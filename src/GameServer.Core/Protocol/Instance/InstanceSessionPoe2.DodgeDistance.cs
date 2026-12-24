namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// How far a dodge roll goes (Agents/docs/poe2-dodge-roll-distance.md). The client's roll takes dodge_roll_travel_distance from
/// its skill record when it starts and lengthens it by the movement speed. The stat is one the server works out, as the
/// client's own function does (0x142822e80 on build 27491293): dodge_roll_base_travel_distance, plus the part for having
/// rolled recently or the one for not having, plus the part while surrounded. A roll whose distance is not the one in the record
/// gets the record again before it starts, so the client and the walk estimate go equally far.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>"Recently": the past 4 seconds (KeywordPopups), here since the last roll began.</summary>
    public const double RecentSeconds = 4;

    /// <summary>Surrounded: at least this many enemies within 3 metres (GameConstants
    /// BaseRequiredEnemiesToBeConsideredSurrounded; KeywordPopups Surrounded), one at the least whatever lowers it.</summary>
    public const int SurroundedEnemies = 5;

    /// <summary>The 3 metres of <see cref="SurroundedEnemies"/> in grid cells.</summary>
    public static double SurroundedCells => AreaCells(30);

    // When the last roll of this session began.
    private double _rolledAt = double.NegativeInfinity;

    private bool RolledRecently(double now) => now < _rolledAt + RecentSeconds;

    private bool Surrounded((int X, int Y) at, Dictionary<string, int> stats, double now) => S(stats, "always_is_surrounded") != 0
        || Enumerable.Range(0, _monsters.Count).Count(i => MonsterAlive(i) && Dist(MonsterPosition(i, now), at) <= SurroundedCells)
            >= Math.Max(1, SurroundedEnemies + S(stats, "required_enemies_to_be_considered_surrounded_offset"));

    // The roll's dodge_roll_base_travel_distance and dodge_roll_travel_distance for one that starts now.
    private (int Base, int Travel) RollTravel((int X, int Y) at, double now)
    {
        var stats = CombatStatsLocked(now);
        int start = DodgeRollBaseTravelDistance + S(stats, "dodge_roll_base_travel_distance");
        int surrounded = S(stats, "dodge_roll_travel_distance_+_while_surrounded");
        return (start, start
            + S(stats, RolledRecently(now) ? "dodge_roll_travel_distance_+_if_dodge_rolled_recently" : "dodge_roll_travel_distance_+_if_not_dodge_rolled_recently")
            + (surrounded != 0 && Surrounded(at, stats, now) ? surrounded : 0));
    }

    // The roll's skill record with these distances, when the client has others.
    private IEnumerable<byte[]> RollRecord(int start, int travel)
    {
        IReadOnlyList<(uint Key, int Value)> stats = [(DodgeRollBaseTravelDistanceStat, start), (DodgeRollTravelDistanceStat, travel)];
        if (_player.Skills?.FirstOrDefault(s => s.Id == Poe2StartingSkills.DodgeRollId) is not { } old || old.Stats?.SequenceEqual(stats) == true) return [];
        var skill = old with { Stats = stats };
        _player = _player with { Skills = [.. _player.Skills.Select(s => s.Id == skill.Id ? skill : s)] };
        return [InstanceGemsPoe2.ActorSkills(PlayerId, [skill])];
    }
}
