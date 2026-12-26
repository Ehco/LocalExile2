using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private static double SelfDuration(int modifier) => Math.Max(0, 1 + modifier / 100d);

    // Action duration is fixed at payment. Only complete quarters count.
    private (SkillModifiers? Mods, int Quarters) ActionDefence(double now)
    {
        if (_supports.Count == 0 || _playerAction is not { } a || now < a.Start || now >= a.End) return default;
        return (GemModifiers(a.SkillId), (int)Math.Floor(a.Seconds * 4));
    }

    private int ActionDefenceIncrease(bool armour, double now)
    {
        var (m, units) = ActionDefence(now);
        return m == null ? 0 : units * (armour ? m.ActionArmour : m.ActionEvasion);
    }

    // Integrate each hit separately over eight seconds, including any final
    // fraction between ticks. Recovery that exceeds a full pool is lost.
    private readonly record struct Recoup(double Life, double Mana, double Last, double End);
    private readonly List<Recoup> _recoup = [];

    private void StartRecoup(double life, double mana, double now)
    {
        if (life > 0 || mana > 0) _recoup.Add(new(life / 8, mana / 8, now, now + 8));
    }

    private void RecoupHit(int damage, double now)
    {
        var (m, quarters) = ActionDefence(now);
        if (m == null || quarters == 0) return;
        double basis = damage * quarters / 100d;
        StartRecoup(basis * m.LifeRecoup, basis * m.ManaRecoup, now);
    }

    private IEnumerable<byte[]> RecoupTick(double now)
    {
        if (_playerLife == 0) _recoup.Clear();
        double life = 0, mana = 0;
        for (int i = _recoup.Count - 1; i >= 0; i--)
        {
            var r = _recoup[i];
            if (now <= r.Last) continue;
            double elapsed = Math.Min(now, r.End) - r.Last;
            life += r.Life * elapsed;
            mana += r.Mana * elapsed;
            if (now >= r.End) _recoup.RemoveAt(i);
            else _recoup[i] = r with { Last = now };
        }
        if (life > 0) foreach (var m in RecoverPlayer(InstanceCombatPoe2.LifePool, life)) yield return m;
        if (mana > 0) foreach (var m in RecoverPlayer(InstanceCombatPoe2.ManaPool, mana)) yield return m;
    }
}
