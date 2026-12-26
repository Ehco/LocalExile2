using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>The character's skill gems (PORTING-POE2.md, wave 30): the gems socketed in the skill slots, kept per
/// character, each granting its skill; the gem window cuts an uncut gem from the inventory into a free slot. Wave 46: a
/// skill gem has <see cref="InstanceGemsPoe2.SupportSocketCount"/> support sockets, the socket panel's 0x38 / 0x39 put
/// a held support gem in and take it out, and the supports go in the skill's record and change its cost and hits.</summary>
public sealed partial class InstanceSessionPoe2
{
    // slot → the gem and its level.
    private readonly SortedDictionary<byte, (Poe2Gems.Gem Gem, int Level)> _gems = [];
    // slot → socket → the support gem in it and its level.
    private readonly Dictionary<byte, SortedDictionary<int, (Poe2Gems.Gem Gem, int Level)>> _supports = [];
    private Poe2Gems _gemTable = Poe2Gems.Empty;
    private Action<IReadOnlyCollection<int>>? _onGems;
    private readonly Poe2Inventory _skillSlots = new(InstanceGemsPoe2.SkillSlotsInventoryId, InstanceGemsPoe2.SkillSlotCount, 1);
    private readonly List<byte[]> _gemChanges = [];

    /// <summary>The socketed gems as the character record keeps them (<see cref="Poe2Gems.Encode"/>, and the supports
    /// <see cref="Poe2Gems.EncodeSupport"/>).</summary>
    public IReadOnlyCollection<int> Gems { get { lock (_lock) return EncodedGems(); } }

    /// <summary>The skill gems in the skill slots, as items.</summary>
    public IReadOnlyList<Poe2Inventory.Entry> SkillSlots { get { lock (_lock) return [.. _skillSlots.Items]; } }

    private IReadOnlyCollection<int> EncodedGems() =>
    [
        .. _gems.Select(g => Poe2Gems.Encode(g.Value.Gem.Row, g.Value.Level, g.Key)),
        .. _supports.Where(s => _gems.ContainsKey(s.Key))
            .SelectMany(s => s.Value.Select(x => Poe2Gems.EncodeSupport(x.Value.Gem.Row, x.Value.Level, s.Key, x.Key))),
    ];

    // The saved gems take their slots and become items (0xde on entering, after the starting weapon), with their saved
    // supports in their sockets. Outside campaign mode the gateway can seed an empty loadout
    // from Characters.StartSkillGem for testing; the test knob startingUncutGem puts an Uncut Skill Gem (Level
    // 1) in its inventory as well (once: not while one is there).
    // Called after InitLoot: the item types are needed.
    private void InitGems(IEnumerable<int>? gems, Poe2Gems? table, Action<IReadOnlyCollection<int>>? onGems, bool startingGem, bool startingUncutGem)
    {
        (_gemTable, _onGems) = (table ?? Poe2Gems.Empty, onGems);
        var saved = (gems ?? []).ToList();
        var supports = InstanceGemsPoe2.SavedSupports(_gemTable, saved);
        foreach (var (row, level, slot) in saved.Where(v => !Poe2Gems.IsSupport(v)).Select(Poe2Gems.Decode))
        {
            if (_gemTable.FindRow(row) is not { } gem || _gems.ContainsKey((byte)slot) || slot >= InstanceGemsPoe2.SkillSlotCount) continue;
            _gems[(byte)slot] = (gem, Math.Max(1, level));
            if (supports.TryGetValue(slot, out var sockets)) _supports[(byte)slot] = sockets;
            if (SocketItem((byte)slot) is { } change) _gemChanges.Add(change);
        }
        // InitEquipment runs before the saved gems and their supports are available: with any worn equipment it gave their
        // records the hand's stats alone, without mana cost, cooldown, cast time or supports. Make them again.
        if (_gems.Count > 0 && _skillsRemade)
        {
            var hand = InstanceGemsPoe2.HandOf(_player.Skills);
            var restored = _gems.Keys.Select(slot => GemSkill(InstanceGemsPoe2.FirstGemSkillId + slot, hand))
                .OfType<GrantedSkillPoe2>().ToDictionary(s => s.Id);
            _player = _player with { Skills = [.. (_player.Skills ?? []).Where(s => !restored.ContainsKey(s.Id)), .. restored.Values] };
            _clientSkills.UnionWith(restored.Keys);
        }
        if (startingGem && _gems.Count == 0 && _gemTable.StartingGem(_objectType) is { } first
            && InstanceGemsPoe2.Skill(first, EquippedLevel(first, 1), 0, InstanceGemsPoe2.HandOf(_player.Skills)) is { } skill)
        {
            _gems[0] = (first, 1);
            if (SocketItem(0) is { } change) _gemChanges.Add(change);
            _player = _player with { Skills = [.. (_player.Skills ?? []).Where(s => s.Id != skill.Id), skill] };
            _onGems?.Invoke(EncodedGems());
        }
        if (startingUncutGem && _gemTable.UncutFor(Poe2Gems.SkillKind, 1) is { } uncut
            && !_mainInventory.Items.Any(e => e.Item.TypeHash == uncut.Hash)
            && _itemTypesByHash.GetValueOrDefault(uncut.Hash) is { } type
            && _mainInventory.Add(Poe2Items.Create(type), type.Width, type.Height, type.MaxStack) is { } given)
            _gemChanges.Add(given);
    }

