namespace GameServer.Core.Accounts;

/// <param name="ClientDigestHash">PBKDF2 over the official client's password digest (SHA-256 of the UTF-16LE password),
/// so logins from the real client can be checked; null for accounts made before it existed until their next dev login.</param>
/// <param name="Poe2Stash">PoE2: the account's stash tabs' items (inventory id 0x800 + tab), saved with a character's
/// inventory by "set_items" (PORTING-POE2.md, wave 47). PoE1 keeps its stash in the Gateway's own saves.</param>
/// <param name="Poe2StashFolders">PoE2: the stash's folders, in order ("set_stash_folders"; PORTING-POE2.md, wave 53).</param>
/// <param name="Poe2ShopPoints">PoE2: the account's points for the in-game shop, a u32 as the client holds them, and
/// <paramref name="Poe2Microtransactions"/> the microtransactions it owns (MtxTypes HASH32s), both saved by "set_shop"
/// (PORTING-POE2.md, wave 56).</param>
/// <param name="Poe2StashTabs">PoE2: the stash tabs bought in the shop, in order, after the four free tabs (tab 4 is the
/// first; "set_stash_tabs", which saves the points with them; PORTING-POE2.md, wave 57).</param>
/// <param name="Poe2MysteryBoxes">PoE2: the account's unopened mystery boxes, one MtxTypes HASH32 per box (duplicates
/// are boxes of the same kind), saved by "set_mystery_boxes" (PORTING-POE2.md, wave 58).</param>
/// <param name="Poe2CharacterSlots">PoE2: the character slots the account bought in the shop (Extra Character Slot),
/// on top of <see cref="AccountService.MaxCharacters"/> ("set_character_slots"; PORTING-POE2.md, wave 59).</param>
/// <param name="Poe2Guild">PoE2: the account's guild (one, its leader the account), null without one ("set_guild";
/// wave 60).</param>
/// <param name="Poe2GuildStash">PoE2: the guild stash tabs' items (inventory id 0x900 + tab), saved with a character's
/// inventory by "set_items" (wave 60). Kept when the guild is left, so a new guild finds them again.</param>
/// <param name="Poe2StashSettings">PoE2: what the player set on the stash tabs beside their name and colour: order,
/// affinities, the public flag ("set_stash_settings"). A tab without an entry has the defaults; a save from before it has
/// none.</param>
public sealed record Account(Guid Id, string Name, string PasswordHash, string PasswordSalt, DateTimeOffset CreatedUtc,
    string? ClientDigestHash = null, IReadOnlyList<SavedItem>? Poe2Stash = null, IReadOnlyList<SavedStashFolder>? Poe2StashFolders = null,
    uint Poe2ShopPoints = 0, IReadOnlyList<uint>? Poe2Microtransactions = null,
    IReadOnlyList<SavedStashTab>? Poe2StashTabs = null, IReadOnlyList<uint>? Poe2MysteryBoxes = null,
    int Poe2CharacterSlots = 0, SavedGuild? Poe2Guild = null, IReadOnlyList<SavedItem>? Poe2GuildStash = null,
    IReadOnlyList<SavedStashTabSettings>? Poe2StashSettings = null);

/// <summary>A PoE2 guild as the account keeps it (wave 60): its name, tag and status message, its points (paid for guild
/// items in the shop), how many guild stash tabs it has, when it was made (Unix seconds) and the guild cosmetics it
/// owns (MtxTypes HASH32s).</summary>
public sealed record SavedGuild(string Name, string Tag, string Status = "", uint Points = 0, int Tabs = 1, long CreatedUnix = 0,
    IReadOnlyList<uint>? Microtransactions = null);

/// <summary>A PoE2 stash folder as the account keeps it (wave 53): its name and the normal tabs in it (tab indices). The
/// folder's own index in the client's tab list is the normal tabs' count plus its place in the account's list. Its colour
/// is the u32 the tab settings send (C→S 0xee; 0 the default), its position the one among the tab buttons (null: where its
/// first tab was).</summary>
public sealed record SavedStashFolder(string Name, IReadOnlyList<int> Tabs, uint Colour = 0, int? Position = null);

