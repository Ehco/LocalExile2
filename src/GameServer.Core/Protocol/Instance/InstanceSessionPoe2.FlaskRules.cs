using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The flasks and charms to PoE2's rules (PORTING-POE2.md, wave 95; the arithmetic is <see cref="Poe2FlaskRules"/>):
/// <list type="bullet">
/// <item>A use with the flask's mods and the player's stats: the charges it takes (a chance to take none), the instant
/// share at once, the rest over its time, the life or mana a "costs" prefix takes. A life flask's recovery ends at full
/// life (a mana flask's at full mana) unless a stat keeps it. A charm is not used by hand.</item>
/// <item>Kills fill the flasks and charms by the monster's Power and rarity, with the "charges gained" modifiers and the
/// killing skill's supports; a flask's "chance to gain a charge on kill"; the per-minute generation. The fractions are
/// kept per flask bar cell.</item>
/// <item>Charms trigger on their condition (<see cref="OnPlayerAilment"/>, <see cref="OnPlayerDamageTaken"/>, a stun, a
/// rare or unique kill) while they have the charges and their effect is not on: the charges go (0xde), the charm's buff
/// (BuffDefinitions <c>utility_charm_*</c>, 0x1eb) for its duration, its immunity, its on-use mods. Behind
/// <see cref="CharmTriggers"/> (env Game_POE2_CHARMS=1), off by default: no charm buff has been seen live.</item>
/// </list>
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether charms trigger (env Game_POE2_CHARMS=1); the default of each session's <see cref="CharmTriggers"/>.
    /// Off by default: a charm's 0x1eb buff has not been tried live.</summary>
    public static bool CharmTriggersDefault { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_CHARMS") == "1";

    /// <summary>This session's switch (<see cref="CharmTriggersDefault"/>).</summary>
    public bool CharmTriggers { get; set; } = CharmTriggersDefault;

    /// <summary>Whether a life or mana flask's use shows its BuffDefinitions <c>flask_effect_life</c> /
    /// <c>flask_effect_mana</c> buff (the flask's recovery per minute in its value), as PoE1's server does (env
    /// Game_POE2_FLASK_BUFF=1). Off by default: not tried live.</summary>
    public static bool FlaskEffectBuffDefault { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_FLASK_BUFF") == "1";

    public bool FlaskEffectBuff { get; set; } = FlaskEffectBuffDefault;

    // The charges' fractions (kills give half charges) and the active charms' ends, by flask bar cell: a change of charges
    // gives the item a new id (Poe2Inventory.Replace).
    private readonly Dictionary<(byte X, byte Y), double> _flaskChargeFraction = [];
    private readonly Dictionary<(byte X, byte Y), double> _charmActiveUntil = [];
    private readonly Dictionary<PlayerAilmentPoe2, double> _ailmentImmuneUntil = [];
    private double _flaskGenerationFrom = double.NaN;
    // The resistance a running resistance charm gives (percent, its UtilityFlaskBuffs value: 25 for the Ruby Charm), by
    // its buff (wave 92).
    private readonly Dictionary<string, int> _charmResistance = [];

    private static readonly Dictionary<Poe2DamageType, string> ResistanceCharmBuffs = new()
    {
        [Poe2DamageType.Fire] = "utility_charm_fire_resistance",
        [Poe2DamageType.Cold] = "utility_charm_cold_resistance",
        [Poe2DamageType.Lightning] = "utility_charm_lightning_resistance",
        [Poe2DamageType.Chaos] = "utility_charm_chaos_resistance",
    };

    /// <summary>How often the per-minute charge generation is added (seconds; ours).</summary>
    public const double GenerationStepSeconds = 1;

    /// <summary>A flask's or charm's own stats by Stats Id: its mods' (implicit and explicit, a unique's) and, for an item
    /// made without its implicit, the base's implicit at its lowest value.</summary>
    private Dictionary<string, int> LocalFlaskStats(Item item, Poe2Items.ItemType type)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var (id, v) in Poe2ItemProperties.Stats(item, type, _modTable, Poe2Uniques.Current)) d[id] = d.GetValueOrDefault(id) + v;
        if (!item.Mods.Any(m => m.Section == ModSection.Implicit))
            foreach (var implicitMod in type.Implicits ?? [])
                foreach (var s in implicitMod.Stats) d[s.Id] = d.GetValueOrDefault(s.Id) + s.Min;
        return d;
    }

    private bool PlayerOnLowLife => _playerLife <= _maximumLife * LowLifeFraction;
    private bool PlayerOnLowMana => _playerMana <= _maximumMana * LowLifeFraction;

    // C→S 0x70 / 0x8c: the flask's use with its mods and the player's stats.
    private IReadOnlyList<byte[]> UseFlaskWithRules(Poe2Inventory.Entry entry, Poe2Items.ItemType type, Poe2Items.FlaskValues flask, double now)
    {
        if (Poe2FlaskRules.KindOf(flask) == Poe2FlaskRules.Kind.Charm) return [];   // charms trigger on their own
        var stats = PlayerStatBag();
        if (_persistentBonuses.LifeFlasks != 0)
            stats["flask_life_to_recover_+%"] = stats.GetValueOrDefault("flask_life_to_recover_+%") + _persistentBonuses.LifeFlasks;
        var use = Poe2FlaskRules.UseOf(flask, entry.Item.Quality, LocalFlaskStats(entry.Item, type), stats, PlayerOnLowLife, PlayerOnLowMana);
        if (entry.Item.Charges < use.PerUse) return [];
        bool kept = Roll(stats.GetValueOrDefault("flasks_%_chance_to_not_consume_charges"));
        // The charges go (or stay, on the chance): the flask goes out again either way, which the client waits for.
        if (_flasks.Replace(entry.Id, entry.Item with { Charges = entry.Item.Charges - (kept ? 0 : use.PerUse) }) is not { } change) return [];
        using var source = measure?.Enter(measure.Emit("flask", now, PlayerId, PlayerId, new { item = type.Id, item_id = entry.Id,
            charges_before = entry.Item.Charges, spent = kept ? 0 : use.PerUse, life = use.Life, mana = use.Mana,
            instant = use.Instant, duration = use.Seconds }, action: true));
        var sent = new List<byte[]> { change };
        foreach (var (pool, amount) in new[] { (InstanceCombatPoe2.LifePool, use.Life), (InstanceCombatPoe2.ManaPool, use.Mana) })
        {
            if (amount <= 0) continue;
            double instant = amount * use.Instant, rest = amount - instant;
            if (instant > 0) sent.AddRange(RecoverPlayer(pool, instant));
            int over = (int)Math.Round(rest, MidpointRounding.AwayFromZero);
            if (over > 0) _recoveries.Add(new(pool, over, now, use.Seconds) { Trace = measure?.Current });
            if (FlaskEffectBuff && over > 0)
                sent.AddRange(ApplyBuff(PlayerId, pool == InstanceCombatPoe2.LifePool ? "flask_effect_life" : "flask_effect_mana", use.Seconds, now,
                    values: [(int)Math.Round(over * 60 / Math.Max(0.1, use.Seconds))]));
        }
        // The "costs" prefixes: mana for a life flask (Impairing … Sapping), life for a mana flask (Aged … Caustic).
        if (use.ManaCost >= 1 && _playerMana > 0)
        {
            _playerMana = Math.Max(0, _playerMana - (int)use.ManaCost);
            sent.Add(InstanceCombatPoe2.LifeUpdate(PlayerId, _playerMana, InstanceCombatPoe2.ManaPool));
        }
        if (use.LifeCost >= 1)
        {
            _playerLife = Math.Max(1, _playerLife - (int)use.LifeCost);
            sent.Add(InstanceCombatPoe2.LifeUpdate(PlayerId, _playerLife));
        }
        return sent;
    }

    // The most charges the flask in a cell holds, with its mods.
    private int FlaskMaxCharges(Poe2Inventory.Entry entry, Poe2Items.ItemType type, Poe2Items.FlaskValues flask) =>
        Poe2FlaskRules.UseOf(flask, entry.Item.Quality, LocalFlaskStats(entry.Item, type), null).MaxCharges;

    // Adds `amountOf(kind, local)` charges to every flask and charm (fractions kept by cell): 0xde per item that gained a
    // whole charge.
    private List<byte[]> AddFlaskCharges(Func<Poe2FlaskRules.Kind, Dictionary<string, int>, double> amountOf)
    {
        var sent = new List<byte[]>();
        foreach (var entry in _flasks.Items.ToList())
        {
            if (_itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is not { Flask: { } flask } type) continue;
            var cell = (entry.X, entry.Y);
            var local = LocalFlaskStats(entry.Item, type);
            int max = Poe2FlaskRules.UseOf(flask, entry.Item.Quality, local, null).MaxCharges;
            if (entry.Item.Charges >= max) { _flaskChargeFraction.Remove(cell); continue; }
            double total = _flaskChargeFraction.GetValueOrDefault(cell) + amountOf(Poe2FlaskRules.KindOf(flask), local);
            int whole = (int)Math.Floor(total + 1e-9);
            _flaskChargeFraction[cell] = Math.Max(0, total - whole);
            if (whole <= 0) continue;
            int charges = Math.Min(max, entry.Item.Charges + whole);
            if (charges >= max) _flaskChargeFraction.Remove(cell);
            if (_flasks.Replace(entry.Id, entry.Item with { Charges = charges }) is { } change) sent.Add(change);
        }
        return sent;
    }

    // A kill's charges for the flasks and charms: the monster's (Poe2FlaskRules) times the gain modifiers, and a flask's
    // own chance of one more.
    private List<byte[]> FlaskChargesOnKill(MonsterRarity rarity, Dictionary<string, int> stats, Dictionary<string, int> killingSkill) =>
        AddFlaskCharges((kind, local) =>
            (kind == Poe2FlaskRules.Kind.Charm ? Poe2FlaskRules.CharmChargesOnKill(rarity) : Poe2FlaskRules.FlaskChargesOnKill(rarity))
                * Poe2FlaskRules.ChargeGainFactor(kind, local, stats, killingSkill)
            + (Roll(local.GetValueOrDefault("local_%_chance_to_gain_flask_charge_on_kill")) ? 1 : 0));

    // Each tick (from FlaskTick): the per-minute generation, the death and stun watch (ChargeSources.cs).
    private IEnumerable<byte[]> FlaskRulesTick(double now)
    {
        foreach (var m in ChargeSourcesTick(now)) yield return m;
        // Generation is worked out once a second (the stats are read then).
        if (double.IsNaN(_flaskGenerationFrom) || _pausedAt is not null || _playerLife <= 0) { _flaskGenerationFrom = now; yield break; }
        double from = _flaskGenerationFrom;
        if (now - from < GenerationStepSeconds) yield break;
        _flaskGenerationFrom = now;
        double minutes = (now - from) / 60;
        Dictionary<string, int>? stats = null;
        bool any = false;
        foreach (var entry in _flasks.Items)
            if (_itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is { Flask: { } f } t)
            {
                stats ??= PlayerStatBag();
                if (Poe2FlaskRules.ChargesPerMinute(Poe2FlaskRules.KindOf(f), LocalFlaskStats(entry.Item, t), stats) > 0) { any = true; break; }
            }
        if (!any) yield break;
        foreach (var m in AddFlaskCharges((kind, local) =>
            Poe2FlaskRules.ChargesPerMinute(kind, local, stats) * minutes * Poe2FlaskRules.ChargeGainFactor(kind, local, stats)))
            yield return m;
    }

    // A life recovery ends at full life and a mana one at full mana (PoE2: "Life Flask Effects are not removed when
    // Unreserved Life is Filled" is a unique's), unless the player's stats keep it.
    private void EndFullRecoveries()
    {
        bool lifeFull = _playerLife >= _maximumLife, manaFull = _playerMana >= _maximumMana;
        if (!lifeFull && !manaFull) return;
        if (!_recoveries.Any(r => r.Pool == InstanceCombatPoe2.LifePool ? lifeFull : manaFull)) return;
        var stats = PlayerStatBag();
        bool keepLife = stats.GetValueOrDefault("life_flask_effects_are_not_removed_at_full_life") != 0;
        bool keepMana = stats.GetValueOrDefault("mana_flask_effects_are_not_removed_at_full_mana") != 0;
        _recoveries.RemoveAll(r =>
        {
            bool end = r.Pool == InstanceCombatPoe2.LifePool ? lifeFull && !keepLife : manaFull && !keepMana;
            if (end) measure?.Emit("flask_cap_end", observationTime, PlayerId, PlayerId, new { remaining = r.Amount - r.Applied, pool_id = r.Pool }, parent: r.Trace);
            return end;
        });
    }

    // ---- Charms ------------------------------------------------------------------------------------------------------

    /// <summary>Something befell the player (wave 92's ailments, a stun): the charms that answer it trigger. The messages
    /// to send (the charm's 0xde, its buff, what its mods recover); nothing with <see cref="CharmTriggers"/> off. Takes the
    /// session's lock.</summary>
    public IReadOnlyList<byte[]> OnPlayerAilment(PlayerAilmentPoe2 ailment, double now)
    {
        lock (_lock) return [.. PlayerAilmentNow(ailment, now)];
    }

    /// <summary>The player took <paramref name="amount"/> of <paramref name="type"/> damage from a hit: Ruby, Sapphire,
    /// Topaz and Amethyst Charms trigger on fire, cold, lightning and chaos. Takes the session's lock.</summary>
    public IReadOnlyList<byte[]> OnPlayerDamageTaken(DamageType type, int amount, double now)
    {
        lock (_lock)
        {
            if (amount <= 0) return [];
            var trigger = type switch
            {
                DamageType.Fire => Poe2FlaskRules.CharmTrigger.FireDamage,
                DamageType.Cold => Poe2FlaskRules.CharmTrigger.ColdDamage,
                DamageType.Lightning => Poe2FlaskRules.CharmTrigger.LightningDamage,
                DamageType.Chaos => Poe2FlaskRules.CharmTrigger.ChaosDamage,
                _ => Poe2FlaskRules.CharmTrigger.None,
            };
            return TriggerCharms(trigger, now, null);
        }
    }

    /// <summary>Whether a charm's effect keeps <paramref name="ailment"/> off the player at <paramref name="now"/> (for the
    /// ailments' code to ask before it applies one).</summary>
    public bool PlayerAilmentImmune(PlayerAilmentPoe2 ailment, double now)
    {
        lock (_lock)
        {
            bool immune = _ailmentImmuneUntil.TryGetValue(ailment, out double until) && now < until;
            if (immune) measure?.Emit("immunity", now, null, PlayerId, new { ailment = ailment.ToString(), until });
            return immune;
        }
    }

    /// <summary>A charm's immunity has just started while the player has <paramref name="ailment"/>: the ailments' code
    /// (wave 92, InstanceSessionPoe2.PlayerAilments.cs) takes it off and adds its messages to <paramref name="sent"/>.</summary>
    partial void CleansePlayerAilment(PlayerAilmentPoe2 ailment, double now, List<byte[]> sent);

    private IEnumerable<byte[]> PlayerAilmentNow(PlayerAilmentPoe2 ailment, double now) =>
        TriggerCharms(Poe2FlaskRules.TriggerOf(ailment), now, null, ailment);

    // Every charm in the flask bar whose trigger this is, with the charges and its effect not on, is used.
    private List<byte[]> TriggerCharms(Poe2FlaskRules.CharmTrigger trigger, double now, Dictionary<string, int>? stats,
        PlayerAilmentPoe2? ailment = null)
    {
        var sent = new List<byte[]>();
        if (!CharmTriggers || trigger == Poe2FlaskRules.CharmTrigger.None || _playerLife <= 0) return sent;
        foreach (var entry in _flasks.Items.ToList())
        {
            if (_itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is not { Flask: { } flask } type
                || Poe2FlaskRules.KindOf(flask) != Poe2FlaskRules.Kind.Charm) continue;
            var local = LocalFlaskStats(entry.Item, type);
            if (Poe2FlaskRules.TriggerOf(local) != trigger) continue;
            var cell = (entry.X, entry.Y);
            if (_charmActiveUntil.TryGetValue(cell, out double until) && now < until) continue;
            stats ??= PlayerStatBag();
            var use = Poe2FlaskRules.UseOf(flask, entry.Item.Quality, local, stats);
            bool free = stats.GetValueOrDefault("charms_use_no_charges") != 0;
            if (!free && entry.Item.Charges < use.PerUse) continue;
            bool kept = free || Roll(stats.GetValueOrDefault("charms_%_chance_to_not_consume_charges"));
            if (_flasks.Replace(entry.Id, entry.Item with { Charges = entry.Item.Charges - (kept ? 0 : use.PerUse) }) is { } change) sent.Add(change);
            _charmActiveUntil[cell] = now + use.CharmSeconds;
            foreach (var buff in flask.Buffs ?? [])
            {
                if (buff.Values.Length > 0) _charmResistance[buff.Id] = buff.Values[0];
                sent.AddRange(ApplyBuff(PlayerId, buff.Id, use.CharmSeconds, now, values: buff.Values.Length > 0 ? buff.Values : null));
                foreach (var immune in Poe2FlaskRules.ImmunitiesOf(buff.Id))
                {
                    _ailmentImmuneUntil[immune] = Math.Max(_ailmentImmuneUntil.GetValueOrDefault(immune), now + use.CharmSeconds);
                    if (ailment == immune) CleansePlayerAilment(immune, now, sent);
                }
            }
            sent.AddRange(CharmOnUse(local, stats, now));
        }
        return sent;
    }

    // A charm's on-use mods (Herbal … Evergreen life, Drizzling … Raindancer's mana, the uniques' charges) and the
    // player's recover_%_maximum_mana_on_charm_use.
    private List<byte[]> CharmOnUse(Dictionary<string, int> local, Dictionary<string, int> stats, double now)
    {
        var sent = new List<byte[]>();
        if (local.GetValueOrDefault("charm_recover_X_life_when_used") is int life and > 0) sent.AddRange(RecoverPlayer(InstanceCombatPoe2.LifePool, life));
        double mana = local.GetValueOrDefault("charm_recover_X_mana_when_used") + _maximumMana * stats.GetValueOrDefault("recover_%_maximum_mana_on_charm_use") / 100.0;
        if (mana > 0) sent.AddRange(RecoverPlayer(InstanceCombatPoe2.ManaPool, mana));
        if (local.GetValueOrDefault("charm_grants_power_charge_when_used") != 0) sent.AddRange(GainChargesWithStats(ChargeTypePoe2.Power, 1, now, stats));
        if (local.GetValueOrDefault("charm_grants_frenzy_charge_when_used") != 0) sent.AddRange(GainChargesWithStats(ChargeTypePoe2.Frenzy, 1, now, stats));
        return sent;
    }

    /// <summary>The resistance (percent) a running resistance charm gives against <paramref name="type"/> at
    /// <paramref name="now"/>; wave 92's typed monster hits take it off that part.</summary>
    private int CharmResistance(Poe2DamageType type, double now) =>
        ResistanceCharmBuffs.TryGetValue(type, out var buff) && HasBuff(PlayerId, buff, now) ? _charmResistance.GetValueOrDefault(buff) : 0;

    // Death ends the charms' effects (their buffs go with the death on the client).
    private void EndCharms()
    {
        _charmActiveUntil.Clear();
        _ailmentImmuneUntil.Clear();
    }

    /// <summary>Whether the charm in the flask bar cell (x, y) has its effect on at <paramref name="now"/>.</summary>
    public bool CharmActive(byte x, byte y, double now)
    {
        lock (_lock) return _charmActiveUntil.TryGetValue((x, y), out double until) && now < until;
    }
}
