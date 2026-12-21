namespace GameServer.Data.Ggpk;

/// <summary>Read-only access to PoE2's loose <c>Bundles2</c> files using a caller-supplied decoder.</summary>
public sealed class GameFileSystem : IDisposable
{
    private const long BundleCacheBudgetBytes = 1L << 30; // 1 GiB

    private readonly string _installRoot;
    private readonly IOodleDecoder _oodle;
    private readonly Dictionary<int, byte[]> _bundleCache = new();
    private readonly LinkedList<int> _lru = new();
    private readonly Dictionary<int, LinkedListNode<int>> _lruNodes = new();
    private long _cacheBytes;

    public GameIndex Index { get; }

    private GameFileSystem(string installRoot, GameIndex index, IOodleDecoder oodle)
    {
        _installRoot = installRoot;
        Index = index;
        _oodle = oodle;
    }

    /// <summary>Opens a loose <c>Bundles2</c> folder (a Steam install): the index is <c>Bundles2/_.index.bin</c> and
    /// the bundle names it lists are relative to the install root, the folder's parent.</summary>
    public static GameFileSystem OpenBundles(string bundlesDir, IOodleDecoder oodle)
    {
        byte[] indexRaw = File.ReadAllBytes(Path.Combine(bundlesDir, "_.index.bin"));
        var index = GameIndex.Parse(BundleFile.DecompressWhole(indexRaw, oodle));
        string root = Path.GetDirectoryName(Path.GetFullPath(bundlesDir).TrimEnd(Path.DirectorySeparatorChar, '/'))
            ?? throw new ArgumentException($"no parent folder: {bundlesDir}", nameof(bundlesDir));
        return new GameFileSystem(root, index, oodle);
    }

    public bool TryReadFile(string path, out byte[] data)
    {
        if (!Index.TryGetFile(path, out var loc))
        {
            data = Array.Empty<byte>();
            return false;
        }
        data = BundleFile.DecompressSlice(GetBundle(loc.BundleIndex), loc.Offset, loc.Size, _oodle);
        return true;
    }

    /// <summary>Every file path in the bundle index (decompresses the path table once per call).</summary>
    public IEnumerable<string> EnumeratePaths() => Index.Paths(BundleFile.DecompressWhole(Index.PathTableBundle, _oodle));

    public byte[] ReadFile(string path)
    {
        if (!TryReadFile(path, out var data))
            throw new FileNotFoundException($"file not present in bundle index: {path}", path);
        return data;
    }

    public void ClearBundleCache()
    {
        _bundleCache.Clear();
        _lru.Clear();
        _lruNodes.Clear();
        _cacheBytes = 0;
    }

    private byte[] GetBundle(int index)
    {
        if (_bundleCache.TryGetValue(index, out var cached))
        {
            Touch(index);
            return cached;
        }

        byte[] raw = File.ReadAllBytes(Path.Combine(_installRoot, Index.BundleFiles[index]));
        _bundleCache[index] = raw;
        _lruNodes[index] = _lru.AddFirst(index);
        _cacheBytes += raw.Length;

        while (_cacheBytes > BundleCacheBudgetBytes && _lru.Last is { } last)
        {
            int evict = last.Value;
            _lru.RemoveLast();
            _lruNodes.Remove(evict);
            if (_bundleCache.Remove(evict, out var evicted))
                _cacheBytes -= evicted.Length;
        }

        return raw;
    }

    private void Touch(int index)
    {
        if (_lruNodes.TryGetValue(index, out var node))
        {
            _lru.Remove(node);
            _lru.AddFirst(node);
        }
    }

    public void Dispose() => ClearBundleCache();
}