/// <summary>What the player set on a PoE2 stash tab beside its name and colour. <paramref name="Tab"/> is the storage index
/// (0 to 3 the free tabs, then the bought ones), which no reordering changes: the tab's items stay under inventory id
/// 0x800 + that index. <paramref name="Position"/> is its place among the tab buttons (null: after the placed ones, in
/// storage order), <paramref name="Affinities"/> a bitset of StashTabAffinities ids, <paramref name="Public"/> the settings'
/// "public" box.</summary>
public sealed record SavedStashTabSettings(int Tab, int? Position = null, uint Affinities = 0, bool Public = false);

/// <summary>A PoE2 stash tab bought in the shop (wave 57): its StashType row, its name and its colour (the u32 the tab
/// settings send, C→S 0xee; 0 the default). Its index is 4 + its place in the account's list; its items are in
/// <see cref="Account.Poe2Stash"/> under inventory id 0x800 + that index.</summary>
public sealed record SavedStashTab(byte Type, string Name, uint Colour = 0);

/// <summary>PoE1's classes are Characters.dat IntegerIds (0 to 6); PoE2's own six classes follow them (Poe2Classes maps
/// both to PoE2's Characters.datc64 rows).</summary>
public enum CharacterClass { Scion, Marauder, Ranger, Witch, Duelist, Templar, Shadow, Warrior, Sorceress, Huntress, Mercenary, Monk, Druid }

/// <param name="AreaId">Stored for compatibility with existing character saves.</param>
/// <param name="LastTown">WorldAreas Id of the last town the character entered (Auth records it when the Gateway resolves
/// a town ticket). Every official login starts there, as in the real game; null = never entered a town, which logs in at
/// <see cref="AccountService.StartingArea"/>.</param>
/// <param name="Portrait">The worn portrait (a MicrotransactionCharacterPortraitVariations variation, 0 = the class's):
/// the character list shows it (the Gateway reports picks with "set_portrait").</param>
/// <param name="QuestFlags">PoE2: the character's quest flags (QuestFlags.datc64 Ids), kept by the Gateway with
/// "set_quest_flags" (PORTING-POE2.md, wave 27). PoE1 keeps its own in the character saves.</param>
/// <param name="Waypoints">PoE2: the WorldAreas Ids whose waypoint the character has activated ("set_waypoints").</param>
/// <param name="Passives">PoE2: the allocated passive nodes (PassiveSkillGraphIds, "set_passives"; wave 28).</param>
/// <param name="Experience">PoE2: the character's total experience and <paramref name="Gold"/> its gold
/// ("set_progress", or "set_items" for a vendor trade; wave 29). PoE1 keeps both in the character saves.</param>
/// <param name="Gems">PoE2: the socketed skill gems (Poe2Gems.Encode, "set_gems"; wave 30).</param>
/// <param name="Items">PoE2: the main inventory's items and the one on the cursor ("set_items"; wave 31).</param>
/// <param name="SkillSlots">PoE2: the skill bar, one value per bound slot (slot &lt;&lt; 24 | skill id; "set_skill_slots").</param>
/// <param name="WeaponSet">PoE2: the active weapon set, 0 (I) or 1 (II) ("set_weapon_set"; wave 48).</param>
/// <param name="Poe2Cosmetics">PoE2: the worn cosmetics, one per MicrotransactionSlot ("set_cosmetics"; wave 56). The
/// owned ones are the account's (<see cref="Account.Poe2Microtransactions"/>), what is worn is the character's.</param>
/// <param name="Poe2Checkpoints">PoE2: the lit checkpoints per area ("set_checkpoints"): lit checkpoints are the
/// character's, kept between sessions (live 2026-11-29 they were only kept while the Gateway ran).</param>
/// <param name="Poe2Atlas">PoE2: the endgame Atlas's seed and completed nodes ("set_atlas"; wave 105).</param>
public sealed record Character(
    Guid Id, Guid AccountId, string Name, CharacterClass Class, int Level,
    string League, string AreaId, DateTimeOffset CreatedUtc, DateTimeOffset LastPlayedUtc, string? LastTown = null,
    ushort Portrait = 0, HardcoreDeathRecord? HardcoreDeath = null, IReadOnlyList<string>? QuestFlags = null,
    IReadOnlyList<string>? Waypoints = null, IReadOnlyList<int>? Passives = null, uint Experience = 0, uint Gold = 0,
    IReadOnlyList<int>? Gems = null, IReadOnlyList<SavedItem>? Items = null, IReadOnlyList<int>? SkillSlots = null,
    byte WeaponSet = 0, IReadOnlyList<SavedCosmeticPoe2>? Poe2Cosmetics = null,
    IReadOnlyList<SavedCheckpointsPoe2>? Poe2Checkpoints = null, SavedAtlasPoe2? Poe2Atlas = null);

