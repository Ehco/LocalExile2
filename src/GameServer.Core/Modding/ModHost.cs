using System.Reflection;
using System.Runtime.Loader;

namespace GameServer.Core.Modding;

/// <summary>Loads the mods of a folder (<c>&lt;Name&gt;/&lt;Name&gt;.dll</c>, by name), calls their hooks and reloads the ones
/// whose DLLs change. A mod that cannot be loaded or throws is logged and left out; the others and the server go on. Mods are
/// ordinary .NET code with the server's own rights: this is no sandbox.</summary>
public sealed class ModHost(Action<string> log) : IDisposable
{
    private static readonly TimeSpan WatchInterval = TimeSpan.FromSeconds(1);

    private sealed class Entry(string folder, string stamp, int id)
    {
        public string Folder { get; } = folder;
        public string Stamp { get; } = stamp;
        public int Id { get; } = id;
        public string Name { get; set; } = folder;
        public Mod? Mod { get; set; }
        public Context? Context { get; set; }
        public string? Error { get; set; }
    }

    private readonly List<Entry> _entries = [];
    private readonly object _gate = new();
    private string? _root;
    private Timer? _watch;
    private Dictionary<string, string> _seen = [];
    private int _lastId;

    public static ModHost Load(string root, Action<string> log)
    {
        var host = new ModHost(log) { _root = Path.GetFullPath(root) };
        host.Refresh(force: true);
        return host;
    }

    /// <summary>From now on looks at the folder every second and takes up what changed.</summary>
    public void Watch() => _watch ??= new Timer(_ =>
    {
        // A folder in the middle of a change can refuse to be read: the next look will do.
        try { Refresh(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }, null, WatchInterval, WatchInterval);

    /// <summary>Loads new mods, reloads changed ones and unloads those whose folder is gone; with <paramref name="force"/>,
    /// reloads all. Without it a change counts once two looks in a row find the same files: a build may still be copying.</summary>
    public void Refresh(bool force = false)
    {
        lock (_gate)
        {
            if (_root is null) return;
            var found = Directory.Exists(_root)
                ? Directory.GetDirectories(_root).ToDictionary(f => Path.GetFileName(f), Stamp) : [];
            foreach (var gone in _entries.Where(e => !found.ContainsKey(e.Folder)).ToList()) Unload(gone);
            foreach (var (folder, stamp) in found.OrderBy(f => f.Key, StringComparer.OrdinalIgnoreCase))
            {
                var old = _entries.Find(e => e.Folder == folder);
                if (!force && (old?.Stamp == stamp || _seen.GetValueOrDefault(folder) != stamp)) continue;
                if (old is not null) Unload(old);
                LoadFolder(folder, stamp);
            }
            _seen = found;
            _entries.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Folder, b.Folder));
        }
    }

    // What a reload depends on: the folder's DLLs. Not its other files, which the mod may write itself.
    private static string Stamp(string folder) => string.Join('|', new DirectoryInfo(folder).GetFiles("*.dll")
        .OrderBy(f => f.Name, StringComparer.Ordinal).Select(f => $"{f.Name}:{f.Length}:{f.LastWriteTimeUtc.Ticks}"));

    private void LoadFolder(string folder, string stamp)
    {
        var entry = NewEntry(folder, stamp);
        try
        {
            string path = Path.Combine(_root!, folder, folder + ".dll");
            if (!File.Exists(path)) throw new FileNotFoundException($"no {folder}.dll in its folder");
            entry.Context = new Context(path);
            var assembly = entry.Context.LoadCopy(path);
            var types = assembly.GetExportedTypes().Where(t => t.IsSubclassOf(typeof(Mod)) && !t.IsAbstract).ToList();
            if (types.Count != 1) throw new InvalidOperationException($"{types.Count} public Mod classes, expected one");
            entry.Name = $"{folder} {assembly.GetName().Version?.ToString(3)}";
            Start(entry, (Mod)Activator.CreateInstance(types[0])!, Path.GetDirectoryName(path)!);
        }
        catch (Exception e)
        {
            Stop(entry, "load", (e as TargetInvocationException)?.InnerException ?? e);
        }
    }

    internal void Add(string name, Mod mod)
    {
        lock (_gate) Start(NewEntry(name, ""), mod, "");
    }

