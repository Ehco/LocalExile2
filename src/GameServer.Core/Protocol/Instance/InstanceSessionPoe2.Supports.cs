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

    // Each finisher tracks strikes from other skills. Replacing its skill record resets the counter.
    private readonly HashSet<uint> _comboChanges = [];

    private static int ComboStat(GrantedSkillPoe2 skill, uint key) =>
        skill.SkillStats?.FirstOrDefault(s => s.Key == key).Value ?? 0;

    private static bool WaitingForCombo(GrantedSkillPoe2 skill) =>
        ComboStat(skill, InstanceGemsPoe2.ComboCurrentStat) < ComboStat(skill, InstanceGemsPoe2.ComboRequiredStat);

    private void UpdateCombo(uint source, bool consume)
    {
        foreach (var skill in _player.Skills ?? [])
        {
            if ((skill.Id == source) != consume) continue;
            int required = ComboStat(skill, InstanceGemsPoe2.ComboRequiredStat);
            if (required <= 0) continue;
            int current = ComboStat(skill, InstanceGemsPoe2.ComboCurrentStat);
            int next = consume ? 0 : Math.Min(required, current + 1);
            if (next == current) continue;
            var updated = skill with { SkillStats = [.. skill.SkillStats!.Select(s =>
                s.Key == InstanceGemsPoe2.ComboCurrentStat ? (s.Key, next) : s)] };
            _player = _player with { Skills = [.. _player.Skills!.Select(s => s.Id == skill.Id ? updated : s)] };
            _comboChanges.Add(skill.Id);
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
        damage = ConditionalDamage(m, DamageType.Physical, i, damage);   // the weapon skills the server knows hit physical
        int before = _monsterLife[i];
        foreach (var msg in DamageMonster(i, damage, now)) yield return msg;
        foreach (var msg in AfterSupportedHit(m, i, before, now)) yield return msg;
    }

    // A hit's damage with the supports' conditional "more" the server can judge (the unconditional ones are in the
    // record's stats or the cast already): a target on low life (≤ 35 %) or full life, the player on low life, an attack's
    // projectile that has pierced, forked or chained before this hit.
    private int ConditionalDamage(SkillModifiers m, DamageType type, int i, int damage, SkillProjectile? shot = null)
    {
        if (m.More.All(x => x.Condition is null)) return damage;
        int full = Math.Max(1, (int)_monsters[i].Object.Life);
        var conditions = new HashSet<string>();
        // The use already passed the threshold before paying mana. All hits of that use qualify.
        if (m.ComboRequired > 0 && Poe2Build.Is100) conditions.Add("support_combo_finisher_damage_+%_final");
        if (_monsterLife[i] <= full * LowLifeFraction) conditions.Add(SupportsPoe2.Conditions.TargetLowLife);
        if (_monsterLife[i] >= full) conditions.Add(SupportsPoe2.Conditions.TargetFullLife);
        if (_playerLife <= _maximumLife * LowLifeFraction) conditions.Add(SupportsPoe2.Conditions.UserLowLife);
        if (shot is { Pierced: true }) conditions.Add(SupportsPoe2.Conditions.PiercedEnemy);
        if (shot is { Forked: true }) conditions.Add(SupportsPoe2.Conditions.ForkedProjectile);
        if (shot is { Chained: true }) conditions.Add(SupportsPoe2.Conditions.ChainedHit);
        double conditional = m.DamageMultiplier(type, conditions: conditions) / m.DamageMultiplier(type);
        return double.IsFinite(conditional) && conditional > 0 ? (int)Math.Round(damage * conditional, MidpointRounding.AwayFromZero) : damage;
    }

    // After a supported hit took the i-th monster from `before`: Culling Strike (the rest of its life when it is left at
    // or under the threshold), the leech of the physical attack damage dealt (the culled rest does not count), and the
    // life / mana on a cull. `mitigated`: the hit met the monster's defences by type, so the cull does not meet them again.
    private IEnumerable<byte[]> AfterSupportedHit(SkillModifiers m, int i, int before, double now, double physicalShare = 1, bool mitigated = false)
    {
        int full = Math.Max(1, (int)_monsters[i].Object.Life);
        int after = _monsterLife[i], dealt = Math.Max(0, before - after);
        bool culled = after > 0 && m.Culls((int)(_monsters[i].Rolled?.Rarity ?? MonsterRarity.Normal), after / (double)full);
        if (culled) foreach (var msg in DamageMonster(i, after, now, mitigated: mitigated, kill: true)) yield return msg;
        bool attack = m.SkillTypes.Count == 0 || m.SkillTypes.Contains("Attack");
        // Wave 104: at most EffectiveMaxDamageForLeech counts; with Game_POE2_COMBAT_RULES the leech comes over time.
        int leeched = Poe2CombatRules.LeechDamage((int)Math.Round(dealt * physicalShare));
        if (attack && m.LifeLeechPermyriad > 0) foreach (var msg in Leech(InstanceCombatPoe2.LifePool, leeched * m.LifeLeechPermyriad / 10_000.0)) yield return msg;
        if (attack && m.ManaLeechPermyriad > 0) foreach (var msg in Leech(InstanceCombatPoe2.ManaPool, leeched * m.ManaLeechPermyriad / 10_000.0)) yield return msg;
        if (culled && m.LifeOnCullPercent > 0) foreach (var msg in RecoverPlayer(InstanceCombatPoe2.LifePool, _maximumLife * m.LifeOnCullPercent / 100.0)) yield return msg;
        if (culled && m.ManaOnCullPercent > 0) foreach (var msg in RecoverPlayer(InstanceCombatPoe2.ManaPool, _maximumMana * m.ManaOnCullPercent / 100.0)) yield return msg;
    }

    // ---- K0's skill engine (InstanceSessionPoe2.SkillEngine.cs): the supports of a registered skill's cast ----------

    /// <summary>The supports a cast of K0's engine carries, as <see cref="SkillModifiers"/> (compatible ones only).</summary>
    internal static SkillModifiers ModifiersOf(SkillCastPoe2 cast) =>
        cast.Gem is { } gem && cast.Supports.Count > 0 ? SupportsPoe2.Modifiers(gem, cast.Supports) : new SkillModifiers();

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
        if (m.IsEmpty) return cast;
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
            DamageMore = cast.DamageMore * more,
            AreaMore = cast.AreaMore * area,
            ExtraProjectiles = cast.ExtraProjectiles + m.AdditionalProjectiles,
        };
    }

    // K0's engine hooks (InstanceSessionPoe2.SkillEngine.cs), filled with the methods below: the supports' combined
    // damage, area and projectiles on a cast; the conditional "more" before a hit; culling and leech after it (the
    // monster's life before the hit is kept for the cull check).
    partial void ApplySupportModifiers(ref SkillCastPoe2 cast) => cast = SupportsCast(cast);

    private int _supportHitLifeBefore;

    partial void BeforeSkillHit(SkillCastPoe2 cast, int monster, ref int damage)
    {
        damage = SupportsDamage(cast, monster, damage);
        _supportHitLifeBefore = _monsterLife[monster];
    }

    partial void AfterSkillHit(SkillCastPoe2 cast, int monster, int damage, double now, List<byte[]> sent) =>
        sent.AddRange(SupportsAfterHit(cast, monster, _supportHitLifeBefore, now));

    // K0's engine hook in HitMonster before the hit lands: the conditional "more" (Execute ...).
    private int SupportsDamage(SkillCastPoe2 cast, int monster, int damage) =>
        ModifiersOf(cast) is { IsEmpty: false } m ? ConditionalDamage(m, MainType(cast), monster, damage) : damage;

    // K0's engine hook in HitMonster after the damage: culling, leech, recovery on cull.
    private IEnumerable<byte[]> SupportsAfterHit(SkillCastPoe2 cast, int monster, int before, double now) =>
        ModifiersOf(cast) is { IsEmpty: false } m ? AfterSupportedHit(m, monster, before, now) : [];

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