    // A gem as an item: its .it components (Base, SkillGem, Quality, and Sockets for a skill gem).
    // The SkillGem component carries the level as the client reads it (Poe2Gems.Gem.ItemExperience): live 2026-11-29 an
    // Unearth upgraded to level 2 still showed level 1, with experience 0.
    private Item GemItem(Poe2Gems.Gem gem, int level, IReadOnlyList<string> fallback)
    {
        var type = _itemTypesByHash.GetValueOrDefault(gem.Hash);
        return new Item(gem.Hash, type?.Components ?? fallback, type?.VisualIdentity ?? 0) { GemExperience = gem.ItemExperience(level) };
    }

    // The gem of a slot as an item of the skill slots inventory, with its support sockets and the supports in
    // them (each as its own item, the Sockets component's nested item data).
    private Item SlotItem(byte slot) => SlotItem(_gems[slot].Gem, _gems[slot].Level, _supports.GetValueOrDefault(slot));

    private Item SlotItem(Poe2Gems.Gem gem, int level, SortedDictionary<int, (Poe2Gems.Gem Gem, int Level)>? sockets)
    {
        var item = GemItem(gem, level, ["Base", "SkillGem", "Quality", "Sockets"]);
        return item with
        {
            Sockets = [.. Enumerable.Range(0, InstanceGemsPoe2.SupportSocketCount).Select(i => new ItemSocket(Poe2Items.SupportSocketColour,
                sockets is not null && sockets.TryGetValue(i, out var s) ? GemItem(s.Gem, s.Level, ["Base", "SkillGem", "Quality"]) with { SocketedSupport = true } : null))],
        };
    }

    // The support gems socketed in a skill gem item (taken off the skill slots or about to go into them), by socket.
    private SortedDictionary<int, (Poe2Gems.Gem Gem, int Level)> SupportsOfItem(Item item)
    {
        var sockets = new SortedDictionary<int, (Poe2Gems.Gem Gem, int Level)>();
        for (int i = 0; i < item.Sockets.Count && i < InstanceGemsPoe2.SupportSocketCount; i++)
            if (item.Sockets[i].Gem is { } nested && _gemTable.FindHash(nested.TypeHash) is { Kind: Poe2Gems.SupportKind } support)
                sockets[i] = (support, support.SupportLevel(nested.GemExperience));
        return sockets;
    }

    // The slot's gem goes to its own cell of the skill slots (x = slot), the first free one if that is taken.
    private byte[]? SocketItem(byte slot) =>
        _skillSlots.Restore(SlotItem(slot), 1, 1, slot, 0) ?? _skillSlots.Add(SlotItem(slot), 1, 1, 1);

    // Only sword-specific socketed skill gems get Echo's bonus. Preserve the item's level and experience,
    // the saved level, and the fixed level of Reflection granted by the weapon.
    private int EquippedLevel(Poe2Gems.Gem gem, int level) =>
        _handsWorn.SwordLevels != 0 && gem.Kind == Poe2Gems.SkillKind && gem.Weapons is { Count: > 0 } weapons
            && weapons.All(w => w is 3 or 8)
        ? gem.At(level + _handsWorn.SwordLevels)?.GemLevel ?? level : level;

    // The Actor skill of the gem behind a skill id (FirstGemSkillId + slot) with its supports, for a hand.
    private GrantedSkillPoe2? GemSkill(uint skillId, InstanceGemsPoe2.Hand hand)
    {
        uint slot = skillId - InstanceGemsPoe2.FirstGemSkillId;
        if (skillId < InstanceGemsPoe2.FirstGemSkillId || slot >= InstanceGemsPoe2.SkillSlotCount || !_gems.TryGetValue((byte)slot, out var g)) return null;
        return InstanceGemsPoe2.Skill(g.Gem, EquippedLevel(g.Gem, g.Level), (int)slot, hand, SupportsOf((byte)slot));
    }

    private IReadOnlyList<(Poe2Gems.Gem Gem, int Level)> SupportsOf(byte slot) =>
        slot == byte.MaxValue && MainHandInventory.Items.FirstOrDefault()?.Item.InherentSkill is { } innate
            ? [.. InherentSupports(innate)] :
        _supports.TryGetValue(slot, out var sockets) ? [.. sockets.Values] : [];

    private IEnumerable<byte[]> GemMessages() => _gemChanges;

