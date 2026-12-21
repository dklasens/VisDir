using System.Buffers.Binary;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using VisDir.Core;

namespace VisDir.Core.Tests;

public sealed class GenericAccuracyTests
{
    [Fact]
    public void FreshSparseWritesAreMeasuredOrReportedAsPending()
    {
        string folder = Path.Combine(Path.GetTempPath(), "visdir-sparse-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            void MakeSparse(string name, bool write)
            {
                using var file = File.Create(Path.Combine(folder, name));
                Assert.True(DeviceIoControl(file.SafeFileHandle, 0x900C4 /* FSCTL_SET_SPARSE */,
                    IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero));
                file.SetLength(64L << 20);
                if (write) file.WriteByte(123);
            }
            MakeSparse("hole", false);
            MakeSparse("written", true);
            using var scanner = new GenericScanner();
            var result = scanner.Scan(new ScanOptions { Path = folder }, default, null);
            Assert.Equal(0UL, result.Root.Children!.Single(n => n.Name == "hole").AllocatedSize);
            var written = result.Root.Children!.Single(n => n.Name == "written");
            Assert.Equal(64UL << 20, written.LogicalSize);
            if (written.AllocatedSize == 0)
                Assert.Contains(result.Issues, i => i.Path == written.GetPath() && i.Reason.Contains("Rescan after writes settle"));
            else Assert.InRange(written.AllocatedSize, 1UL, 64UL << 20);
            Assert.DoesNotContain(result.Issues, i => i.Path == Path.Combine(folder, "hole"));
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool DeviceIoControl(Microsoft.Win32.SafeHandles.SafeFileHandle file, uint code,
        IntPtr input, uint inputSize, IntPtr output, uint outputSize, out uint returned, IntPtr overlapped);

    private unsafe delegate int ParseBatch(byte* data, int length, List<FsNode> sink, bool extended, ulong volume);

    [Fact]
    public unsafe void EnumerationPreservesFullIdentityAndDoesNotDeduplicateDistinctFiles()
    {
        using var scanner = new GenericScanner();
        var parse = typeof(GenericScanner).GetMethod("ParseBatch", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<ParseBatch>(scanner);
        var children = new List<FsNode>();
        foreach (ulong high in new ulong[] { 1, 2 })
        {
            byte[] entry = Entry(high == 1 ? "a" : "b", 42, high);
            fixed (byte* buffer = entry) Assert.Equal(1, parse(buffer, entry.Length, children, true, 0x12345678ABCDEFUL));
        }
        var root = new FsNode { Name = @"C:\", Flags = NodeFlags.Directory };
        root.AddChildren(children);
        HardlinkAccounting.Apply(root);
        TreeOps.Finalize(root);
        Assert.Equal(8192UL, root.TotalAllocated);
        Assert.Equal(2UL, children[1].FileKeyHigh);
        Assert.Equal(0x12345678ABCDEFUL, children[1].VolumeKey);
    }

    [Fact]
    public unsafe void MalformedNamesCannotReadIntoNextEntry()
    {
        using var scanner = new GenericScanner();
        var parse = typeof(GenericScanner).GetMethod("ParseBatch", BindingFlags.Instance | BindingFlags.NonPublic)!
            .CreateDelegate<ParseBatch>(scanner);
        byte[] data = new byte[192];
        Entry("a", 42, 0).CopyTo(data, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(data, 96);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(60), 32);
        var children = new List<FsNode>();
        fixed (byte* buffer = data) Assert.Equal(-1, parse(buffer, data.Length, children, true, 1));
        Assert.Empty(children);
    }

    [Fact]
    public void ActualHardlinksAreStableAcrossThreadCountsAndSubfolderScopes()
    {
        string directory = Path.Combine(Path.GetTempPath(), "visdir-hardlinks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "a"));
        Directory.CreateDirectory(Path.Combine(directory, "z"));
        string source = Path.Combine(directory, "z", "original.bin");
        string alias = Path.Combine(directory, "a", "alias.bin");
        File.WriteAllBytes(source, new byte[16 * 1024]);
        try
        {
            Assert.True(CreateHardLinkW(alias, source, IntPtr.Zero), $"CreateHardLink failed: {Marshal.GetLastWin32Error()}");
            using var scanner = new GenericScanner();
            ScanResult first = scanner.Scan(new ScanOptions { Path = directory, Threads = 1 }, default, null);
            ScanResult second = scanner.Scan(new ScanOptions { Path = directory, Threads = 8 }, default, null);
            Assert.Equal(2, first.Stats.FileCount);
            Assert.Equal(first.Root.TotalAllocated, second.Root.TotalAllocated);
            Assert.Equal(0UL, first.Root.Children!.Single(n => n.Name == "z").TotalAllocated);
            Assert.True(first.Root.Children!.Single(n => n.Name == "a").TotalAllocated > 0);
            ScanResult subtree = scanner.Scan(new ScanOptions { Path = Path.Combine(directory, "z") }, default, null);
            Assert.Equal(first.Root.TotalAllocated, subtree.Root.TotalAllocated);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void HardlinkWithStaleDirectoryEntryUsesTheCurrentFileSize()
    {
        string directory = Path.Combine(Path.GetTempPath(), "visdir-stale-link-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "a"));
        Directory.CreateDirectory(Path.Combine(directory, "z"));
        string source = Path.Combine(directory, "z", "data.bin"), alias = Path.Combine(directory, "a", "data.bin");
        try
        {
            File.WriteAllBytes(source, new byte[4096]);
            Assert.True(CreateHardLinkW(alias, source, IntPtr.Zero), $"CreateHardLink failed: {Marshal.GetLastWin32Error()}");
            using (var file = new FileStream(source, FileMode.Append)) file.Write(new byte[1 << 20]);
            const ulong length = (1 << 20) + 4096;
            using var scanner = new GenericScanner();
            ScanResult result = scanner.Scan(new ScanOptions { Path = directory }, default, null);
            FsNode owner = result.Root.Children!.Single(n => n.Name == "a").Children!.Single();
            FsNode other = result.Root.Children!.Single(n => n.Name == "z").Children!.Single();
            Assert.Equal(length, owner.LogicalSize);
            Assert.Equal(length, other.LogicalSize);
            Assert.Equal(0UL, other.AllocatedSize);
            Assert.InRange(owner.AllocatedSize, length, length + (1 << 20));
            Assert.Equal(owner.AllocatedSize, result.Root.TotalAllocated);
            Assert.Empty(result.Issues);
        }
        finally { Directory.Delete(directory, true); }
    }

    [Fact]
    public void WindowsCompressedFileReportsItsDiskUsage()
    {
        string directory = Path.Combine(Path.GetTempPath(), "visdir-wof-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path = Path.Combine(directory, "packed.bin");
            var content = new byte[4 << 20];
            for (int i = 0; i < content.Length; i++) content[i] = (byte)(i / 97 % 251);
            File.WriteAllBytes(path, content);
            // compact.exe reports success even where the filesystem lacks WOF support, so check the result.
            using (var compact = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("compact.exe", $"/c /exe:xpress4k \"{path}\"")
                { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true })!)
            {
                compact.StandardOutput.ReadToEnd();
                compact.WaitForExit();
            }
            uint low = GetCompressedFileSizeW(path, out uint high);
            Assert.True(high == 0 && low < content.Length, "This test needs a temporary folder on an NTFS volume.");
            using var scanner = new GenericScanner();
            ScanResult result = scanner.Scan(new ScanOptions { Path = directory }, default, null);
            FsNode file = Assert.Single(result.Root.Children!);
            Assert.Equal((ulong)content.Length, file.LogicalSize);
            Assert.Equal(low, file.AllocatedSize);
            Assert.Equal(low, result.Root.TotalAllocated);
            Assert.Empty(result.Issues);
        }
        finally { Directory.Delete(directory, true); }
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetCompressedFileSizeW(string path, out uint high);

    [Fact]
    public void CancelledScanDoesNotPublishAPartialSuccess()
    {
        using var scanner = new GenericScanner();
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => scanner.Scan(
            new ScanOptions { Path = Path.GetTempPath() }, cancellation.Token, null));
    }

    private static byte[] Entry(string name, long low, ulong high)
    {
        var bytes = new byte[96];
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(40), 4096);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(48), 4096);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(60), (uint)(name.Length * 2));
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(72), low);
        BinaryPrimitives.WriteUInt64LittleEndian(bytes.AsSpan(80), high);
        Encoding.Unicode.GetBytes(name).CopyTo(bytes, 88);
        return bytes;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateHardLinkW(string newName, string existingName, IntPtr security);
}
