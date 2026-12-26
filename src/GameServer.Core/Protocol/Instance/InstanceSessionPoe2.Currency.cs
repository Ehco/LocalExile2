using GameServer.Core.Accounts;
using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>Currency used on items (PORTING-POE2.md, wave 39): C→S 0x8f names the orb and the target, the server rolls
/// the change (<see cref="Poe2Currency"/>), replaces the target and spends one orb, each as an inventory change (0xde).
/// The crafted item is saved with its rarity and mods (<see cref="SavedItem"/>), the main hand's too.</summary>
public sealed partial class InstanceSessionPoe2
{
    private Poe2ModTable _modTable = Poe2ModTable.Empty;

    private void InitCurrency(Poe2ModTable? mods) => _modTable = mods ?? Poe2ModTable.Empty;

    /// <summary>The spell the main hand grants (the wand's Chaos Bolt) as the server hits with it, or null.</summary>
    public AttackPoe2? WeaponSpell { get { lock (_lock) return _player.Skills?.FirstOrDefault(s => s.Id == Poe2StartingSkills.WeaponGrantedSkillId)?.Spell; } }

    /// <summary>The inventories an orb and its target may be in: the main inventory, the cursor and the equipment.</summary>
    private Poe2Inventory? CraftingInventoryOf(uint id) => InventoryOf(id);

    /// <summary>The crafting data (wave 72: essences, runes, the Greater / Perfect orbs' minimum levels); the Gateway's
    /// data/poe2/crafting.json by default.</summary>
    public Poe2CraftingData CraftingData { get; set; } = Poe2CraftingData.Shared;

    /// <summary>The unique an Orb of Chance makes of a base, or null when it destroys the item (the unique items' code
    /// sets it); without it the Orb of Chance is refused.</summary>
    public Func<Poe2Items.ItemType, Random, Item?>? UniqueRoller { get; set; }

    /// <summary>Whether Hinekora's Lock may be used (Game_POE2_HINEKORAS_LOCK, off by default). An item that is locked stays
    /// so either way.</summary>
    public bool HinekorasLock { get; set; }

    // The omens set active by a right-click (0x70) in the main inventory, by item id (wave 72). The Toggleable
    // component's wire is not known: the client is not told, the server applies them to the next matching currency.
    private readonly HashSet<uint> _activeOmens = [];

    /// <summary>The active omens' item types (Ids).</summary>
    public IReadOnlyList<string> ActiveOmens { get { lock (_lock) return [.. ActiveOmenEntries().Select(o => o.Type.Id)]; } }

    private IEnumerable<(Poe2Inventory.Entry Entry, Poe2Items.ItemType Type)> ActiveOmenEntries() =>
        _mainInventory.Items.Where(e => _activeOmens.Contains(e.Id))
            .Select(e => (e, _itemTypesByHash.GetValueOrDefault(e.Item.TypeHash))).Where(p => p.Item2 is not null).Select(p => (p.e, p.Item2!));

    /// <summary>1.0 stores toggleable omens under Currency. Also accept the older Omens path.</summary>
    public static bool IsOmen(Poe2Items.ItemType type) =>
        type.Id.Contains("/Omens/", StringComparison.Ordinal) ||
        (type.Id.StartsWith("Metadata/Items/Currency/Omen", StringComparison.Ordinal) && type.Components.Contains("Toggleable"));

    // C→S 0x70 on an omen: it becomes active, or inactive again. Nothing is sent (see _activeOmens).
    private IReadOnlyList<byte[]> ToggleOmen(uint itemId)
    {
        if (!_activeOmens.Remove(itemId)) _activeOmens.Add(itemId);
        return [];
    }

