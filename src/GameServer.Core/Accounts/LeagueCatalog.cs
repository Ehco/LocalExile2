using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Accounts;

/// <summary>The Standard, Hardcore and Solo Self-Found variants used by the PoE2 character screen.</summary>
public sealed record League(string Name, string Base, bool Hardcore, bool Ssf,
    string SsfParent = "", string HardcoreParent = "")
{
    public bool IsMain => !Hardcore && !Ssf;

    public string Description =>
        (string.Equals(Base, LeagueCatalog.Standard, StringComparison.OrdinalIgnoreCase) ? "The permanent league." : $"The {Base} challenge league.")
        + (Hardcore ? " Characters that die move to the parent league." : "")
        + (Ssf ? " Solo Self-Found disables trading and parties." : "");

    // The fifth string remains present on the wire even though the client has no third variant.
    public LeagueEntry Entry() => new(Name, Description, SsfParent, HardcoreParent, "", 0, 0, 0,
        (byte)((IsMain ? LeagueEntry.Main : 0) | (Hardcore ? LeagueEntry.Hardcore : 0)),
        (byte)(IsMain ? 0 : LeagueEntry.Variant), 0, 0, 0, 0xd1);
}

public sealed class LeagueCatalog
{
    public const string Standard = "Standard";

    public IReadOnlyList<League> All { get; }

    public LeagueCatalog(IEnumerable<string> baseLeagues)
    {
        var all = new List<League>();
        foreach (string b in baseLeagues.Select(n => n.Trim()).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            all.AddRange(Variants(b));
        if (all.Count == 0) all.AddRange(Variants(Standard));
        All = all;
    }

    public static LeagueCatalog Default { get; } = new([Standard]);

    public static LeagueCatalog FromEnvironment() =>
        Environment.GetEnvironmentVariable("Game_LEAGUES") is { Length: > 0 } list ? new(list.Split(',')) : Default;

    public League? Find(string? name) =>
        name is null ? null : All.FirstOrDefault(l => string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Resolves saved characters in the configured catalog or the default Standard family.
    /// Creation uses <see cref="Find"/> so a narrower configuration does not offer disabled families again.</summary>
    public League? ResolveSavedLeague(string? name) => Find(name) ?? Default.Find(name);

    private static IEnumerable<League> Variants(string b)
    {
        bool std = string.Equals(b, Standard, StringComparison.OrdinalIgnoreCase);
        string hc = std ? "Hardcore" : $"Hardcore {b}";
        string ssf = $"SSF {b}";
        string hcSsf = std ? "SSF Hardcore" : $"HC SSF {b}";
        yield return new(b, b, false, false);
        yield return new(hc, b, true, false, HardcoreParent: b);
        yield return new(ssf, b, false, true, SsfParent: b);
        yield return new(hcSsf, b, true, true, SsfParent: hc);
    }
}