/// <summary>A PoE2 character's endgame Atlas (wave 105, "set_atlas"; Game_POE2_ENDGAME=1): the seed of its node layout
/// (World.Poe2Atlas.Generate) and the nodes it has completed. Null on a character that never ran a map (older saves
/// load as before).</summary>
public sealed record SavedAtlasPoe2(uint Seed, IReadOnlyList<int> Completed);

/// <summary>A PoE2 area's lit checkpoints as the character record keeps them: the area's WorldAreas HASH16 and the lit
/// checkpoints' order among the area's checkpoints, in activation order.</summary>
public sealed record SavedCheckpointsPoe2(ushort Area, IReadOnlyList<int> Lit);

/// <summary>A worn PoE2 cosmetic as the character record keeps it (wave 56): the MicrotransactionSlot Id it fills, the
/// microtransaction (MtxTypes HASH32) and the pick's option byte.</summary>
public sealed record SavedCosmeticPoe2(byte Slot, uint Hash, byte Option = 0);

/// <summary>A PoE2 item as the character record keeps it (wave 31): its inventory id, cell, base type HASH32 and stack
/// size; since wave 39 also its item level (0: level 1, as a save without it), rarity (ItemRarity), level requirement
/// (null: the base's) and explicit mods, so a crafted item comes back as it was; since wave 42 its implicit mods' rolls
/// (null: rolled again from the base, as a save from before) and a rare item's name (Words HASH32s). Note keeps a
/// merchant listing. GemExperience stores the SkillGem value for a loose gem (a support's level).</summary>
public sealed record SavedItem(uint InventoryId, byte X, byte Y, uint TypeHash, int Stack, byte ItemLevel = 0, byte Rarity = 0,
    int? RequiredLevel = null, IReadOnlyList<SavedMod>? Mods = null, IReadOnlyList<SavedMod>? Implicits = null,
    IReadOnlyList<uint>? Name = null, bool Unidentified = false, SavedCraft? Craft = null, string? Note = null,
    int GemExperience = 0);

/// <summary>A PoE2 character's total experience and gold, saved together.</summary>
public sealed record SavedProgress(uint Experience, uint Gold);

/// <summary>A mod of a <see cref="SavedItem"/>: its Mods HASH16 and rolled values, one per stat.</summary>
public sealed record SavedMod(ushort Hash, IReadOnlyList<int> Values);

/// <summary>What PoE2 crafting changed on a <see cref="SavedItem"/> beyond its mods (wave 72): quality, corrupted (Vaal
/// Orb), the fractured mod count (Fracturing Orb), mirrored (a Mirror of Kalandra copy), the corruption implicits (the
/// enchant list), sockets (0: empty, else the nested item's type HASH32) and the armour's defence roll (Sacred Orb).
/// Jewels retain the full item by socket index, including any rolls and name. Older saves only have hashes. A nested item
/// the loaded data does not know stays here as it is (UnresolvedSocket).</summary>
public sealed record SavedCraft(byte Quality = 0, bool Corrupted = false, byte Fractured = 0, bool Mirrored = false,
    IReadOnlyList<SavedMod>? Enchants = null, IReadOnlyList<uint>? Sockets = null, byte DefenceRoll = 0,
    IReadOnlyDictionary<int, SavedItem>? Jewels = null, IReadOnlyDictionary<int, SavedItem>? InherentSupports = null,
    uint Foresight = 0);                                             // the seed of Hinekora's Lock (Item.Foresight), 0 without one

/// <summary>A committed Hardcore death. The source league is retained after migration.
/// Stored with the account's character record, separately from mutable inventory/progress saves.</summary>
public sealed record HardcoreDeathRecord(string SourceLeague, DateTimeOffset AtUtc, bool PermanentlyDead);

public sealed record Session(string Token, Guid AccountId, DateTimeOffset IssuedUtc, DateTimeOffset ExpiresUtc);
