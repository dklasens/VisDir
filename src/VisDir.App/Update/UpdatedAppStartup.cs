using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;

namespace VisDir.App.Update;

internal static class UpdatedAppStartup
{
    private const string WindowArgument = "--updated-window";
    private static EventWaitHandle? _ready;
    private static Timer? _startupDeadline;

    // Older per-machine updaters launch the new EXE elevated and watch that PID
    // for failure. Ask the desktop shell to launch the actual UI as the desktop
    // user, then acknowledge the old updater only after the window's Loaded event.
    internal static bool HandOff(string[] arguments)
    {
        if (arguments is [WindowArgument, var value] && Guid.TryParseExact(value, "N", out var id))
        {
            using var identity = WindowsIdentity.GetCurrent();
            var acl = new EventWaitHandleSecurity();
            acl.AddAccessRule(new EventWaitHandleAccessRule(identity.User!, EventWaitHandleRights.FullControl, AccessControlType.Allow));
            acl.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
                EventWaitHandleRights.Synchronize, AccessControlType.Allow));
            _ready = EventWaitHandleAcl.Create(false, EventResetMode.ManualReset, EventName(id), out bool created, acl);
            if (!created) throw new InvalidOperationException("Update confirmation already exists.");
            // Release the new binaries for rollback even if UI initialization stalls.
            _startupDeadline = new Timer(_ => { if (!_ready.WaitOne(0)) Environment.Exit(1); },
                null, TimeSpan.FromSeconds(18), Timeout.InfiniteTimeSpan);
            return false;
        }
        if (arguments.Length != 0 || !UpdateService.HasPendingStartupHealthCheck || !Core.ScanCoordinator.IsElevated()) return false;
        id = Guid.NewGuid();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application", throwOnError: true)!)!;
        dynamic windows = shell.Windows();
        object location = 0;
        object? root = null;
        int hwnd = 0;
        dynamic desktop = windows.FindWindowSW(ref location, ref root, 8 /* SWC_DESKTOP */, ref hwnd, 1 /* SWFO_NEEDDISPATCH */);
        string exe = Environment.ProcessPath ?? throw new InvalidOperationException("Application path unavailable.");
        desktop.Document.Application.ShellExecute(exe, $"{WindowArgument} {id:N}", AppContext.BaseDirectory, "open", 1);

        var clock = Stopwatch.StartNew();
        TimeSpan timeout = TimeSpan.FromSeconds(22);
        while (clock.Elapsed < timeout)
        {
            if (EventWaitHandleAcl.TryOpenExisting(EventName(id), EventWaitHandleRights.Synchronize, out var signal))
            {
                using (signal)
                    if (signal.WaitOne(TimeSpan.FromMilliseconds(Math.Max(0, (timeout - clock.Elapsed).TotalMilliseconds))))
                    {
                        UpdateService.ReportHealthyStart();
                        return true;
                    }
                break;
            }
            Thread.Sleep(50);
        }
        throw new TimeoutException("The updated window did not report a healthy startup.");
    }

    private static string EventName(Guid id) => @"Local\VisDir-update-window-" + id.ToString("N");

    internal static void ReportReady()
    {
        if (_ready is not null) _ready.Set();
        else UpdateService.ReportHealthyStart();
        _startupDeadline?.Dispose();
    }
}
