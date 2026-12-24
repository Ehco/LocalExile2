using System.Text.Json.Serialization;

namespace GameServer.Core.World;

/// <summary>
/// Positioned's quest-flag blocking (build 26744644): server-only objects whose .ot Positioned is <c>blocking = true</c>
/// with a quest-flag rule close a way until the player has a flag. The client parses the keys into the Positioned type
/// data itself (<c>0x141de43f0</c>: "block_quest_flag" <c>0x1434e96b8</c> stores an entry with +0x18 = 0,
/// "unblock_quest_flag" <c>0x1434e95d8</c> +0x18 = 1, "unblock_quest_flag_all" <c>0x1434e9728</c> +0x18/+0x1a = 1, two
/// 0x1b-byte entries at type +0x30) and applies them to its own walk against the player's quest flags; the server sends
/// the object and holds its own walk estimate at the same place (<see cref="Blocks"/>, <see cref="Footprint"/>).
/// <list type="bullet">
/// <item>The Grim Tangle's roots (<c>Metadata/QuestObjects/Four_Act1/GrimTangleRootsBlocking</c>, object_size 6,
/// unblock_quest_flag GrimTangleRootsUnblocked): four room lines of <c>1_6/Rooms/entrance_1.arm</c> ((171|180|189|198,
/// 129)), by the waypoint and the "Summon Una" point. The Grim Tangle Una's "Fey Spirits" (NPCTalk 162) script sets the
/// flag: <c>triggerer.Delay( 8.0, {SetQuestFlag(GrimTangleRootsUnblocked);})</c>, 8 seconds into her song
/// (<see cref="Protocol.Instance.NpcTalk.DelayedFlags"/>). QuestStates 55 "You have found roots
/// blocking the path forward through the Grim Tangle. They are impassable for now."</item>
/// <item>The memorial gate's blockers (<c>1_7/Objects/GraveyardArenaDoorBlocker</c>, object_size 6,
/// unblock_quest_flag_all GraveyardKeysUsed): three lines of <c>1_7/Rooms/unique/arena_gate.arm</c> ((141|150|158,
/// 221), model Tools/Blocker_Walk_1_1_01.ao).</item>
/// <item>The Cemetery arena's exit gate (<c>1_7/Objects/GraveyardArenaExitDoor</c>, object_size 3,
/// unblock_quest_flag_all BitterGuyDestroyed; model Graveyard/GraveyardExitGate/GraveyardExitGate.ao, a fixed-height
/// line of <c>1_7/Rooms/unique/arena(_flip).arm</c> (149, 290)): the way on to the Hunting Grounds once Lachlann is
/// put to rest. Its client Transitionable opens it (on_transition <c>open</c>, create_transitioned <c>idle_open</c>):
/// it is transitioned with the same flag that unblocks it (<see cref="Poe2QuestTriggers.TransitionFlags"/>).</item>
/// <item>The Act 2 caravan's side ramp (<c>2_town/Objects/CaravanBlocker</c>, <c>CaravanBlocker2</c>,
/// <c>CaravanUnblocker</c>, object_size 10, all at (386, 351) of <c>town_Worship.arm</c>;
/// <see cref="Poe2Travel.SideRampOpen"/>). These are <c>no_serialise</c> without <c>server_only</c>: the client makes them
/// itself from the level, so the server never sends them and only holds them (<see cref="Held"/>).</item>
/// </list>
/// The rule (<see cref="Blocks"/>) is the client's <c>0x141de0e60</c>: for each of the two entries, the player's flag
/// test (<c>0x141de0a20</c>; "_all" (+0x1a) asks every player of the instance, the same for one player) compared with the
/// entry's unblock byte; an equal result (an unblock flag held, or a block flag missing) means "not blocking", and only
/// when no entry says so does the object block. Its caller <c>0x141ee0180</c> is the object collision test, run at each
/// query against the querying player's flags, so a flag set later opens the way without the object being created again.
/// The client files agree: Renly (block_quest_flag Met-Renly) and RenlyIntro (unblock_quest_flag Met-Renly) swap at the
/// same flag; the fallen Hooded One blocks from TreeOfSoulsMentorReleased (block) until UnaHoodedOneInjuredGoToGrimTangle
/// (unblock).
/// </summary>
public static class Poe2QuestBlocking
{
    /// <summary>Positioned's keys as quest_objects.py writes them ("blocking": object_size and the flag keys).</summary>
    public sealed record Keys(
        [property: JsonPropertyName("size")] int Size,
        [property: JsonPropertyName("block_quest_flag")] string? Block = null,
        [property: JsonPropertyName("unblock_quest_flag")] string? Unblock = null,
        [property: JsonPropertyName("block_quest_flag_all")] string? BlockAll = null,
        [property: JsonPropertyName("unblock_quest_flag_all")] string? UnblockAll = null)
    {
        public IEnumerable<string> BlockFlags => new[] { Block, BlockAll }.OfType<string>();
        public IEnumerable<string> UnblockFlags => new[] { Unblock, UnblockAll }.OfType<string>();
    }

