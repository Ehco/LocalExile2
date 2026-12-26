using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// What an attack gem's hit does beyond its weapon damage, for every gem alike from its stat sets (gems.json): the damage
/// types (active_skill_base_physical_damage_%_to_convert_to_*, then the supports' conversions), the ailments of those
/// types, poison and bleeding, the supports' on-hit effects (Execute, culling, leech), the cap on extra targets, and the
/// gem's further stat sets that follow the hit (<see cref="AttackFollowUpsPoe2"/>: an explosion, a later bolt, shards, a
/// poison cloud). The numbers are the data's; which set follows what is not in it, so the table names the sets.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>How often a poison cloud poisons what stands in it, in seconds (ours).</summary>
    public const double PoisonCloudTickSeconds = 0.5;

    // One use of an attack gem, kept with its hits and projectiles: a hit that lands later still has its own skill's data.
    private sealed record AttackUse(uint SkillId, Poe2Gems.Gem Gem, Poe2Gems.Combat? Combat, AttackPoe2 Weapon, SkillModifiers Modifiers, bool Ammo)
    {
        // The passives' increased damage at its start (AttackPassiveIncrease): on every hit of the use, once.
        public int SourceLevel { get; init; }
        public byte WeaponSet { get; init; }
        public int Empowered { get; init; }
        public int AftershockChance { get; init; }
        public bool AftershockRolled { get; set; }
        public int PassiveIncrease { get; init; }
        public InstanceGemsPoe2.RawHand? BaseHand { get; init; }
        public bool Lucky { get; init; }

        // An ammo gem's sets are the loading action's, not its bolt's.
        private IReadOnlyList<Poe2Gems.StatSet> Sets => Ammo ? [] : Gem.Effect.Sets ?? [];

        public int Count => Sets.Count;
        public string Id(int set) => Sets[set].Id;

        // The stat set of the k-th hit (gems.py): the main one, or the further ones in order when the main deals no damage.
        public int SetOfHit(int k) => Sets is [var main, ..] && main.Flags.Contains("base_deal_no_damage") ? k + 1 : 0;

        // The same hit asks for many different stats. Index the short level array without
        // building a captured predicate and a LINQ enumerator for every stat lookup.
        private Poe2Gems.LevelSet? LevelSet(int set)
        {
            if (Combat?.Sets is not { } levels) return null;
            for (int n = 0; n < levels.Count; n++)
                if (levels[n].Set == set) return levels[n];
            return null;
        }

        public int? Own(int set, string stat) =>
            !Ammo && LevelSet(set)?.Stats is { } level && level.TryGetValue(stat, out int l) ? l
            : set < Sets.Count && Sets[set].Stats.TryGetValue(stat, out int v) ? v : null;

        // A value of a set, else the main set's (a duration, a radius).
        public int Value(int set, string stat) => Own(set, stat) ?? (set == 0 ? 0 : Own(0, stat) ?? 0);

        // A value a further set adds to the main one's (Lightning Arrow converts 80 %, its beams 20 % more).
        public int Sum(int set, string stat) => (Own(set, stat) ?? 0) + (set == 0 ? 0 : Own(0, stat) ?? 0);

        public bool OwnFlag(int set, string flag) => set < Sets.Count && Sets[set].Flags.Contains(flag);

        public bool Has(int set, string flag) => OwnFlag(0, flag) || OwnFlag(set, flag);

        // What the supports give its projectiles, unless the skill's never pierce or chain.
        public int SupportPierceChance => OwnFlag(0, "cannot_pierce") ? 0 : Modifiers.PierceChance;
        public int SupportChains => OwnFlag(0, "base_projectiles_cannot_chain") ? 0 : Modifiers.Chains;

        // The set's share of the weapon's damage: its own BaseMultiplier, else the main set's.
        private int Multiplier(int set)
        {
            int own = LevelSet(set)?.Multiplier ?? 0;
            return own != 0 || set == 0 ? own : LevelSet(0)?.Multiplier ?? 0;
        }

        public (int Minimum, int Maximum) Damage(int set) => AttacksPoe2.Damage(Weapon, new Poe2Gems.Hit(Multiplier(set), 0));

        // How many more monsters than the one struck a hit's area takes (*_maximum_number_of_extra_targets), null for all.
        public int? ExtraTargets()
        {
            if (Count == 0) return null;
            var names = Sets[0].Stats.Keys.Concat(LevelSet(0)?.Stats.Keys ?? []);
            return names.FirstOrDefault(k => k.EndsWith("_maximum_number_of_extra_targets", StringComparison.Ordinal)) is { } name ? Value(0, name) : null;
        }

        private IEnumerable<AttackFollowUpsPoe2.Rule> FollowUps =>
            Enumerable.Range(0, Count).Skip(1).Select(k => AttackFollowUpsPoe2.Of(Id(k))).OfType<AttackFollowUpsPoe2.Rule>();

        // Whether the sets that follow this gem's hit use its radius themselves, so the hit has no area of its own.
        public bool RadiusIsFollowUps => Count > 1 && !OwnFlag(0, "is_area_damage") && FollowUps.Any();

        // The flight of its projectile in cells, and whether that ends on the ground aimed at (a ground-targeted shot, a
        // spear that stays and explodes).
        public (double Length, bool Lands) Flight((int X, int Y) aim)
        {
            double length = AttackPoe2.RangedAttackRange;
            if (Value(0, "projectile_maximum_range_override") is > 0 and var range) length = Math.Min(length, AreaCells(range));
            bool lands = OwnFlag(0, "projectiles_fire_at_ground") && Gem.Is("GroundTargetedProjectile") || FollowUps.Any(r => r.Lands);
            if (!lands || aim == (0, 0)) return (length, false);
            double least = Math.Max(1, AreaCells(Value(0, "remote_spear_mine_minimum_target_distance")));
            return (Math.Min(length, Math.Max(least, Math.Sqrt((double)aim.X * aim.X + (double)aim.Y * aim.Y))), true);
        }
    }

    // A gem's raw weapon roll is split by type, then the skill converts physical damage.
    // Apply the supports to that result once, before armour and resistance.
    private DamagePoe2 AttackDamageTypes(AttackUse use, int set, double damage, int roll, int min, int max, int i, double now,
        SkillProjectile? shot = null)
    {
        var basis = use.BaseHand?.Split(roll, min, max, damage) ?? new DamagePoe2(damage, 0, 0, 0, 0);
        double fire = use.Sum(set, "active_skill_base_physical_damage_%_to_convert_to_fire"),
            cold = use.Sum(set, "active_skill_base_physical_damage_%_to_convert_to_cold"),
            lightning = use.Sum(set, "active_skill_base_physical_damage_%_to_convert_to_lightning"),
            chaos = use.Sum(set, "active_skill_base_physical_damage_%_to_convert_to_chaos");
        double total = fire + cold + lightning + chaos, share = basis.Physical / Math.Max(100, total);
        var split = new DamagePoe2(total >= 100 ? 0 : basis.Physical - total * share, basis.Fire + fire * share,
            basis.Cold + cold * share, basis.Lightning + lightning * share, basis.Chaos + chaos * share);
        if (use.Modifiers.IsEmpty && use.Modifiers.More.Count == 0 && use.Modifiers.Gain.Count == 0) return split;
        var supported = use.Modifiers.Apply(split, conditions: HitConditions(use.Modifiers, i, now, shot));
        // Only an older skill record without the raw hand has already rolled the supported total.
        // Preserve integer hits before armour. Floating point factors such as 1.14 can otherwise
        // push an exact half below the rounding boundary after physical mitigation.
        if (use.BaseHand is not null && supported.Total == supported.Physical)
            return supported with { Physical = WholeHit(supported.Physical) };
        if (use.BaseHand is not null || supported.Total <= 0) return supported;
        return DamagePoe2.From(t => damage * (supported[t] / supported.Total));
    }

    // Only the legacy attack rules bake defences into the damage over time. For 1.0.1, damaging
    // ailments use pre-mitigation damage and take their own type's resistance once per tick.
    private bool _dotsMitigated;

    private IEnumerable<byte[]> AttackAilments(AttackUse use, int set, int i, DamagePoe2 types, DamagePoe2 beforeDefence, double now, bool fullLife, double physicalFactor)
    {
        var rolled = new List<(Poe2DamageType, int)>(5);
        foreach (var t in DamagePoe2.Types)
            if (types[t] >= 0.5) rolled.Add((SpellType(t), (int)Math.Round(types[t])));
        var damaging = beforeDefence;
        bool previous = _dotsMitigated;
        _dotsMitigated = CombatRules && !Poe2Build.Is101;
        if (_dotsMitigated)
        {
            // Legacy mitigation still excludes the new hit-only modifiers.
            damaging = types;
            if (types.Physical > 0 && physicalFactor != 1) damaging = damaging with { Physical = types.Physical / physicalFactor };
            if (beforeDefence.Fire > 0 && (use.Modifiers.ElementalPenetration > 0 || use.Modifiers.InvertResistance > 0 || use.Modifiers.IgnoreFireResistance))
                damaging = damaging with { Fire = beforeDefence.Fire * RulesTaken(i, Poe2DamageType.Fire, now, byPlayer: false) };
        }
        try { return ApplyHitAilments(use.SkillId, s => use.Value(set, s), f => use.Has(set, f), use.Modifiers, i, rolled, now,
            attack: true, damaging: damaging, fullLife: fullLife); }
        finally { _dotsMitigated = previous; }
    }

    private static Poe2DamageType SpellType(DamageType t) => t switch
    {
        DamageType.Fire => Poe2DamageType.Fire,
        DamageType.Cold => Poe2DamageType.Cold,
        DamageType.Lightning => Poe2DamageType.Lightning,
        DamageType.Chaos => Poe2DamageType.Chaos,
        _ => Poe2DamageType.Physical,
    };

    // Poison (of a hit's physical and chaos damage) and bleeding (of its physical damage): the chance is the skill's, the
    // supports' and the player's; the amounts are GameConstants' (Poe2AilmentConstants).
    private IEnumerable<byte[]> ApplyPoisonAndBleeding(Func<string, int> stat, Func<string, bool> flag, SkillModifiers mods, int i,
        double physical, double chaos, bool attack, double now, bool fullLife)
    {
        var sent = new List<byte[]>();
        if (physical + chaos <= 0) return mods.Incision > 0 ? AddIncision(i, mods.Incision, now) : sent;
        bool bled = false;
        var player = CombatStatsLocked(now);
        // Conditions are sampled before either application. A hit causing both cannot boost itself.
        bool poisoned = mods.BleedAgainstPoison != 1 && _spellDots.Any(d => d.Monster == i && d.Until > now
            && d.Key.StartsWith(PoisonDotKey, StringComparison.Ordinal) && d.PerSecond > 0);
        double poisonBase = stat("base_chance_to_poison_on_hit_%") + S(player, "base_chance_to_poison_on_hit_%")
            + mods.AilmentChance.GetValueOrDefault(AilmentPoe2.Poison);
        double bleedBase = stat("base_chance_to_inflict_bleeding_%") + S(player, "base_chance_to_inflict_bleeding_%")
            + mods.AilmentChance.GetValueOrDefault(AilmentPoe2.Bleed);
        double poisonChance = (mods.PoisonChanceToBleed ? 0 : poisonBase) + (mods.BleedChanceToPoison ? bleedBase : 0);
        double bleedChance = 10 * _incisions.GetValueOrDefault(i) + (mods.BleedChanceToPoison ? 0 : bleedBase) + (mods.PoisonChanceToBleed ? poisonBase : 0);
        if (!flag("cannot_poison") && !mods.NeverInflicts.Contains(AilmentPoe2.Poison))
        {
            double chance = flag("global_poison_on_hit") ? 100
                : poisonChance * mods.AilmentChanceMore.GetValueOrDefault(AilmentPoe2.Poison, 1);
            if (Rolled(chance / 100)) sent.AddRange(AddPoison(stat, flag, mods, i, physical + chaos, null, now));
        }
        if (physical > 0 && !flag("cannot_cause_bleeding") && !mods.NeverInflicts.Contains(AilmentPoe2.Bleed))
        {
            double chance = flag("global_bleed_on_hit") || attack && flag("attacks_inflict_bleeding_on_hit") ? 100
                : bleedChance * (fullLife ? 1 + mods.FullLifeBleed / 100d : 1) * mods.AilmentChanceMore.GetValueOrDefault(AilmentPoe2.Bleed, 1);
            if (Rolled(chance / 100))
            {
                bled = true;
                double incision = SpendIncisions(i, mods, now, sent);
                Gouge(i, mods, now);
                sent.AddRange(SpellAddDot(i, "bleeding", Poe2DamageType.Physical, physical * Poe2AilmentConstants.MonsterBleedPerMinute / 100 / 60
                        * (1 + stat("active_skill_bleeding_effect_+%_final") / 100.0) * mods.AilmentEffectOf(AilmentPoe2.Bleed) * MatchingEffect(mods, PlayerAilmentPoe2.Bleed, now)
                        * incision * (poisoned ? mods.BleedAgainstPoison : 1),
                    now + Poe2AilmentConstants.MonsterBleedSeconds * mods.AilmentDurationOf(AilmentPoe2.Bleed), now, "bleeding", openWound: mods.OpenWound, bleeding: mods));
                Transfer(mods, PlayerAilmentPoe2.Bleed, now, sent);
            }
        }
        if (!bled && mods.Incision > 0) sent.AddRange(AddIncision(i, mods.Incision, now));
        return sent;
    }

    // One poison: as many as the limit (one, and the supports' and the skill's more) deal their damage at a time, the
    // strongest ones; a weaker one than all of them adds nothing.
    private IEnumerable<byte[]> AddPoison(Func<string, int> stat, Func<string, bool> flag, SkillModifiers mods, int i, double damage, double? seconds, double now)
    {
        if (mods.PoisonAgainstBleeding != 1 && _spellDots.Any(d => d.Monster == i && d.Key == "bleeding" && d.Until > now && d.PerSecond > 0))
            damage *= mods.PoisonAgainstBleeding;
        double perSecond = damage * Poe2AilmentConstants.PoisonPercentPerMinute / 100 / 60
            * (1 + stat("active_skill_poison_effect_+%_final") / 100.0) * mods.AilmentEffectOf(AilmentPoe2.Poison) * MatchingEffect(mods, PlayerAilmentPoe2.Poison, now);
        double until = now + (seconds ?? Poe2AilmentConstants.MonsterPoisonSeconds) * mods.AilmentDurationOf(AilmentPoe2.Poison);
        if (mods.PoisonSpeedPerRage > 0)
        {
            double speed = 1 + RageAt(now) * mods.PoisonSpeedPerRage / 100d;
            perSecond *= speed;
            until = now + (until - now) / speed;
        }
        int limit = flag("poisons_you_inflict_can_stack_infintely") ? 50 : 1 + Math.Max(0, mods.AdditionalPoisonStacks);
        string key = "";
        double weakest = double.MaxValue;
        for (int k = 0; k < limit; k++)
        {
            string slot = $"poison:{k}";
            double rate = _spellDots.FirstOrDefault(d => d.Monster == i && d.Key == slot && d.Until > now)?.PerSecond ?? 0;
            if (rate < weakest) (key, weakest) = (slot, rate);
            if (rate == 0) break;
        }
        if (perSecond <= 0 || perSecond < weakest || until <= now) return [];
        var poison = SpellAddDot(i, key, Poe2DamageType.Chaos, perSecond, until, now, "poison", plague: mods);
        if (mods.TransferAilment)
        {
            var sent = poison.ToList();
            Transfer(mods, PlayerAilmentPoe2.Poison, now, sent);
            poison = sent;
        }
        if (mods.Corrosion <= 0) return poison;
        int total = WholeHit(perSecond * (until - now));
        return [.. poison, .. BreakMonsterArmour(i, total, DamagePoe2.Of(DamageType.Chaos, total),
            new(0, 0, 0, mods.Corrosion), mods, now)];
    }

    // ---- the gem's further stat sets ----

    private double SetRadius(AttackUse use, int set, bool adds)
    {
        const string Radius = "active_skill_base_area_of_effect_radius", Secondary = "active_skill_base_secondary_area_of_effect_radius";
        int units = adds ? use.Sum(set, Radius) : use.Own(set, Radius) ?? use.Own(set, Secondary) ?? use.Value(set, Radius);
        return Math.Max(StrikeRadius, AreaCells(units) * use.Modifiers.RadiusMultiplier);
    }

    // The sets that follow a hit of `use` at `point` (on `struck`, when a monster was; along `way`, a projectile's).
    private IEnumerable<byte[]> AttackFollowUps(AttackUse use, (int X, int Y) point, int? struck, (double X, double Y) way, double now)
    {
        var sent = new List<byte[]>();
        for (int k = 1; k < use.Count; k++)
        {
            int set = k;
            if (use.OwnFlag(set, AttackFollowUpsPoe2.PoisonsWithoutHit))
            {
                sent.AddRange(PoisonCloud(use, set, point, now));
                continue;
            }
            if (AttackFollowUpsPoe2.Of(use.Id(set)) is not { } rule) continue;
            switch (rule.Kind)
            {
                case AttackFollowUpsPoe2.FollowUp.Explosion:
                    sent.AddRange(AttackArea(use, set, point, SetRadius(use, set, rule.AddsRadius), now));
                    break;
                case AttackFollowUpsPoe2.FollowUp.Delayed:
                    double delay = use.Value(set, "base_skill_detonation_time") is > 0 and var fuse
                        ? use.Modifiers.FuseSeconds(fuse) : Math.Max(0, use.Value(set, "base_skill_effect_duration")) / 1000d;
                    Schedule(now + delay, t => AttackArea(use, set,
                        struck is int m && _monsterLife[m] > 0 ? MonsterCell(m, t) : point, SetRadius(use, set, rule.AddsRadius), t));
                    break;
                case AttackFollowUpsPoe2.FollowUp.Shards:
                    AddShards(use, set, rule, point, struck, way, now);
                    break;
            }
        }
        return sent;
    }

    private IEnumerable<byte[]> AttackArea(AttackUse use, int set, (int X, int Y) centre, double radius, double now)
    {
        var (min, max) = use.Damage(set);
        for (int i = 0; i < _monsters.Count; i++)
            if (_monsterLife[i] > 0 && Distance(MonsterCell(i, now), centre) <= radius + AreaSlack)
                foreach (var msg in HitMonster(i, min, max, 0, centre, melee: false, now, use, set)) yield return msg;
    }

    // Projectiles from the impact: a cone on along the flight, all round, or one at each monster near.
    private void AddShards(AttackUse use, int set, AttackFollowUpsPoe2.Rule rule, (int X, int Y) point, int? struck, (double X, double Y) way, double now)
    {
        int count = Math.Max(1, use.Own(set, rule.CountStat) ?? 1);
        double length = AreaCells(use.Own(set, "projectile_spread_radius") ?? rule.RangeUnits);
        var ways = new List<(double X, double Y)>();
        if (rule.Aim == AttackFollowUpsPoe2.Aim.Nearest)
            ways.AddRange(Enumerable.Range(0, _monsters.Count).Where(i => i != struck && _monsterLife[i] > 0)
                .Select(i => (At: MonsterCell(i, now), Far: Distance(MonsterCell(i, now), point)))
                .Where(x => x.Far > 0 && x.Far <= length).OrderBy(x => x.Far).Take(count)
                .Select(x => ((x.At.X - point.X) / x.Far, (x.At.Y - point.Y) / x.Far)));
        else
        {
            double facing = way == (0, 0) ? 0 : Math.Atan2(way.Y, way.X);
            for (int k = 0; k < count; k++)
            {
                double a = facing + (rule.Aim == AttackFollowUpsPoe2.Aim.Round ? 2 * Math.PI * k / count
                    : count == 1 ? 0 : (k / (count - 1.0) - 0.5) * AttackFollowUpsPoe2.ConeDegrees * Math.PI / 180);
                ways.Add((Math.Cos(a), Math.Sin(a)));
            }
        }
        var (min, max) = use.Damage(set);
        double radius = use.Own(set, "active_skill_base_area_of_effect_radius") is > 0 and var units ? AreaCells(units) * use.Modifiers.RadiusMultiplier : 0;
        foreach (var (x, y) in ways)
        {
            var shard = new SkillProjectile
            {
                X = point.X, Y = point.Y, Ux = x, Uy = y, Release = now, Length = length, Radius = radius, FromPlayer = false,
                Minimum = min, Maximum = max, Use = use, Set = set,
                CellsPerSecond = ShotSpeed(use),
            };
            if (struck is int s) shard.Struck.Add(s);
            _skillProjectiles.Add(shard);
        }
    }

    // A set that poisons without a hit, as if it hit with its damage: once at the burst when the poison lasts as long as
    // the skill (Poisonburst Arrow), else whatever stands in the cloud while it lasts; the cloud grows.
    private IEnumerable<byte[]> PoisonCloud(AttackUse use, int set, (int X, int Y) centre, double now)
    {
        double radius = SetRadius(use, set, adds: false), seconds = use.Value(set, "base_skill_effect_duration") / 1000.0 * use.Modifiers.DurationMultiplier;
        if (use.Has(set, "poison_duration_is_skill_duration")) return PoisonArea(use, set, centre, radius, seconds, now);
        double grows = use.Value(set, "active_skill_ground_effect_radius_+%_final_per_second") / 100.0,
            most = use.Value(set, "active_skill_ground_effect_radius_+%_final_per_second_max") / 100.0;
        double duration = use.Modifiers.GroundSeconds(seconds);
        for (double after = PoisonCloudTickSeconds; after <= duration + 1e-6; after += PoisonCloudTickSeconds)
        {
            double at = radius * (1 + Math.Min(most, grows * after)) * use.Modifiers.GroundRadius(after);
            Schedule(now + after, t => PoisonArea(use, set, centre, at, null, t));
        }
        return PoisonArea(use, set, centre, radius, null, now);
    }

    private IEnumerable<byte[]> PoisonArea(AttackUse use, int set, (int X, int Y) centre, double radius, double? seconds, double now)
    {
        var sent = new List<byte[]>();
        var (min, max) = use.Damage(set);
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (_monsterLife[i] <= 0 || Distance(MonsterCell(i, now), centre) > radius + AreaSlack) continue;
            Provoke(i);
            NoteHitSkill(i, use.SkillId);
            int roll = AilmentRandom.Next(min, Math.Max(min, max) + 1);
            var types = AttackDamageTypes(use, set, Increased(roll, use.PassiveIncrease), roll, min, max, i, now);
            sent.AddRange(AddPoison(s => use.Value(set, s), f => use.Has(set, f), use.Modifiers, i, types.Physical + types.Chaos, seconds, now));
        }
        return sent;
    }
}