    private Entry NewEntry(string folder, string stamp)
    {
        var entry = new Entry(folder, stamp, ++_lastId);
        _entries.Add(entry);
        return entry;
    }

    private void Start(Entry entry, Mod mod, string folder)
    {
        string name = entry.Name;
        (mod.Folder, mod.Logger) = (folder, line => log($"{name}: {line}"));
        entry.Mod = mod;
        if (Call(entry, nameof(Mod.OnLoad), m => { m.OnLoad(); return true; })) log($"{name} loaded");
    }

    private void Unload(Entry entry)
    {
        // A stopped mod too: it may have started something in OnLoad.
        try { entry.Mod?.OnUnload(); }
        catch (Exception e) { log($"{entry.Name} failed in {nameof(Mod.OnUnload)}: {e}"); }
        if (entry.Mod is not null) log($"{entry.Name} unloaded");
        entry.Mod = null;
        entry.Context?.Unload();   // the memory goes once nothing uses the old copy any more
        _entries.Remove(entry);
    }

    /// <summary>Stops watching and unloads every mod.</summary>
    public void Dispose()
    {
        _watch?.Dispose();
        lock (_gate)
        {
            _root = null;   // a look already waiting for the lock loads nothing again
            foreach (var entry in _entries.ToList()) Unload(entry);
        }
    }

    /// <summary>One line per mod for <c>/mods</c>, with what stopped it.</summary>
    public IReadOnlyList<string> Describe()
    {
        lock (_gate)
            return _entries.Count == 0 ? ["No mods loaded."]
                : [.. _entries.Select(e => e.Error is null ? e.Name : $"{e.Name} (stopped: {e.Error})")];
    }

    /// <summary>Calls <see cref="Mod.OnEnter"/> on the mods loaded since <paramref name="entered"/>, a session's last
    /// result (0 at first), and returns the new one. The session's other hooks take it, so that OnEnter always comes first,
    /// for a mod loaded while the player is in the area as well. A number, not the mods: a session must not keep an unloaded
    /// mod in memory.</summary>
    internal int Enter(int entered, IModSession session)
    {
        lock (_gate)
        {
            foreach (var entry in _entries)
                if (entry.Id > entered) Call(entry, nameof(Mod.OnEnter), mod => { mod.OnEnter(session); return true; });
            return _lastId;
        }
    }

    /// <summary>Calls a hook on each running mod the session has entered, until one returns true; whether one did.</summary>
    internal bool Any(string hook, int entered, Func<Mod, bool> call)
    {
        lock (_gate)
            foreach (var entry in _entries)
                if (entry.Id <= entered && Call(entry, hook, call)) return true;
        return false;
    }

    internal void Each(string hook, int entered, Action<Mod> call) => Any(hook, entered, mod => { call(mod); return false; });

    private bool Call(Entry entry, string hook, Func<Mod, bool> call)
    {
        if (entry.Error is not null || entry.Mod is not { } mod) return false;
        try { return call(mod); }
        catch (Exception e) { Stop(entry, hook, e); return false; }
    }

    private void Stop(Entry entry, string hook, Exception e)
    {
        entry.Error = $"{hook}: {e.GetType().Name}: {e.Message}";
        log($"{entry.Name} stopped in {hook}: {e}");
    }

    // A mod's own dependencies come from its folder. The server's assemblies must be the running ones, even when a copy lies
    // beside the mod: with a second GameServer.Core its class would not be a Mod.
    private sealed class Context(string path) : AssemblyLoadContext(Path.GetFileNameWithoutExtension(path), isCollectible: true)
    {
        private readonly AssemblyDependencyResolver _resolver = new(path);

        protected override Assembly? Load(AssemblyName name) =>
            name.Name?.StartsWith("GameServer.", StringComparison.Ordinal) != true
            && _resolver.ResolveAssemblyToPath(name) is { } file ? LoadCopy(file) : null;

        // From memory: a file loaded by path stays locked, and a build could not replace it.
        public Assembly LoadCopy(string file)
        {
            string symbols = Path.ChangeExtension(file, ".pdb");
            using var dll = new MemoryStream(File.ReadAllBytes(file));
            using var pdb = File.Exists(symbols) ? new MemoryStream(File.ReadAllBytes(symbols)) : null;
            return LoadFromStream(dll, pdb);
        }
    }
}
