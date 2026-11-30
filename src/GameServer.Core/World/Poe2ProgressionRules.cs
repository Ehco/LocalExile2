namespace GameServer.Core.World;

/// <summary>
/// PoE2's progression rules where they differ from PoE1's shared <see cref="Progression"/> (wave 107). Off unless
/// <c>Game_POE2_PROGRESSION_RULES=1</c>: none of them has been seen live.
/// <list type="bullet">
/// <item>The death experience penalty: none in the campaign (Acts 1–4 and the interludes, WorldAreas Act 1–6); in the
/// endgame (WorldAreas Act 10, its towns and hideouts excepted) a death loses 10 % of the current level's experience
/// (the span from its start to the next level's), never below the level's start. No loss at the last level.</item>
/// <item>The extra level penalty from level 95: experience × 1 / (1 + 0.1 × (level − 94)), as PoE1's (the PoE2
/// formula past the safe zone is PoE1's curve; that this one also holds is assumed).</item>
/// </list>
/// The other rules already match: ExperienceLevels (100 rows, the generated table equals build 26744644's), the safe
/// zone 3 + level / 16, the rarity's experience through <c>monster_slain_experience_+%</c> (Poe2MonsterRarity.With), no
/// party share (one player per session), life 16 + 12 per level + 2 per strength, mana 30 + 4 per level + 2 per
/// intelligence, no attributes per level (Character.ot life_per_level 12, mana_per_level 4, *_per_level 0).
/// </summary>
public static class Poe2ProgressionRules
{
    /// <summary>Game_POE2_PROGRESSION_RULES=1 turns the rules on (the death penalty, the level 95+ penalty, and the
    /// Gateway's per-instance monster memory).</summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_PROGRESSION_RULES") == "1";

    /// <summary>The share of the current level's experience a death in the endgame loses.</summary>
    public const double DeathPenaltyShare = 0.10;

    /// <summary>WorldAreas' Act of the endgame (the Atlas maps, Ziggurat Refuge, the expedition sub-areas).</summary>
    public const int EndgameAct = 10;

    /// <summary>Whether a death in <paramref name="area"/> costs experience: an endgame area that is not a town. Unknown
    /// areas (null) cost nothing.</summary>
    public static bool DeathPenaltyApplies(Poe2Areas.Area? area) => area is { Town: false, Act: >= EndgameAct };

    /// <summary>The experience a death loses at <paramref name="experience"/>: 10 % of the level's span, at most what the
    /// player has above the level's start; 0 at the last level or without the table.</summary>
    public static uint DeathExperienceLoss(uint experience, IReadOnlyList<uint> levelStarts)
    {
        int level = Progression.LevelFor(experience, levelStarts);
        if (level >= levelStarts.Count || level >= Progression.MaxLevel) return 0;
        uint start = levelStarts[level - 1], next = levelStarts[level];
        uint loss = (uint)Math.Floor((next - start) * DeathPenaltyShare);
        return Math.Min(loss, experience - start);
    }

    /// <summary>The extra experience factor from level 95: 1 / (1 + 0.1 × (level − 94)); 1 below 95.</summary>
    public static double HighLevelFactor(int playerLevel) => playerLevel < 95 ? 1 : 1 / (1 + 0.1 * (playerLevel - 94));

    /// <summary>A kill's experience with the level 95+ factor applied (at least 1 when <paramref name="gain"/> is).</summary>
    public static uint WithHighLevelFactor(uint gain, int playerLevel)
    {
        double f = HighLevelFactor(playerLevel);
        return gain == 0 || f >= 1 ? gain : (uint)Math.Max(1, Math.Round(gain * f));
    }
}