    // C→S 0x8f: the target is replaced by what the orb makes of it (a new item id, as PoE1's server does: the client
    // replaces an item only by a removal and an addition), then one orb leaves its stack. An unknown item, an orb used on
    // itself, a currency without an effect here or a target it cannot change gets no answer and spends nothing. Wave 72:
    // every currency of Poe2Crafting; the Orb of Chance may destroy the target (0xde removal; refused on worn items), the
    // Mirror of Kalandra puts a mirrored copy in the main inventory (refused without room), and each omen the use
    // consumed leaves its stack.
    // With a preview's number the use is only answered with what it would make (0x2d1), and refused on an item that is not
    // locked: there the outcome is not settled yet.
    private IReadOnlyList<byte[]> UseItemOn(InstanceItemsPoe2.UseOn use, ushort? preview = null)
    {
        if (CraftingInventoryOf(use.InventoryId) is not { } from || from.Find(use.ItemId) is not { } orb) return [];
        if (CraftingInventoryOf(use.TargetInventoryId) is not { } into || into.Find(use.TargetId) is not { } target) return [];
        // ClientStrings.ItemErrorInAsyncTrade: a listed item cannot be modified. This includes
        // spending from a priced stack. An ordinary stash item or a withdrawn listing remains usable.
        if (ReferenceEquals(orb, target) || (orb.Item.Note is not null && IsMerchantTab(from))
            || (target.Item.Note is not null && IsMerchantTab(into))) return [];
        if (_itemTypesByHash.GetValueOrDefault(orb.Item.TypeHash) is not { } orbType
            || _itemTypesByHash.GetValueOrDefault(target.Item.TypeHash) is not { } targetType || target.Item.HasUnresolvedSocket) return [];
        var omens = ActiveOmenEntries().ToList();
        if (preview is not null && target.Item.Foresight == 0) return [];
        var context = new Poe2Crafting.Context(_modTable, _random)
        {
            Data = CraftingData, Omens = [.. omens.Select(o => o.Type.Id)], TypeOf = id => _itemTypes.GetValueOrDefault(id), Unique = UniqueRoller,
            Locks = HinekorasLock,
        };
        if (Poe2Crafting.Apply(orbType.Id, target.Item, targetType, context) is not { } outcome) return [];
        bool worn = EquipmentOf(use.TargetInventoryId) is not null;
        if (outcome.Kind == Poe2Crafting.OutcomeKind.Destroyed && worn) return [];
        if (outcome.Kind == Poe2Crafting.OutcomeKind.Copied && _mainInventory.FreeCell(targetType.Width, targetType.Height) is null) return [];
        if (preview is ushort number)
            return [InstanceForesightPoe2.Result(number, outcome.Kind == Poe2Crafting.OutcomeKind.Destroyed ? null : outcome.Item)];
        var sheet = worn ? CurrentSheet().Stats : null;
        byte[]? change = outcome.Kind switch
        {
            Poe2Crafting.OutcomeKind.Destroyed => into.Remove(target.Id),
            Poe2Crafting.OutcomeKind.Copied => _mainInventory.Add(outcome.Item, targetType.Width, targetType.Height, 1),
            _ => into.Replace(target.Id, outcome.Item),
        };
        if (change is null || from.Take(orb.Id, 1) is not { } spent) return [];
        List<byte[]> replies = [change, spent];
        foreach (string used in outcome.OmensUsed ?? [])
            if (omens.FirstOrDefault(o => o.Type.Id == used || o.Type.Id.EndsWith("/" + used, StringComparison.Ordinal)) is { Entry: { } omen }
                && _mainInventory.Find(omen.Id) is { } still)
            {
                if (_mainInventory.Take(still.Id, 1) is { } omenChange) replies.Add(omenChange);
                if (_mainInventory.Find(still.Id) is null) _activeOmens.Remove(still.Id);
            }
        if (worn) ForgetCombatStats();
        ItemsChanged();
        // Local weapon values are also embedded in attack records, separate from the character sheet.
        if (into == MainHandInventory && EquippedHands() != _handsWorn)
            replies.AddRange(EquipmentChanged());
        else
        {
            if (into == MainHandInventory) WeaponModsChanged();
            if (sheet is not null && !sheet.SequenceEqual(CurrentSheet().Stats)) replies.AddRange(EquipmentStatsMessages());
        }
        return replies;
    }

    // C→S 0x2ce: what a currency would make of a locked item. Nothing changes; a use the server would refuse is answered as
    // failed, and so are the two forms whose use it does not know (0x2cf, 0x2d0).
    private IReadOnlyList<byte[]> Foresee(InstanceForesightPoe2.Request request) =>
        request.Use is { } use && UseItemOn(use, request.Number) is { Count: > 0 } result ? result : [InstanceForesightPoe2.Failure(request.Number)];

