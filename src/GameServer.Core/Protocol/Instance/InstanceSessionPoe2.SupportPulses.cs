using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private int _cullBonus;
    private double _cullUntil, _flareReady, _novaReady;
    private uint? _fullManaUse;

    // Snapshot eligibility before payment. The flare itself uses the remaining mana.
    private void UseManaBurst(uint skill, (int X, int Y) target, double now)
    {
        if (_fullManaUse != skill) return;
        _fullManaUse = null;
        Flare(target, now);
    }

    private void Flare((int X, int Y) centre, double now)
    {
        int spent = _playerMana / 4;
        if (now < _flareReady || spent == 0 || _playerLife <= 0) return;
        _flareReady = now + 1;
        _playerMana -= spent;
        CheckLowMana(_playerMana + spent, now);
        Schedule(now, t => [InstanceCombatPoe2.LifeUpdate(PlayerId, _playerMana, InstanceCombatPoe2.ManaPool),
            .. SecondaryArea(centre, 20, spent, DamageType.Fire, t)]);
    }

    private void BurstsOnHit(int i, SkillModifiers? mods, bool critical, double now)
    {
        if (mods == null || _playerLife <= 0) return;
        if (mods.RiftThreshold > 0) ShockingRift(i, mods, now);
        if (mods.PillarCount > 0) FlamePillars(i, mods, now);
        if (critical && mods.ManaFlare) Flare(MonsterCell(i, now), now);
        if (!mods.BloodNova || now < _novaReady || _playerLife < 4 || !mods.SkillTypes.Contains("Attack")) return;
        _novaReady = now + 4;
        int spent = _playerLife / 4;
        _playerLife -= spent;
        int life = _playerLife;
        var centre = MonsterCell(i, now);
        Schedule(now, t => [InstanceCombatPoe2.LifeUpdate(PlayerId, life),
            .. SecondaryArea(centre, 20, spent, DamageType.Physical, t)]);
    }

    // The electrocution explosion belongs to the effect which applied control.
    private readonly HashSet<int> _thunder = [];

    private void CorpseBurst(int i, double now)
    {
        bool thunder = _thunder.Remove(i) && MonsterElectrocuted(i, now);
        if (!thunder) return;
        var at = MonsterCell(i, now);
        int life = SpellMaximumLife(i);
        Schedule(now + .4, t => SecondaryArea(at, 20, WholeHit(life * .15), DamageType.Lightning, t));
    }

    private void AttackConditions(SkillModifiers m)
    {
        if (m.PoiseDamage != 0 && _playerPoise.Buildup > 0) m.More.Add(new(m.PoiseDamage, Scope: HitScopePoe2.Attack));
        if (m.StunFromPoise != 0)
            m.HitStunMore *= Math.Max(0, 1 + Math.Clamp(PlayerStunShare, 0, 1) * m.StunFromPoise / 100d);
        if (_empoweredUse && m.EmpoweredAccuracy != 0)
            m.AccuracyMore *= Math.Max(0, 1 + m.EmpoweredAccuracy / 100d);
    }

    private double AncestralSlam(uint skill, Poe2Gems.Gem gem, SkillModifiers m, double now)
    {
        if (m.AncestralMs <= 0 || m.AncestralUses <= 0 || !gem.Is("Slam")) return 1;
        var clock = ClockFor(skill, gem.Row);
        if (now >= clock.AncestralReady)
        {
            clock.AncestralReady = now + m.AncestralMs / 1000d;
            clock.AncestralLeft = m.AncestralUses;
        }
        if (clock.AncestralLeft == 0) return 1;
        clock.AncestralLeft--;
        int scale = m.AncestralDouble ? 2 : 1;
        m.More.Add(new(30 * scale));
        double radius = m.RadiusMultiplier;
        m.AreaIncrease += 25 * scale;
        return radius > 0 ? m.RadiusMultiplier / radius : 1;
    }

    private readonly Dictionary<int, double> _presence = [];
    private double _atmosphereUntil;

    private bool Intimidated(int i, double now) =>
        _intimidate.GetValueOrDefault(i) > now || _presence.GetValueOrDefault(i) > now;

    private void PresenceTick(double now)
    {
        // Keep expired entries until the target leaves. Remaining inside does not restart the debuff.
        var present = MonstersInRadius(Walk.Cell(now), AreaCells(40), now).ToHashSet();
        foreach (int i in _presence.Keys.Where(k => !present.Contains(k)).ToArray()) _presence.Remove(i);
        foreach (int i in present) _presence.TryAdd(i, now + _persistentBonuses.DeclarationMs / 1000d);
    }

    private void CheckLowMana(int before, double now)
    {
        if (_persistentBonuses.AtmosphereMs > 0 && before > _maximumMana * LowLifeFraction && PlayerOnLowMana)
            _atmosphereUntil = now + _persistentBonuses.AtmosphereMs / 1000d;
    }
}
