using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private readonly Dictionary<int, int> _easyTargets = [];

    private IEnumerable<byte[]> PushOnHit(int i, SkillModifiers m, bool native, int distance, int limit, int near, int far, double now)
    {
        if (!m.Push && !native) return [];
        return PushTarget(i, now, distance, m.PushRange > 0 ? m.PushRange : limit, near, far, m.PushMore, m.EasyTarget);
    }

    // Resolve the displacement on the walk grid. No client impulse or extra
    // monster action is synthesized. Pinned targets and stationary bosses stay put.
    private IEnumerable<byte[]> PushTarget(int i, double now, int distance, int limit, int near, int far, double more, int weakness,
        (int X, int Y)? centre = null)
    {
        if (!MonsterAlive(i) || Pinned(i, now) || _bosses.ContainsKey(i) || BossUntargetable(i, now)) yield break;
        var source = centre ?? Walk.Cell(now);
        var at = MonsterCell(i, now);
        double length = Distance(source, at);
        if (length <= 0 || more <= 0) yield break;
        double share = limit <= 0 ? 0 : Math.Clamp(length / AreaCells(limit), 0, 1);
        // In the absence of a native distance, use a five-unit local estimate.
        double units = (distance == 0 ? 5 : distance / 100d) * more * Math.Max(0, 1 + (near + (far - near) * share) / 100d);
        double cells = Math.Abs(units) * CellsPerAreaUnit;
        if (limit > 0) cells = Math.Min(cells, AreaCells(limit));
        if (units < 0) cells = Math.Min(cells, length - 1);
        var to = at;
        for (int n = 1; n <= Math.Round(cells); n++)
        {
            double scale = Math.Sign(units) * n / length;
            int x = at.X + (int)Math.Round((at.X - source.X) * scale);
            int y = at.Y + (int)Math.Round((at.Y - source.Y) * scale);
            if (_walkable != null && !_walkable(x, y)) break;
            if (!ShotLineClear(to, (x, y))) break;
            to = (x, y);
        }
        if (to == at) yield break;
        var state = _monsterStates[i];
        state.Walk.Place(to, now);
        state.NextDecision = Math.Max(state.NextDecision, now + .1);
        if (weakness > 0) _easyTargets[i] = weakness;
        yield return InstanceMovementPoe2.Teleport(MonsterId(i), to.X, to.Y);
    }

    private IEnumerable<byte[]> WindWave(double now)
    {
        var origin = Walk.Cell(now);
        foreach (int i in MonstersInRadius(origin, AreaCells(20), now).ToArray())
            if (ShotLineClear(origin, MonsterCell(i, now)))
                foreach (var m in PushTarget(i, now, 1200, 20, 50, -90, 1, 0)) yield return m;
    }
}
