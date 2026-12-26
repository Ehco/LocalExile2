using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The monsters' hits on the player with their damage types, and the ailments they inflict (PORTING-POE2.md, wave 92).
/// With <see cref="PlayerAilments"/> (env Game_POE2_PLAYER_AILMENTS=1):
/// <list type="bullet">
/// <item>a monster's or boss's hit is split by the types of its variety's melee attack or ranged skill
/// (data/poe2/monster-hit-types.json: the effect's physical conversion or its base damage types); an active resistance
/// charm takes its value off its type; a shock raises the whole hit;</item>
/// <item>the ailments, against the player's ailment threshold (GameConstants PlayerAilmentThresholdLifeFactor: half its
/// maximum life): cold chills (ChillEffectMultiplier × its share, at most ChillMaxEffect %, at least 5 %, for
/// BaseChillDurationPlayer) and builds the freeze bar (× FreezeDamageScalePlayer, × the hit's freeze multiplier, against
/// the maximum life as the player's stun); a full bar freezes for FreezeDurationPlayer (the player is held as by a
/// heavy stun); lightning shocks at its share × ShockChanceMultiplier % (× shock chance stats) for
/// BaseShockDurationPlayer (BaseShockMagnitude % more damage taken); fire ignites at its share ×
/// IgniteChanceMultiplier % (× ignite chance stats): IgniteHitDamagePercentPerMinute of the fire a minute for
/// BaseIgniteDuration; a hit with poison on hit poisons (PoisonHitDamagePercentPerMinute of its physical and chaos, for
/// BasePoisonDuration, stacking); a hit with bleeding on hit (or its chance) bleeds (BleedingHitDamagePercentPerMinute of
/// its physical for BaseBleedingDuration);</item>
/// <item>each shows as its buff (chilled with its slow, frozen, shocked with its damage taken, ignited, poison,
/// bleeding) and triggers the charms that answer it (wave 95's <see cref="OnPlayerAilment"/>; a charm's immunity is asked
/// first with <see cref="PlayerAilmentImmune"/>, and its cure takes the ailment off in <c>CleansePlayerAilment</c>).</item>
/// </list>
/// Off, monster hits stay untyped and nothing here acts. Ours: the chill's 5 % floor, the player's poise threshold (its
/// maximum life), damage over time ticks of <see cref="DotTickSeconds"/>, the strongest ignite and bleed kept.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether monster hits carry their types and ailments to the player (env Game_POE2_PLAYER_AILMENTS=1); the
    /// default of each session's <see cref="PlayerAilments"/>.</summary>
    public static bool PlayerAilmentsDefault { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_PLAYER_AILMENTS") == "1";

    /// <summary>This session's switch (<see cref="PlayerAilmentsDefault"/>).</summary>
    public bool PlayerAilments { get; set; } = PlayerAilmentsDefault;

    /// <summary>The ailment chances' rolls (their own stream, so that the damage rolls do not move).</summary>
    public Random AilmentRandom { get; set; } = new(92);

    /// <summary>The smallest chill the player gets (percent; ours).</summary>
    public const double MinimumChillPercent = 5;

    private sealed class PlayerDot
    {
        public required string Kind;
        public CombatMeasurementPoe2.Link? Trace;
        public double PerSecond, Until;
    }

    private readonly List<PlayerDot> _playerDots = [];
    private readonly Bar _playerFreezeBar = new();
    private double _playerFrozenUntil = double.NegativeInfinity, _playerShockUntil = double.NegativeInfinity, _playerShock;
    private double _playerDotFrom = double.NegativeInfinity, _playerDotDue;
    // The last hit's parts by type, after mitigation (for its ailments).
    private IReadOnlyList<(Poe2DamageType Type, int Amount)> _playerHitParts = [];
    // The same before its mitigation (wave 104: the damaging ailments' base under the combat rules).
    private IReadOnlyList<(Poe2DamageType Type, int Amount)> _playerHitRaw = [];
    private Poe2HitTypes.Hit _playerHitKind = Poe2HitTypes.Physical;

    /// <summary>Whether the player is frozen at <paramref name="now"/>.</summary>
    public bool PlayerFrozen(double now) => now < _playerFrozenUntil;

    /// <summary>The player's freeze build-up as a share of its threshold (its maximum life).</summary>
    public double PlayerFreezeShare { get { lock (_lock) return _playerFreezeBar.Value / Math.Max(1, _maximumLife); } }

    /// <summary>The damage over time on the player now, per second, by kind (ignite, poison, bleeding).</summary>
    public IReadOnlyDictionary<string, double> PlayerDots(double now)
    {
        lock (_lock)
            return _playerDots.Where(d => now < d.Until).GroupBy(d => d.Kind).ToDictionary(g => g.Key, g => g.Sum(d => d.PerSecond));
    }

    /// <summary>The player's shock (more damage taken, 0.2 for 20 %) at <paramref name="now"/>.</summary>
    public double PlayerShock(double now) { lock (_lock) return now < _playerShockUntil ? _playerShock : 0; }

    // The i-th monster's (or a boss's) hit of `damage` on the player, before it lands: its types, a shock's more damage
    // taken and an active resistance charm. The damage that lands.
    private int PlayerHitTaken(int monster, Poe2Monsters.Attack attack, int damage, double now)
    {
        (_playerHitParts, _playerHitRaw) = ([], []);
        if (!PlayerAilments && !CombatRules || monster < 0 || monster >= _monsters.Count) return damage;
        _playerHitKind = HitTypes.HitOf(_monsters[monster].VarietyId, attack.Projectile is not null);
        if (now < _playerShockUntil) damage = (int)Math.Round(damage * (1 + _playerShock), MidpointRounding.AwayFromZero);
        var raw = _playerHitKind.Split(damage);
        // Wave 104 (Game_POE2_COMBAT_RULES): armour on the physical part, the resistances (a charm's among them) on the
        // others; without the rules only an active resistance charm and a monster's curse.
        bool seraph = CombatRules && _persistentBonuses.Seraph > 0 && raw.Any(p => p.Type != Poe2DamageType.Physical)
            && Rolled(_persistentBonuses.Seraph / 100d);
        var parts = raw
            .Select(p => (p.Type, Amount: CombatRules ? MitigatePart(p.Type, p.Amount, now, seraph)
                : (int)Math.Round(p.Amount * (1 - (CharmResistance(p.Type, now) + CurseResistance(p.Type, now)) / 100.0), MidpointRounding.AwayFromZero)))
            .Where(p => p.Amount > 0).ToList();
        (_playerHitParts, _playerHitRaw) = (parts, raw);
        return parts.Sum(p => p.Amount);
    }

    // After a hit that the player survived: its ailments, their buffs and the charms they trigger.
    private IEnumerable<byte[]> AilmentsOnPlayer(double now)
    {
        if (!PlayerAilments || _playerLife <= 0 || _playerHitParts.Count == 0) yield break;
        var hit = _playerHitKind;
        int Part(Poe2DamageType t) => _playerHitParts.Where(p => p.Type == t).Sum(p => p.Amount);
        int physical = Part(Poe2DamageType.Physical), fire = Part(Poe2DamageType.Fire), cold = Part(Poe2DamageType.Cold),
            lightning = Part(Poe2DamageType.Lightning), chaos = Part(Poe2DamageType.Chaos);
        double threshold = Math.Max(1, _maximumLife * Poe2AilmentConstants.PlayerAilmentThresholdLifeFactor)
            * (ChannelSupport(now)?.ChannelAilment ?? 1);
        var sent = new List<byte[]>();
        // Damage taken of a type: the resistance charms (wave 95).
        foreach (var (type, amount) in new[] { (DamageType.Fire, fire), (DamageType.Cold, cold), (DamageType.Lightning, lightning),
                     (DamageType.Chaos, chaos) })
            sent.AddRange(OnPlayerDamageTaken(type, amount, now));

        if (cold > 0 && !hit.Has("cold_damage_cannot_chill") && !hit.Has("never_freeze_or_chill")
            && !PlayerAilmentImmune(PlayerAilmentPoe2.Chill, now))
        {
            double effect = Poe2AilmentConstants.ChillEffectMultiplier * cold / threshold
                * (1 + hit.Stat("active_skill_chill_effect_+%_final") / 100.0) * (1 + hit.Stat("stormweaver_chill_effect_+%_final") / 100.0);
            effect = Math.Min(Poe2AilmentConstants.ChillMaxEffect, effect);
            if (effect >= MinimumChillPercent)
            {
                _playerChillUntil = now + Poe2AilmentConstants.ChillSecondsPlayer;
                sent.AddRange(ApplyBuff(PlayerId, "chilled", Poe2AilmentConstants.ChillSecondsPlayer, now, values: [-(int)Math.Round(effect)]));
            }
        }
        if (cold > 0 && !PlayerFrozen(now) && !hit.Has("never_freeze") && !hit.Has("never_freeze_or_chill")
            && !PlayerAilmentImmune(PlayerAilmentPoe2.Freeze, now))
        {
            double gain = cold * Poe2AilmentConstants.FreezeDamageScalePlayer * (1 + hit.Stat("active_skill_hit_damage_freeze_multiplier_+%_final") / 100.0);
            if (_playerFreezeBar.Add(gain, Math.Max(1, _maximumLife), now)) sent.AddRange(FreezePlayer(now));
        }
        if (lightning > 0 && !hit.Has("never_shock") && !PlayerAilmentImmune(PlayerAilmentPoe2.Shock, now)
            && Rolled(lightning / threshold * Poe2AilmentConstants.ShockChanceMultiplier / 100.0
                * (1 + hit.Stat("shock_chance_+%") / 100.0) * (1 + hit.Stat("active_skill_shock_chance_+%_final") / 100.0)))
        {
            _playerShock = Math.Max(now < _playerShockUntil ? _playerShock : 0, Poe2AilmentConstants.BaseShockMagnitude / 100.0);
            _playerShockUntil = now + Poe2AilmentConstants.ShockSecondsPlayer * SelfDuration(_persistentBonuses.ShockSelf);
            sent.AddRange(ApplyBuff(PlayerId, "shocked", _playerShockUntil - now, now, values: [(int)Math.Round(_playerShock * 100)]));
            sent.AddRange(PlayerAilmentNow(PlayerAilmentPoe2.Shock, now));
        }
        if (fire > 0 && !hit.Has("never_ignite") && !PlayerAilmentImmune(PlayerAilmentPoe2.Ignite, now)
            && Rolled(fire / threshold * Poe2AilmentConstants.IgniteChanceMultiplier / 100.0
                * (1 + hit.Stat("ignite_chance_+%") / 100.0) * (1 + hit.Stat("active_skill_ignite_chance_+%_final") / 100.0)))
        {
            sent.AddRange(AddPlayerDot("ignite", DotBase(Poe2DamageType.Fire, fire, now) * Poe2AilmentConstants.IgnitePercentPerMinute / 6000.0,
                Poe2AilmentConstants.IgniteSeconds * SelfDuration(_persistentBonuses.IgniteSelf),
                stacks: false, "ignited", now));
            sent.AddRange(PlayerAilmentNow(PlayerAilmentPoe2.Ignite, now));
        }
        if (physical + chaos > 0 && !PlayerAilmentImmune(PlayerAilmentPoe2.Poison, now) && Rolled(PoisonChance(hit)))
        {
            sent.AddRange(AddPlayerDot("poison", PoisonBase(physical + chaos, now) * Poe2AilmentConstants.PoisonPercentPerMinute / 6000.0,
                Poe2AilmentConstants.PoisonSeconds, stacks: true, "poison", now));
            sent.AddRange(PlayerAilmentNow(PlayerAilmentPoe2.Poison, now));
        }
        if (physical > 0 && !PlayerAilmentImmune(PlayerAilmentPoe2.Bleed, now) && Rolled(BleedChance(hit)))
        {
            sent.AddRange(AddPlayerDot("bleeding", DotBase(Poe2DamageType.Physical, physical, now) * Poe2AilmentConstants.BleedingPercentPerMinute / 6000.0,
                Poe2AilmentConstants.BleedingSeconds, stacks: false, "bleeding", now));
            sent.AddRange(PlayerAilmentNow(PlayerAilmentPoe2.Bleed, now));
        }
        foreach (var m in sent) yield return m;
    }

    // A damaging ailment's base from the hit's part of a type: the part that landed, or under the combat rules (wave
    // 104) the part before mitigation with the type's resistance on the damage over time (none on a bleed).
    private double DotBase(Poe2DamageType type, int landed, double now) =>
        !CombatRules ? landed : DotTaken(type, _playerHitRaw.Where(p => p.Type == type).Sum(p => p.Amount), now);

    // Poison: the physical and chaos before mitigation, as chaos damage over time (chaos resistance).
    private double PoisonBase(int landed, double now) =>
        !CombatRules ? landed : DotTaken(Poe2DamageType.Chaos,
            _playerHitRaw.Where(p => p.Type is Poe2DamageType.Physical or Poe2DamageType.Chaos).Sum(p => p.Amount), now);

    /// <summary>A hit's chance (0–1) to poison: always with global_poison_on_hit, else base_chance_to_poison_on_hit_%.</summary>
    public static double PoisonChance(Poe2HitTypes.Hit hit) =>
        hit.Has("global_poison_on_hit") || hit.Has("base_poison_on_hit") ? 1
            : Math.Clamp((hit.Stat("base_chance_to_poison_on_hit_%") + hit.Stat("poison_on_hit_%")) / 100.0, 0, 1);

    /// <summary>A hit's chance (0–1) to bleed: always with attacks_inflict_bleeding_on_hit, else its chance stats.</summary>
    public static double BleedChance(Poe2HitTypes.Hit hit) =>
        hit.Has("attacks_inflict_bleeding_on_hit") || hit.Has("global_bleed_on_hit") ? 1
            : Math.Clamp((hit.Stat("bleed_on_hit_with_attacks_%") + hit.Stat("base_chance_to_inflict_bleeding_%")) / 100.0, 0, 1);

    private bool Rolled(double chance) => chance >= 1 || chance > 0 && AilmentRandom.NextDouble() < chance;

    // Frozen: the attack in progress is lost, the player stands, skill uses are dropped (PlayerStunBlocks) until it thaws.
    // A held skill's hold stays and goes on after the thaw, as after a heavy stun (InstanceSessionPoe2.Stun.cs).
    private IEnumerable<byte[]> FreezePlayer(double now)
    {
        _playerFrozenUntil = now + Poe2AilmentConstants.FreezeSecondsPlayer * SelfDuration(_persistentBonuses.FreezeSelf);
        InterruptAttack(now);
        HoldWalk(_playerFrozenUntil, now);
        foreach (var m in ApplyBuff(PlayerId, "frozen", _playerFrozenUntil - now, now)) yield return m;
        foreach (var m in PlayerAilmentNow(PlayerAilmentPoe2.Freeze, now)) yield return m;
    }

    // A damage over time on the player: an ignite or a bleed replaces a weaker one (the time refreshed), poison stacks.
    private IEnumerable<byte[]> AddPlayerDot(string kind, double perSecond, double seconds, bool stacks, string buff, double now)
    {
        if (perSecond <= 0) return [];
        if (_playerDots.Count == 0) (_playerDotFrom, _playerDotDue) = (now, 0);
        var old = stacks ? null : _playerDots.FirstOrDefault(d => d.Kind == kind && now < d.Until);
        var application = measure?.Emit("ailment_apply", now, null, PlayerId, new { kind, perSecond, seconds, stacks,
            prior = old?.Trace?.Id, prior_rate = old?.PerSecond });
        if (old is null) _playerDots.Add(new PlayerDot { Kind = kind, PerSecond = perSecond, Until = now + seconds, Trace = application });
        else
        {
            if (perSecond > old.PerSecond) old.Trace = application;
            (old.PerSecond, old.Until) = (Math.Max(old.PerSecond, perSecond), Math.Max(old.Until, now + seconds));
        }
        double until = _playerDots.Where(d => d.Kind == kind).Max(d => d.Until);
        int count = _playerDots.Count(d => d.Kind == kind && now < d.Until);
        return ApplyBuff(PlayerId, buff, until - now, now, stacks: stacks ? count : 1);
    }

    // Wave 95's hook: a charm's immunity has just started while the player has the ailment that set it off. The ailment
    // and its buff are taken off.
    partial void CleansePlayerAilment(PlayerAilmentPoe2 ailment, double now, List<byte[]> sent)
    {
        switch (ailment)
        {
            case PlayerAilmentPoe2.Freeze:
                _playerFrozenUntil = Math.Min(_playerFrozenUntil, now);
                if (!PlayerStunBlocks(now)) HoldWalk(now, now);   // thawed: the held direction walks on at once
                _playerFreezeBar.Value = 0;
                sent.AddRange(RemoveBuff(PlayerId, "frozen"));
                break;
            case PlayerAilmentPoe2.Chill: _playerChillUntil = now; sent.AddRange(RemoveBuff(PlayerId, "chilled")); break;
            case PlayerAilmentPoe2.Shock:
                _playerShockUntil = Math.Min(_playerShockUntil, now);
                sent.AddRange(RemoveBuff(PlayerId, "shocked"));
                break;
            case PlayerAilmentPoe2.Ignite: CureDot("ignite", "ignited"); break;
            case PlayerAilmentPoe2.Poison: CureDot("poison", "poison"); break;
            case PlayerAilmentPoe2.Bleed: CureDot("bleeding", "bleeding"); break;
        }

        void CureDot(string kind, string buff)
        {
            _playerDots.RemoveAll(d => d.Kind == kind);
            sent.AddRange(RemoveBuff(PlayerId, buff));
        }
    }

    // The damage over time on the player since the last tick (whole points, the rest carried); all of it ends at death.
    private IEnumerable<byte[]> PlayerAilmentTick(double now)
    {
        if (_playerDots.Count == 0) yield break;
        if (_playerLife <= 0) { _playerDots.Clear(); yield break; }
        if (now - _playerDotFrom < DotTickSeconds) yield break;
        double from = _playerDotFrom;
        _playerDotFrom = now;
        var contributors = measure is null ? null : new List<long>();
        foreach (var d in _playerDots)
        {
            double due = d.PerSecond * Math.Max(0, Math.Min(now, d.Until) - from);
            _playerDotDue += due;
            var component = measure?.Emit("ailment_tick", now, null, PlayerId, new { d.Kind, d.PerSecond, due, expires = now >= d.Until }, parent: d.Trace);
            if (component is not null) contributors!.Add(component.Id);
        }
        _playerDots.RemoveAll(d => now >= d.Until);
        int whole = (int)_playerDotDue;
        _playerDotDue -= whole;
        if (whole > 0)
        {
            using var aggregate = measure?.Enter(measure.Emit("dot_application", now, null, PlayerId, new { whole, contributors = contributors?.ToArray(), remainder = _playerDotDue }));
            foreach (var m in GroundDamagePlayer(whole, now)) yield return m;
        }
    }

    // A resurrection or a new area: the player's ailments are gone.
    private void ClearPlayerAilments()
    {
        _playerDots.Clear();
        _playerFreezeBar.Value = 0;
        _playerChillUntil = _playerFrozenUntil = _playerShockUntil = double.NegativeInfinity;
    }

    private double _playerChillUntil;

    private bool MatchingAilment(PlayerAilmentPoe2 ailment, double now) => ailment switch
    {
        PlayerAilmentPoe2.Shock => now < _playerShockUntil,
        PlayerAilmentPoe2.Freeze => now < _playerFrozenUntil,
        PlayerAilmentPoe2.Chill => now < _playerChillUntil,
        PlayerAilmentPoe2.Bleed => _playerDots.Any(d => d.Kind == "bleeding" && now < d.Until),
        PlayerAilmentPoe2.Poison => _playerDots.Any(d => d.Kind == "poison" && now < d.Until),
        PlayerAilmentPoe2.Ignite => _playerDots.Any(d => d.Kind == "ignite" && now < d.Until),
        _ => false,
    };

    private double MatchingEffect(SkillModifiers m, PlayerAilmentPoe2 ailment, double now) =>
        m.CommiserateMore != 0 && MatchingAilment(ailment, now) ? 1 + m.CommiserateMore / 100d : 1;

    private void Transfer(SkillModifiers m, PlayerAilmentPoe2 ailment, double now, List<byte[]> sent)
    {
        if (m.TransferAilment && MatchingAilment(ailment, now)) CleansePlayerAilment(ailment, now, sent);
    }
}
