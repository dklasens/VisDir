using VisDir.App.Sunburst;
using VisDir.Core;

namespace VisDir.App;

/// <summary>A bounded projection of an immutable scan snapshot. Only one page gets row models.</summary>
public sealed record DirectoryPage(
    IReadOnlyList<FsNode> Nodes, IReadOnlyDictionary<FsNode, int> BranchRanks,
    int PageIndex, int PageCount, int MatchCount, int TotalCount,
    int SmallerCount, ulong SmallerBytes, bool IncludesSmallerGroup)
{
    public const int PageSize = 200;
}

/// <summary>Page offsets for one folder and filter in an immutable scan snapshot.</summary>
public sealed class DirectoryViewModel
{
    private readonly FsNode _root;
    private readonly string _query;
    private readonly bool _showAll;
    private readonly bool _groupSmaller;
    private readonly IReadOnlyList<FsNode> _children;
    private readonly Dictionary<FsNode, int> _ranks = new(ReferenceEqualityComparer.Instance);
    private readonly List<int>? _pageStarts;
    private readonly int _matchingChildren;
    private readonly int _smallerCount;
    private readonly ulong _smallerBytes;

    public static DirectoryPage Build(FsNode root, string query, bool showAll, int pageIndex,
        CancellationToken cancellationToken = default) =>
        new DirectoryViewModel(root, query, showAll, cancellationToken).GetPage(pageIndex, cancellationToken);

    internal DirectoryViewModel(FsNode root, string query, bool showAll, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _root = root;
        _children = root.Children ?? [];
        _query = query.Trim();
        _showAll = showAll;
        _groupSmaller = !showAll && _query.Length == 0 && root.TotalAllocated > 0;
        // An unfiltered, expanded page starts at its array offset. Other views need
        // only one child index per page, even if a filter matches millions of names.
        if (_groupSmaller || _query.Length > 0) _pageStarts = [];
        for (int i = 0; i < _children.Count; i++)
        {
            if ((i & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
            FsNode child = _children[i];
            bool visible = SunburstLayout.IsVisibleChild(root, child, i, _ranks.Count);
            if (visible) _ranks.Add(child, _ranks.Count);
            else
            {
                _smallerCount++;
                _smallerBytes = TreeOps.SaturatingAdd(_smallerBytes, child.TotalAllocated);
            }
            if ((_groupSmaller && !visible) || !NameMatches(child)) continue;
            if (_pageStarts is not null && _matchingChildren % DirectoryPage.PageSize == 0) _pageStarts.Add(i);
            _matchingChildren++;
        }
    }

    private bool NameMatches(FsNode child) =>
        _query.Length == 0 || child.Name.Contains(_query, StringComparison.OrdinalIgnoreCase);

    internal bool IsFor(FsNode root, string query, bool showAll) =>
        ReferenceEquals(root, _root) && _showAll == showAll && string.Equals(query, _query, StringComparison.OrdinalIgnoreCase);

    internal DirectoryPage GetPage(int pageIndex, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        bool group = _groupSmaller && _smallerCount > 0;
        int matches = _matchingChildren + (group ? 1 : 0);
        int pages = Math.Max(1, (int)(((long)matches + DirectoryPage.PageSize - 1) / DirectoryPage.PageSize));
        pageIndex = Math.Clamp(pageIndex, 0, pages - 1);
        int start = pageIndex * DirectoryPage.PageSize;
        int count = Math.Min(DirectoryPage.PageSize, _matchingChildren - start);
        var nodes = new List<FsNode>(count);
        if (count > 0)
        {
            int i = _pageStarts?[pageIndex] ?? start;
            while (nodes.Count < count)
            {
                if ((i & 255) == 0) cancellationToken.ThrowIfCancellationRequested();
                FsNode child = _children[i++];
                if ((!_groupSmaller || _ranks.ContainsKey(child)) && NameMatches(child)) nodes.Add(child);
            }
        }
        return new DirectoryPage(nodes, _ranks, pageIndex, pages, matches, _children.Count,
            _smallerCount, _smallerBytes, group && pageIndex == pages - 1);
    }
}

/// <summary>Invalidates all work and references belonging to a previous directory or scan.</summary>
public sealed class DirectoryViewSession : IDisposable
{
    private CancellationTokenSource _cancellation = new();
    public FsNode? Root { get; private set; }
    public long Generation { get; private set; }
    public CancellationToken Token => _cancellation.Token;

    public void Reset(FsNode? root)
    {
        _cancellation.Cancel();
        _cancellation.Dispose();
        _cancellation = new CancellationTokenSource();
        Root = root;
        Generation++;
    }

    public bool IsCurrent(long generation, FsNode root) =>
        generation == Generation && ReferenceEquals(Root, root);

    public void Dispose()
    {
        _cancellation.Cancel();
        _cancellation.Dispose();
        Root = null;
        Generation++;
    }
}
