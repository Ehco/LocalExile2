namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    // KeywordPopups Withered (1.0.1) and BuffDefinitions withered: 5% increased damage
    // over time taken per stack. The old active effect's chaos stat is not a hit bonus.
    private const int WitherLimit = 10;
    private readonly Dictionary<int, List<double>> _witheredUntil = [];

    internal int WitheredStacks(int monster, double now)
    {
        if (!_witheredUntil.TryGetValue(monster, out var ends)) return 0;
        int count = 0;
        foreach (double end in ends) if (end > now) count++;
        return count;
    }

    private void ApplyWither(int monster, double now, double seconds, int count = 1)
    {
        if (seconds <= 0 || count <= 0 || !MonsterAlive(monster) || BossUntargetable(monster, now)) return;
        if (!_witheredUntil.TryGetValue(monster, out var ends)) _witheredUntil[monster] = ends = new(WitherLimit);
        ends.RemoveAll(end => end <= now);
        double until = now + seconds;
        for (int n = 0; n < Math.Min(WitherLimit, count); n++)
        {
            if (ends.Count == WitherLimit)
            {
                if (ends[0] >= until) break;
                ends.RemoveAt(0);
            }
            int at = ends.BinarySearch(until);
            ends.Insert(at < 0 ? ~at : at, until);
        }
    }

    private IEnumerable<byte[]> WitherChannel(SkillCastPoe2 cast)
    {
        double radius = cast.RadiusCells();
        double seconds = cast.Stat("active_skill_withered_base_duration_ms") / 1000.0
            * (cast.ResolvedSupports?.DurationMultiplier ?? 1);
        if (radius <= 0 || seconds <= 0) return [];
        Schedule(cast.Start + cast.Seconds, now =>
        {
            if (_playerLife <= 0 || _heldCast?.SkillId != cast.SkillId || _held is null) return [];
            for (int i = 0; i < _monsters.Count; i++)
                if (MonsterAlive(i) && Distance(MonsterCell(i, now), cast.AimCell) <= radius)
                    ApplyWither(i, now, seconds);
            return [];
        }, cancellable: true);
        return [];
    }

    private IEnumerable<byte[]> EndWither(SkillCastPoe2 cast)
    {
        return StartCooldown(cast with { Start = cast.Now });
    }
}
