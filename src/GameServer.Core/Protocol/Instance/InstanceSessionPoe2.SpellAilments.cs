using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Elemental ailments in a basic form (K1, PORTING-POE2.md wave 62), from the spells' hits: cold chills (the monster
/// walks slower) and builds up freeze (a frozen monster stands and does nothing), lightning may shock (more damage
/// taken, from any hit), fire may ignite (a burn). The threshold is the monster's maximum life, as PoE2's ailment
/// threshold is for normal monsters; the numbers are PoE2's base values as we know them, not checked against the client.
/// Each also goes to the client as its buff (K0's 0x1eb: chilled with its slow, shocked with its damage taken, frozen,
/// ignited), which is not seen live yet.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Chill: a cold hit slows by (10 % + its share of the threshold), at most <see cref="ChillMaxSlow"/>, for
    /// <see cref="ChillSeconds"/>; active_skill_chill_effect_+%_final raises it.</summary>
    public const double ChillSeconds = 2, ChillMaxSlow = 0.5;

    /// <summary>Freeze: cold damage (times 1 + active_skill_hit_damage_freeze_multiplier_+%_final) builds up; at the
    /// threshold the monster is frozen for <see cref="FreezeSeconds"/>. The build-up is lost after
    /// <see cref="FreezeBuildupSeconds"/> without a cold hit.</summary>
    public const double FreezeSeconds = 4, FreezeBuildupSeconds = 4;

    /// <summary>Shock: a lightning hit's chance is its share of the threshold (times 1 + active_skill_shock_chance_+%_final);
    /// a shocked monster takes <see cref="ShockMore"/> more damage (times 1 + shock_effect_+%) for <see cref="ShockSeconds"/>.</summary>
    public const double ShockSeconds = 4, ShockMore = 0.2;

    /// <summary>Ignite: a fire hit's chance is its share of the threshold (times 1 + active_skill_ignite_chance_+%_final);
    /// the monster burns for <see cref="IgnitePerSecond"/> of the hit's fire damage a second for <see cref="IgniteSeconds"/>.</summary>
    public const double IgniteSeconds = 4, IgnitePerSecond = 0.2;

    private sealed class SpellAilment
    {
        public double ChillUntil, Slow, FrozenUntil, Buildup, BuildupAt, ShockUntil, Shock;
    }

    private readonly Dictionary<int, SpellAilment> _spellAilments = [];

    private SpellAilment SpellAilmentOf(int i) => _spellAilments.TryGetValue(i, out var a) ? a : _spellAilments[i] = new SpellAilment();

    /// <summary>Whether the i-th monster is frozen at <paramref name="now"/>.</summary>
    public bool IsMonsterFrozen(int i, double now) => _spellAilments.TryGetValue(i, out var a) && now < a.FrozenUntil;

    /// <summary>How much the i-th monster's chill slows it at <paramref name="now"/> (0 to <see cref="ChillMaxSlow"/>).</summary>
    public double MonsterChillSlow(int i, double now) => _spellAilments.TryGetValue(i, out var a) && now < a.ChillUntil ? a.Slow * MonsterSlowShare(i) : 0;

    /// <summary>The factor on the damage the i-th monster takes at <paramref name="now"/> (its shock).</summary>
    public double MonsterShockFactor(int i, double now) => _spellAilments.TryGetValue(i, out var a) && now < a.ShockUntil ? 1 + a.Shock : 1;

    private static int SpellStat(SpellCast c, SpellPayload part, string name) =>
        part.Stats.TryGetValue(name, out int v) ? v : c.Def.First.Stat(name);

    private static bool SpellFlag(SpellCast c, SpellPayload part, string name) => part.Has(name) || c.Def.First.Has(name);

    private IEnumerable<byte[]> SpellApplyAilments(SpellCast c, SpellPayload part, int i, IReadOnlyList<(Poe2DamageType Type, int Amount)> rolled, double now) =>
        ApplyHitAilments(c.SkillId, s => SpellStat(c, part, s), f => SpellFlag(c, part, f), ModifiersOf(c.Cast), i, rolled, now, attack: false);

    // The ailments of a player skill's hit, a spell's or an attack's: `stat` and `flag` read the skill's stat set, `mods`
    // are its supports'.
    private IEnumerable<byte[]> ApplyHitAilments(uint skillId, Func<string, int> stat, Func<string, bool> flag, SkillModifiers mods, int i,
        IReadOnlyList<(Poe2DamageType Type, int Amount)> rolled, double now, bool attack)
    {
        if (BossUntargetable(i, now)) return [];   // the hit did nothing: no burn or poison that outlasts the intermission
        double threshold = SpellMaximumLife(i);
        var a = SpellAilmentOf(i);
        var sent = new List<byte[]>();
        uint id = MonsterId(i);
        int cold = rolled.Where(r => r.Type == Poe2DamageType.Cold).Sum(r => r.Amount);
        int lightning = rolled.Where(r => r.Type == Poe2DamageType.Lightning).Sum(r => r.Amount);
        int fire = rolled.Where(r => r.Type == Poe2DamageType.Fire).Sum(r => r.Amount);
        // "Never freeze, shock or ignite" is one flag of some skills.
        bool none = flag("active_skill_never_freeze_shock_ignite"), canFreeze = !none && !mods.NeverInflicts.Contains(AilmentPoe2.Freeze);
        if (cold > 0 && !flag("cold_damage_cannot_chill") && !flag("never_freeze_or_chill") && !mods.NeverInflicts.Contains(AilmentPoe2.Chill))
        {
            double effect = (1 + stat("active_skill_chill_effect_+%_final") / 100.0) * mods.AilmentEffectOf(AilmentPoe2.Chill);
            // Wave 104 (Game_POE2_COMBAT_RULES): GameConstants ChillEffectMultiplier × the share, at most ChillMaxEffect.
            double slow = CombatRules ? Poe2CombatRules.ChillEffect(cold, threshold, effect) / 100
                : Math.Min(ChillMaxSlow, (0.1 + cold / threshold) * effect);
            if (now >= a.ChillUntil || slow >= a.Slow) a.Slow = slow;
            a.ChillUntil = Math.Max(a.ChillUntil, now + ChillSeconds);
            sent.AddRange(ApplyBuff(id, "chilled", a.ChillUntil - now, now, skillId, values: [-(int)Math.Round(a.Slow * 100)]));
        }
        // With the stun bar (wave 92) freeze and electrocute build up as the client's bars (InstanceSessionPoe2.StunBar.cs).
        if (StunBar)
        {
            var (freezeMore, canElectrocute, electrocuteMore) = BarStats(stat, flag);
            bool freezes = canFreeze && !flag("never_freeze") && !flag("never_freeze_or_chill");
            canElectrocute &= !mods.NeverInflicts.Contains(AilmentPoe2.Electrocute);
            sent.AddRange(BarColdLightning(i, freezes ? cold : 0, lightning, freezeMore, canElectrocute, electrocuteMore, skillId, now));
        }
        else if (cold > 0 && canFreeze && !flag("never_freeze") && !flag("never_freeze_or_chill") && now >= a.FrozenUntil)
        {
            if (now - a.BuildupAt > FreezeBuildupSeconds) a.Buildup = 0;
            a.Buildup += cold * (1 + stat("active_skill_hit_damage_freeze_multiplier_+%_final") / 100.0);
            a.BuildupAt = now;
            if (a.Buildup >= threshold)
            {
                a.Buildup = 0;
                SpellFreeze(i, now + FreezeSeconds);
                sent.AddRange(ApplyBuff(id, "frozen", FreezeSeconds, now, skillId));
            }
        }
        if (lightning > 0 && !none && !flag("never_shock")
            && _random.NextDouble() < mods.AilmentChanceOf(AilmentPoe2.Shock, 100 * ShareChance(lightning, threshold, Poe2CombatRules.ShockChanceMultiplier)
                * (1 + stat("active_skill_shock_chance_+%_final") / 100.0)) / 100)
        {
            a.Shock = Math.Max(now < a.ShockUntil ? a.Shock : 0, ShockMore * (1 + stat("shock_effect_+%") / 100.0) * mods.AilmentEffectOf(AilmentPoe2.Shock));
            double shocks = ShockSeconds * mods.AilmentDurationOf(AilmentPoe2.Shock);
            a.ShockUntil = now + shocks;
            sent.AddRange(ApplyBuff(id, "shocked", shocks, now, skillId, values: [(int)Math.Round(a.Shock * 100)]));
        }
        if (fire > 0 && !none && !flag("never_ignite") && !mods.NeverInflicts.Contains(AilmentPoe2.Ignite)
            && (flag("always_ignite") || _random.NextDouble() < mods.AilmentChanceOf(AilmentPoe2.Ignite,
                100 * ShareChance(fire, threshold, Poe2CombatRules.IgniteChanceMultiplier) * (1 + stat("active_skill_ignite_chance_+%_final") / 100.0)) / 100))
            sent.AddRange(SpellAddDot(i, "ignite", Poe2DamageType.Fire, fire * IgnitePerSecond * (1 + stat("active_skill_ignite_effect_+%_final") / 100.0)
                    * mods.AilmentEffectOf(AilmentPoe2.Ignite),
                now + IgniteSeconds * (1 + stat("active_skill_ignite_duration_+%_final") / 100.0) * mods.AilmentDurationOf(AilmentPoe2.Ignite), now, "ignited"));
        sent.AddRange(ApplyPoisonAndBleeding(stat, flag, mods, i, rolled.Where(r => r.Type == Poe2DamageType.Physical).Sum(r => r.Amount),
            rolled.Where(r => r.Type == Poe2DamageType.Chaos).Sum(r => r.Amount), attack, now));
        return sent;
    }

    // A hit's chance (0–1) to shock or ignite from its damage's share of the threshold: the share itself (wave 62), or
    // under the combat rules (wave 104) the share × the GameConstants multiplier in percent (shock 25, ignite 20).
    private double ShareChance(double damage, double threshold, double multiplier) =>
        CombatRules ? Math.Min(100, damage / threshold * multiplier) / 100 : damage / threshold;

    // Frozen: the swing under way is lost and the monster waits until it thaws (MonsterTick stops its walk).
    private void SpellFreeze(int i, double until)
    {
        var a = SpellAilmentOf(i);
        a.FrozenUntil = Math.Max(a.FrozenUntil, until);
        var s = _monsterStates[i];
        (s.Hit, s.Curse) = (null, null);
        s.FreeAt = Math.Max(s.FreeAt, a.FrozenUntil);
        s.NextDecision = Math.Max(s.NextDecision, a.FrozenUntil);
    }
}
