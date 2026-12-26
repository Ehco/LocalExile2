using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// PoE2's hit and defence rules on the server (wave 104, <see cref="Poe2CombatRules"/>), behind <see cref="CombatRules"/>
/// (env <c>Game_POE2_COMBAT_RULES=1</c>; off by default, as the game gets harder and easier in places and none of it is
/// seen live yet). On:
/// <list type="bullet">
/// <item>a monster's hit on the player: its accuracy (DefaultMonsterStats) against the player's evasion (7 + the worn
/// pieces' + base_evasion_rating, Ã— the increases), through an entropy counter (no random misses); a shield's block
/// chance (ShieldTypes Block Ã— block_chance_+%, at most 50 + additional_maximum_block_%) stops the rest; what lands is
/// split by its types (monster-hit-types.json), the physical part reduced by armour (A / (A + 10 Ã— D), at most 90 %), the
/// others by the player's resistances (passives, quest rewards, worn items, a resistance charm) with the area level's
/// penalty (ResistancePenaltyPerAreaLevel, elemental only), capped at 75 + the maximum stats;</item>
/// <item>the ignite, poison and bleeding the hit inflicts (with Game_POE2_PLAYER_AILMENTS) are worked out from the hit
/// before mitigation and then reduced by fire / chaos resistance (bleeding by nothing);</item>
/// <item>the player's attack: its accuracy (6 a level + 8 a dexterity + accuracy_rating, Ã— accuracy_rating_+%, falling
/// off beyond 20 units to âˆ’90 % at 90) against the monster's evasion through the monster's entropy; a missed attack
/// lands nothing (no action hit). A hit may crit (the weapon's critical chance, 5 % unarmed, Ã— the increases and the
/// supports'), for +100 % (+ base_critical_strike_multiplier_+); its physical part is reduced by the monster's armour (at
/// most 75 %) and each converted part by its own resistance, once, before leech and the ailments;</item>
/// <item>a hit's resistances on a monster: the curse's lowering added to the resistance (not a separate multiplier), the
/// player's penetration (base_reduce_enemy_*_resistance_%) taking a positive resistance down to 0 at most;</item>
/// <item>the spells' ailments on monsters at the data's chances: shock 25 Ã— and ignite 20 Ã— the hit's share of the
/// threshold (percent), chill 100 Ã— the share (at most 50 %);</item>
/// <item>life regeneration (life_regeneration_rate_per_minute_%, base_life_regeneration_rate_per_minute,
/// life_regeneration_rate_+%), mana regeneration's mana_regeneration_rate_+%, the energy shield's
/// energy_shield_delay_-% and energy_shield_recharge_rate_+%;</item>
/// <item>leech over time: each hit's leech is an instance recovering 2 % of the pool a second (PoB2's LeechRateBase).</item>
/// </list>
/// Always (data, small): the energy shield's recharge starts 4 s after the last damage (BaseShieldRegenCooldownTimeMs).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The default of each session's <see cref="CombatRules"/> (env Game_POE2_COMBAT_RULES=1).</summary>
    public static bool CombatRulesDefault { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_COMBAT_RULES") == "1";

    /// <summary>Whether PoE2's hit and defence rules apply (see the class notes).</summary>
    public bool CombatRules { get; set; } = CombatRulesDefault;

    /// <summary>The rules' own rolls (entropy seeds, crits, blocks), so that the damage rolls do not move.</summary>
    public Random CombatRandom { get; set; } = new(104);

    /// <summary>What the last monster hit on the player came to (tests and logs).</summary>
    public enum DefenceOutcome { None, Hit, Evaded, Blocked }

    public DefenceOutcome LastDefence { get; private set; }

    /// <summary>Whether the player's last attack roll missed, and whether it was a critical hit.</summary>
    public bool LastAttackMissed { get; private set; }

    public bool LastAttackCritical { get; private set; }

    private readonly EvasionEntropy _playerEvasion = new();
    private readonly Dictionary<int, EvasionEntropy> _monsterEvasion = [];

    // ---- The player's stats by Stats Id -------------------------------------------------------------------------

    private Dictionary<string, int>? _combatStats;
    private double _combatStatsAt = double.NegativeInfinity;

    /// <summary>How long the summed stats are kept (seconds; a change of the tree, the equipment or the
    /// weapon set renews them at once).</summary>
    public const double CombatStatsSeconds = 0.25;

    /// <summary>The player's stats by Stats Id: the passives' (a weapon set node's only while its set is in use), the
    /// quest rewards' and the worn items' (their global stats; the local ones are in the items' own values).</summary>
    public IReadOnlyDictionary<string, int> CombatStats(double now)
    {
        lock (_lock) return CombatStatsLocked(now);
    }

    private Dictionary<string, int> CombatStatsLocked(double now)
    {
        if (_combatStats is { } cached && now >= _combatStatsAt && now - _combatStatsAt < CombatStatsSeconds) return cached;
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        void Add(string id, int v) => d[id] = d.GetValueOrDefault(id) + v;
        foreach (var (id, _, v) in PassiveModifiers()) Add(id, v);
        foreach (var (id, _, v) in _quests.RewardStats(_questFlags)) Add(id, v);
        var uniques = Poe2Uniques.Current;
        foreach (var row in ActiveRows)
            if (Equipment[row].Items.FirstOrDefault() is { } worn && _itemTypesByHash.GetValueOrDefault(worn.Item.TypeHash) is { } type)
                foreach (var (id, v) in Poe2ItemProperties.Stats(worn.Item, type, _modTable, uniques, _itemTypesByHash))
                    if (!id.StartsWith("local_", StringComparison.Ordinal)) Add(id, v);
        (_combatStats, _combatStatsAt) = (d, now);
        return d;
    }

    private void ForgetCombatStats() => _combatStats = null;

    private static int S(Dictionary<string, int> s, string id) => s.GetValueOrDefault(id);

    private int SheetStat(uint key) => CurrentSheet().Stats.Where(s => s.Key == key).Sum(s => s.Value);

    private int AreaLevel => _area?.Level ?? (_monsters.Count > 0 ? _monsters[0].Level : 1);

    // ---- Defence ---------------------------------------------------------------------------------------------------

    /// <summary>The player's armour: the worn pieces' (the sheet's) plus base_physical_damage_reduction_rating, Ã— the
    /// global increases.</summary>
    public double PlayerArmour(double now)
    {
        lock (_lock)
        {
            var s = CombatStatsLocked(now);
            double flat = SheetStat(Poe2CharacterStats.Armour) + S(s, "base_physical_damage_reduction_rating")
                + S(s, "base_physical_damage_reduction_rating_no_display");
            return Math.Max(0, flat * (1 + (ActionDefenceIncrease(true, now) + S(s, "physical_damage_reduction_rating_+%") + S(s, "evasion_and_physical_damage_reduction_rating_+%")
                + S(s, "global_armour_evasion_energy_shield_+%")) / 100.0));
        }
    }

    /// <summary>The player's evasion rating: 7 (Character.ot) plus the worn pieces' and base_evasion_rating, Ã— the
    /// global increases.</summary>
    public double PlayerEvasion(double now)
    {
        lock (_lock)
        {
            var s = CombatStatsLocked(now);
            double flat = Poe2CombatRules.PlayerBaseEvasion + SheetStat(Poe2CharacterStats.EvasionRating) + S(s, "base_evasion_rating");
            return Math.Max(0, flat * (1 + (ActionDefenceIncrease(false, now) + S(s, "evasion_rating_+%") + S(s, "evasion_and_physical_damage_reduction_rating_+%")
                + S(s, "global_armour_evasion_energy_shield_+%")) / 100.0));
        }
    }

    /// <summary>The player's resistance to a damage type in this area: the stats' (and an active resistance charm's)
    /// with the area level's penalty for the elements, capped at 75 + the maximum stats, at least âˆ’200. Physical: 0.</summary>
    public int PlayerResistance(Poe2DamageType type, double now)
    {
        lock (_lock) return PlayerResistanceLocked(type, now);
    }

    private int PlayerResistanceLocked(Poe2DamageType type, double now)
    {
        string? name = type switch
        {
            Poe2DamageType.Fire => "fire", Poe2DamageType.Cold => "cold", Poe2DamageType.Lightning => "lightning",
            Poe2DamageType.Chaos => "chaos", _ => null,
        };
        if (name is null) return 0;
        var s = CombatStatsLocked(now);
        bool elemental = type != Poe2DamageType.Chaos;
        int value = S(s, $"base_{name}_damage_resistance_%") + CharmResistance(type, now) + CurseResistance(type, now)
            + (elemental ? S(s, "base_resist_all_elements_%") + Poe2CombatRules.ResistancePenalty(AreaLevel) : 0);
        int maximum = Poe2CombatRules.BaseMaxResistance + S(s, $"base_maximum_{name}_damage_resistance_%")
            + S(s, "additional_maximum_all_resistances_%") + (elemental ? S(s, "additional_maximum_all_elemental_resistances_%") : 0);
        return Poe2CombatRules.CappedResistance(value, maximum);
    }

    /// <summary>The player's chance to block (percent): the worn shield's (or buckler's) with block_chance_+%, capped.</summary>
    public int PlayerBlockChance(double now)
    {
        lock (_lock)
        {
            if (Equipment[Poe2Equipment.OffRow(_weaponSet)].Items.FirstOrDefault() is not { } worn
                || _itemTypesByHash.GetValueOrDefault(worn.Item.TypeHash) is not { } type) return 0;
            var s = CombatStatsLocked(now);
            return Poe2CombatRules.BlockChance(Poe2ItemProperties.Block(worn.Item, type, _modTable, Poe2Uniques.Current, _itemTypesByHash),
                S(s, "block_chance_+%"), S(s, "additional_maximum_block_%"));
        }
    }

    // A monster's hit before its damage: evaded (its accuracy against the player's evasion, by entropy) or blocked
    // (the shield's chance). Hits without a known monster (its kit's spells) are neither.
    private DefenceOutcome AvoidHit(int monster, double now)
    {
        if (monster < 0 || monster >= _monsters.Count) return DefenceOutcome.Hit;
        double accuracy = (_monsters[monster].LevelStats?.Accuracy ?? 0) * MonsterSight(monster, now);
        if (accuracy > 0)
        {
            double evasion = PlayerEvasion(now);
            int chance = Poe2CombatRules.HitChance(accuracy, evasion);
            bool landed = _playerEvasion.Hits(chance, now, CombatRandom);
            measure?.Emit("evasion_check", now, MonsterId(monster), PlayerId, new { accuracy, evasion, chance_percent = chance, landed });
            if (!landed) return DefenceOutcome.Evaded;
        }
        int block = PlayerBlockChance(now);
        int? roll = block > 0 ? CombatRandom.Next(100) : null;
        measure?.Emit("block_check", now, MonsterId(monster), PlayerId, new { chance_percent = block, roll_percent = roll });
        if (roll < block) return DefenceOutcome.Blocked;
        return DefenceOutcome.Hit;
    }

    // A part of a hit on the player after its mitigation: armour on the physical part, resistance on the others.
    private int MitigatePart(Poe2DamageType type, int amount, double now, bool seraph)
    {
        if (amount <= 0) return 0;
        double left = type == Poe2DamageType.Physical
            ? amount * (1 - Poe2CombatRules.ArmourReduction(PlayerArmour(now), amount))
            : amount * (seraph ? .10 : Poe2CombatRules.ResistFactor(PlayerResistanceLocked(type, now)));
        return Math.Max(0, (int)Math.Round(left, MidpointRounding.AwayFromZero));
    }

    // A damage over time on the player from a hit's raw part: its resistance (fire for ignite, chaos for poison; a
    // bleed is physical and armour does not apply to damage over time).
    private double DotTaken(Poe2DamageType type, double perSecond, double now) =>
        type == Poe2DamageType.Physical ? perSecond : perSecond * Poe2CombatRules.ResistFactor(PlayerResistanceLocked(type, now));

    // ---- Offence ---------------------------------------------------------------------------------------------------

    /// <summary>The player's accuracy rating (before its distance falloff).</summary>
    public double PlayerAccuracy(double now)
    {
        lock (_lock)
        {
            var s = CombatStatsLocked(now);
            int local = MainHandLocal("local_accuracy_rating");
            return Poe2CombatRules.PlayerAccuracy(_level, CurrentSheet().Dexterity, S(s, "accuracy_rating") + local, S(s, "accuracy_rating_+%") + _persistentBonuses.Accuracy);
        }
    }

    /// <summary>The player's accuracy with a skill's supports (<see cref="PlayerAccuracy"/> for one without any) against a
    /// monster this many cells from the player, before the distance falloff.</summary>
    public double PlayerAttackAccuracy(uint skillId, double cells, double now)
    {
        lock (_lock) return AttackAccuracy(skillId == 0 ? null : GemModifiers(skillId), cells, now);
    }

    private double AttackAccuracy(SkillModifiers? m, double cells, double now)
    {
        double accuracy = PlayerAccuracy(now);
        return m is null ? accuracy : accuracy * m.AccuracyMore * (cells <= CloseAccuracyCells ? m.CloseAccuracyMore : 1);
    }

    // Two metres: a radius of 20 (AreaCells).
    private static readonly double CloseAccuracyCells = AreaCells(20);

    // A local stat of the main hand (its own mods).
    private int MainHandLocal(string id)
    {
        if (Equipment[Poe2Equipment.MainRow(_weaponSet)].Items.FirstOrDefault() is not { } worn
            || _itemTypesByHash.GetValueOrDefault(worn.Item.TypeHash) is not { } type) return 0;
        return Poe2ItemProperties.Stats(worn.Item, type, _modTable, Poe2Uniques.Current, _itemTypesByHash).Where(s => s.Id == id).Sum(s => s.Value);
    }

    /// <summary>The player's attack critical chance (percent) with a skill's supports.</summary>
    public double PlayerAttackCriticalChance(uint skillId, double now)
    {
        lock (_lock) return AttackCriticalChance(skillId == 0 ? null : GemModifiers(skillId), now);
    }

    private double AttackCriticalChance(SkillModifiers? m, double now) =>
        HitCriticalChance(m, now, MainHand?.Weapon?.Critical ?? Poe2CombatRules.UnarmedCriticalChance, false, null, 0);

    // Both attack and spell base chances are in hundredths. Target conditions
    // are evaluated on impact, while a charge is committed at skill use.
    private double HitCriticalChance(SkillModifiers? m, double now, int basis, bool spell, int? target, uint skill)
    {
        if (m?.CannotCrit == true || basis <= 0) return 0;
        var stats = CombatStatsLocked(now);
        int increased = S(stats, "critical_strike_chance_+%")
            + S(stats, spell ? "spell_critical_strike_chance_+%" : "attack_critical_strike_chance_+%")
            + (m?.CriticalChanceIncrease ?? 0);
        double more = m?.CriticalChanceMore ?? 1;
        if (m != null)
        {
            if (m.RageCrit > 0) increased += RageAt(now) / 5 * m.RageCrit;
            if (m.Inevitable) increased += Math.Min(m.CritLimit, SecondsSinceCritical(skill, now) * m.CritPerSecond);
            if (target is int i)
            {
                if (m.ImmobilisedCrit > 0 && (Pinned(i, now) || IsMonsterFrozen(i, now)
                    || MonsterElectrocuted(i, now) || MonsterHeavyStunned(i, now))) increased += m.ImmobilisedCrit;
                if (m.BlindCritMore != 1 && MonsterSight(i, now) < 1) more *= m.BlindCritMore;
            }
        }
        double chance = Poe2CombatRules.CriticalChance(basis, 0, increased, more);
        if (target is int k)
            chance = Math.Clamp(chance * (1 + (ActivePin(k, now)?.Critical ?? 0) / 100.0) + CriticalWeakness(k, now), 0, 100);
        return !spell && m is { CritCap: > 0 } ? Math.Min(m.CritCap, chance) : chance;
    }

    private int SecondsSinceCritical(uint skill, double now) => GemOf(skill) is { } g
        ? (int)Math.Clamp(Math.Floor(now - ClockFor(skill, g.Gem.Row).LastCritical), 0, 3600) : 0;

    private double HitCriticalMultiplier(SkillModifiers? m, uint skill, int i, double now, bool spell)
    {
        int bonus = spell ? Poe2CombatRules.PlayerCriticalBonus + S(CombatStatsLocked(now), "base_critical_strike_multiplier_+")
            + S(CombatStatsLocked(now), "spell_critical_strike_multiplier_+") : PlayerAttackCriticalBonus(now);
        double factor = m?.CriticalBonusMore ?? 1;
        if (m is { BlindBonusMore: not 1 } && MonsterSight(i, now) < 1) factor *= m.BlindBonusMore;
        if (m?.Inevitable == true)
            factor *= 1 + Math.Max(m.BonusLimit, SecondsSinceCritical(skill, now) * m.BonusPerSecond) / 100d;
        return Poe2CombatRules.CriticalMultiplier((int)Math.Round((bonus + (m?.BonusCriticalDamage ?? 0)) * factor));
    }

    private void OnCriticalHit(SkillModifiers? m, uint skill, double now)
    {
        if (m is null) return;
        if (m.Inevitable && GemOf(skill) is { } g) ClockFor(skill, g.Gem.Row).LastCritical = now;
        if (Roll(m.CriticalVolatility)) GainVolatility(1, now);
        if (m.SelfDazeMs > 0)
        {
            _selfDazeUntil = now + m.SelfDazeMs / 1000d;
            Schedule(now, t => ApplyBuff(PlayerId, "dazed", m.SelfDazeMs / 1000d, t, skill, values: [-3333]));
        }
        if (m.RageLoss > 0) _rage.Adjust(-RagePool.Maximum * m.RageLoss / 100, now);
        if (m is { BlazingMs: > 0, BlazingFire: > 0 })
            (_blazingFire, _blazingUntil) = (m.BlazingFire, now + m.BlazingMs / 1000d);
    }

    /// <summary>The player's attack critical damage bonus (percent).</summary>
    public int PlayerAttackCriticalBonus(double now)
    {
        lock (_lock)
        {
            var s = CombatStatsLocked(now);
            return Poe2CombatRules.PlayerCriticalBonus + S(s, "base_critical_strike_multiplier_+") + S(s, "attack_critical_strike_multiplier_+")
                + MainHandLocal("local_critical_strike_multiplier_+");
        }
    }

    // What a player attack that landed rolled: its damage after a critical hit and before any mitigation.
    private readonly record struct AttackRoll(int Damage, double CriticalChance, double? CriticalRoll);

    // A player attack's roll of `damage` on the i-th monster from `from`: null when it misses.
    private AttackRoll? PlayerAttackRoll(int i, uint skillId, (int X, int Y) from, double now, int damage, SkillModifiers? snapshot = null)
    {
        (LastAttackMissed, LastAttackCritical) = (false, false);
        var mods = snapshot ?? (skillId != 0 && _supports.Count > 0 ? GemModifiers(skillId) : null);
        double evasion = (_monsters[i].LevelStats?.Evasion ?? 0) * MonsterSight(i, now) * (Maimed(i, now) ? 0.85 : 1);
        if (evasion > 0 && !Pinned(i, now) && !Parried(i, now) && !(mods?.SpendDaze == true && Dazed(i, now))
            && !(mods?.CannotMissFullLife == true && _monsterLife[i] >= _monsters[i].Object.Life))
        {
            double units = Distance(from, MonsterCell(i, now)) * UnitsPerCell;
            double accuracy = Poe2CombatRules.AccuracyAtDistance(
                AttackAccuracy(mods, Distance(Walk.Cell(now), MonsterCell(i, now)), now), units);
            var entropy = _monsterEvasion.TryGetValue(i, out var e) ? e : _monsterEvasion[i] = new EvasionEntropy();
            if (!entropy.Hits(Poe2CombatRules.HitChance(accuracy, evasion), now, CombatRandom))
            {
                measure?.Emit("avoid", now, PlayerId, MonsterId(i), new { outcome = "miss", accuracy, evasion, units }, skillId);
                LastAttackMissed = true;
                return null;
            }
        }
        double chance = HitCriticalChance(mods, now, MainHand?.Weapon?.Critical ?? Poe2CombatRules.UnarmedCriticalChance,
            false, i, skillId);
        double? critRoll = chance > 0 ? CombatRandom.NextDouble() * 100 : null;
        bool second = mods?.Bifurcate == true && chance > 0 && CombatRandom.NextDouble() * 100 < chance;
        if (critRoll < chance || second)
        {
            LastAttackCritical = true;
            double multiplier = HitCriticalMultiplier(mods, skillId, i, now, false);
            if (second && critRoll < chance) multiplier += multiplier - 1;
            damage = (int)Math.Round(damage * multiplier, MidpointRounding.AwayFromZero);
        }
        return new(damage, chance, critRoll);
    }

    // What the i-th monster takes of each part of a landed player attack: the physical part less its armour, each other
    // part less that type's resistance (with the curses and the player's penetration). DamageMonster takes the sum as mitigated.
    private DamagePoe2 MitigateAttack(int i, uint skillId, AttackRoll roll, DamagePoe2 parts, double now, SkillModifiers? mods = null)
    {
        double armour = EffectiveMonsterArmour(i, now);
        double physical = parts.Physical * PinDamageTaken(i, now) * WoundFactor(i, now) * BrokenHitFactor(i, DamageType.Physical, now)
            * (1 - Poe2CombatRules.ArmourReduction(armour, parts.Physical, Poe2CombatRules.MonsterMaxPhysicalReduction));
        measure?.Emit("attack_defence", now, PlayerId, MonsterId(i), new { armour, evasion = (_monsters[i].LevelStats?.Evasion ?? 0) * MonsterSight(i, now),
            critical = LastAttackCritical, chance_percent = roll.CriticalChance, roll_percent = roll.CriticalRoll,
            afterCritical = roll.Damage, afterArmour = WholeHit(parts.Total - parts.Physical + physical), parts }, skillId);
        return DamagePoe2.From(t => t == DamageType.Physical ? physical
            : parts[t] <= 0 ? 0 : parts[t] * BrokenHitFactor(i, t, now) * RulesTaken(i, SpellType(t), now, byPlayer: true, mods));
    }

    // Use the actual proportions of this hit. MonsterTakenMore without a skill context remains
    // unchanged for minions and other sources. Penetration is never passed to damage over time.
    private int TypedHitDamage(int i, int damage, DamagePoe2 parts, double now, SkillModifiers? mods, out DamagePoe2 taken)
    {
        taken = default;
        if (damage <= 0 || parts.Total <= 0) return 0;
        Span<double> result = stackalloc double[5];
        result.Clear();
        foreach (var type in DamagePoe2.Types)
        {
            if (parts[type] <= 0) continue;
            var element = SpellType(type);
            double factor = CombatRules || (mods?.ElementalPenetration > 0 && type is DamageType.Fire or DamageType.Cold or DamageType.Lightning)
                    || mods?.InvertResistance > 0 || (mods?.IgnoreFireResistance == true && type == DamageType.Fire)
                ? RulesTaken(i, element, now, byPlayer: true, mods)
                : MonsterTakenMore(i, (Poe2SkillKinds.Element)(1 << (int)element), now);
            if (type == DamageType.Physical) factor *= PinDamageTaken(i, now) * WoundFactor(i, now);
            factor *= BrokenHitFactor(i, type, now);
            result[(int)type] = parts[type] * factor;
        }
        taken = new(result[(int)DamageType.Physical], result[(int)DamageType.Fire], result[(int)DamageType.Cold],
            result[(int)DamageType.Lightning], result[(int)DamageType.Chaos]);
        return WholeHit(damage * taken.Total / parts.Total);
    }

    // The whole points of a hit's damage: a hit that deals any deals at least 1.
    private static int WholeHit(double damage) => damage <= 0 ? 0 : Math.Max(1, (int)Math.Round(damage, MidpointRounding.AwayFromZero));

    /// <summary>The player's penetration of a damage type (base_reduce_enemy_*_resistance_%, and the elemental one for
    /// fire, cold and lightning).</summary>
    public int PlayerPenetration(Poe2DamageType type, double now)
    {
        lock (_lock)
        {
            var s = CombatStatsLocked(now);
            return type switch
            {
                Poe2DamageType.Fire => S(s, "base_reduce_enemy_fire_resistance_%") + S(s, "reduce_enemy_elemental_resistance_%"),
                Poe2DamageType.Cold => S(s, "base_reduce_enemy_cold_resistance_%") + S(s, "reduce_enemy_elemental_resistance_%"),
                Poe2DamageType.Lightning => S(s, "base_reduce_enemy_lightning_resistance_%") + S(s, "reduce_enemy_elemental_resistance_%"),
                Poe2DamageType.Chaos => S(s, "base_reduce_enemy_chaos_resistance_%"),
                _ => 0,
            };
        }
    }

    // MonsterTakenMore under the rules, for a hit known by its elements only: the mean of RulesTaken over its types.
    private double RulesTakenMore(int i, Poe2SkillKinds.Element elements, double now, bool byPlayer) =>
        Poe2MonsterModEffects.Types(elements).Average(t => RulesTaken(i, t, now, byPlayer));

    // The factor the i-th monster's resistance leaves of damage of one type: its mods' and auras' resistance (capped) plus the
    // largest curse lowering of that type (× the curse share), then the player's penetration (not a minion's).
    private double RulesTaken(int i, Poe2DamageType t, double now, bool byPlayer, SkillModifiers? mods = null)
    {
        double share = MonsterCurseShare(i);
        int exposure = ExposurePoints(i, t, now);
        int resistance = Poe2MonsterModEffects.Resistance(s => ModAndAuraStat(i, s), t, exposure);
        int lowered = 0;
        foreach (var d in DebuffsOn(i, now))
            foreach (var (element, value) in d.Resist)
                if (Poe2MonsterModEffects.Types(element).Contains(t) && element != Poe2SkillKinds.Element.Physical) lowered = Math.Min(lowered, value);
        resistance = Math.Max(Poe2CombatRules.ResistanceFloor, resistance + (int)Math.Round(lowered * share, MidpointRounding.AwayFromZero));
        int afterCurse = resistance;
        int penetration = byPlayer && CombatRules ? PlayerPenetration(t, now) : 0;
        if (byPlayer && t is Poe2DamageType.Fire or Poe2DamageType.Cold or Poe2DamageType.Lightning)
        {
            if (Roll(mods?.InvertResistance ?? 0)) resistance = Math.Max(Poe2CombatRules.ResistanceFloor, -resistance);
            penetration += mods?.ElementalPenetration ?? 0;
        }
        if (byPlayer && t == Poe2DamageType.Fire && mods?.IgnoreFireResistance == true) resistance = 0;
        else if (byPlayer) resistance = Poe2CombatRules.Penetrated(resistance, penetration);
        measure?.Emit("resistance", now, _hitBy?.Id, MonsterId(i), new { type = t.ToString(), curse_lowering = lowered,
            curse_share = share, exposure, afterCurse, penetration, effective = resistance, multiplier = Poe2CombatRules.ResistFactor(resistance) });
        return Poe2CombatRules.ResistFactor(resistance) * (t == Poe2DamageType.Lightning ? JoltFactor(i, now) : 1);
    }

    // ---- Recovery --------------------------------------------------------------------------------------------------

    private double _lifeRegenFrom = double.NaN, _lifeRegenFraction;

    // Life regeneration since the last tick (whole points), from the stats; PoE2 has no base life regeneration.
    private IEnumerable<byte[]> LifeRegenTick(double now)
    {
        double from = double.IsNaN(_lifeRegenFrom) ? now : _lifeRegenFrom;
        _lifeRegenFrom = now;
        if (_playerLife <= 0 || _playerLife >= _maximumLife) { _lifeRegenFraction = 0; yield break; }
        double perSecond = _maximumLife * _persistentBonuses.LifePerMinute / 6000.0;
        if (CombatRules)
        {
            var s = CombatStatsLocked(now);
            perSecond += (_maximumLife * S(s, "life_regeneration_rate_per_minute_%") / 100.0 + S(s, "base_life_regeneration_rate_per_minute")) / 60;
            perSecond *= 1 + S(s, "life_regeneration_rate_+%") / 100.0;
        }
        if (perSecond <= 0) yield break;
        _lifeRegenFraction += Math.Max(0, now - from) * perSecond;
        int gain = (int)_lifeRegenFraction;
        if (gain <= 0) yield break;
        _lifeRegenFraction -= gain;
        int before = _playerLife;
        _playerLife = Math.Min(_maximumLife, _playerLife + gain);
        measure?.Emit("pool", now, PlayerId, PlayerId, new { pool = "life", cause = "regeneration", before, after = _playerLife, maximum = _maximumLife, gain });
        yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerLife);
    }

    // The mana regeneration's factor (mana_regeneration_rate_+%).
    private double ManaRegenFactor(double now) => (Surging(now) ? 1.2 : 1) * Math.Max(0, 1 + (_persistentBonuses.ManaRate
        + (CombatRules ? S(CombatStatsLocked(now), "mana_regeneration_rate_+%") : 0)) / 100.0);

    // The energy shield's recharge delay and rate factor.
    private double RechargeDelay(double now) => CombatRules
        ? Poe2CombatRules.RechargeDelay(S(CombatStatsLocked(now), "energy_shield_delay_-%"))
        : Poe2CombatRules.EnergyShieldRechargeDelaySeconds;

    private double RechargeFactor(double now) => CombatRules ? Math.Max(0, 1 + S(CombatStatsLocked(now), "energy_shield_recharge_rate_+%") / 100.0) : 1;

    // Leech instances: what each has left to give (points) and its pool.
    private sealed class LeechInstance
    {
        public required byte Pool;
        public double Left;
        public bool KeepAtFull;
        /// <summary>When its hit landed, which may be between two frames (<see cref="DueTick"/>).</summary>
        public double Start;
        public CombatMeasurementPoe2.Link? Trace;
    }

    private readonly List<LeechInstance> _leech = [];
    private double _leechFrom = double.NaN;

    /// <summary>The leech the player has still to receive, by pool (life, mana).</summary>
    public (double Life, double Mana) LeechLeft
    {
        get
        {
            lock (_lock)
                return (_leech.Where(l => l.Pool == InstanceCombatPoe2.LifePool).Sum(l => l.Left),
                    _leech.Where(l => l.Pool == InstanceCombatPoe2.ManaPool).Sum(l => l.Left));
        }
    }

    // A hit's leech: at once without the rules, else an instance recovering over time.
    private IEnumerable<byte[]> Leech(byte pool, double amount, bool keepAtFull = false)
    {
        if (amount <= 0) return [];
        if (!CombatRules) return RecoverPlayer(pool, amount);
        _leech.Add(new LeechInstance { Pool = pool, Left = amount, Start = observationTime, KeepAtFull = keepAtFull,
            Trace = measure?.Emit("leech_start", observationTime, null, PlayerId, new { pool_id = pool, amount }) });
        return [];
    }

    // The leech instances since the last tick: each gives 2 % of its pool's maximum a second until it is spent; a full
    // pool ends its instances (as PoE's leech does).
    private IEnumerable<byte[]> LeechTick(double now)
    {
        double from = double.IsNaN(_leechFrom) ? now : _leechFrom;
        _leechFrom = now;
        if (_leech.Count == 0) yield break;
        if (_playerLife <= 0) { _leech.Clear(); yield break; }
        double life = 0, mana = 0;
        foreach (var l in _leech)
        {
            bool isLife = l.Pool == InstanceCombatPoe2.LifePool;
            double dt = Math.Max(0, now - Math.Max(from, l.Start));
            double give = Math.Min(l.Left, Poe2CombatRules.LeechRatePerSecond * (isLife ? _maximumLife : _maximumMana) * dt);
            l.Left -= give;
            if (give > 0) measure?.Emit("leech_contribution", now, null, PlayerId, new { pool_id = l.Pool, give, remaining = l.Left, dt }, parent: l.Trace);
            if (isLife) life += give; else mana += give;
        }
        byte[][] recovered = [.. RecoverPlayer(InstanceCombatPoe2.LifePool, life), .. RecoverPlayer(InstanceCombatPoe2.ManaPool, mana)];
        // After the recovery: the step that fills a pool ends its leech, however long the step was.
        if (_playerLife >= _maximumLife) _leech.RemoveAll(l => l.Pool == InstanceCombatPoe2.LifePool && !l.KeepAtFull);
        if (_playerMana >= _maximumMana) _leech.RemoveAll(l => l.Pool == InstanceCombatPoe2.ManaPool);
        _leech.RemoveAll(l => l.Left <= 1e-9);
        foreach (var m in recovered) yield return m;
    }

    // The rules' per-frame work: life regeneration and leech.
    private IEnumerable<byte[]> CombatRulesTick(double now)
    {
        if (CombatRules) return [.. LifeRegenTick(now), .. LeechTick(now)];
        if (_persistentBonuses.LifePerMinute > 0) return LifeRegenTick(now);
        _lifeRegenFrom = now;
        _lifeRegenFraction = 0;
        return [];
    }
}
