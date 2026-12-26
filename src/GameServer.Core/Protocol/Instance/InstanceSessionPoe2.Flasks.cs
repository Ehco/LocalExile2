using GameServer.Core.Accounts;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The character's flasks (PORTING-POE2.md, wave 32): the flask bar's inventory, a use that spends charges and
/// recovers life or mana over the flask's time, the charges kills give back, and the mana pool the server keeps for it.</summary>
public sealed partial class InstanceSessionPoe2
{
    private readonly Poe2Inventory _flasks = new(InstanceFlasksPoe2.FlaskInventoryId,
        InstanceInventoriesPoe2.PlayerDefaults[InstanceFlasksPoe2.FlaskRow].Width, InstanceInventoriesPoe2.PlayerDefaults[InstanceFlasksPoe2.FlaskRow].Height);
    private readonly List<byte[]> _flaskChanges = [];
    private int _playerMana;

    // A recovery in progress: Amount into Pool over Seconds from Start, Applied so far.
    private sealed class Recovery(byte pool, int amount, double start, double seconds)
    {
        public byte Pool = pool;
        public int Amount = amount, Applied;
        public CombatMeasurementPoe2.Link? Trace;
        public double Start = start, Seconds = Math.Max(0.1, seconds);
    }

    private readonly List<Recovery> _recoveries = [];

    /// <summary>The flasks of the flask bar, as items (their charges in <see cref="Item.Charges"/>).</summary>
    public IReadOnlyList<Poe2Inventory.Entry> Flasks { get { lock (_lock) return [.. _flasks.Items]; } }

    /// <summary>The player's current mana (the server's: flasks refill it; skills do not spend it yet).</summary>
    public int PlayerMana { get { lock (_lock) return _playerMana; } }

    // The two flasks a new PoE2 character has (Lesser Life Flask, Lesser Mana Flask) for a character whose save holds no
    // flask (0xde on entering, after the inventory). Called after InitItems (the saved flasks) and InitExperience (the
    // mana maximum).
    private void InitFlasks(bool startingFlasks)
    {
        _playerMana = _maximumMana;
        if (!startingFlasks || _flasks.Items.Count > 0) return;
        foreach (var (id, x) in new[] { (Poe2Items.LesserLifeFlask, (byte)0), (Poe2Items.LesserManaFlask, (byte)1) })
            if (_itemTypes.GetValueOrDefault(id) is { Flask: not null } type
                && _flasks.Restore(Poe2Items.CreateFlask(type), type.Width, type.Height, x, 0) is { } change)
                _flaskChanges.Add(change);
    }

    private IEnumerable<byte[]> FlaskMessages() => _flaskChanges;

    /// <summary>Mana regenerates this share of the maximum per second: Character.ot
    /// character_inherent_mana_regeneration_rate_per_minute_% 240 (wave 104).</summary>
    public const double ManaRegenPerSecond = World.Poe2CombatRules.ManaRegenerationPerSecond;

    private double _manaRegenFrom, _manaFraction;

    // A gem skill's mana cost (gems.json "mana", the level's CostAmounts) off the player's mana: false, and no use, when
    // there is not enough; the new mana (0x1cf on the mana pool) when there was a cost.
    private bool SpendMana(uint skillId, out byte[][] sent) => SpendMana(skillId, GemCombat(skillId)?.Mana ?? 0, out sent);