    // C→S 0x5f / 0x60: the uncut gem named leaves its inventory, the chosen gem takes the first free slot (or the one
    // asked for) at the uncut gem's tier, and its skill goes to the client (Actor update, then the skill list: 0x66 in
    // full, as the skill is new to it, SkillListUpdate). A support gem cut from an uncut support gem goes to the main
    // inventory instead (wave 46), to be socketed. Nothing goes out when the request names no uncut gem of ours or no gem
    // of its kind, or there is no room: the client's window stays as it is.
    // The uncut gem may be in the main inventory or a stash tab (any inventory a click may name but the cursor): the
    // window keeps the inventory of the item it was opened on (+0x424) and sends it as is. Live 2026-11-30 an uncut gem
    // engraved in stash tab 0 sent 005F 00 900D0738 00000800 00000005, and the server, which took the main inventory
    // only, answered nothing; the same gem moved to the inventory (00000001 00000012) was cut.
    private IReadOnlyList<byte[]> CutGem(InstanceGemsPoe2.CutGem cut)
    {
        if (InventoryOf(cut.InventoryId) is not { } from || from == _cursor || from.Find(cut.ItemId) is not { } entry)
            return [];
        if (_gemTable.UncutByHash(entry.Item.TypeHash) is not { } uncut) return [];
        // 0x60 naming the skill slots and a gem item there is an upgrade, not a cut: live 2026-11-29 Gemcutting Unearth to
        // level 2 sent 0060 00 00000001 00000002 0000003F 00000001 FF (main inventory, the uncut gem, the skill slots'
        // inventory, Unearth's item), and reading the last u32 as the gem to cut made a Leap Slam.
        if (cut.Target == _skillSlots.InventoryId) return UpgradeGem(from, entry, uncut, cut.Key);
        if (_gemTable.Resolve(cut.Key) is not { } gem) return [];
        // A support cuts from an Uncut Support Gem of at least its SkillGems CraftingLevel (Level 1 in Act 1: the 84 of
        // level 1); one of level 0 (lineage supports) is never cut (wave 46 follow-up).
        if (gem.Kind == Poe2Gems.SupportKind && uncut.Kind == Poe2Gems.SupportKind)
            return CanEngraveSupport(uncut, gem) ? CutSupport(from, entry, gem) : [];
        // A skill gem from an uncut skill gem, a spirit gem (Demon Magus ...) from an uncut spirit gem (ReservationGemUncut);
        // the Spirit it reserves is the persistent skills' (InstanceSessionPoe2.Buffs.cs, wave 64).
        if (!(gem.Kind == Poe2Gems.SkillKind && uncut.Kind == Poe2Gems.SkillKind)
            && !(gem.Kind == Poe2Gems.SpiritKind && uncut.Kind == Poe2Gems.SpiritKind)) return [];
        byte? free = cut.Target is { } target && target < InstanceGemsPoe2.SkillSlotCount && !_gems.ContainsKey((byte)target)
            ? (byte)target
            : Enumerable.Range(0, InstanceGemsPoe2.SkillSlotCount).Select(s => (byte)s).FirstOrDefault(s => !_gems.ContainsKey(s), (byte)255) is var s && s != 255 ? s : null;
        if (free is not { } slot) return [];
        int level = Math.Max(1, uncut.Tier);
        if (InstanceGemsPoe2.Skill(gem, EquippedLevel(gem, level), slot, InstanceGemsPoe2.HandOf(_player.Skills)) is not { } skill) return [];
        var messages = new List<byte[]>();
        if (from.Take(entry.Id, 1) is { } taken) messages.Add(taken);
        _gems[slot] = (gem, level);
        _nextPersistentCheck = 0;
        _supports.Remove(slot);
        if (SocketItem(slot) is { } socketed) messages.Add(socketed);
        _player = _player with { Skills = [.. (_player.Skills ?? []).Where(s => s.Id != skill.Id), skill] };
        messages.Add(InstanceGemsPoe2.ActorSkills(PlayerId, [skill]));
        messages.Add(SkillListUpdate([skill.Id]));
        _onGems?.Invoke(EncodedGems());
        if (measure is not null) MeasureLoadout();
        ItemsChanged();
        return messages;
    }

