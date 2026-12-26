using GameServer.Core.Protocol.Login;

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
/// vtable's +0x108; slot 17 <c>0x141dc4ff0</c> writes exactly those 3 bytes. Slots 20 and 22 (the update readers) are <c>ret 0</c>:
/// a Chest component update (0x2f9) carries nothing. The opening of an existing chest is its own message,
/// <see cref="OpenedId"/> (<see cref="OpenedMessage"/>), which plays the open animation; a chest created with bit 0 set
/// shows the animation's end. Slot 24 <c>0x141dc56c0</c> (the client's own open) refuses while +0x169 or +0x16b is set:
/// those two are sent 0.</item>
/// <item>Stats: an empty table (7 bytes); ObjectMagicProperties: identified (bit 3, as every object's,
/// <see cref="MagicProperties.WriteObjectPoe2"/>) with, under <see cref="SendRarity"/>, the rarity bits (unverified);
/// InteractionAction: u8 0;</item>
/// <item>StateMachine (CampsiteChest's <c>open</c>): u8 count, u8 0 timers, per state a compact value and u8 2;
/// MinimapIcon: u8 2 (shown); Transitionable: u8 1 closed, 2 opened (unverified); BaseEvents: nothing.</item>
/// </list>
/// Then the tasks byte.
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

    /// <summary>Its level line's height, lean, size and mirroring (<see cref="PositionedPoe2"/>), or null for none.</summary>
    public float? Height { get; init; }
    /// <inheritdoc cref="Height"/>
    public World.Poe2Pose? Pose { get; init; }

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

    /// <summary>The .ot chain's per_player_quest_flag_state rules (state, value, flag): the states they name follow the
    /// player's flags, not the opening (<see cref="ForFlags"/>).</summary>
    public IReadOnlyList<(string State, int Value, string Flag)> StateRules { get; init; } = [];

    /// <summary>The chest opened: bit 0 set, and its StateMachine's <c>open</c> state at 1 when that is the server's own
    /// (CampsiteChest's and BlacksmithChest's define_shared_checkpoint_state). A rule's state is left to the flags: Una's
    /// Lute Box's <c>open</c> is UnaLuteQuestDeliveredLute's (Lutebox.ot), and its
    /// <c>on_or_create_state_open_1</c> jumps to the end of the open clip (Delay 0.01, PlayAnimation( open ),
    /// GoToAnimationEnd, PauseAnimation): set by the opening, it cut the lid's animation (S→C 0x1e4) short.</summary>
    public ChestObjectPoe2 Open() => this with
    {
        Opened = true,
        States = [.. States.Select(s => s.Name == "open" && !StateRules.Any(r => r.State == s.Name) ? (s.Name, 1) : s)],
    };

    /// <summary>The StateMachine's .ot defaults, by state name (the type's sharedStates).</summary>
    public IReadOnlyList<(string Name, int Value)> StateDefaults { get; init; } = [];

    /// <summary>The chest with its rule states for a player with these flags: each named state at its .ot default
    /// unless a rule's flag is set (a later rule wins).</summary>
    public ChestObjectPoe2 ForFlags(IReadOnlySet<string> flags) => StateRules.Count == 0 ? this : this with
    {
        States = [.. States.Select(s => StateRules.Any(r => r.State == s.Name)
            ? (s.Name, StateRules.LastOrDefault(r => r.State == s.Name && flags.Contains(r.Flag)) is { Flag: not null } r ? r.Value
                : StateDefaults.FirstOrDefault(d => d.Name == s.Name).Value)
            : s)],
    };

    /// <summary>The Chest component's 3 bytes (reader 0x141dc50d0).</summary>
    public byte[] ChestData() => [(byte)(Opened ? 1 : 0), 0, 0];

    /// <summary>The StateMachine's data (as in the blob: u8 count, u8 0 timers, per state a compact value and u8 2), for
    /// its component update (0x2f9, the creation layout, as the checkpoints').</summary>
    public byte[] StateMachineData()
    {
        var w = new BlobWriter();
        WriteStateMachine(w);
        return w.ToArray();
    }

    /// <summary>Transitionable's u8 state, 1 closed and 2 opened (the same mapping as the blob's; unverified).</summary>
    public byte TransitionState => (byte)(Opened ? 2 : 1);

    /// <summary>S→C 0x1e4: a chest opened (world group; the world factory 0x142197070 builds it, class vtable
    /// 0x1435229d8).</summary>
    public const ushort OpenedId = 0x1e4;

    /// <summary>
    /// S→C <see cref="OpenedId"/>, the opening of a chest the client has (Steam build 26744644). Reader
    /// <c>0x141f7b0a0</c> (vtable slot 2; the writer <c>0x141f7b000</c> mirrors it): the object header (u32 object id,
    /// u32, u8, u16), u8 flags (bit 0 opened → message +0x20, bit 1 → +0x21, bit 2 → +0x22), u8 → +0x23, u32 opener
    /// object id (big-endian, → +0x24). The world handler <c>0x142143b00</c> finds the object by the header's id
    /// (<c>0x1421444a3</c>), switches on the message id (table at <c>0x142145bc4</c>: 0x1e4 → case <c>0x142145509</c>),
    /// takes the object's Chest (<c>0x140196dd0</c>) and copies the bytes to Chest +0x168 (opened), +0x169, +0x16e,
    /// +0x16b. When the opened bit turns on (it was clear), it looks up the opener and calls the chest's vtable +0xe8
    /// with it: ClientChest's <c>0x1416f0940</c>, which plays the open (Chest +0x110 = <c>0x141dc5810</c>, clip chosen
    /// by <c>0x141dc5c20</c>: the .ot's own name, else <c>open_front</c> / <c>open_left</c> / <c>open_right</c> /
    /// <c>open_back</c> by the opener's side when the model has them, else <c>open</c>) with the .ao's SoundEvents for
    /// that clip (a figurine's shatter sound at 0.41 s). The other bytes are sent as the creation's (0), so the
    /// handler's change calls (+0xf8, +0x108, +0x38) do not run.
    /// </summary>
    public static byte[] OpenedMessage(uint chestId, uint openerId) =>
        new LoginWriter().U16(OpenedId).U32(chestId).U32(0).U8(0).U16(0).U8(1).U8(0).U32(openerId).ToArray();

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
                case "Positioned": PositionedPoe2.Write(w, GridX, GridY, Rotation, Height, Pose); break;
                case "Animated": if (Model is null) w.U8(0); else w.U8(1).WStr32(Model); break;
                case "Chest": w.Bytes(ChestData()); break;
                case "Stats": w.Stats(null).U32(0).U8(0).U8(0); break;
                case "ObjectMagicProperties":
                    // The base magic properties (u16 flags: bits 0-2 rarity, bit 3 identified; u8), then the component's
                    // own u8 flags, as a monster's: always identified (MagicProperties.WriteObjectPoe2).
                    MagicProperties.WriteObjectPoe2(w, SendRarity ? Rarity : (byte)0);
                    break;
                case "InteractionAction": w.U8(Poe2Build.CanInteract); break;
                case "MinimapIcon": w.U8(0x02); break;
                case "Transitionable": w.U8(TransitionState); break;
                case "StateMachine": WriteStateMachine(w); break;
                // BaseEvents: no data.
            }
        }
        w.U8(0);            // tasks
        return w.ToArray();
    }

    void WriteStateMachine(BlobWriter w)
    {
        w.U8((byte)States.Count).U8(0);
        foreach (var (_, v) in States) w.CompactI(v).U8(0x02);
    }
}
