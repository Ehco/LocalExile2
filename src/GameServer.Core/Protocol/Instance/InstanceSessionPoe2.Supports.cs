using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// What the supports of a gem's skill do when its hit lands (PORTING-POE2.md, wave 46 follow-up): the conditional "more" the
/// server can judge (a target on low life: Execute I), Culling Strike (Culling Strike I on rare and unique monsters),
/// the life and mana recovered on a cull (Life Drain, Soul Drain) and the life and mana leeched from the physical
/// attack damage (Life Leech I, Mana Leech; PoE leeches over time, the server gives it at once, up to the maximum).
/// The supports' cost, damage, speed and area are in the skill's record and combat values already
/// (<see cref="InstanceGemsPoe2.Skill"/>, <see cref="InstanceGemsPoe2.SupportedCombat"/>).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>PoE2's "low life": at most 35 % of the maximum.</summary>
    public const double LowLifeFraction = 0.35;

    /// <summary>The supports' modifiers of the gem behind a skill id (FirstGemSkillId + slot), for the skills' own code:
    /// projectiles, ailments, culling, leech, duration ... (<see cref="SkillModifiers"/>). Empty for the other skills.</summary>
    public SkillModifiers GemModifiers(uint skillId)
    {
        lock (_lock)
        {
            return GemOf(skillId) is { } g
                ? SupportsPoe2.Modifiers(g.Gem, SupportsOf(g.Slot))
                : new SkillModifiers();
        }
    }

    // A hit of `damage` from the skill `skillId` on the i-th monster, with its supports' on-hit effects; a skill without
    // supports (or not a gem's) is a plain DamageMonster.
    private IEnumerable<byte[]> DamageMonsterWith(uint skillId, int i, int damage, double now)
    {
        NoteHitSkill(i, skillId);   // wave 95: its kill's and stun's charges
        var m = skillId == 0 ? null : GemModifiers(skillId);
        if (m is null || m.IsEmpty)
        {
            foreach (var msg in DamageMonster(i, damage, now)) yield return msg;
            yield break;
        }
        damage = ConditionalDamage(m, DamageType.Physical, i, damage, now);   // the weapon skills the server knows hit physical
        int before = _monsterLife[i];
        foreach (var msg in DamageMonster(i, damage, now, stunScale: m.HitStunMore, buildOnly: m.BuildOnly > 0)) yield return msg;
        foreach (var msg in AfterSupportedHit(m, i, before, now)) yield return msg;
    }

    // A hit's damage with the supports' conditional "more" the server can judge (the unconditional ones are in the
    // record's stats or the cast already): a target on low life (≤ 35 %) or full life, its prior ailments, the player on low life, an attack's
    // projectile that has pierced, forked or chained before this hit.
    private int ConditionalDamage(SkillModifiers m, DamageType type, int i, int damage, double now, SkillProjectile? shot = null)
    {
        var conditions = HitConditions(m, i, now, shot);
        if (conditions is null) return damage;
        double conditional = m.DamageMultiplier(type, conditions: conditions) / m.DamageMultiplier(type);
        return double.IsFinite(conditional) && conditional >= 0 ? (int)Math.Round(damage * conditional, MidpointRounding.AwayFromZero) : damage;
    }

    private IReadOnlySet<string>? HitConditions(SkillModifiers m, int i, double now, SkillProjectile? shot = null)
    {
        if (m.FireGainVsIgnite == 0 && !m.More.Exists(x => x.Condition is not null)) return null;
        int full = Math.Max(1, (int)_monsters[i].Object.Life);
        var conditions = new HashSet<string>();
        if (m.MomentumUnits > 0 && Walk.DistanceAt(now) * UnitsPerCell - m.DistanceAtUse >= m.MomentumUnits) conditions.Add("momentum");
        if (_monsterLife[i] <= full * LowLifeFraction) conditions.Add(SupportsPoe2.Conditions.TargetLowLife);
        if (_monsterLife[i] >= full) conditions.Add(SupportsPoe2.Conditions.TargetFullLife);
        if (_playerLife <= _maximumLife * LowLifeFraction) conditions.Add(SupportsPoe2.Conditions.UserLowLife);
        if (IsMonsterFrozen(i, now)) conditions.Add(SupportsPoe2.Conditions.TargetFrozen);
        if (MonsterSight(i, now) < 1) conditions.Add(SupportsPoe2.Conditions.TargetBlinded);
        foreach (var d in _spellDots)
        {
            if (d.Monster != i || d.Until <= now || d.PerSecond <= 0) continue;
            if (d.Key == "ignite") conditions.Add(SupportsPoe2.Conditions.TargetIgnited);
            else if (d.Key == "bleeding") conditions.Add(SupportsPoe2.Conditions.TargetBleeding);
            else if (d.Key.StartsWith(PoisonDotKey, StringComparison.Ordinal)) conditions.Add(SupportsPoe2.Conditions.TargetPoisoned);
        }
        if (shot is { Pierced: true }) conditions.Add(SupportsPoe2.Conditions.PiercedEnemy);
        if (shot is { Forked: true }) conditions.Add(SupportsPoe2.Conditions.ForkedProjectile);
        if (shot is { Chained: true }) conditions.Add(SupportsPoe2.Conditions.ChainedHit);
        return conditions;
    }

    // After a supported hit took the i-th monster from `before`: Culling Strike (the rest of its life when it is left at
    // or under the threshold), the leech of the physical attack damage dealt (the culled rest does not count), and the
    // life / mana on a cull. `mitigated`: the hit met the monster's defences by type, so the cull does not meet them again.
    private IEnumerable<byte[]> AfterSupportedHit(SkillModifiers m, int i, int before, double now, DamagePoe2 taken = default, bool mitigated = false)
    {
        int full = Math.Max(1, (int)_monsters[i].Object.Life);
        int after = _monsterLife[i], dealt = Math.Max(0, before - after);
        if (m.ArmourImplosion && dealt > 0 && FullyBroken(i, now)) ArmourBurst(i, m, true, now);
        if (m.BlindFullLife && before >= full && dealt > 0) Blind(i, m, now);
        bool culled = after > 0 && m.Culls((int)(_monsters[i].Rolled?.Rarity ?? _monsters[i].Object.Rarity), after / (double)full);
        if (culled)
        {
            bool charged = MonsterShockFactor(i, now) > 1 || MonsterElectrocuted(i, now);
            foreach (var msg in DamageMonster(i, after, now, mitigated: mitigated, kill: true)) yield return msg;
            culled = _monsterLife[i] == 0;
            if (culled && charged)
                foreach (var msg in GrantInfusion("support_thrill_of_the_kill_buff", m.Thrill, m.ThrillMs, now, m.ThrillShock))
                    yield return msg;
        }
        // Effect 1347 identifies the trigger and radius, but 1.0.1 lacks a damage
        // value. Keep the missing stat visible and capture eligible kills for review.
        if (measure != null && before > 0 && _monsterLife[i] == 0 && Pinned(i, now)
            && m.Stats.GetValueOrDefault("trigger_bone_shrapnel_explosion_on_killing_pinned_enemy") > 0)
        {
            var point = MonsterCell(i, now);
            int eligible = NearbyAilmentTargets(i, 20, now).Count(k => ShotLineClear(point, MonsterCell(k, now)));
            measure.Emit("bone_shrapnel_unresolved", now, PlayerId, MonsterId(i),
                new { effect = 1347, life = full, radius = 20, eligible, reason = "missing_base_damage" });
        }
        if (m.FrozenSpite && before > 0 && _monsterLife[i] == 0 && IsMonsterFrozen(i, now))
            FrozenFragments(i, now);
        bool attack = m.SkillTypes.Count == 0 || m.SkillTypes.Contains("Attack");
        // Wave 104: at most EffectiveMaxDamageForLeech counts; with Game_POE2_COMBAT_RULES the leech comes over time.
        if (m.SiphonShield > 0 && before > 0 && _monsterLife[i] == 0 && MonsterShockFactor(i, now) > 1
            && _playerLife > 0 && _playerEnergyShield < _maximumEnergyShield)
        {
            _playerEnergyShield = Math.Min(_maximumEnergyShield, _playerEnergyShield + _maximumEnergyShield * m.SiphonShield / 100);
            yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerEnergyShield, InstanceCombatPoe2.EnergyShieldPool);
        }
        double physicalShare = taken.Total > 0 ? taken.Physical / taken.Total : 1;
        int leeched = Poe2CombatRules.LeechDamage((int)Math.Round(dealt * physicalShare));
        if (attack && m.LifeLeechPermyriad > 0) foreach (var msg in Leech(InstanceCombatPoe2.LifePool, leeched * m.LifeLeechPermyriad / 10_000.0, m.KeepLifeLeech)) yield return msg;
        if (m.ElementalManaLeech && m.ManaLeechPermyriad > 0)
        {
            double elemental = taken.Fire + taken.Cold + taken.Lightning;
            leeched = taken.Total > 0 ? Poe2CombatRules.LeechDamage((int)Math.Round(dealt * elemental / taken.Total)) : 0;
        }
        if (attack && m.ManaLeechPermyriad > 0) foreach (var msg in Leech(InstanceCombatPoe2.ManaPool, leeched * m.ManaLeechPermyriad / 10_000.0)) yield return msg;
        if (culled && m.LifeOnCullPercent > 0) foreach (var msg in RecoverPlayer(InstanceCombatPoe2.LifePool, _maximumLife * m.LifeOnCullPercent / 100.0)) yield return msg;
        if (culled && m.ManaOnCullPercent > 0) foreach (var msg in RecoverPlayer(InstanceCombatPoe2.ManaPool, _maximumMana * m.ManaOnCullPercent / 100.0)) yield return msg;
    }

    // ---- K0's skill engine (InstanceSessionPoe2.SkillEngine.cs): the supports of a registered skill's cast ----------

    /// <summary>The supports a cast of K0's engine carries, as <see cref="SkillModifiers"/> (compatible ones only).</summary>
    internal static SkillModifiers ModifiersOf(SkillCastPoe2 cast) =>
        cast.ResolvedSupports ?? (cast.Gem is { } gem && cast.Supports.Count > 0
            ? SupportsPoe2.Modifiers(gem, cast.Supports) : new SkillModifiers());

    // The element a cast's hits deal most of: physical for an attack (the weapon), the spell's largest resolved damage.
    private static DamageType MainType(SkillCastPoe2 cast)
    {
        if (cast.Weapon is not null && (cast.Is("Attack") || !cast.Is("Spell"))) return DamageType.Physical;
        var damage = cast.LevelSet(0)?.Damage;
        if (damage is null || damage.Count == 0) return DamageType.Physical;
        return TypeOf(damage.MaxBy(d => d.Value.Min + d.Value.Max).Key);
    }

    static DamageType TypeOf(string element) => element switch
    {
        "fire" => DamageType.Fire, "cold" => DamageType.Cold, "lightning" => DamageType.Lightning, "chaos" => DamageType.Chaos,
        _ => DamageType.Physical,
    };

    /// <summary>
    /// K0's engine hook after the supports' own <see cref="SupportBehaviourPoe2.Cast"/>s (CastOf): the supports'
    /// combined values on the cast. A spell's damage gets the supports' damage (<see cref="SkillModifiers.Apply"/> of its
    /// resolved damage by element) in <see cref="SkillCastPoe2.DamageMore"/>; an attack's is in its weapon values
    /// already (the record's stats, <see cref="InstanceGemsPoe2.SupportedStats"/>). The area: <see
    /// cref="SkillModifiers.RadiusMultiplier"/> in <see cref="SkillCastPoe2.AreaMore"/>, over what <see
    /// cref="SkillCastPoe2.RadiusCells"/> takes from gems.json's support values itself. Added projectiles.
    /// </summary>
    private SkillCastPoe2 SupportsCast(SkillCastPoe2 cast)
    {
        var m = ModifiersOf(cast);
        bool mystic = cast.Is("Spell") && Mystic(cast.Now);
        if (m.IsEmpty && !HasInfusion(cast.Now) && !mystic && cast.Now >= _volatileUntil && cast.Now >= _bladesUntil) return cast;
        if (cast.Now < _volatileUntil) GainElement(m, DamageType.Chaos, _volatilePower);
        if (cast.Now < _bladesUntil) GainElement(m, DamageType.Physical, _bladeGain);
        if (mystic) m.More.Add(new((int)Math.Round(15 * (1 + _persistentBonuses.MysticEffect / 100d))));
        m.SecondaryLevel = cast.Level;
        m.SecondaryWeapon = cast.Weapon;
        SnapshotInfusions(m, cast.Now, cast.Is("Spell"));
        if (cast.Is("Spell")) StartMovementBonus(m, cast.Now);
        SnapshotChargeBonus(m, cast.Now);
        m.GainFromLifeCost(cast.Combat?.Mana ?? 0);
        double more = 1;
        if (MainType(cast) != DamageType.Physical || cast.Weapon is null || cast.Is("Spell"))
        {
            var d = cast.LevelSet(0)?.Damage;
            var split = d is { Count: > 0 }
                ? DamagePoe2.From(t => d.Where(e => TypeOf(e.Key) == t).Sum(e => (e.Value.Min + e.Value.Max) / 2.0))
                : DamagePoe2.Of(MainType(cast), 1);
            Action<string, DamagePoe2>? observe = null;
            if (measure?.Detail(PlayerId, cast.Target, cast.SkillId) == true)
            {
                observe = (stage, values) => measure.Emit("support_projection", cast.Now, PlayerId, cast.Target,
                    new { stage, values, basis = "level_set_range_midpoints_or_unit_fallback", cast.Key }, cast.SkillId);
                observe("base", split);
            }
            more = split.Total > 0 ? m.ApplyObserved(split, false, null, observe).Total / split.Total : 1;
        }
        int legacy = cast.Supports.Sum(s => s.Gem.At(s.Level)?.Combat?.Support?.AreaIncrease ?? 0);
        double area = m.RadiusMultiplier / Math.Sqrt(Math.Max(0.01, 100 + legacy) / 100.0);
        return cast with
        {
            ResolvedSupports = m,
            DamageBeforeProjection = cast.DamageMore,
            DamageMore = cast.DamageMore * more,
            AreaMore = cast.AreaMore * area,
            ExtraProjectiles = cast.ExtraProjectiles + m.AdditionalProjectiles,
        };
    }

    // K0's engine hooks (InstanceSessionPoe2.SkillEngine.cs), filled with the methods below: the supports' combined
    // damage, area and projectiles on a cast; the conditional "more" before a hit; culling and leech after it (the
    // monster's life before the hit is kept for the cull check).
    partial void ApplySupportModifiers(ref SkillCastPoe2 cast) => cast = SupportsCast(cast);

    // The modifier is per use. Multiple charge types never multiply this bonus more than once.
    private void SnapshotChargeBonus(SkillModifiers m, double now)
    {
        if (m.MoreWithCharge != 0 && (_charges.Count(ChargeTypePoe2.Endurance, now) > 0
            || _charges.Count(ChargeTypePoe2.Frenzy, now) > 0 || _charges.Count(ChargeTypePoe2.Power, now) > 0))
            m.More.Add(new(m.MoreWithCharge));
    }

    // After payment and before the behaviour starts. Resolve once on the private cast/attack
    // modifiers, so projectiles, secondary hits and damage over time all keep the same result.
    private IReadOnlyList<byte[]> ConsumeSupportCorpses(SkillModifiers m, (int X, int Y) from, double now)
    {
        if (m.CorpseLimit <= 0 || m.CorpseRange <= 0) return [];
        double radius = AreaCells(m.CorpseRange);
        var corpses = AvailableCorpses(now)
            .Where(c => c.Index >= 0 && !_skillRaises.Exists(r => r.Corpse.Id == c.Id) && !_detonations.Exists(d => d.Corpse.Id == c.Id))
            .Select(c => (Corpse: c, Range: Distance(c.Cell, from)))
            .Where(p => p.Range <= radius).OrderBy(p => p.Range).ThenBy(p => p.Corpse.Id).Take(m.CorpseLimit).ToArray();
        if (corpses.Length == 0) return [];
        var sent = new List<byte[]>(corpses.Length);
        foreach (var (corpse, _) in corpses) sent.Add(UseCorpse(corpse));
        if (m.ChaosAfterCorpse != 0) m.More.Add(new(m.ChaosAfterCorpse, DamageTypeSet.Chaos));
        if (m.ChaosPerCorpse != 0) m.More.Add(new(m.ChaosPerCorpse * corpses.Length, DamageTypeSet.Chaos));
        return sent;
    }

    partial void BeforeSkillHit(SkillCastPoe2 cast, int monster, ref int damage, bool typed, double now)
    {
        if (!typed) damage = SupportsDamage(cast, monster, damage, now);
    }

    partial void AfterSkillHit(SkillCastPoe2 cast, int monster, int before, double now, List<byte[]> sent, DamagePoe2 taken) =>
        sent.AddRange(SupportsAfterHit(cast, monster, before, now, taken));

    // K0's engine hook in HitMonster before the hit lands: the conditional "more" (Execute ...).
    private int SupportsDamage(SkillCastPoe2 cast, int monster, int damage, double now) =>
        ModifiersOf(cast) is { IsEmpty: false } m ? ConditionalDamage(m, MainType(cast), monster, damage, now) : damage;

    // K0's engine hook in HitMonster after the damage: culling, leech, recovery on cull.
    private IEnumerable<byte[]> SupportsAfterHit(SkillCastPoe2 cast, int monster, int before, double now, DamagePoe2 taken) =>
        ModifiersOf(cast) is { IsEmpty: false } m ? AfterSupportedHit(m, monster, before, now, taken) : [];

    // The fractions of a point of life and mana recovered but not given yet (a hit's leech is often under a point).
    private double _lifeRecovered, _manaRecovered;

    // Life or mana back to the player (whole points, the fractions kept for later, up to the maximum): the pool's
    // update, or nothing.
    private byte[][] RecoverPlayer(byte pool, double amount, [System.Runtime.CompilerServices.CallerMemberName] string cause = "")
    {
        bool life = pool == InstanceCombatPoe2.LifePool;
        double kept = (life ? _lifeRecovered : _manaRecovered) + amount;
        int give = (int)Math.Floor(kept + 1e-9);
        if (life) _lifeRecovered = kept - give; else _manaRecovered = kept - give;
        if (give <= 0 || _playerLife <= 0) return [];
        if (life && _playerLife < _maximumLife)
        {
            int before = _playerLife;
            _playerLife = Math.Min(_maximumLife, _playerLife + give);
            measure?.Emit("pool", observationTime, null, PlayerId, new { pool = "life", cause, before, after = _playerLife, maximum = _maximumLife, amount, give });
            return [InstanceCombatPoe2.LifeUpdate(PlayerId, _playerLife)];
        }
        if (!life && _playerMana < _maximumMana)
        {
            int before = _playerMana;
            _playerMana = Math.Min(_maximumMana, _playerMana + give);
            measure?.Emit("pool", observationTime, null, PlayerId, new { pool = "mana", cause, before, after = _playerMana, maximum = _maximumMana, amount, give });
            return [InstanceCombatPoe2.LifeUpdate(PlayerId, _playerMana, InstanceCombatPoe2.ManaPool)];
        }
        return [];
    }
}
