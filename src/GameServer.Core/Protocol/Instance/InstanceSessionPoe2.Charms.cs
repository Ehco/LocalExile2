using GameServer.Core.Accounts;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Charms (PORTING-POE2.md, wave 92). The client has no use message for a charm: it fires by itself when its condition
/// happens, its condition being its implicit (BaseItemTypes Implicit_Mods: CharmImplicitUseOnFreeze1
/// <c>local_flask_use_on_affected_by_freeze</c>, …). A charm in the flask bar (Inventories row 11 "Flask1": the life flask
/// at x 0, the mana flask at x 1, charms from x 2) with a use's charges (ComponentCharges, its mods) and no effect running
/// spends them (0xde with the charm again) and puts its buff on the player (Flasks UtilityBuff, e.g.
/// <c>utility_charm_freeze_immunity</c>) for its duration (Flasks RecoveryTime, × local_charm_duration_+% and quality).
/// An immunity charm also takes the ailment that fired it off; a resistance charm's value (UtilityFlaskBuffs, 25 % for
/// the Ruby Charm) is taken off that type of the hits while it runs. Charges come back per kill as the flasks' do.
/// Conditions met here: frozen, ignited, shocked, poisoned, bleeding (Game_POE2_PLAYER_AILMENTS), stunned
/// (Game_POE2_STUN), fire / cold / lightning / chaos damage taken (Game_POE2_PLAYER_AILMENTS), a rare or unique kill;
/// not slowed or cursed (no monster slows or curses the player yet).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>What fires a charm.</summary>
    public enum CharmTrigger
    {
        None, Frozen, Ignited, Shocked, Poisoned, Bleeding, Stunned, Slowed, Cursed,
        FireDamage, ColdDamage, LightningDamage, ChaosDamage, RareKill,
    }

    /// <summary>The charm's condition from its stat (an implicit or a mod), or <see cref="CharmTrigger.None"/>.</summary>
    public static CharmTrigger CharmTriggerOf(string stat) => stat switch
    {
        "local_flask_use_on_affected_by_freeze" => CharmTrigger.Frozen,
        "local_flask_use_on_affected_by_ignite" => CharmTrigger.Ignited,
        "local_flask_use_on_affected_by_shock" => CharmTrigger.Shocked,
        "local_flask_use_on_affected_by_poison" => CharmTrigger.Poisoned,
        "local_flask_use_on_affected_by_bleed" => CharmTrigger.Bleeding,
        "local_flask_use_on_stunned" => CharmTrigger.Stunned,
        "local_flask_use_on_affected_by_slow" => CharmTrigger.Slowed,
        "local_charm_trigger_when_cursed" => CharmTrigger.Cursed,
        "local_flask_use_on_fire_damage_taken" => CharmTrigger.FireDamage,
        "local_flask_use_on_cold_damage_taken" => CharmTrigger.ColdDamage,
        "local_flask_use_on_lightning_damage_taken" => CharmTrigger.LightningDamage,
        "local_flask_use_on_chaos_damage_taken" => CharmTrigger.ChaosDamage,
        "local_flask_use_on_killing_rare_or_unique_enemy" => CharmTrigger.RareKill,
        _ => CharmTrigger.None,
    };

    /// <summary>The immunity buff a condition's charm gives (BuffDefinitions), or null.</summary>
    public static string? CharmImmunityBuff(CharmTrigger trigger) => trigger switch
    {
        CharmTrigger.Frozen => "utility_charm_freeze_immunity",
        CharmTrigger.Ignited => "utility_charm_ignite_immunity",
        CharmTrigger.Shocked => "utility_charm_shock_immunity",
        CharmTrigger.Poisoned => "utility_charm_poison_immunity",
        CharmTrigger.Bleeding => "utility_charm_bleeding_immunity",
        CharmTrigger.Stunned => "utility_charm_stun_immunity",
        CharmTrigger.Slowed => "utility_charm_slow_immunity",
        CharmTrigger.Cursed => "utility_charm_curse_immunity",
        _ => null,
    };

    private static readonly Dictionary<Poe2DamageType, string> ResistanceBuffs = new()
    {
        [Poe2DamageType.Fire] = "utility_charm_fire_resistance",
        [Poe2DamageType.Cold] = "utility_charm_cold_resistance",
        [Poe2DamageType.Lightning] = "utility_charm_lightning_resistance",
        [Poe2DamageType.Chaos] = "utility_charm_chaos_resistance",
    };

    // The resistance an active charm gives against a type (percent), by its buff.
    private readonly Dictionary<string, int> _charmResistance = [];

    /// <summary>The flask bar's first charm cell.</summary>
    public const int FirstCharmSlot = 2;

    /// <summary>Whether the player is immune to the condition by a charm now.</summary>
    private bool CharmImmune(CharmTrigger trigger, double now) =>
        CharmImmunityBuff(trigger) is { } buff && HasBuff(PlayerId, buff, now);

    // The resistance a running charm gives against a type (percent).
    private int CharmResistance(Poe2DamageType type, double now) =>
        ResistanceBuffs.TryGetValue(type, out var buff) && HasBuff(PlayerId, buff, now) ? _charmResistance.GetValueOrDefault(buff) : 0;

    /// <summary>The conditions a charm in the flask bar answers (its item's stats, else its type's implicits).</summary>
    private IEnumerable<CharmTrigger> TriggersOf(Item item, Poe2Items.ItemType type)
    {
        var stats = Poe2ItemProperties.Stats(item, type, _modTable, Poe2Uniques.Current).Select(s => s.Id)
            .Concat((type.Implicits ?? []).SelectMany(m => m.Stats.Select(s => s.Id)));
        return stats.Select(CharmTriggerOf).Where(t => t != CharmTrigger.None).Distinct();
    }

    /// <summary>The charms of the flask bar that answer <paramref name="trigger"/> (tests).</summary>
    public IReadOnlyList<Poe2Inventory.Entry> CharmsFor(CharmTrigger trigger)
    {
        lock (_lock)
            return [.. _flasks.Items.Where(e => _itemTypesByHash.GetValueOrDefault(e.Item.TypeHash) is { Flask.Type: Poe2Items.CharmFlaskType } t
                && TriggersOf(e.Item, t).Contains(trigger))];
    }

    // The condition happened: each charm that answers it, has a use's charges and whose effect is not running fires.
    private IEnumerable<byte[]> TriggerCharms(CharmTrigger trigger, double now)
    {
        if (_playerLife <= 0) yield break;
        foreach (var entry in _flasks.Items.ToList())
        {
            if (_itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is not { Flask: { Type: Poe2Items.CharmFlaskType } flask } type) continue;
            if (!TriggersOf(entry.Item, type).Contains(trigger)) continue;
            var stats = Poe2ItemProperties.Flask(entry.Item, type, _modTable, Poe2Uniques.Current);
            int perUse = stats?.PerUse ?? flask.PerCharge;
            if (entry.Item.Charges < perUse) continue;
            var buffs = flask.Buffs ?? [];
            if (buffs.Any(b => HasBuff(PlayerId, b.Id, now))) continue;
            if (_flasks.Replace(entry.Id, entry.Item with { Charges = entry.Item.Charges - perUse }) is not { } change) continue;
            yield return change;
            double seconds = Math.Max(0.1, (stats?.CharmTenths is > 0 ? stats.CharmTenths : flask.RecoveryTenths) / 10.0);
            foreach (var b in buffs)
            {
                if (b.Values.Length > 0) _charmResistance[b.Id] = b.Values[0];
                foreach (var m in ApplyBuff(PlayerId, b.Id, seconds, now, values: b.Values)) yield return m;
            }
            // An immunity charm cures what fired it.
            if (CharmImmunityBuff(trigger) is { } immunity && buffs.Any(b => b.Id == immunity))
                foreach (var m in CurePlayer(trigger, now)) yield return m;
        }
    }

    // A kill: a rare or unique monster fires the Golden Charm.
    private IEnumerable<byte[]> KillCharms(int i, double now) =>
        PlayerAilments && i < _monsters.Count && _monsters[i].Object.Rarity is MonsterRarity.Rare or MonsterRarity.Unique
            ? TriggerCharms(CharmTrigger.RareKill, now) : [];

    // ---- The flask bar ----------------------------------------------------------------------------------------------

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
                    var stats = Poe2ItemProperties.Stats(worn.Item, t, _modTable, Poe2Uniques.Current).ToList();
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
