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
    public static double ChillSeconds => Poe2Build.Is101 ? Poe2AilmentConstants.ChillSeconds : 2;
    public const double ChillMaxSlow = 0.5;

    /// <summary>Freeze: cold damage (times 1 + active_skill_hit_damage_freeze_multiplier_+%_final) builds up; at the
    /// threshold the monster is frozen for <see cref="FreezeSeconds"/>. The build-up is lost after
    /// <see cref="FreezeBuildupSeconds"/> without a cold hit.</summary>
    public const double FreezeSeconds = 4, FreezeBuildupSeconds = 4;

    /// <summary>Shock: a lightning hit's chance is its share of the threshold (times 1 + active_skill_shock_chance_+%_final);
    /// a shocked monster takes <see cref="ShockMore"/> more damage (times 1 + shock_effect_+%) for <see cref="ShockSeconds"/>.</summary>
    public static double ShockSeconds => Poe2Build.Is101 ? Poe2AilmentConstants.ShockSeconds : 4;
    public const double ShockMore = 0.2;

    /// <summary>Ignite: in 1.0.1 the hit adds Flammability before its roll. On success
    /// the monster burns for <see cref="IgnitePerSecond"/> of the hit's fire damage a second for <see cref="IgniteSeconds"/>.</summary>
    public static double IgniteSeconds => Poe2AilmentConstants.MonsterIgniteSeconds;
    public const double IgnitePerSecond = 0.2;

    private sealed class SpellAilment
    {
        public Queue<(double Until, double Percent)>? Flammability;
        public double FlammabilityPercent;
        public double BlindUntil, BlindPenalty;
        public double MaimUntil = double.NegativeInfinity, ReprieveUntil = double.NegativeInfinity;
        public int FreezeCharges, FreezeBreak;
        public double WetUntil = double.NegativeInfinity, WetVisualUntil = double.NegativeInfinity;
        public double CannotFreezeUntil = double.NegativeInfinity;
        public int Stormfire;
        public double StormfireUntil;
        public double ChillUntil, Slow, FrozenUntil, Buildup, BuildupAt, ShockUntil, Shock;
    }

    private readonly Dictionary<int, SpellAilment> _spellAilments = [];

    private SpellAilment SpellAilmentOf(int i) => _spellAilments.TryGetValue(i, out var a) ? a : _spellAilments[i] = new SpellAilment();

    // Blind reduces accuracy and evasion, independently of whether combat rolls are enabled.
    // Never turn a zero rating into a hit or a guaranteed miss by enabling the optional rules.
    internal double MonsterSight(int i, double now) =>
        _spellAilments.TryGetValue(i, out var a) && now < a.BlindUntil ? 1 - a.BlindPenalty : 1;

    private void Blind(int i, SkillModifiers mods, double now)
    {
        if (mods.CannotBlind || !MonsterAlive(i) || BossUntargetable(i, now)) return;
        var a = SpellAilmentOf(i);
        double penalty = Math.Clamp(0.20 * (1 + mods.BlindEffect / 100.0), 0, 1);
        if (penalty <= 0 || (now < a.BlindUntil && a.BlindPenalty > penalty)) return;
        a.BlindPenalty = penalty;
        a.BlindUntil = now + 4;
    }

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
        IReadOnlyList<(Poe2DamageType Type, int Amount)> rolled, double now, bool attack, DamagePoe2? damaging = null, bool fullLife = false)
    {
        if (BossUntargetable(i, now)) return [];   // the hit did nothing: no burn or poison that outlasts the intermission
        double threshold = SpellMaximumLife(i);
        var a = SpellAilmentOf(i);
        var sent = new List<byte[]>();
        uint id = MonsterId(i);
        int blindChance = stat("global_chance_to_blind_on_hit_%") + (attack ? stat("attacks_chance_to_blind_on_hit_%") : 0);
        if (blindChance > 0 && !mods.CannotBlind && !flag("cannot_inflict_blind") && rolled.Count > 0
            && Rolled(blindChance / 100.0)) Blind(i, mods, now);
        int cold = rolled.Where(r => r.Type == Poe2DamageType.Cold).Sum(r => r.Amount);
        int lightning = rolled.Where(r => r.Type == Poe2DamageType.Lightning).Sum(r => r.Amount);
        int fire = rolled.Where(r => r.Type == Poe2DamageType.Fire).Sum(r => r.Amount);
        int chaos = rolled.Where(r => r.Type == Poe2DamageType.Chaos).Sum(r => r.Amount);
        if (chaos > 0 && mods.WitherPerThreshold > 0 && mods.WitherDurationMs > 0)
        {
            double chance = chaos / threshold * mods.WitherPerThreshold / 100.0;
            int guaranteed = mods.WitherRollOver ? (int)Math.Min(WitherLimit, Math.Floor(chance)) : 0;
            int count = guaranteed + (guaranteed < WitherLimit && Rolled(chance - guaranteed) ? 1 : 0);
            ApplyWither(i, now, mods.WitherDurationMs / 1000.0 * mods.DurationMultiplier, count);
        }
        bool wet = a.WetUntil > now;
        double freezeScale = mods.FreezeBuildupMore * (wet ? 1.25 : 1);
        int freezing = cold + (mods.ChaosCanFreeze ? chaos : 0);
        int shocking = lightning + (mods.ChaosCanShock ? chaos : 0);
        int poisonChaos = damaging is { } basis ? (int)Math.Round(basis.Chaos) : chaos;
        int physical = damaging is { } raw ? (int)Math.Round(raw.Physical) : rolled.Where(r => r.Type == Poe2DamageType.Physical).Sum(r => r.Amount);
        int igniting = (damaging is { } source ? (int)Math.Round(source.Fire) : fire) + (mods.ChaosCanIgnite ? poisonChaos : 0);
        bool frozenBefore = now < a.FrozenUntil, electrocutedBefore = MonsterElectrocuted(i, now);
        if (!electrocutedBefore && mods.Overload && !mods.NeverInflicts.Contains(AilmentPoe2.Electrocute)
            && _electrocuteBars.TryGetValue(i, out var primed))
        {
            double limit = MonsterBarThreshold(i);
            primed.Decay(limit, now);
            var rarity = _monsters[i].Rolled?.Rarity ?? _monsters[i].Object.Rarity;
            if (primed.Value >= limit * (40 + 10 * (int)rarity) / 100d)
            {
                primed.Value = 0;
                sent.AddRange(Electrocute(i, now, mods));
            }
        }
        // "Never freeze, shock or ignite" is one flag of some skills.
        bool none = flag("active_skill_never_freeze_shock_ignite"), canFreeze = !none && !mods.NeverInflicts.Contains(AilmentPoe2.Freeze);
        if (cold > 0 && !flag("cold_damage_cannot_chill") && !flag("never_freeze_or_chill") && !mods.NeverInflicts.Contains(AilmentPoe2.Chill))
        {
            double effect = (1 + stat("active_skill_chill_effect_+%_final") / 100.0) * mods.AilmentEffectOf(AilmentPoe2.Chill) * MatchingEffect(mods, PlayerAilmentPoe2.Chill, now) * mods.SlowMultiplier;
            // Wave 104 (Game_POE2_COMBAT_RULES): GameConstants ChillEffectMultiplier × the share, at most ChillMaxEffect.
            double slow = CombatRules ? Poe2CombatRules.ChillEffect(cold, threshold, effect) / 100
                : Math.Min(ChillMaxSlow, (0.1 + cold / threshold) * effect);
            if (slow > 0) Transfer(mods, PlayerAilmentPoe2.Chill, now, sent);
            if (now >= a.ChillUntil || slow >= a.Slow) a.Slow = slow;
            a.ChillUntil = Math.Max(a.ChillUntil, now + ChillSeconds * mods.AilmentDurationOf(AilmentPoe2.Chill));
            sent.AddRange(ApplyBuff(id, "chilled", a.ChillUntil - now, now, skillId, values: [-(int)Math.Round(a.Slow * 100)]));
        }
        // With the stun bar (wave 92) freeze and electrocute build up as the client's bars (InstanceSessionPoe2.StunBar.cs).
        bool freezes = now >= a.CannotFreezeUntil && canFreeze && !flag("never_freeze") && !flag("never_freeze_or_chill");
        if (StunBar || mods.LightningCanElectrocute)
        {
            var (freezeMore, canElectrocute, electrocuteMore) = BarStats(stat, flag);
            canElectrocute = (canElectrocute || mods.LightningCanElectrocute) && !mods.NeverInflicts.Contains(AilmentPoe2.Electrocute);
            sent.AddRange(BarColdLightning(i, StunBar && freezes ? freezing : 0, lightning,
                freezeMore * freezeScale, canElectrocute, electrocuteMore, skillId, now, mods));
        }
        if (!StunBar && freezing > 0 && freezes && now >= a.FrozenUntil)
        {
            if (now - a.BuildupAt > FreezeBuildupSeconds) a.Buildup = 0;
            a.Buildup += freezing * (1 + stat("active_skill_hit_damage_freeze_multiplier_+%_final") / 100.0) * freezeScale;
            a.BuildupAt = now;
            if (a.Buildup >= threshold)
            {
                a.Buildup = 0;
                SpellFreeze(i, now + FreezeSeconds);
                sent.AddRange(ApplyBuff(id, "frozen", FreezeSeconds, now, skillId));
            }
        }
        if (!frozenBefore && now < a.FrozenUntil)
        {
            Transfer(mods, PlayerAilmentPoe2.Freeze, now, sent);
            if (mods.ShatterMs > 0) sent.AddRange(GrantInfusion("shatter_fang", RageAt(now) / 2, mods.ShatterMs, now));
            a.FreezeBreak = mods.FreezeBreak;
            if (mods.FrostGroundRadius > 0 && mods.FrostGroundMs > 0)
                sent.AddRange(AddGround(new("ChilledGround", 0, MonsterCell(i, now), AreaCells(mods.FrostGroundRadius) * mods.RadiusMultiplier,
                    mods.FrostGroundMs * mods.DurationMultiplier / 1000, false, Key: $"nexus:{skillId}"), now, mods));
            Expose(i, Poe2DamageType.Cold, mods, mods.ExposeOnFreezeMs, now);
            bool unique = (_monsters[i].Rolled?.Rarity ?? _monsters[i].Object.Rarity) == MonsterRarity.Unique;
            sent.AddRange(GrantInfusion("ice_bite", mods.IceBite, mods.IceBiteMs * (unique ? 1 + mods.IceBiteUnique / 100.0 : 1), now));
        }
        bool innervate = !electrocutedBefore && MonsterElectrocuted(i, now);
        if (mods.BreakOnDisable > 0 && (innervate || (!frozenBefore && now < a.FrozenUntil)))
            sent.AddRange(BreakArmourPercent(i, mods.BreakOnDisable, mods, now));
        // Spread once, from the original victim only. Secondary targets receive an ailment, never a hit.
        if (!frozenBefore && now < a.FrozenUntil && mods.ChillOnFreezeRadius > 0 && now < a.ChillUntil
            && cold > 0 && !flag("cold_damage_cannot_chill") && !mods.NeverInflicts.Contains(AilmentPoe2.Chill))
        {
            foreach (int other in NearbyAilmentTargets(i, mods.ChillOnFreezeRadius, now))
            {
                var b = SpellAilmentOf(other);
                if (now >= b.ChillUntil || a.Slow > b.Slow) b.Slow = a.Slow;
                b.ChillUntil = Math.Max(b.ChillUntil, a.ChillUntil);
                sent.AddRange(ApplyBuff(MonsterId(other), "chilled", b.ChillUntil - now, now, skillId,
                    values: [-(int)Math.Round(b.Slow * 100)]));
            }
        }
        if (shocking > 0 && !none && !flag("never_shock")
            && ((wet && mods.ShockDrenched && !mods.NeverInflicts.Contains(AilmentPoe2.Shock))
                || _random.NextDouble() < (wet ? 1.5 : 1)
                * mods.AilmentChanceOf(AilmentPoe2.Shock, 100 * ShareChance(shocking, threshold, Poe2CombatRules.ShockChanceMultiplier)
                * (1 + stat("active_skill_shock_chance_+%_final") / 100.0)) / 100))
        {
            double magnitude = ShockMore * (1 + stat("shock_effect_+%") / 100.0) * mods.AilmentEffectOf(AilmentPoe2.Shock) * MatchingEffect(mods, PlayerAilmentPoe2.Shock, now);
            a.Shock = Math.Max(now < a.ShockUntil ? a.Shock : 0, magnitude);
            double shocks = ShockSeconds * mods.AilmentDurationOf(AilmentPoe2.Shock);
            a.ShockUntil = now + shocks;
            (a.Stormfire, a.StormfireUntil) = (mods.Stormfire, a.ShockUntil);
            if (shocks > 0) Transfer(mods, PlayerAilmentPoe2.Shock, now, sent);
            if (mods.ReflectShock && shocks > 0 && !PlayerAilmentImmune(PlayerAilmentPoe2.Shock, now))
            {
                _playerShock = Math.Max(now < _playerShockUntil ? _playerShock : 0, magnitude);
                _playerShockUntil = Math.Max(_playerShockUntil, now + shocks * SelfDuration(_persistentBonuses.ShockSelf));
                sent.AddRange(ApplyBuff(PlayerId, "shocked", _playerShockUntil - now, now, values: [(int)Math.Round(_playerShock * 100)]));
                sent.AddRange(PlayerAilmentNow(PlayerAilmentPoe2.Shock, now));
            }
            innervate |= shocks > 0;
            if (shocks > 0) Expose(i, Poe2DamageType.Lightning, mods, mods.ExposeOnShockMs, now);
            sent.AddRange(ApplyBuff(id, "shocked", shocks, now, skillId, values: [(int)Math.Round(a.Shock * 100)]));
            if (shocks > 0 && mods.ShockNearbyRadius > 0 && Rolled(mods.ShockNearbyChance / 100.0))
            {
                // Prefer the nearest eligible target when several are in range.
                foreach (int other in NearbyAilmentTargets(i, mods.ShockNearbyRadius, now).Take(1))
                {
                    var b = SpellAilmentOf(other);
                    if (now >= b.ShockUntil || a.Shock > b.Shock) b.Shock = a.Shock;
                    b.ShockUntil = Math.Max(b.ShockUntil, a.ShockUntil);
                    (b.Stormfire, b.StormfireUntil) = (mods.Stormfire, a.ShockUntil);
                    Expose(other, Poe2DamageType.Lightning, mods, mods.ExposeOnShockMs, now);
                    sent.AddRange(ApplyBuff(MonsterId(other), "shocked", b.ShockUntil - now, now, skillId,
                        values: [(int)Math.Round(b.Shock * 100)]));
                }
            }
        }
        if (innervate)
        {
            if (mods.StaticChance > 0) StaticShocks(i, mods, attack, now);
            sent.AddRange(GrantInfusion("innervate_support", mods.Innervate, mods.InnervateMs, now));
            if (mods.CurrentChance > 0 && Rolled(mods.CurrentChance / 100d))
                TriggerCurrent(i, mods, attack, now);
        }
        int drenchMs = stat("skill_base_drench_on_hit_duration_ms");
        if (drenchMs > 0 && rolled.Count > 0)
            sent.AddRange(Drench(i, drenchMs * mods.DurationMultiplier / 1000, skillId, now));
        if (igniting > 0 && !none && !flag("never_ignite") && !mods.NeverInflicts.Contains(AilmentPoe2.Ignite)
            && RollIgnite(a, mods, igniting, threshold, stat("active_skill_ignite_chance_+%_final"), flag("always_ignite"), now))
        {
            double rate = igniting * IgnitePerSecond * (1 + stat("active_skill_ignite_effect_+%_final") / 100.0)
                * mods.AilmentEffectOf(AilmentPoe2.Ignite) * MatchingEffect(mods, PlayerAilmentPoe2.Ignite, now);
            double seconds = IgniteSeconds * (1 + stat("active_skill_ignite_duration_+%_final") / 100.0) * mods.AilmentDurationOf(AilmentPoe2.Ignite);
            if (rate > 0 && seconds > 0)
            {
                if (frozenBefore && now < a.FrozenUntil)
                {
                    // The first charge is the frozen-target bonus. Further charges count once each.
                    int extra = mods.BurnFreeze ? Math.Max(0, a.FreezeCharges - 1) : 0;
                    rate *= 1 + (mods.FrozenIgnite + extra * mods.ExtraFreezeIgnite) / 100d;
                    if (mods.BurnFreeze)
                    {
                        a.FreezeCharges = 1;
                        sent.AddRange(ConsumeFreeze(i, false, skillId, now));
                    }
                }
                sent.AddRange(SpellAddDot(i, "ignite", Poe2DamageType.Fire, rate, now + seconds, now, "ignited", fieryDeathChance: mods.FieryDeathChance, spreadRadius: mods.IgniteSpreadRadius));
                Transfer(mods, PlayerAilmentPoe2.Ignite, now, sent);
                Expose(i, Poe2DamageType.Fire, mods, mods.ExposeOnIgniteMs, now);
            }
        }
        sent.AddRange(ApplyPoisonAndBleeding(stat, flag, mods, i, physical, poisonChaos, attack, now, fullLife));
        return sent;
    }

    // 1.0.1 KeywordPopups Flammability and GameConstants BaseFlammabilityDuration.
    // Each roll uses the sum including this hit. Only the new contribution uses this
    // hit's modifiers. Store expiry in game time, without a timer for every target.
    private bool RollIgnite(SpellAilment state, SkillModifiers mods, int damage, double threshold, int extra, bool always, double now)
    {
        double percent = Poe2Build.Is101 ? Poe2CombatRules.IgniteChance(damage, threshold)
            : 100 * ShareChance(damage, threshold, Poe2CombatRules.IgniteChanceMultiplier);
        double amount = Math.Max(0, mods.AilmentChanceOf(AilmentPoe2.Ignite, percent * (1 + extra / 100.0)));
        if (!Poe2Build.Is101) return always || _random.NextDouble() < amount / 100;
        var stacks = state.Flammability ??= new();
        while (stacks.TryPeek(out var first) && first.Until <= now)
            state.FlammabilityPercent -= stacks.Dequeue().Percent;
        if (stacks.Count == 0) state.FlammabilityPercent = 0;
        if (amount > 0)
        {
            state.FlammabilityPercent += amount;
            stacks.Enqueue((now + 8, amount));
        }
        return always || _random.NextDouble() < Math.Min(100, state.FlammabilityPercent) / 100;
    }

    private IEnumerable<int> NearbyAilmentTargets(int source, int radius, double now) =>
        MonstersInRadius(MonsterCell(source, now), AreaCells(radius), now)
            .Where(other => other != source && MonsterAliveInWorld(other) && !BossUntargetable(other, now));

    // A hit's chance (0–1) to shock or ignite from its damage's share of the threshold: the share itself (wave 62), or
    // under the combat rules (wave 104) the share × the GameConstants multiplier in percent (shock 25, ignite 20).
    private double ShareChance(double damage, double threshold, double multiplier) =>
        CombatRules ? Math.Min(100, damage / threshold * multiplier) / 100 : damage / threshold;

    private IEnumerable<byte[]> ConsumeFreeze(int i, bool chill, uint skill, double now)
    {
        var a = SpellAilmentOf(i);
        var id = MonsterId(i);
        if (--a.FreezeCharges <= 0)
        {
            var state = _monsterStates[i];
            if (!MonsterElectrocuted(i, now))
            {
                double resume = Math.Max(now, PoiseOf(i).StunnedUntil);
                if (state.FreeAt == a.FrozenUntil) state.FreeAt = resume;
                if (state.NextDecision == a.FrozenUntil) state.NextDecision = resume;
            }
            a.FrozenUntil = now;
            a.CannotFreezeUntil = now + 1;
            foreach (var msg in RemoveBuff(id, "frozen")) yield return msg;
        }
        if (!chill) yield break;
        if (a.ChillUntil <= now || a.Slow < GroundChillSlow) a.Slow = GroundChillSlow;
        a.ChillUntil = Math.Max(a.ChillUntil, now + ChillSeconds);
        foreach (var msg in ApplyBuff(id, "chilled", a.ChillUntil - now, now, skill, values: [-(int)Math.Round(a.Slow * 100)]))
            yield return msg;
    }

    // Frozen: the swing under way is lost and the monster waits until it thaws (MonsterTick stops its walk).
    private void SpellFreeze(int i, double until)
    {
        var a = SpellAilmentOf(i);
        a.FreezeBreak = 0;
        a.FreezeCharges = (_monsters[i].Rolled?.Rarity ?? _monsters[i].Object.Rarity) switch
        {
            MonsterRarity.Unique => 3, MonsterRarity.Rare => 2, _ => 1
        };
        a.FrozenUntil = Math.Max(a.FrozenUntil, until);
        var s = _monsterStates[i];
        (s.Hit, s.Curse) = (null, null);
        s.FreeAt = Math.Max(s.FreeAt, a.FrozenUntil);
        s.NextDecision = Math.Max(s.NextDecision, a.FrozenUntil);
    }
}