    // An uncut skill gem used on a socketed skill gem: the gem goes to the uncut gem's level (only upward), the uncut gem
    // is spent, and the gem item, the skill (an Actor update adding the same id replaces it) and the save follow.
    private IReadOnlyList<byte[]> UpgradeGem(Poe2Inventory from, Poe2Inventory.Entry uncutEntry, Poe2Gems.Uncut uncut, uint gemItemId)
    {
        if (uncut.Kind != Poe2Gems.SkillKind || _skillSlots.Find(gemItemId) is not { } target
            || !_gems.TryGetValue(target.X, out var socketed)) return [];
        byte slot = target.X;
        int level = uncut.Tier;
        // At() can fall back for a temporary equipment bonus. An upgrade must save a real base level.
        if (level <= socketed.Level || !socketed.Gem.Levels.Any(row => row.GemLevel == level)) return [];
        var messages = new List<byte[]>();
        if (from.Take(uncutEntry.Id, 1) is not { } taken) return [];
        messages.Add(taken);
        _gems[slot] = (socketed.Gem, level);
        _nextPersistentCheck = 0;  // reconcile this slot before an old resummon can fire
        if (_skillSlots.Replace(target.Id, SlotItem(slot)) is { } renewed) messages.Add(renewed);
        if (GemSkill(InstanceGemsPoe2.FirstGemSkillId + slot, InstanceGemsPoe2.HandOf(_player.Skills)) is { } skill)
        {
            _player = _player with { Skills = [.. (_player.Skills ?? []).Where(s => s.Id != skill.Id), skill] };
            messages.Add(InstanceGemsPoe2.ActorSkills(PlayerId, [skill]));
        }
        _onGems?.Invoke(EncodedGems());
        if (measure is not null) MeasureLoadout();
        ItemsChanged();
        return messages;
    }

    private static bool CanEngraveSupport(Poe2Gems.Uncut uncut, Poe2Gems.Gem gem) =>
        uncut.Kind == Poe2Gems.SupportKind && gem.Kind == Poe2Gems.SupportKind
        && (gem.SupportData is not { } data || (data.CraftingLevel > 0 && (uncut.Tier == 0 || data.CraftingLevel <= uncut.Tier)));

    // A support gem cut: the uncut gem's stack loses one, the support gem joins the main inventory (where the room is
    // checked first: nothing is spent without it; the cell of a last uncut gem of the main inventory is room).
    private IReadOnlyList<byte[]> CutSupport(Poe2Inventory from, Poe2Inventory.Entry uncut, Poe2Gems.Gem gem)
    {
        if (_mainInventory.FreeCell(1, 1) is null && (from != _mainInventory || uncut.Item.StackSize > 1))
        {
            return [];
        }
        var messages = new List<byte[]>();
        if (from.Take(uncut.Id, 1) is not { } taken)
        {
            return [];
        }
        messages.Add(taken);
        if (_mainInventory.Add(GemItem(gem, 1, ["Base", "SkillGem", "Quality"]), 1, 1, 1) is { } added)
        {
            messages.Add(added);
        }
        else
        {
            return [];
        }
        ItemsChanged();
        return messages;
    }

    // C→S 0x2a / 0x99 (or the gem panel's 0x39) naming a skill gem in the skill slots: the gem leaves its slot for
    // the cursor, its supports stay in its sockets, and its skill leaves the Actor and the skill list. The slot is
    // free again for another gem. Refused with nothing sent: no gem there, the cursor full, or the cell out of range.
    private IReadOnlyList<byte[]> PickUpSkillGem(InstanceItemsPoe2.PickUp pick)
    {
        if (_cursor.Items.Count > 0 || _skillSlots.Find(pick.ItemId) is not { } entry || entry.X >= InstanceGemsPoe2.SkillSlotCount
            || !_gems.ContainsKey(entry.X) || _cursor.FreeCell(1, 1) is null) return [];
        if (_skillSlots.Remove(entry.Id) is not { } removed) return [];
        if (_cursor.Add(entry.Item, 1, 1, 1) is not { } held)
            return _skillSlots.Restore(entry.Item, 1, 1, entry.X, entry.Y) is { } back ? [removed, back] : [removed];
        byte slot = entry.X;
        _gems.Remove(slot);
        _supports.Remove(slot);
        uint skillId = InstanceGemsPoe2.FirstGemSkillId + slot;
        var messages = new List<byte[]> { removed, held };
        _player = _player with { Skills = [.. (_player.Skills ?? []).Where(s => s.Id != skillId)] };
        _clientSkills.Remove(skillId);
        messages.Add(InstanceGemsPoe2.ActorSkills(PlayerId, [], [skillId]));
        if (_slots.Where(s => s.Value == skillId).Select(s => s.Key).ToList() is { Count: > 0 } bound)
        {
            foreach (byte slotIndex in bound) _slots.Remove(slotIndex);
            SaveSkillBar();
        }
        _skillListIds.Remove(skillId);
        messages.Add(FullSkillList(_skillListIds));
        _onGems?.Invoke(EncodedGems());
        if (measure is not null) MeasureLoadout();
        ItemsChanged();
        return messages;
    }