    private bool SpendMana(uint skillId, int cost, out byte[][] sent)
    {
        sent = [];
        _fullManaUse = null;
        if (cost <= 0) return true;
        var mods = _supports.Count > 0 ? GemModifiers(skillId) : null;
        if (mods is { EmpoweredDiscount: not 0 } && _empowered > 0 && mods.SkillTypes.Contains("Attack"))
            cost = (int)Math.Round(cost * Math.Max(0, 1 + mods.EmpoweredDiscount / 100d), MidpointRounding.AwayFromZero);
        var (mana, life) = mods?.Payment(cost) ?? (cost, 0);
        if (mana > 0 && mods?.FreeManaWhenSurrounded == true
            && Surrounded(Walk.Cell(observationTime), CombatStatsLocked(observationTime), observationTime)) mana = 0;
        // Derange adds a cost based on the mana still due, after cost transfers and waivers.
        int shield = (int)Math.Round(mana * (Math.Max(0, mods?.AdditionalShieldCost ?? 0) / 100.0), MidpointRounding.AwayFromZero);
        if (mana > 0 && GemOf(skillId) is { } g && g.Gem.Is("Spell") && Mystic(observationTime))
        {
            shield += mana;
            mana = 0;
        }
        if (mana > _playerMana && observationTime < _atmosphereUntil && GemOf(skillId) is { } spell && spell.Gem.Is("Spell"))
            mana = 0;
        if (_playerMana < mana || _playerEnergyShield < shield || (life > 0 && _playerLife <= life)) return false;
        if (shield > 0)
        {
            _playerEnergyShield -= shield;
            measure?.Emit("pool", observationTime, PlayerId, PlayerId, new { pool = "es", cause = "cost", before = _playerEnergyShield + shield,
                after = _playerEnergyShield, maximum = _maximumEnergyShield, cost = shield }, skillId);
            sent = [InstanceCombatPoe2.LifeUpdate(PlayerId, _playerEnergyShield, InstanceCombatPoe2.EnergyShieldPool)];
        }
        if (mana > 0)
        {
            if (mods?.ManaBurst == true && _playerMana == _maximumMana) _fullManaUse = skillId;
            _playerMana -= mana;
            CheckLowMana(_playerMana + mana, observationTime);
            if (mods is { ArcaneMs: > 0, ArcaneThreshold: > 0 })
            {
                _surgePaid += mana;
                if (100L * _surgePaid >= (long)_maximumMana * mods.ArcaneThreshold)
                {
                    _surgePaid = 0;
                    _surgeUntil = observationTime + mods.ArcaneMs / 1000d;
                }
            }
            measure?.Emit("pool", observationTime, PlayerId, PlayerId, new { pool = "mana", cause = "cost", before = _playerMana + mana,
                after = _playerMana, maximum = _maximumMana, cost = mana }, skillId);
            sent = [.. sent, InstanceCombatPoe2.LifeUpdate(PlayerId, _playerMana, InstanceCombatPoe2.ManaPool)];
        }
        if (life > 0)
        {
            _playerLife -= life;
            measure?.Emit("pool", observationTime, PlayerId, PlayerId, new { pool = "life", cause = "cost", before = _playerLife + life,
                after = _playerLife, maximum = _maximumLife, cost = life }, skillId);
            sent = [.. sent, InstanceCombatPoe2.LifeUpdate(PlayerId, _playerLife)];
        }
        return true;
    }