/// <summary>The stat sets of the attack gems that follow the main hit without a condition the server cannot judge. A set
/// that needs one (gas lit by fire, a perfectly timed or infused use, a consumed mark or charge, the third strike of a
/// combo) is left out, so the gem deals its main hit only.</summary>
public static class AttackFollowUpsPoe2
{
    /// <summary>What follows: an area hit at once, an area hit after the set's fuse (base_skill_detonation_time) or
    /// duration, or projectiles from the impact.</summary>
    public enum FollowUp { Explosion, Delayed, Shards }

    /// <summary>Where shards go: on in a cone, all round, or at the nearest monsters.</summary>
    public enum Aim { Cone, Round, Nearest }

    /// <param name="Kind">What follows.</param>
    /// <param name="Lands">The projectile stays in the ground where it was aimed and the set follows there.</param>
    /// <param name="AddsRadius">The set's radius is added to the main set's.</param>
    /// <param name="Aim">Where the shards go.</param>
    /// <param name="CountStat">The stat with the number of shards.</param>
    /// <param name="RangeUnits">How far the shards go without a projectile_spread_radius (radius units, ours).</param>
    public sealed record Rule(FollowUp Kind, bool Lands = false, bool AddsRadius = false, Aim Aim = Aim.Cone,
        string CountStat = "base_number_of_projectiles", int RangeUnits = 30);

