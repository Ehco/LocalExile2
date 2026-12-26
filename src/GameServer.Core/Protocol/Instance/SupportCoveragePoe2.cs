using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>Single-support coverage in a local extract. This measures stat mapping, not combat behaviour.</summary>
public sealed record SupportCoveragePoe2(int RequestedLevel, int Skills, int SkippedSkills,
    IReadOnlyList<int> SkippedSupports, IReadOnlyList<SupportCoveragePoe2.Support> Supports)
{
    public sealed record Support(int Row, string Name, int Level, int Accepted, int PairsWithUnmappedStats, string[] UnmappedStats);

    public int Pairs => Skills * Supports.Count;
    public int Accepted => Supports.Sum(s => s.Accepted);
    public int Refused => Pairs - Accepted;
    public int PairsWithUnmappedStats => Supports.Sum(s => s.PairsWithUnmappedStats);
    public int DistinctUnmappedStats => Supports.SelectMany(s => s.UnmappedStats).Distinct(StringComparer.Ordinal).Count();

    public static SupportCoveragePoe2 Inventory(IEnumerable<Poe2Gems.Gem> gems, int level = 1)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(level);
        var rows = gems.OrderBy(g => g.Row).ToArray();
        var candidates = rows.Where(g => g.Kind != Poe2Gems.SupportKind).ToArray();
        // The runtime can fall back to permissive compatibility for old extracts. Require the
        // skill type and support level records here so missing data cannot look like coverage.
        var skills = candidates.Where(g => g.SkillData is not null).ToArray();
        List<int> skipped = [];
        List<Support> supports = [];
        foreach (var gem in rows.Where(g => g.Kind == Poe2Gems.SupportKind))
        {
            if (gem.SupportData?.At(level) is not { } effective)
            {
                skipped.Add(gem.Row);
                continue;
            }

            int accepted = 0, withGaps = 0;
            SortedSet<string> unmapped = new(StringComparer.Ordinal);
            foreach (var skill in skills)
            {
                var modifiers = SupportsPoe2.Modifiers(skill, [(gem, level)]);
                if (modifiers.Refused.Count != 0) continue;
                accepted++;
                if (modifiers.Unapplied.Count == 0) continue;
                withGaps++;
                unmapped.UnionWith(modifiers.Unapplied);
            }
            supports.Add(new(gem.Row, gem.Name, effective.Level, accepted, withGaps, [.. unmapped]));
        }
        return new(level, skills.Length, candidates.Length - skills.Length, skipped, supports);
    }
}