    // C→S 0x90: as 0x8f, with the first item of the currency's type in the main inventory.
    private IReadOnlyList<byte[]> UseTypeOn(InstanceItemsPoe2.UseTypeOn use) =>
        _mainInventory.Items.FirstOrDefault(e => e.Item.TypeHash == use.TypeHash) is { } orb
            ? UseItemOn(new(_mainInventory.InventoryId, orb.Id, use.TargetInventoryId, use.TargetId)) : [];

    private SavedItem Saved(uint inventoryId, Poe2Inventory.Entry e) => Saved(inventoryId, e.X, e.Y, e.Item);

    private SavedItem Saved(uint inventoryId, byte x, byte y, Item item)
    {
        List<SavedMod> Of(ModSection section) =>
            [.. item.Mods.Where(m => m.Section == section).Select(m => new SavedMod(m.Hash, [.. m.Values]))];
        var mods = Of(ModSection.Explicit);
        var implicits = Of(ModSection.Implicit);
        return new(inventoryId, x, y, item.TypeHash, item.StackSize,
            ItemLevel: item.ItemLevel == 1 ? (byte)0 : item.ItemLevel, Rarity: (byte)item.Rarity,
            RequiredLevel: item.RequiredLevel, Mods: mods.Count > 0 ? mods : null, Implicits: implicits.Count > 0 ? implicits : null,
            Name: item.NameWords.Count > 0 ? [.. item.NameWords] : null, Unidentified: !item.Identified, Craft: SavedCraftOf(item),
            Note: string.IsNullOrEmpty(item.Note) ? null : item.Note, GemExperience: item.GemExperience);
    }

    /// <summary>What crafting changed beyond the mods (wave 72): quality, corruption, fractured mods, a mirror copy, the
    /// corruption implicit (enchant list), the defence roll and equipment sockets. Keep the old hash array for
    /// runes and old saves. Jewels can carry mods, so keep the whole nested item too. A skill gem's support sockets
    /// are kept on the gem item itself when it is not in a skill slot (taken off the skill panel into the inventory),
    /// with each support's full item (a support's SkillGem i32 is its level, and the saved hash list alone loses it).</summary>
    private SavedCraft? SavedCraftOf(Item item)
    {
        var enchants = item.Mods.Where(m => m.Section == ModSection.Enchant).Select(m => new SavedMod(m.Hash, [.. m.Values])).ToList();
        bool socketed = (item.Components.Contains("Mods") || item.Components.Contains("SkillGem")) && item.Components.Contains("Sockets");
        var sockets = socketed && item.Sockets.Count > 0
            ? item.Sockets.Select(s => s.Gem?.TypeHash ?? s.Unresolved?.TypeHash ?? 0u).ToList() : null;
        Dictionary<int, SavedItem>? supports = null;
        if (item.InherentSkill is { } skill)
            for (int i = 0; i < skill.Sockets.Count; i++)
                if ((skill.Sockets[i].Gem is { } support ? Saved(0, 0, 0, support) : skill.Sockets[i].Unresolved?.Saved) is { } record)
                    (supports ??= [])[i] = record;
        Dictionary<int, SavedItem>? gemSupports = null;
        if (item.Components.Contains("SkillGem"))
            for (int i = 0; i < item.Sockets.Count; i++)
                if (item.Sockets[i].Gem is { } support) (gemSupports ??= [])[i] = Saved(0, 0, 0, support);
        if (item.Quality == 0 && !item.Corrupted && item.FracturedCount == 0 && !item.Mirrored && enchants.Count == 0 && sockets is null && supports is null
            && gemSupports is null && item.DefenceBaseRoll == 0 && item.Foresight == 0) return null;
        Dictionary<int, SavedItem>? jewels = null;
        if (sockets is not null)
            for (int i = 0; i < sockets.Count; i++)
                if (item.Sockets[i].Gem is { } gem && _itemTypesByHash.TryGetValue(gem.TypeHash, out var type) && Poe2Items.IsJewel(type))
                    (jewels ??= [])[i] = Saved(0, 0, 0, gem);
                else if (item.Sockets[i].Unresolved?.Saved is { } record) (jewels ??= [])[i] = record;
        return new(item.Quality, item.Corrupted, item.FracturedCount, item.Mirrored, enchants.Count > 0 ? enchants : null,
            sockets, item.DefenceBaseRoll, jewels, supports, item.Foresight, gemSupports);
    }