    /// <summary>The flag of a set that poisons an area without hitting it.</summary>
    public const string PoisonsWithoutHit = "display_skill_poisons_without_hit";

    /// <summary>The whole angle of a cone of shards (ours; no stat gives it).</summary>
    public const double ConeDegrees = 60;

    private static readonly Dictionary<string, Rule> Rules = new(StringComparer.Ordinal)
    {
        ["DetonatingArrowExplosionPlayer"] = new(FollowUp.Explosion),
        ["PestilentVolleyExplodePlayer"] = new(FollowUp.Explosion),
        ["ExplosiveSpearExplodePlayer"] = new(FollowUp.Delayed, Lands: true),
        ["EarthquakeAftershockPlayer"] = new(FollowUp.Delayed, AddsRadius: true),
        ["StormcallerArrowBoltPlayer"] = new(FollowUp.Delayed),
        ["PhantasmalArrowExplosionPlayer"] = new(FollowUp.Delayed),
        ["IceShotShardPlayer"] = new(FollowUp.Shards),
        ["MoltenBlastSecondaryPlayer"] = new(FollowUp.Shards, Aim: Aim.Round),
        ["ExplosiveConcoctionSecondPlayer"] = new(FollowUp.Shards, Aim: Aim.Round, CountStat: "explosive_concoction_number_of_secondary_projectiles"),
        ["LightningSpearSecondaryProjectilePlayer"] = new(FollowUp.Shards, Aim: Aim.Nearest, RangeUnits: 50),
    };

    /// <summary>The rule of a stat set (GrantedEffectStatSets Id), or null.</summary>
    public static Rule? Of(string statSetId) => Rules.GetValueOrDefault(statSetId);
}