    // C→S 0x70 on a skill gem in the main inventory: the client's "use" of a cut gem puts it into the first free
    // skill slot, as cutting a new gem does (the gem item, its sockets and supports, the skill, the skill list, the
    // save). A spirit or non-gem item is refused; a full skill slots inventory leaves the gem in the bag.
    private IReadOnlyList<byte[]> UseSkillGem(uint itemId)
    {
        if (_mainInventory.Find(itemId) is not { } entry) return [];
        if (_itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash) is not { } type || !type.Components.Contains("SkillGem")) return [];
        if (_gemTable.FindHash(entry.Item.TypeHash) is not { Kind: Poe2Gems.SkillKind or Poe2Gems.SpiritKind } gem) return [];
        byte? free = Enumerable.Range(0, InstanceGemsPoe2.SkillSlotCount).Select(s => (byte)s).FirstOrDefault(s => !_gems.ContainsKey(s), (byte)255) is var f && f != 255 ? f : null;
        if (free is not { } slot) return [];
        int level = gem.ItemLevel(entry.Item.GemExperience);
        var supports = SupportsOfItem(entry.Item);
        if (InstanceGemsPoe2.Skill(gem, EquippedLevel(gem, level), slot, InstanceGemsPoe2.HandOf(_player.Skills), [.. supports.Values]) is not { } skill) return [];
        if (_mainInventory.Take(entry.Id, 1) is not { } taken) return [];
        var messages = new List<byte[]> { taken };
        _gems[slot] = (gem, level);
        if (supports.Count > 0) _supports[slot] = supports; else _supports.Remove(slot);
        if (SocketItem(slot) is { } socketed) messages.Add(socketed);
        _player = _player with { Skills = [.. (_player.Skills ?? []).Where(s => s.Id != skill.Id), skill] };
        _clientSkills.Add(skill.Id);
        messages.Add(InstanceGemsPoe2.ActorSkills(PlayerId, [skill]));
        messages.Add(SkillListUpdate([skill.Id]));
        _onGems?.Invoke(EncodedGems());
        if (measure is not null) MeasureLoadout();
        ItemsChanged();
        return messages;
    }

    /// <summary>Whether the main-inventory item is a skill gem the server can equip (for the 0x70 routing).</summary>
    private bool IsSkillGem(uint itemId) =>
        _mainInventory.Find(itemId) is { } entry
        && _itemTypesByHash.GetValueOrDefault(entry.Item.TypeHash)?.Components.Contains("SkillGem") == true
        && _gemTable.FindHash(entry.Item.TypeHash) is { Kind: Poe2Gems.SkillKind or Poe2Gems.SpiritKind };

    // The skill gem held on the cursor (a SkillGem component whose row is a skill or spirit gem), or null.
    private Item? HeldSkillGemItem() =>
        _cursor.Items.FirstOrDefault() is { } held
        && _itemTypesByHash.GetValueOrDefault(held.Item.TypeHash) is { } type && type.Components.Contains("SkillGem")
        && _gemTable.FindHash(held.Item.TypeHash) is { Kind: Poe2Gems.SkillKind or Poe2Gems.SpiritKind }
        ? held.Item : null;

    // C→S 0x2c (or 0x38) placing a skill gem held on the cursor into a cell of the skill slots: the gem takes the
    // slot (x = slot, y = 0), and whatever gem was there is swapped out onto the cursor. A support gem, an uncut gem
    // or any other item is refused (supports go in the gem's sockets, 0x38 / 0x39).
    private IReadOnlyList<byte[]> PlaceSkillGem(InstanceItemsPoe2.Place place)
    {
        if (_cursor.Items.FirstOrDefault() is not { } held || place.Y != 0 || place.X >= InstanceGemsPoe2.SkillSlotCount) return [];
        if (_itemTypesByHash.GetValueOrDefault(held.Item.TypeHash) is not { } type || !type.Components.Contains("SkillGem")
            || _gemTable.FindHash(held.Item.TypeHash) is not { } gem
            || gem.Kind is not (Poe2Gems.SkillKind or Poe2Gems.SpiritKind)) return [];
        byte slot = (byte)place.X;
        int level = gem.ItemLevel(held.Item.GemExperience);
        var supports = SupportsOfItem(held.Item);
        var item = SlotItem(gem, level, supports);
        if (InstanceGemsPoe2.Skill(gem, EquippedLevel(gem, level), slot, InstanceGemsPoe2.HandOf(_player.Skills), [.. supports.Values]) is not { } skill) return [];
        if (_cursor.Remove(held.Id) is not { } gone) return [];
        var messages = new List<byte[]> { gone };
        if (_skillSlots.Place(item, 1, 1, slot, 0, 1) is not { } done)
            return _cursor.Add(held.Item, 1, 1, 1) is { } undone ? [gone, undone] : [gone];
        messages.Add(done.Change);
        if (done.Displaced is { } displaced && _cursor.Add(displaced.Item, 1, 1, 1) is { } swapped) messages.Add(swapped);
        _gems[slot] = (gem, level);
        if (supports.Count > 0) _supports[slot] = supports; else _supports.Remove(slot);
        _player = _player with { Skills = [.. (_player.Skills ?? []).Where(s => s.Id != skill.Id), skill] };
        _clientSkills.Add(skill.Id);
        messages.Add(InstanceGemsPoe2.ActorSkills(PlayerId, [skill]));
        messages.Add(SkillListUpdate([skill.Id]));
        _onGems?.Invoke(EncodedGems());
        if (measure is not null) MeasureLoadout();
        ItemsChanged();
        return messages;
    }

    // Whether a 0x38 / 0x39 names a socket of a gem in the skill slots: the item is one of them, and the inventory is
    // the skill slots or one the grid moves do not know (the panel's +0x318 is not seen live yet).
    private bool IsGemSocket(InstanceGemsPoe2.SocketClick click) =>
        _skillSlots.Find(click.ItemId) is not null
        && (click.InventoryId == _skillSlots.InventoryId || InventoryOf(click.InventoryId) is null);

    // Move a held support gem into an empty socket, or return the support to the empty cursor.
    // ReadSocketClick normalizes the direction for this build. The gem item is sent again with its sockets (0xde: a new id), the skill again with its supports
    // (an Actor update adding the same id replaces it) and the gems saved. Refused, with nothing sent: no gem there, a
    // socket out of range, a held item that is not a support gem, one of the same support already in the gem (PoE2
    // takes a support once per gem), an occupied socket, a taken-out support with the cursor full.
    private IReadOnlyList<byte[]> SocketGem(InstanceGemsPoe2.SocketClick click)
    {
        if (_skillSlots.Find(click.ItemId) is not { } entry || entry.X >= InstanceGemsPoe2.SkillSlotCount
            || !_gems.ContainsKey(entry.X) || click.Socket >= InstanceGemsPoe2.SupportSocketCount) return [];
        byte slot = entry.X;
        int socket = (int)click.Socket;
        var sockets = _supports.TryGetValue(slot, out var found) ? found : new SortedDictionary<int, (Poe2Gems.Gem Gem, int Level)>();
        var messages = new List<byte[]>();
        if (click.Place)
        {
            if (_cursor.Items.FirstOrDefault() is not { } held || _gemTable.FindHash(held.Item.TypeHash) is not { Kind: Poe2Gems.SupportKind } support
                || sockets.ContainsKey(socket) || sockets.Values.Any(s => s.Gem.Row == support.Row)) return [];
            // Wave 46 follow-up: the support's level is its item's SkillGem i32 (Poe2Gems.Gem.ItemExperience), and a support the
            // skill cannot take (its types, SupportsPoe2.Compatible) stays on the cursor, as the client refuses it.
            int level = support.SupportLevel(held.Item.GemExperience);
            var gem = _gems[slot].Gem;
            if (!SupportsPoe2.Compatible(gem, [.. sockets.Values, (support, level)]).Any(s => s.Gem.Row == support.Row)) return [];
            if (_cursor.Remove(held.Id) is not { } gone) return [];
            messages.Add(gone);
            sockets[socket] = (support, level);
            _supports[slot] = sockets;
        }
        else
        {
            if (!sockets.TryGetValue(socket, out var support) || _cursor.Items.Count > 0) return [];
            if (_cursor.Add(GemItem(support.Gem, support.Level, ["Base", "SkillGem", "Quality"]), 1, 1, 1) is not { } held) return [];
            messages.Add(held);
            sockets.Remove(socket);
        }
        if (_skillSlots.Replace(entry.Id, SlotItem(slot)) is { } renewed) messages.Add(renewed);
        if (GemSkill(InstanceGemsPoe2.FirstGemSkillId + slot, InstanceGemsPoe2.HandOf(_player.Skills)) is { } skill)
        {
            _player = _player with { Skills = [.. (_player.Skills ?? []).Where(s => s.Id != skill.Id), skill] };
            messages.Add(InstanceGemsPoe2.ActorSkills(PlayerId, [skill]));
        }
        _onGems?.Invoke(EncodedGems());
        if (measure is not null) MeasureLoadout();
        ItemsChanged();
        return messages;
    }

    // C→S wire 0x6c (code 0x61): the skill gem panel's drag from a gem item onto a skill slot or a support socket. 25
    // bytes (InstanceGemsPoe2.GemPanelDrag): the gem's key, the dragged gem's inventory and item, two target numbers
    // and two optional bytes. The source pair is resolved against the inventories we know (main inventory first, then
    // the skill slots); a skill or spirit gem goes into the target skill slot (a slot number 0..14, or the item id of a
    // gem in the skill slots), a support gem into the target skill gem's socket (the gem's item id or its slot, then
    // the socket number 0..4). A drag from the skill slots themselves is refused for now.
    private IReadOnlyList<byte[]> GemPanelDrag(InstanceGemsPoe2.GemPanelDrag drag)
    {
        // Cursor item ids change on every pickup. Never resolve a stale drag against another
        // inventory or guess a free slot when a cursor item is already in flight.
        if (_cursor.Items.FirstOrDefault() is { } held)
        {
            if (HeldSkillGemItem() is null || drag.Key != held.Item.TypeHash) return [];
            (uint x, uint y) = (drag.A, drag.B) == (_cursor.InventoryId, held.Id) ? (drag.C, drag.D)
                : (drag.C, drag.D) == (_cursor.InventoryId, held.Id) ? (drag.A, drag.B)
                : (uint.MaxValue, uint.MaxValue);
            if (x >= InstanceGemsPoe2.SkillSlotCount || y != 0) return [];
            return PlaceSkillGem(new InstanceItemsPoe2.Place(_skillSlots.InventoryId, x, y, false));
        }
        // 1.0 engraving names the selected support by hash, not the uncut item's hash.
        // C/D are inventory and item ids. Never reinterpret a stale host id as a slot index.
        if (InventoryOf(drag.A) is { } source && source != _cursor && source != _skillSlots
            && source.Find(drag.B) is { } input && _gemTable.UncutByHash(input.Item.TypeHash) is { } uncut)
        {
            if (_gemTable.FindHash(drag.Key) is not { } selected || !CanEngraveSupport(uncut, selected)) return [];
            if (drag is { C: 0, D: 0, E: 0xff, F: 0xff }) return CutSupport(source, input, selected);
            if (drag.C != _skillSlots.InventoryId || drag.E != 0xff || drag.F >= InstanceGemsPoe2.SupportSocketCount
                || _skillSlots.Find(drag.D) is not { } host || !_gems.ContainsKey(host.X)) return [];
            return InstallPanelSupport(source, input, selected, 1, host.X, drag.F);
        }
        Poe2Inventory? from = null;
        Poe2Inventory.Entry entry = null!;
        uint[] target = [];
        foreach (var (invId, itemId, rest) in new (uint, uint, uint[])[]
        {
            (drag.A, drag.B, [drag.C, drag.D]), (drag.C, drag.D, [drag.A, drag.B]),
        })
        {
            Poe2Inventory? inv = invId == _skillSlots.InventoryId ? _skillSlots : InventoryOf(invId);
            if (inv is null || inv == _cursor || inv.Find(itemId) is not { } found) continue;
            if (_itemTypesByHash.GetValueOrDefault(found.Item.TypeHash)?.Components.Contains("SkillGem") != true) continue;
            if (_gemTable.FindHash(found.Item.TypeHash) is not { Kind: Poe2Gems.SkillKind or Poe2Gems.SpiritKind or Poe2Gems.SupportKind }) continue;
            (from, entry, target) = (inv, found, rest);
            break;
        }
        if (from is null) return [];
        if (from == _skillSlots) return [];
        var gem = _gemTable.FindHash(entry.Item.TypeHash)!;
        if (gem.Kind is not Poe2Gems.SupportKind)
        {
            byte slot = byte.MaxValue;
            for (int i = 0; i < target.Length && slot == byte.MaxValue; i++)
                if (target[i] < InstanceGemsPoe2.SkillSlotCount) slot = (byte)target[i];
            for (int i = 0; i < target.Length && slot == byte.MaxValue; i++)
                if (_skillSlots.Items.FirstOrDefault(e => e.Id == target[i]) is { } at) slot = at.X;
            if (slot == byte.MaxValue && drag.E < InstanceGemsPoe2.SkillSlotCount) slot = drag.E;
            if (slot == byte.MaxValue && drag.F < InstanceGemsPoe2.SkillSlotCount) slot = drag.F;
            if (slot == byte.MaxValue)
                slot = Enumerable.Range(0, InstanceGemsPoe2.SkillSlotCount).Select(s => (byte)s).FirstOrDefault(s => !_gems.ContainsKey(s), byte.MaxValue);
            if (slot >= InstanceGemsPoe2.SkillSlotCount) return [];
            var moved = GemFromInventoryToSlot(from, entry, gem, slot);
            return moved;
        }
        // A support gem: find the target skill gem's slot and the socket.
        byte targetSlot = byte.MaxValue;
        int slotFrom = -1;
        // The target names the socketed skill gem's item (as the socket clicks 0x39 / 0x38 do) or a slot number; a value
        // of the skill slots' own inventory id (63) leaves the slot in the other target number.
        for (int i = 0; i < target.Length && targetSlot == byte.MaxValue; i++)
            if (_skillSlots.Items.FirstOrDefault(e => e.Id == target[i]) is { } hit && _gems.ContainsKey(hit.X)) { targetSlot = hit.X; slotFrom = i; }
        for (int i = 0; i < target.Length && targetSlot == byte.MaxValue; i++)
            if (target[i] < InstanceGemsPoe2.SkillSlotCount && _gems.ContainsKey((byte)target[i])) { targetSlot = (byte)target[i]; slotFrom = i; }
        if (targetSlot == byte.MaxValue && target.Contains(_skillSlots.InventoryId))
            for (int i = 0; i < target.Length; i++)
                if (target[i] < InstanceGemsPoe2.SkillSlotCount) { targetSlot = (byte)target[i]; slotFrom = i; break; }
        if (targetSlot == byte.MaxValue || !_gems.ContainsKey(targetSlot)) return [];
        var sockets = _supports.TryGetValue(targetSlot, out var existing) ? existing : new SortedDictionary<int, (Poe2Gems.Gem Gem, int Level)>();
        var candidates = new List<int>();
        if (drag.F < InstanceGemsPoe2.SupportSocketCount) candidates.Add(drag.F);
        if (drag.E < InstanceGemsPoe2.SupportSocketCount) candidates.Add(drag.E);
        for (int i = 0; i < target.Length; i++)
            if (i != slotFrom && target[i] < InstanceGemsPoe2.SupportSocketCount) candidates.Add((int)target[i]);
        int socket = candidates.FirstOrDefault(s => !sockets.ContainsKey(s), -1);
        if (socket < 0) socket = Enumerable.Range(0, InstanceGemsPoe2.SupportSocketCount).FirstOrDefault(s => !sockets.ContainsKey(s), -1);
        if (socket < 0) return [];
        return InstallPanelSupport(from, entry, gem, gem.SupportLevel(entry.Item.GemExperience), targetSlot, socket);
    }

    private IReadOnlyList<byte[]> InstallPanelSupport(Poe2Inventory from, Poe2Inventory.Entry entry,
        Poe2Gems.Gem gem, int level, byte targetSlot, int socket)
    {
        var sockets = _supports.TryGetValue(targetSlot, out var existing) ? existing : new SortedDictionary<int, (Poe2Gems.Gem Gem, int Level)>();
        if (sockets.ContainsKey(socket) || sockets.Values.Any(s => s.Gem.Row == gem.Row)) return [];
        if (!SupportsPoe2.Compatible(_gems[targetSlot].Gem, [.. sockets.Values, (gem, level)]).Any(s => s.Gem.Row == gem.Row)) return [];
        if (_skillSlots.Items.FirstOrDefault(e => e.X == targetSlot) is not { } slotEntry) return [];
        if (from.Take(entry.Id, 1) is not { } taken) return [];
        var messages = new List<byte[]> { taken };
        sockets[socket] = (gem, level);
        _supports[targetSlot] = sockets;
        if (_skillSlots.Replace(slotEntry.Id, SlotItem(targetSlot)) is { } renewed) messages.Add(renewed);
        if (GemSkill(InstanceGemsPoe2.FirstGemSkillId + targetSlot, InstanceGemsPoe2.HandOf(_player.Skills)) is { } skill)
        {
            _player = _player with { Skills = [.. (_player.Skills ?? []).Where(s => s.Id != skill.Id), skill] };
            messages.Add(InstanceGemsPoe2.ActorSkills(PlayerId, [skill]));
        }
        _onGems?.Invoke(EncodedGems());
        if (measure is not null) MeasureLoadout();
        ItemsChanged();
        return messages;
    }

    // A skill or spirit gem taken from a main-inventory (or other grid) cell into a free skill slot: the gem item leaves
    // its cell, the slot gets the item with its sockets and nested supports, the Actor gets the skill and the skill list
    // is sent, as UseSkillGem does for a right-click.
    private IReadOnlyList<byte[]> GemFromInventoryToSlot(Poe2Inventory from, Poe2Inventory.Entry entry, Poe2Gems.Gem gem, byte slot)
    {
        if (from == _skillSlots || _gems.ContainsKey(slot) || _skillSlots.Items.Any(e => e.X == slot)) return [];
        int level = gem.ItemLevel(entry.Item.GemExperience);
        var supports = SupportsOfItem(entry.Item);
        var item = SlotItem(gem, level, supports);
        if (InstanceGemsPoe2.Skill(gem, EquippedLevel(gem, level), slot, InstanceGemsPoe2.HandOf(_player.Skills), [.. supports.Values]) is not { } skill) return [];
        if (from.Take(entry.Id, 1) is not { } taken) return [];
        var messages = new List<byte[]> { taken };
        if (_skillSlots.Restore(item, 1, 1, slot, 0) is not { } placed)
        {
            if (from.Restore(entry.Item, entry.Width, entry.Height, entry.X, entry.Y) is { } back) messages.Add(back);
            return messages;
        }
        messages.Add(placed);
        _gems[slot] = (gem, level);
        if (supports.Count > 0) _supports[slot] = supports; else _supports.Remove(slot);
        _player = _player with { Skills = [.. (_player.Skills ?? []).Where(s => s.Id != skill.Id), skill] };
        _clientSkills.Add(skill.Id);
        messages.Add(InstanceGemsPoe2.ActorSkills(PlayerId, [skill]));
        messages.Add(SkillListUpdate([skill.Id]));
        _onGems?.Invoke(EncodedGems());
        if (measure is not null) MeasureLoadout();
        ItemsChanged();
        return messages;
    }
}