    // The mana's regeneration since the last tick, in whole points.
    private IEnumerable<byte[]> ManaTick(double now)
    {
        // Game_POE2_TOWN_REFILL=1 only: in a town the pools and the flasks are kept full (waves 87 and earlier). The client
        // data names the well, not the town, as what does that: ClientStrings 7528 TutorialHealingWellDescription "Wells are
        // used to replenish your Life, Mana, and refill your equipped Flasks", 888 / 889 (the flask's and the charm's
        // description) "Refill at Wells or by killing monsters". So by default the camp's well does it
        // (InstanceSessionPoe2.Wells.cs).
        if (TownRefill && _area is { Town: true } && _playerLife > 0)
        {
            if (_playerLife < _maximumLife) { _playerLife = _maximumLife; yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerLife); }
            if (_playerMana < _maximumMana) { _playerMana = _maximumMana; yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerMana, InstanceCombatPoe2.ManaPool); }
            if (_playerEnergyShield < _maximumEnergyShield)
            {
                _playerEnergyShield = _maximumEnergyShield;
                yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerEnergyShield, InstanceCombatPoe2.EnergyShieldPool);
            }
            // And the flasks' charges (wave 87).
            foreach (var change in RefillFlaskCharges()) yield return change;
        }
        double elapsed = Math.Max(0, now - _manaRegenFrom);
        _manaRegenFrom = now;
        if (_playerLife <= 0 || _playerMana >= _maximumMana) { _manaFraction = 0; yield break; }
        _manaFraction += elapsed * _maximumMana * ManaRegenPerSecond * ManaRegenFactor(now);   // wave 104: mana_regeneration_rate_+%
        int gain = (int)_manaFraction;
        if (gain <= 0) yield break;
        _manaFraction -= gain;
        int before = _playerMana;
        _playerMana = Math.Min(_maximumMana, _playerMana + gain);
        measure?.Emit("pool", now, PlayerId, PlayerId, new { pool = "mana", cause = "regeneration", before, after = _playerMana, maximum = _maximumMana, gain });
        yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerMana, InstanceCombatPoe2.ManaPool);
    }

    // C→S 0x70: the flask spends a use's charges (0xde with the flask again) and its recovery starts; a flask without
    // the charges, a dead player or an unknown item change nothing.
    private IReadOnlyList<byte[]> UseFlask(InstanceFlasksPoe2.UseFlask use, double now)
    {
        if (use.InventoryId != _flasks.InventoryId || _flasks.Find(use.ItemId) is not { } entry || _playerLife <= 0) return [];
        if (_itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is not { Flask: { } flask } type) return [];
        // Wave 95: with the flask's mods and the player's stats (InstanceSessionPoe2.FlaskRules.cs).
        return UseFlaskWithRules(entry, type, flask, now);
    }

    // The recoveries' due amounts since the last tick go into the pools (capped at the maximums): a life update (0x1cf)
    // per pool that moved.
    private IEnumerable<byte[]> FlaskTick(double now)
    {
        // Wave 95: charge generation, the death and stun watch (charges, charms).
        foreach (var m in FlaskRulesTick(now)) yield return m;
        if (_recoveries.Count == 0) yield break;
        bool life = false, mana = false;
        foreach (var r in _recoveries)
        {
            int due = (int)Math.Min(r.Amount, Math.Max(0, r.Amount * (now - r.Start) / r.Seconds));
            int give = due - r.Applied;
            if (give <= 0) continue;
            r.Applied = due;
            int before = r.Pool == InstanceCombatPoe2.LifePool ? _playerLife : _playerMana;
            if (r.Pool == InstanceCombatPoe2.LifePool && _playerLife > 0 && _playerLife < _maximumLife)
                (_playerLife, life) = (Math.Min(_maximumLife, _playerLife + give), true);
            else if (r.Pool == InstanceCombatPoe2.ManaPool && _playerMana < _maximumMana)
                (_playerMana, mana) = (Math.Min(_maximumMana, _playerMana + give), true);
            bool isLife = r.Pool == InstanceCombatPoe2.LifePool;
            int after = isLife ? _playerLife : _playerMana;
            measure?.Emit("pool", now, PlayerId, PlayerId, new { pool = isLife ? "life" : "mana", cause = "flask", before, after,
                maximum = isLife ? _maximumLife : _maximumMana, due = give, cap_loss = isLife && _playerLife <= 0 ? (int?)null : give - (after - before) }, parent: r.Trace);
        }
        _recoveries.RemoveAll(r => r.Applied >= r.Amount || _playerLife <= 0);
        EndFullRecoveries();   // wave 95: at full life (mana) the flask's effect ends
        if (life) yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerLife);
        if (mana) yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerMana, InstanceCombatPoe2.ManaPool);
    }

    // Resurrecting refills the flasks and the mana, as a town visit does.
    private IEnumerable<byte[]> RefillFlasks()
    {
        _playerMana = _maximumMana;
        _recoveries.Clear();
        return RefillFlaskCharges();
    }

    // Every flask not full back to its most charges (0xde per flask refilled).
    private IEnumerable<byte[]> RefillFlaskCharges()
    {
        foreach (var entry in _flasks.Items.ToList())
        {
            if (_itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is not { Flask: { } flask } type) continue;
            int max = FlaskMaxCharges(entry, type, flask);   // with its mods (wave 95)
            if (entry.Item.Charges >= max) continue;
            if (_flasks.Replace(entry.Id, entry.Item with { Charges = max }) is { } change) yield return change;
        }
    }

    /// <summary>The flask bar's first charm cell (Inventories row 11 "Flask1": the life flask at x 0, the mana flask at
    /// x 1, charms from x 2).</summary>
    public const int FirstCharmSlot = 2;

    // ---- The flask bar as a move target (wave 92) --------------------------------------------------------------------

    // The flask bar as an inventory the player moves items into and out of.
    private Poe2Inventory? FlaskBarOf(uint id) => id == _flasks.InventoryId ? _flasks : null;

    /// <summary>The charm cells the worn items open (local_charm_slots on the belt, num_charm_slots), at most three; a
    /// worn belt opens one at least (ours: not every belt base has the implicit).</summary>
    private int CharmSlots()
    {
        int slots = 0;
        bool belt = false;
        foreach (byte row in ActiveRows)
            foreach (var worn in Equipment[row].Items)
                if (_itemTypesByHash.GetValueOrDefault(worn.Item.TypeHash) is { } t)
                {
                    belt |= t.ClassName == "Belt";
                    var stats = Poe2ItemProperties.Stats(worn.Item, t, _modTable, Poe2Uniques.Current, _itemTypesByHash).ToList();
                    if (stats.Count == 0)
                        stats = [.. (t.Implicits ?? []).SelectMany(m => m.Stats.Select(s => (s.Id, s.Max)))];
                    slots += stats.Where(s => s.Id is "local_charm_slots" or "num_charm_slots").Sum(s => s.Value);
                }
        return Math.Clamp(Math.Max(slots, belt ? 1 : 0), 0, 3);
    }

    // What the flask bar takes at a cell: a life flask at x 0, a mana flask at x 1, a charm at the open charm cells; row 0.
    private bool FlaskBarAccepts(Poe2Items.ItemType? type, uint x, uint y)
    {
        if (type?.Flask is not { } f || y != 0) return false;
        return f.Type switch
        {
            1 => x == 0,
            2 => x == 1,
            Poe2Items.CharmFlaskType => x >= FirstCharmSlot && x < FirstCharmSlot + CharmSlots(),
            _ => false,
        };
    }
}