    // Restore only known types; a socket keeps the record of any other (UnresolvedSocket). A nested jewel or support
    // gem uses the same mod checks as a loose one. Ignore any deeper sockets.
    private ItemSocket RestoredSocket(SavedCraft craft, int index, uint hash, SocketColour colour)
    {
        if (hash == 0) return new(colour);
        var jewel = craft.Jewels?.GetValueOrDefault(index) is { } record && record.TypeHash == hash ? record : null;
        if (RestorableType(hash) is not { } type || jewel is not null && IsUnresolvedUnique(jewel))
            return new(colour) { Unresolved = new(hash, jewel) };
        if (type.Components.Contains("SkillGem") && craft.GemSupports?.GetValueOrDefault(index) is { } support && support.TypeHash == hash)
            return new(colour, Restored(type, support with { Stack = 1, Craft = null }));
        if (Poe2Items.IsJewel(type) && jewel is not null)
        {
            var state = jewel.Craft is { } saved ? saved with { Sockets = null, Jewels = null } : null;
            return new(colour, Restored(type, jewel with { Stack = 1, Craft = state }));
        }
        return new(colour, Poe2Items.Create(type));
    }

    private Item WithCraft(Item item, SavedCraft? craft)
    {
        if (craft is null) return item;
        var enchants = (craft.Enchants ?? []).Select(m => new ItemMod(ModSection.Enchant, m.Hash, [.. m.Values])).Where(_modTable.Fits);
        var colour = _itemTypesByHash.TryGetValue(item.TypeHash, out var host) && Poe2Items.IsBejewelled(host)
            ? Poe2Items.JewelSocketColour : Poe2Crafting.AugmentSocketColour;
        var sockets = (craft.Sockets ?? []).Select((hash, i) => RestoredSocket(craft, i, hash, colour)).ToList();
        if (item.InherentSkill is { } skill && craft.InherentSupports is { Count: > 0 } supports)
        {
            var slots = skill.Sockets.ToArray();
            foreach (var (index, saved) in supports)
            {
                if ((uint)index >= slots.Length) continue;
                if (RestorableType(saved.TypeHash) is not { } type
                    || !type.Components.Contains("SkillGem") || _gemTable.FindHash(saved.TypeHash)?.Kind != Poe2Gems.SupportKind)
                {
                    slots[index] = slots[index] with { Unresolved = new(saved.TypeHash, saved) };
                    continue;
                }
                var nested = Restored(type, saved with { Stack = 1, Craft = null });
                slots[index] = slots[index] with { Gem = nested with { Quality = saved.Craft?.Quality ?? 0, Corrupted = saved.Craft?.Corrupted ?? false } };
            }
            item = item with { InherentSkill = skill with { Sockets = slots } };
        }
        int explicits = item.Mods.Count(m => m.Section == ModSection.Explicit);
        return item with
        {
            Quality = Math.Min(craft.Quality, (byte)Poe2Crafting.MaximumQuality), Corrupted = craft.Corrupted, Mirrored = craft.Mirrored,
            FracturedCount = (byte)Math.Min(craft.Fractured, explicits), Mods = [.. item.Mods, .. enchants],
            Sockets = sockets.Count > 0 ? sockets : item.Sockets,
            DefenceBaseRoll = item.Components.Contains("Armour") ? Math.Min(craft.DefenceRoll, Item.MaximumDefenceBaseRoll) : (byte)0,
            Foresight = craft.Foresight,
        };
    }

    /// <summary>An item of the type as saved: its stack, item level and level requirement, its implicits (the saved rolls
    /// that are still the type's, or the type's fixed roll for a save without them: wave 42), and as a magic or rare item
    /// the explicit mods the mod table still knows with a value per stat (an unknown mod would stop the client) and a
    /// rare's name.</summary>
    private Item Restored(Poe2Items.ItemType type, SavedItem saved) =>
        RestoredItem(type, saved) is var item && !string.IsNullOrEmpty(saved.Note) ? item with { Note = saved.Note } : item;