    public const string GrimTangleRoots = "Metadata/QuestObjects/Four_Act1/GrimTangleRootsBlocking";
    public const string MemorialGate = Poe2QuestObjects.GateBlocker;
    public const string ArenaExitDoor = "Metadata/Terrain/Gallows/Act1/1_7/Objects/GraveyardArenaExitDoor";

    /// <summary>Whether the server sends the quest blockers and holds its walk estimate at them (env
    /// Game_POE2_QUEST_BLOCKERS=0 turns them off).</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable("Game_POE2_QUEST_BLOCKERS") != "0";

    /// <summary>A blocker of the area that the client makes itself (<see cref="Poe2ServerObjects.ObjectType.ClientMade"/>):
    /// nothing is sent for it, and the server's walk estimate stops at it as the client's walk does.</summary>
    public sealed record Held(string Type, int GridX, int GridY, Keys Keys);

    /// <summary>The client-made blockers among an area's placed objects.</summary>
    public static IReadOnlyList<Held> HeldIn(IReadOnlyList<Poe2Areas.PlacedObject> objects,
        IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType> types) =>
        [.. from o in objects
            where types.TryGetValue(o.Type, out var t) && t is { ClientMade: true, Blocking: not null }
            select new Held(o.Type, o.X, o.Y, types[o.Type].Blocking!)];

    /// <summary>Whether the object blocks a player with these flags.</summary>
    public static bool Blocks(Keys keys, IReadOnlySet<string> flags) =>
        keys.BlockFlags.All(flags.Contains) && !keys.UnblockFlags.Any(flags.Contains);

    /// <summary>Whether a cell is inside a blocker's footprint: within its object_size of its cell on each axis, the
    /// client's object test (a square, as the checkpoints' <c>CheckpointFootprint</c>).</summary>
    public static bool Footprint(Keys keys, int cx, int cy, int x, int y) =>
        Math.Abs(x - cx) <= keys.Size && Math.Abs(y - cy) <= keys.Size;

    /// <summary>
    /// Whether this server can ever set the blocker's unblock flag in its present configuration; a blocker it cannot open
    /// is not sent (it would close the way for good). GrimTangleRootsUnblocked comes from the Grim Tangle Una, and
    /// GraveyardKeysUsed from the memorial gate's trigger, both quest objects (<paramref name="questObjects"/>);
    /// BitterGuyDestroyed from Lachlann's boss (<paramref name="bosses"/>, or the boss spot's skip,
    /// <paramref name="questKills"/>). Any other type: served.
    /// </summary>
    public static bool Openable(string type, bool questObjects, bool bosses, bool questKills) => type switch
    {
        _ when string.Equals(type, GrimTangleRoots, StringComparison.OrdinalIgnoreCase) => questObjects,
        _ when string.Equals(type, MemorialGate, StringComparison.OrdinalIgnoreCase) => questObjects,
        _ when string.Equals(type, ArenaExitDoor, StringComparison.OrdinalIgnoreCase) => bosses || questKills,
        _ => true,
    };

    /// <summary>The blocker types (the ones above): served only with <see cref="Enabled"/>.</summary>
    public static bool IsBlocker(string type) =>
        string.Equals(type, GrimTangleRoots, StringComparison.OrdinalIgnoreCase)
        || string.Equals(type, MemorialGate, StringComparison.OrdinalIgnoreCase)
        || string.Equals(type, ArenaExitDoor, StringComparison.OrdinalIgnoreCase);
}
