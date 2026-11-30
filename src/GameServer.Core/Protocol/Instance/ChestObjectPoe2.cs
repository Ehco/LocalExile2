namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// A PoE2 chest or breakable container (PORTING-POE2.md, wave 68): a Chests.datc64 row (MossyChest11, MossyBoulder1, the
/// Ezomyte figurines) or an .ot type with a Chest component (Clearfell's CampsiteChest), created with S→C 0x2f7 under
/// <c>ObjectTypeHash(TypePath)</c>. The client's GameObjectRegister files every Chests row under its Id on its
/// InheritsFrom .ot (loader <c>0x141e83130</c>, stride 0x19a, base at row +0xd1), so a row without an .ot of its own has
/// Chest.ot's components. The blob, per component in the type's .ot order (data/poe2/chests.json, scripts/re/poe2/chests.py):
/// <list type="bullet">
/// <item>Positioned: 17 bytes as the other server objects'; Animated: u8 1 + the row's model (Chest.ot names none);</item>
/// <item>Chest: 3 bytes. Build 26744644's ClientChest/Chest vtable <c>0x1434e6be8</c> (factory <c>0x141dc4df0</c>, ctor
/// <c>0x141dc5220</c>): slot 19 (the creation reader, as for the other components) is <c>0x141dc50d0</c>: u8 flags (bit 0
/// opened → +0x168, bit 1 → +0x169, bit 2 → +0x16a, bit 3 → +0x16c, bit 4 → +0x16b), u8 → +0x16d, u8 → +0x16e, then the
/// vtable's +0x108; slot 17 <c>0x141dc4ff0</c> writes exactly those 3 bytes. Slot 20 (the update reader) is <c>ret 0</c>:
/// a Chest component update carries nothing, so the opening goes as the object created again with bit 0 set (as PoE1's,
/// Agents/docs/protocol/12-quests.md). Slot 24 <c>0x141dc56c0</c> (the client's own open) refuses while +0x169 or
/// +0x16b is set: those two are sent 0.</item>
/// <item>Stats: an empty table (7 bytes); ObjectMagicProperties: a normal object's 4 bytes (wave 49), or with
/// <see cref="SendRarity"/> the rarity bits and the identified bit (unverified); InteractionAction: u8 0;</item>
/// <item>StateMachine (CampsiteChest's <c>open</c>): u8 count, u8 0 timers, per state a compact value and u8 2;
/// MinimapIcon: u8 2 (shown); Transitionable: u8 1 closed, 2 opened (unverified); BaseEvents: nothing.</item>
/// </list>
/// Then the tasks byte. Nothing of this has been seen live: the Gateway sends chests only with <c>Game_POE2_CHESTS=1</c>.
/// </summary>
public sealed record ChestObjectPoe2(string TypePath, int GridX, int GridY, IReadOnlyList<string> Components, float Rotation = 0,
    string? Model = null)
{
    static readonly HashSet<string> Supported =
        ["Positioned", "BaseEvents", "Animated", "Chest", "Stats", "ObjectMagicProperties", "InteractionAction",
         "StateMachine", "MinimapIcon", "Transitionable"];

    /// <summary>Whether <see cref="Blob"/> can write a type with these components: Positioned first, a Chest, nothing
    /// unknown.</summary>
    public static bool CanSerialize(IReadOnlyList<string> components) => components.Count > 0 && components[0] == "Positioned" &&
        components.Contains("Chest") && components.All(Supported.Contains);

    /// <summary>The Chest component's bit 0: the chest has been opened (or the breakable broken).</summary>
    public bool Opened { get; init; }

    /// <summary>Opened by a hit (Chests column _8: urns, boulders, baskets, figurines) rather than by a click.</summary>
    public bool Breakable { get; init; }

    /// <summary>How many times its drop is rolled (Chests column _6: 10 for a chest, 2 for a boulder, 1 for an urn).</summary>
    public int Drops { get; init; } = 1;

    /// <summary>Its rarity: 0 normal, 1 magic, 2 rare (the .ot's Chest rarity, or rolled for a *MagicAndRare row).</summary>
    public byte Rarity { get; init; }

    /// <summary>Write the rarity into ObjectMagicProperties (u16 flags: rarity in bits 0–2, bit 3 identified); off: the
    /// normal 4 bytes whatever the rarity (the rarity then only changes the drops).</summary>
    public bool SendRarity { get; init; }

    /// <summary>Positioned's object_size (Chest.ot 1): the reach of a click is measured from its edge.</summary>
    public int ObjectSize { get; init; } = 1;

    /// <summary>A quest chest's item (wave 102, Poe2QuestObjects: Una's Lute Box gives the Lute, its Chests row's
    /// BaseItemTypesKey), dropped once on opening unless the character has had it; null for none.</summary>
    public string? QuestDrop { get; init; }

    /// <summary>The quest flags opening it sets (the Lute Box: UnaLuteSeenLute).</summary>
    public IReadOnlyList<string> QuestFlags { get; init; } = [];

    /// <summary>No rolled loot (QuestChest.ot's drop_slots = 0): only <see cref="QuestDrop"/>.</summary>
    public bool NoLoot { get; init; }

    /// <summary>The StateMachine's shared states and their values, in .ot order.</summary>
    public IReadOnlyList<(string Name, int Value)> States { get; init; } = [];

    /// <summary>The index of a component in the blob (what a component update 0x2f9 names); -1 without it.</summary>
    public int ComponentIndex(string component) => Components.ToList().IndexOf(component);

    /// <summary>The chest opened: bit 0 set, and its StateMachine's <c>open</c> state (CampsiteChest, HagCauldron) at 1.</summary>
    public ChestObjectPoe2 Open() => this with
    {
        Opened = true,
        States = [.. States.Select(s => s.Name == "open" ? (s.Name, 1) : s)],
    };

    /// <summary>The Chest component's 3 bytes (reader 0x141dc50d0).</summary>
    public byte[] ChestData() => [(byte)(Opened ? 1 : 0), 0, 0];

    public byte[] Blob()
    {
        if (!CanSerialize(Components)) throw new ArgumentException($"unsupported components: {string.Join(", ", Components)}");
        var w = new BlobWriter();
        w.U8(0x02);         // object flags: in the wake zone
        w.U8(0);            // base data entry count
        foreach (string c in Components)
        {
            switch (c)
            {
                case "Positioned": w.I32(GridX).I32(GridY).F32(Rotation).U16(0).U8(0).U8(0).U8(0); break;
                case "Animated": if (Model is null) w.U8(0); else w.U8(1).WStr32(Model); break;
                case "Chest": w.Bytes(ChestData()); break;
                case "Stats": w.Stats(null).U32(0).U8(0).U8(0); break;
                case "ObjectMagicProperties":
                    // The base magic properties (u16 flags: bits 0-2 rarity, bit 3 identified; u8), then the component's
                    // own u8 flags, as a monster's (MonsterObjectPoe2.WriteMagicProperties).
                    if (SendRarity && Rarity != 0) { MagicProperties.Write(w, Rarity, identified: true, [], poe2: true); w.U8(0); }
                    else w.U16(0).U8(0).U8(0);
                    break;
                case "InteractionAction": w.U8(0); break;
                case "MinimapIcon": w.U8(0x02); break;
                case "Transitionable": w.U8((byte)(Opened ? 2 : 1)); break;
                case "StateMachine":
                    w.U8((byte)States.Count).U8(0);
                    foreach (var (_, v) in States) w.CompactI(v).U8(0x02);
                    break;
                // BaseEvents: no data.
            }
        }
        w.U8(0);            // tasks
        return w.ToArray();
    }
}
