using GameServer.Core.Accounts;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The character's equipment (PORTING-POE2.md, wave 40, written without a live test): the equipment inventories
/// (<see cref="Poe2Equipment"/>), what moving an item in or out of them changes (the model, the hands, the skills that
/// use the main hand, the defences on the character sheet), and the starting weapon, given only to a character whose save
/// holds no equipment and no item of its type. Attribute and level requirements are not checked.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    private Dictionary<byte, Poe2Inventory>? _equipment;
    private readonly List<byte[]> _equipmentChanges = [];
    private Poe2Items.ItemType? _startingWeapon;

    // A craft or a swap between two copies of the same base can change the attack's values.
    private (uint? Main, uint? Off, Poe2Items.WeaponValues? Weapon, bool Reflection, int SwordLevels, Item? InherentSkill) _handsWorn;

    private (uint? Main, uint? Off, Poe2Items.WeaponValues? Weapon, bool Reflection, int SwordLevels, Item? InherentSkill) EquippedHands()
    {
        var main = MainHand;
        int swordLevels = main?.Wieldable is 3 or 8 ? MainHandLocal("sword_skill_gem_level_+") : 0;
        return (main?.Hash, OffHand?.Hash, main?.Weapon, HasReflection, swordLevels, MainHandInventory.Items.FirstOrDefault()?.Item.InherentSkill);
    }

    // The Actor's three hand records as last sent (0x324): the hands in use, weapon set I's, weapon set II's.
    private ((byte, byte), (byte, byte), (byte, byte))? _recordsSent;
    private bool _usesExplicitStance;

    // The active weapon set (0 = I, 1 = II; wave 48), from the save; _onWeaponSet gets each new one to save.
    private byte _weaponSet;
    private Action<byte>? _onWeaponSet;

    /// <summary>The active weapon set: 0 (I) or 1 (II).</summary>
    public byte WeaponSet { get { lock (_lock) return _weaponSet; } }

    /// <summary>Whether an equipment change also sends the model's look (the Inventories update). On by default
    /// (Gateway: Game_POE2_EQUIP_LOOK=0 turns it off); the Buffer Underflow once blamed on it was the update going to the
    /// wrong component (InstanceEquipmentPoe2.InventoriesComponent, live 2026-11-29).</summary>
    public bool SendEquipmentLook { get; set; } = true;

    /// <summary>Whether the look update also carries the hands. The Gateway turns it on by default (Game_POE2_HAND_LOOK=0
    /// turns it off): live 2026-11-29 the hands draw and clear per slot once the component indexes were fixed; before,
    /// a hand record hid both hands. The property's own default (off) is for tests that build a session directly.</summary>
    public bool SendHandLooks { get; set; }

    // The rows' inventories; weapon set I's main hand is _weapon1.
    private Dictionary<byte, Poe2Inventory> Equipment => _equipment ??= Poe2Equipment.Rows.ToDictionary(row => row,
        row => row == Poe2Equipment.Weapon1Row ? _weapon1 : new Poe2Inventory(InstanceInventoriesPoe2.InventoryId(row),
            InstanceInventoriesPoe2.PlayerDefaults[row].Width, InstanceInventoriesPoe2.PlayerDefaults[row].Height));

    /// <summary>What is worn, by Inventories row (an empty list for an empty row).</summary>
    public IReadOnlyDictionary<byte, IReadOnlyList<Poe2Inventory.Entry>> Worn
    {
        get { lock (_lock) return Equipment.ToDictionary(e => e.Key, e => (IReadOnlyList<Poe2Inventory.Entry>)[.. e.Value.Items]); }
    }

    /// <summary>The player's Actor skills as the client has them now.</summary>
    public IReadOnlyList<GrantedSkillPoe2> PlayerSkills { get { lock (_lock) return _player.Skills ?? []; } }

    // The equipment row of an inventory id, or null.
    private byte? EquipmentRowOf(uint inventoryId) =>
        Equipment.FirstOrDefault(e => e.Value.InventoryId == inventoryId) is { Value: not null } found ? found.Key : null;

    private Poe2Inventory? EquipmentOf(uint inventoryId) => EquipmentRowOf(inventoryId) is byte row ? Equipment[row] : null;

    // The type of what a row holds, or null.
    private Poe2Items.ItemType? WornType(byte row) =>
        Equipment[row].Items.FirstOrDefault() is { } e ? _itemTypesByHash.GetValueOrDefault(e.Item.TypeHash) : null;

    // The active weapon set's hands: what the Actor's records, the skills and the stats use.
    // The main hand with its own weapon values (wave 70): the local mods' added damage, increased physical damage and
    // quality, attack speed, critical chance and reach (Poe2ItemProperties.Weapon) in place of the base's WeaponTypes, so
    // the sheet's main hand stats and every attack that uses the weapon take them. Preserve the damage types for
    // supports and skill tooltips, including when a socket swap changes the element but leaves the totals unchanged.
    private Poe2Items.ItemType? MainHand => EffectiveWeapon(Poe2Equipment.MainRow(_weaponSet));

    private Poe2Items.ItemType? EffectiveWeapon(byte row)
    {
        if (Equipment[row].Items.FirstOrDefault() is not { } worn || _itemTypesByHash.GetValueOrDefault(worn.Item.TypeHash) is not { } type)
            return null;
        if (type.Weapon is not { } v || Poe2ItemProperties.Weapon(worn.Item, type, _modTable, Poe2Uniques.Current, _itemTypesByHash) is not { } w) return type;
        w = ApplyWornAttackStats(w);
        return type with
        {
            Weapon = v with
            {
                MinimumDamage = w.TotalMinimum, MaximumDamage = w.TotalMaximum, AttackMs = w.AttackMs, Range = w.Range, Critical = w.Critical,
                DamageByType = w.TotalMinimum != w.PhysicalMinimum || w.TotalMaximum != w.PhysicalMaximum ? w : null,
            },
        };
    }
    // Global flat attack damage (rings, gloves, quivers) is added after each weapon's local
    // quality and damage rolls. Keep item tooltips unchanged. Refresh both hands on a set swap.
    private Dictionary<string, int>? _wornAttackStats;
    private Poe2ItemProperties.WeaponStats ApplyWornAttackStats(Poe2ItemProperties.WeaponStats w)
    {
        if (_wornAttackStats is null)
        {
            var stats = new Dictionary<string, int>();
            foreach (byte row in ActiveRows)
                if (Equipment[row].Items.FirstOrDefault() is { } worn && _itemTypesByHash.GetValueOrDefault(worn.Item.TypeHash) is { } type)
                    foreach (var (id, value) in Poe2ItemProperties.Stats(worn.Item, type, _modTable, Poe2Uniques.Current, _itemTypesByHash))
                        if (id.StartsWith("attack_", StringComparison.Ordinal))
                            stats[id] = stats.GetValueOrDefault(id) + value;
            _wornAttackStats = stats;
        }
        if (_wornAttackStats.Count == 0) return w;
        int Add(string stat) => _wornAttackStats.GetValueOrDefault(stat);
        int speed = Add("attack_speed_+%") + Add("attack_and_cast_speed_+%");
        return w with
        {
            PhysicalMinimum = w.PhysicalMinimum + Add("attack_minimum_added_physical_damage"),
            PhysicalMaximum = w.PhysicalMaximum + Add("attack_maximum_added_physical_damage"),
            FireMinimum = w.FireMinimum + Add("attack_minimum_added_fire_damage"),
            FireMaximum = w.FireMaximum + Add("attack_maximum_added_fire_damage"),
            ColdMinimum = w.ColdMinimum + Add("attack_minimum_added_cold_damage"),
            ColdMaximum = w.ColdMaximum + Add("attack_maximum_added_cold_damage"),
            LightningMinimum = w.LightningMinimum + Add("attack_minimum_added_lightning_damage"),
            LightningMaximum = w.LightningMaximum + Add("attack_maximum_added_lightning_damage"),
            ChaosMinimum = w.ChaosMinimum + Add("attack_minimum_added_chaos_damage"),
            ChaosMaximum = w.ChaosMaximum + Add("attack_maximum_added_chaos_damage"),
            AttackMs = speed == 0 ? w.AttackMs : Math.Max(1, (int)Math.Round(w.AttackMs * 100.0 / Math.Max(1, 100 + speed))),
        };
    }

    private Poe2Items.ItemType? OffHand => WornType(Poe2Equipment.OffRow(_weaponSet));

    // The off hand with its own weapon values (as MainHand): what a dual-wielded attack is timed with (its attack
    // speed), null for an empty off hand. A shield or a focus has no weapon values (Poe2StartingSkills.OffHandStats).
    private Poe2Items.ItemType? OffHandWeapon => EffectiveWeapon(Poe2Equipment.OffRow(_weaponSet));
    private Poe2Inventory MainHandInventory => Equipment[Poe2Equipment.MainRow(_weaponSet)];

    // The rows whose items count now: every equipment row but the inactive weapon set's.
    private IEnumerable<byte> ActiveRows =>
        Poe2Equipment.Rows.Where(row => Poe2Equipment.SetOf(row) is not byte set || set == _weaponSet);

    // A saved item back in its equipment row (0xde on entering); false when it does not belong there or the row is taken.
    private bool RestoreWorn(Item item, Poe2Items.ItemType type, uint inventoryId)
    {
        if (EquipmentRowOf(inventoryId) is not byte row || Equipment[row].Items.Count > 0 || !CanWear(type, row)) return false;
        if (Equipment[row].Restore(item, type.Width, type.Height, 0, 0) is not { } change) return false;
        _equipmentChanges.Add(change);
        return true;
    }

    // After the saved items (InitItems): the starting weapon goes to the main hand for a character whose save holds no
    // equipment and no item of the weapon's type (a new character, or a save from before equipment was kept); then, when
    // the equipment is not what the Gateway built the player for (its class's weapon in the main hand and nothing else),
    // the player's look, skills, stats and energy shield are made again for what is worn.
    // The skills were made again for the worn hands before the saved gems were there (InitGems makes theirs again).
    private bool _skillsRemade;

    private void InitEquipment(bool savedEquipment, IReadOnlySet<uint> savedTypes, byte weaponSet, Action<byte>? onWeaponSet)
    {
        _weaponSet = weaponSet < Poe2Equipment.WeaponSets ? weaponSet : (byte)0;
        _onWeaponSet = onWeaponSet;
        _player = _player with { WeaponSet = _weaponSet };
        if (_startingWeapon is { } weapon && !savedEquipment && !savedTypes.Contains(weapon.Hash)
            && _weapon1.Add(Poe2Items.Create(weapon), weapon.Width, weapon.Height, 1) is { } given)
            _equipmentChanges.Insert(0, given);
        _wornAttackStats = null;
        _handsWorn = EquippedHands();
        _lookRows = [.. Poe2Equipment.Rows.Where(row => WornType(row) is not null)];
        _clientSkills.UnionWith((_player.Skills ?? []).Select(sk => sk.Id));
        bool asBuilt = Equipment.All(e => e.Key == Poe2Equipment.Weapon1Row || e.Value.Items.Count == 0)
            && !_handsWorn.Reflection && _handsWorn.SwordLevels == 0
            && _handsWorn.Main == _startingWeapon?.Hash && _handsWorn.Weapon == _startingWeapon?.Weapon
            && !EquipmentModifiers().Any(m => m.Key == 0) && _weaponSet == 0;   // no mod the sheet counts
        if (asBuilt) return;
        _skillsRemade = true;
        var sheet = CurrentSheet();
        var hand = Poe2StartingSkills.MainHandStats(ClassRow, MainHand, OffHandWeapon);
        var replaced = new HashSet<uint>([.. sheet.Stats.Select(s => s.Key), .. HandKeys, .. DefenceKeys]);
        _player = _player with
        {
            Visible = WornLooks(empty: false),
            Skills = HandSkills(),
            Stats = [.. (_player.Stats ?? []).Where(s => !replaced.Contains(s.Key)), .. sheet.Stats, .. hand],
            EnergyShield = (uint)sheet.MaximumEnergyShield,
            // The worn mods' life and mana (wave 42); the pools start full (InitMonsters, InitFlasks).
            Life = (uint)Math.Max(1, sheet.MaximumLife), Mana = (uint)Math.Max(0, sheet.MaximumMana),
        };
        (_maximumLife, _maximumMana, _maximumEnergyShield) = (Math.Max(1, sheet.MaximumLife), Math.Max(0, sheet.MaximumMana), sheet.MaximumEnergyShield);
    }

    // The equipment as the save keeps it.
    private IEnumerable<SavedItem> SaveEquipment() =>
        Equipment.Values.SelectMany(inv => inv.Items.Select(e => Saved(inv.InventoryId, e)));   // with rarity and mods

    private IEnumerable<byte[]> EquipmentMessages() => _equipmentChanges;

    // The look of every equipment row: the worn items, and with `empty` an empty record for each empty row (what takes an
    // item off the model).
    // With `empty`, an empty record for each row that just became empty (live 2026-11-29: an empty record for every empty
    // row hid what was worn, and the off hand's took the wand off the model too), sent before the worn items.
    private IReadOnlyList<VisibleItem> WornLooks(bool empty, bool hands = false)
    {
        // The hands get an empty record only with SendHandLooks (on in the Gateway). Before the component indexes were
        // fixed, an empty hand record hid both hands live (2026-11-29); with them fixed the hands clear per slot.
        var emptied = empty ? Poe2Equipment.Rows.Where(row => WornType(row) is null && _lookRows.Contains(row)
            && (SendHandLooks || row is not (Poe2Equipment.Weapon1Row or Poe2Equipment.Offhand1Row))).ToList() : [];
        if (empty) _lookRows = [.. Poe2Equipment.Rows.Where(row => WornType(row) is not null)];
        // In an update (`empty`) the hands go out only with SendHandLooks (see above).
        // Dressed in the worn cosmetics when they are drawn (wave 94, InstanceSessionPoe2.CosmeticLooks.cs).
        return DressLooks(
        [
            .. emptied.Select(row => VisibleItem.Empty(Poe2Equipment.VisualSlot(row))),
            .. Poe2Equipment.Rows.Where(row => !empty || SendHandLooks || row is not (Poe2Equipment.Weapon1Row or Poe2Equipment.Offhand1Row))
                .Select(row => WornType(row) is { } type
                    ? Poe2Equipment.Visible(type, row) with { VisualIdentity = WornVisual(row, type) }
                    : null)
                .Where(v => v is not null).Select(v => v!),
        ], update: empty);
    }

    // The worn item's own ItemVisualIdentity (a unique's art, from poe2db): the base type's is its only fallback.
    private ushort WornVisual(byte row, Poe2Items.ItemType type) =>
        Equipment[row].Items.FirstOrDefault() is { Item.VisualIdentity: not 0 and var art } ? art : type.VisualIdentity;

    // The rows the client's model last showed an item in.
    private HashSet<byte> _lookRows = [];

    // Skill ids known to the Actor after the most recent addition or removal.
    private readonly HashSet<uint> _clientSkills = [];

    // The modifiers the worn armour pieces give the character sheet (CurrentSheet): their base armour, evasion and energy
    // shield, which the sheet sends as the final armour (0xeb), evasion rating (0x114) and maximum energy shield.
    private IEnumerable<(string Id, uint Key, int Value)> EquipmentModifiers()
    {
        // Each worn piece's defences with its local mods and quality (Poe2ItemProperties.Defences, wave 70), and a worn
        // sceptre's Spirit (ItemSpirit, into base_spirit: the pool of wave 64).
        int armour = 0, evasion = 0, shield = 0, spirit = 0;
        var uniques = Poe2Uniques.Current;
        foreach (var row in ActiveRows)
            if (Equipment[row].Items.FirstOrDefault() is { } worn && _itemTypesByHash.GetValueOrDefault(worn.Item.TypeHash) is { } wornType)
            {
                var (a, e, es) = Poe2ItemProperties.Defences(worn.Item, wornType, _modTable, uniques, _itemTypesByHash);
                (armour, evasion, shield) = (armour + a, evasion + e, shield + es);
                spirit += Poe2ItemProperties.Spirit(worn.Item, wornType, _modTable, uniques, _itemTypesByHash);
            }
        if (armour != 0) yield return ("armour", Poe2CharacterStats.Armour, armour);
        if (evasion != 0) yield return ("evasion_rating", Poe2CharacterStats.EvasionRating, evasion);
        if (shield != 0) yield return ("base_maximum_energy_shield", 0x81, shield);
        if (spirit != 0) yield return ("base_spirit", BaseSpiritKey, spirit);
        // The worn items' implicit and explicit mods the sheet folds in (attributes, life, mana, energy shield, movement
        // speed: Poe2Currency.SheetStats, wave 42; a unique's own mods too, wave 70). The folded stats need no client key (0).
        foreach (var row in ActiveRows)
            if (Equipment[row].Items.FirstOrDefault() is { } worn
                && _itemTypesByHash.GetValueOrDefault(worn.Item.TypeHash) is { } type)
                foreach (var (id, value) in Poe2ItemProperties.Stats(worn.Item, type, _modTable, uniques, _itemTypesByHash))
                    if (Poe2Currency.SheetStats.TryGetValue(id, out var sheetId)) yield return (sheetId, 0, value);
    }

    // The stat keys a main hand's values use, and the defences: an update after an equipment change sends each, 0 for one
    // the new equipment no longer gives.
    private static readonly uint[] HandKeys =
        [.. Poe2StartingSkills.WeaponStats(1, 1, 1000, 1).Select(s => s.Key), Poe2StartingSkills.MainHandTotalBaseAttackDurationMs,
            Poe2StartingSkills.MainHandWeaponType, .. Poe2StartingSkills.OffHandKeys,
            .. InstanceGemsPoe2.DamageKeys.Where(d => d.Key != DamageType.Physical).SelectMany(d => new[] { d.Value.Min, d.Value.Max })];
    private static readonly uint[] DefenceKeys = [Poe2CharacterStats.Armour, Poe2CharacterStats.EvasionRating, Poe2CharacterStats.MaximumEnergyShield,
        BaseSpiritKey];

    // The player's skills for the main hand worn: the attack (Punch unarmed, Default Attack with a weapon), the dodge roll,
    // the weapon's own attack and the skill it grants (Poe2StartingSkills.For), the socketed gems' skills with the new hand
    // (InstanceGemsPoe2.Skill), and any other skill as it is.
    private IReadOnlyList<GrantedSkillPoe2> HandSkills()
    {
        var starting = Poe2StartingSkills.For(ClassRow, MainHand, OffHandWeapon, _gemTable);
        var hand = InstanceGemsPoe2.HandOf(starting);
        var reflection = ReflectionGrant(hand);
        var startingIds = new HashSet<uint> { Poe2StartingSkills.PunchId, Poe2StartingSkills.DodgeRollId, Poe2StartingSkills.WeaponAttackId,
            Poe2StartingSkills.WeaponGrantedSkillId };
        return
        [
            // The roll does not depend on the hands: its record stays as it was last sent (InstanceSessionPoe2.DodgeDistance.cs).
            .. starting.Select(s => s.Id == Poe2StartingSkills.DodgeRollId ? _player.Skills?.FirstOrDefault(old => old.Id == s.Id) ?? s : s),
            .. reflection is not null ? new[] { reflection } : [],
            .. (_player.Skills ?? []).Where(s => !startingIds.Contains(s.Id))
                .Select(s => s.Id >= InstanceGemsPoe2.FirstGemSkillId ? GemSkill(s.Id, hand) ?? s with { Stats = hand.Stats, Source = hand.Source } : s),
        ];
    }

    // An item went into or out of an equipment row: the Actor's hands (0x324), the skills whose record changed (an Actor
    // update removing them, then one adding them again: an update's removals run after its additions, 0x14219bbd0), what
    // the model wears with every skill's weapon check run again (0x2f9 to Inventories), the skill bar's entries for the
    // changed skills (0x66: a merge, or the full list for a new one), and the stats (0x1d3, with the energy shield pool
    // when its maximum moved).
    private IReadOnlyList<byte[]> EquipmentChanged()
    {
        // Armour, rings and the like leave the hands and skills as they are: only the stats go out. (Live 2026-11-29 an
        // armour change sent a skill removal and addition too, and the client stopped on "Buffer Underflow".)
        ForgetCombatStats();   // wave 104
        _wornAttackStats = null;
        var hands = EquippedHands();
        if (hands == _handsWorn)
        {
            WeaponModsChanged(); // same wand base, possibly a different spell damage roll
            _player = _player with { Visible = WornLooks(empty: false) };
            var statsOnly = new List<byte[]>();
            // A change in the inactive weapon set: its hand record only.
            if (HandRecords() is { } records) statsOnly.Add(records);
            if (SendEquipmentLook) statsOnly.Add(InstanceEquipmentPoe2.Worn(PlayerId, WornLooks(empty: true), []));
            statsOnly.AddRange(EquipmentStatsMessages());
            return statsOnly;
        }
        _handsWorn = hands;
        var messages = new List<byte[]> { HandRecords(always: true)! };
        var before = (_player.Skills ?? []).ToDictionary(s => s.Id);
        var after = HandSkills();
        var changed = after.Where(s => !before.TryGetValue(s.Id, out var old) || !SameRecord(old, s)).ToList();
        var gone = before.Keys.Where(id => after.All(s => s.Id != id)).ToList();
        _player = _player with { Skills = after, Visible = WornLooks(empty: false) };
        WeaponModsChanged();
        if (!hands.Reflection) messages.AddRange(DismissReflection());
        // One update: the changed skills as additions (an added id that exists replaces that skill) and the skills now
        // gone as removals (the wand's Chaos Bolt leaves the bar with the wand). The "Buffer Underflow" once blamed on a
        // removal was the update going to the wrong component (InstanceEquipmentPoe2.InventoriesComponent).
        if (changed.Count > 0 || gone.Count > 0) messages.Add(InstanceGemsPoe2.ActorSkills(PlayerId, changed, gone));
        // The look (the Inventories update) goes out with SendEquipmentLook (on by default; the Buffer Underflow it was
        // once suspected of was the update going to the wrong component).
        // Every skill the client holds is checked again against the new hands, the ones the server dropped too (they stay
        // on the client, live 2026-11-29: Chaos Bolt stayed lit with the wand off); both hands are drawn again.
        _clientSkills.ExceptWith(gone);
        _clientSkills.UnionWith(after.Select(s => s.Id));
        if (SendEquipmentLook) messages.Add(InstanceEquipmentPoe2.Worn(PlayerId, WornLooks(empty: true, hands: true), [.. _clientSkills.Order()]));
        // A skill that is gone keeps its place on the skill bar (the client keeps the skill, greyed): the wand's Chaos Bolt
        // was missing from the bar after the wand came off and went back on (live 2026-11-29).
        // A skill new to the client's list (the first time a weapon's skill comes) needs the full list (SkillListUpdate).
        if (changed.Count > 0) messages.Add(SkillListUpdate(changed.Select(s => s.Id)));
        messages.AddRange(EquipmentStatsMessages());
        return messages;
    }

    // A weapon set's hand types for the Actor's records: in the active set an empty main hand is a bare one (Unarmed),
    // what the client puts there itself (Punch needs it); in the other an empty hand is none (0x77), as before wave 48.
    private (byte, byte) HandTypes(byte set)
    {
        var main = WornType(Poe2Equipment.MainRow(set));
        return (main is null && set == _weaponSet ? InstanceSkillsPoe2.UnarmedType : Poe2Equipment.HandType(main),
            Poe2Equipment.HandType(WornType(Poe2Equipment.OffRow(set))));
    }

    // The Actor's hand records (0x324) when they differ from what was sent, or with `always`: the active set's hands in
    // record 0 (every skill's source byte 0x40 names it), then set I's and set II's.
    private byte[]? HandRecords(bool always = false)
    {
        var records = (HandTypes(_weaponSet), HandTypes(0), HandTypes(1));
        if (!always && records == _recordsSent) return null;
        // On 1.0 an empty name leaves the last explicit stance in place even with the refresh bit.
        // The Warrior's default stance lacks DoubleSlam. Both mace classes need the
        // ItemClasses.ItemStance name, including the off-hand suffix, on the first draw.
        // Stance(null, null) is "Unarmed" in every player ACT in build 27491293.
        bool sword = InstanceSkillsPoe2.UsesSwordStance(records.Item1);
        var main = WornType(Poe2Equipment.MainRow(_weaponSet));
        bool mace = Poe2Build.Is100 && main is { Wieldable: 5 or 10, Stance: not null };
        _usesExplicitStance |= sword || mace;
        string? stance = null;
        if (_usesExplicitStance && !sword)
        {
            var off = OffHand;
            stance = main is { Stance: null } || off is { Stance: null } ? "default"
                : PlayerClips.Stance(main?.Stance, off?.Stance) ?? "default";
        }
        _recordsSent = records;
        return InstanceSkillsPoe2.WeaponRecords(PlayerId, records.Item1, records.Item2, records.Item3, activeStance: stance);
    }

    // C→S 0xfe: the swap to a weapon set. The Stats component's active set (0x1d5), then what an equipment change of the
    // hands sends (the hand records with the new set's hands in record 0, the skills made again for its main hand, the
    // look with every skill's weapon check, the skill bar, the stats), and 0xff, which ends the client's wait. A set
    // already active or out of range gets the active set again (a client outside lockstep has switched by itself).
    private IReadOnlyList<byte[]> SwapWeaponSet(byte set)
    {
        if (set >= Poe2Equipment.WeaponSets || set == _weaponSet)
            return [InstanceEquipmentPoe2.ActiveWeaponSet(PlayerId, _weaponSet), InstanceEquipmentPoe2.WeaponSetAnswered()];
        NoteWeaponSetPassives();   // wave 101
        _weaponSet = set;
        _player = _player with { WeaponSet = set };
        _onWeaponSet?.Invoke(set);
        if (measure is not null) MeasureLoadout();
        var messages = new List<byte[]> { InstanceEquipmentPoe2.ActiveWeaponSet(PlayerId, set) };
        messages.AddRange(EquipmentChanged());
        messages.AddRange(WeaponSetPassiveStats());
        messages.Add(InstanceEquipmentPoe2.WeaponSetAnswered());
        return messages;
    }

    // The sheet with the new defences and the main hand's values, every hand and defence key sent (0 when gone), and the
    // energy shield moved by the change of its maximum, as a passive change does.
    private IEnumerable<byte[]> EquipmentStatsMessages()
    {
        int spiritBefore = SpiritMaximumUnlocked();
        var sheet = CurrentSheet();
        var stats = new Dictionary<uint, int>();
        foreach (uint key in HandKeys.Concat(DefenceKeys)) stats[key] = 0;
        if (Poe2Build.Is100 && _player.Stats?.Any(s => s.Key == Poe2Build.Stat(0x5c12)) == true)
            ArmourDisplay(stats, 0, 0);
        foreach (var (key, value) in sheet.Stats.Concat(Poe2StartingSkills.MainHandStats(ClassRow, MainHand, OffHandWeapon))) stats[key] = value;
        _player = _player with { Stats = [.. (_player.Stats ?? []).Where(s => !stats.ContainsKey(s.Key)), .. stats.Where(s => s.Value != 0).Select(s => (s.Key, s.Value))] };
        // The worn mods' life and mana move the maximums as a passive does (not refilled; wave 42).
        (_maximumLife, _maximumMana) = (sheet.MaximumLife, sheet.MaximumMana);
        _playerLife = Math.Min(_playerLife, _maximumLife);
        _playerMana = Math.Min(_playerMana, _maximumMana);
        int shield = _playerEnergyShield;
        _playerEnergyShield = Math.Clamp(_playerEnergyShield + sheet.MaximumEnergyShield - _maximumEnergyShield, 0, sheet.MaximumEnergyShield);
        _maximumEnergyShield = sheet.MaximumEnergyShield;
        // The whole stat list, not just the keys that moved: live 2026-11-29 the changed keys alone left the gems' attribute
        // check without intelligence ("requires 9, you have 20") and the shield's maximum where it was (43/10), as if the
        // update replaced the list. The keys now gone go out as 0 after it.
        foreach (var m in InstanceCombatPoe2.PlayerStatsUpdate(PlayerId,
            WithSlow([.. _player.Stats ?? [], .. stats.Where(s => s.Value == 0).Select(s => (s.Key, s.Value))]))) yield return m;
        // Each pool again after the stats, as a level-up does: live 2026-11-29 a ring's +10 life (and earlier armour's
        // energy shield, 43/10) reached the maximum only on the next entry, with the stats update alone.
        yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerLife);
        yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerMana, InstanceCombatPoe2.ManaPool);
        if (_maximumEnergyShield > 0 || _playerEnergyShield != shield)
            yield return InstanceCombatPoe2.LifeUpdate(PlayerId, _playerEnergyShield, InstanceCombatPoe2.EnergyShieldPool);
        // A sceptre's Spirit moves the pool (wave 70): the pool's total and reservation as the persistent skills send them.
        if (spiritBefore != SpiritMaximumUnlocked()) yield return SpiritMessage();
        _nextPersistentCheck = 0;   // the active skills against the new pool and costs on the next frame (PersistentTick)
    }

    // The Spirit pool as SpiritMaximum computes it, for callers that already hold the lock.
    private int SpiritMaximumUnlocked() => BonusSpirit + (_player.Stats ?? []).Where(s => s.Key == BaseSpiritKey || s.Key == SpiritKey).Sum(s => s.Value);

    private static bool SameRecord(GrantedSkillPoe2 a, GrantedSkillPoe2 b)
    {
        var x = new BlobWriter();
        var y = new BlobWriter();
        ActorSkillsPoe2.WriteRecord(x, a);
        ActorSkillsPoe2.WriteRecord(y, b);
        return x.ToArray().AsSpan().SequenceEqual(y.ToArray()) && a.Spell == b.Spell;
    }

    // Whether the held item may go into an equipment row now: its kind fits the row, and the hands stay holdable (a
    // two-handed weapon with nothing in the off hand but a bow's quiver).
    private bool CanWear(Poe2Items.ItemType type, byte row) =>
        Poe2Equipment.Fits(type, row) && Poe2Equipment.SetOf(row) switch
        {
            byte set when row == Poe2Equipment.MainRow(set) => Poe2Equipment.Together(type, WornType(Poe2Equipment.OffRow(set))),
            byte set => Poe2Equipment.Together(WornType(Poe2Equipment.MainRow(set)), type),
            _ => true,
        };

    /// <summary>The Actor's weapon records on entering (0x324 after the skill list): the active set's hands, then each
    /// set's, when either set holds anything.</summary>
    private IEnumerable<byte[]> EnterWeaponRecords()
    {
        if (Poe2Equipment.Rows.Any(row => Poe2Equipment.SetOf(row) is not null && WornType(row) is not null))
            yield return HandRecords(always: true)!;
    }
}
