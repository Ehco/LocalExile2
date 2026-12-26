using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private readonly record struct Infusion(double Until, int Percent, int Shock);
    private readonly Dictionary<string, Infusion> _infusions = [];
    private double _reprieveReady = double.NegativeInfinity;

    private bool HasInfusion(double now) => _infusions.Count != 0 && _infusions.Values.Any(b => b.Until > now);

    private IEnumerable<byte[]> GrantInfusion(string id, int percent, double ms, double now, int shock = 0)
    {
        if (percent <= 0 || ms <= 0 || _playerLife <= 0) return [];
        double until = now + ms / 1000;
        if (_infusions.TryGetValue(id, out var previous) && previous.Until > now)
        {
            if (previous.Percent > percent) return [];
            if (previous.Percent == percent && previous.Until >= until && previous.Shock >= shock) return [];
        }
        _infusions[id] = new(until, percent, shock);
        return ApplyBuff(PlayerId, id, ms / 1000, now);
    }

    // BuffDefinitions grants non_skill_base_all_damage_%_to_gain_as_* even where the
    // support's source stat has "attack" in its name. Freeze on the first target of a
    // nova cannot change the remaining hits of that same nova.
    private void SnapshotInfusions(SkillModifiers m, double now, bool spell)
    {
        foreach (var (id, buff) in _infusions)
        {
            if (now >= buff.Until) continue;
            if (id == "stunning_magic_buff")
            {
                if (spell) m.More.Add(new(buff.Percent));
                continue;
            }
            DamageType type = id switch
            {
                "ice_bite" or "shatter_fang" => DamageType.Cold,
                "fury" => DamageType.Physical,
                _ => DamageType.Lightning,
            };
            var key = ((DamageType?)null, type);
            m.Gain[key] = m.Gain.GetValueOrDefault(key) + buff.Percent;
            if (buff.Shock > 0)
                m.AilmentChance[AilmentPoe2.Shock] = m.AilmentChance.GetValueOrDefault(AilmentPoe2.Shock) + buff.Shock;
        }
    }

    internal bool Maimed(int i, double now) => _spellAilments.TryGetValue(i, out var a) && a.MaimUntil > now;
    internal double WalkSlowFactor(int i, double now) =>
        (_riftHinder.GetValueOrDefault(i) > now ? 1 - .30 * MonsterSlowShare(i) : 1) *
        BleedHaste(i, now, true) * (1 - MonsterChillSlow(i, now)) * (Maimed(i, now) ? 1 - .30 * MonsterSlowShare(i) : 1);

    private double ReprieveSpeed(int i, double now) =>
        _spellAilments.TryGetValue(i, out var a) && a.ReprieveUntil > now
            ? 1 - .40 * MonsterSlowShare(i) : 1;

    // TriggeredReprievePlayer (1.0.1, GrantedEffects 1491) has its own ten-second cooldown.
    // It fires on a successful use, not on a hit, a rejected press or an ability preview.
    private IEnumerable<byte[]> Reprieve(uint skill, double now)
    {
        if (now < _reprieveReady) yield break;
        _reprieveReady = now + 10;
        var from = Walk.Cell(now);
        foreach (int i in MonstersInRadius(from, AreaCells(35), now))
        {
            if (!MonsterAliveInWorld(i) || BossUntargetable(i, now)) continue;
            SpellAilmentOf(i).ReprieveUntil = now + 1;
            foreach (var msg in ApplyBuff(MonsterId(i), "time_reprieve", 1, now, skill)) yield return msg;
        }
    }
}