    // A known hash may still need a component the writer cannot encode (for example, Toggleable).
    // Keep the original record in overflow or in its unresolved socket until it can be sent intact.
    private Poe2Items.ItemType? RestorableType(uint hash) =>
        _itemTypesByHash.TryGetValue(hash, out var type) && Item.CanSerialize(type.Components) ? type : null;

    // A saved unique whose name word is not in the loaded table (data/poe2/uniques.json missing or older than the save).
    // Restored knows only its base, and the next save would then lose the unique for good. The inventory, the stash and the
    // guild stash keep the record aside instead, as an unknown type's, and try it again on the next entry.
    private static bool IsUnresolvedUnique(SavedItem saved) =>
        saved.Rarity == (byte)ItemRarity.Unique && saved.Name is [uint word, ..] && Poe2Uniques.Current.ByWord(word) is null;

    private Item RestoredItem(Poe2Items.ItemType type, SavedItem saved)
    {
        var item = Poe2Items.Create(type, saved.Stack);
        if (saved.GemExperience > 0 && item.Components.Contains("SkillGem"))
            item = item with { GemExperience = saved.GemExperience };
        if (saved.ItemLevel > 0) item = item with { ItemLevel = saved.ItemLevel };
        if (saved.RequiredLevel is int required) item = item with { RequiredLevel = required };
        if (saved.Implicits is { } implicits)
            item = item with { Mods = [.. implicits.Select(m => new ItemMod(ModSection.Implicit, m.Hash, [.. m.Values])).Where(m => Poe2Items.ImplicitFits(type, m))] };
        // A unique (wave 70): its name word names it in Poe2Uniques, which keeps the mods that are still its own; its
        // crafted state (wave 72: quality, corruption, sockets ...) comes back on top.
        if (saved.Rarity == (byte)ItemRarity.Unique && saved.Name is [uint word, ..])
            return WithCraft(WithInherentSkill(Poe2Uniques.Current.Restore(item, word, (saved.Implicits ?? []).Concat(saved.Mods ?? [])
                .Select(m => new ItemMod(ModSection.Explicit, m.Hash, [.. m.Values])), !saved.Unidentified) ?? item), saved.Craft);
        var mods = (saved.Mods ?? []).Select(m => new ItemMod(ModSection.Explicit, m.Hash, [.. m.Values])).Where(_modTable.Fits).ToList();
        // An item whose saved mods no longer fit comes back normal; one saved without any (an Orb of Annulment took the
        // last) keeps its rarity and name.
        if (saved.Rarity is not ((byte)ItemRarity.Magic or (byte)ItemRarity.Rare) || mods.Count == 0 && saved.Mods is { Count: > 0 })
            return WithCraft(item, saved.Craft);
        return WithCraft(item with
        {
            Rarity = (ItemRarity)saved.Rarity, Identified = !saved.Unidentified, Mods = [.. item.Mods, .. mods],
            NameWords = saved.Rarity == (byte)ItemRarity.Rare ? saved.Name ?? [] : [],
        }, saved.Craft);
    }

    // The main hand's granted spell takes the weapon's mods (Poe2Currency.WithWeaponMods): its base values are the
    // type's (Poe2StartingSkills.Granted), so a change of mods never compounds.
    private void WeaponModsChanged()
    {
        if (MainHandInventory.Items.FirstOrDefault() is not { } weapon || _itemTypesByHash.GetValueOrDefault(weapon.Item.TypeHash) is not { } type
            || Poe2StartingSkills.Granted(type)?.Spell is not { } spell
            || _player.Skills?.FirstOrDefault(s => s.Id == Poe2StartingSkills.WeaponGrantedSkillId) is not { } granted) return;
        var scaled = granted with { Spell = Poe2Currency.WithWeaponMods(spell, weapon.Item, _modTable) };
        _player = _player with { Skills = [.. _player.Skills.Select(s => s.Id == granted.Id ? scaled : s)] };
    }
}
