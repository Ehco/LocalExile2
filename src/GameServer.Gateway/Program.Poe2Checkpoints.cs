using GameServer.Core.Accounts;
using GameServer.Core.World;

// PoE2 checkpoint travel, the current checkpoint and in-area transitions (PORTING-POE2.md, wave 86).
partial class Program
{
    /// <summary>Game_POE2_IN_AREA=0 leaves the in-area transitions out (Ogham Manor's stairs, paired by their rooms'
    /// "uniqueXN" tags); on by default.</summary>
    static readonly bool Poe2InAreaOn = Environment.GetEnvironmentVariable("Game_POE2_IN_AREA") != "0";

    /// <summary>The room tags Poe2Areas.Exits pairs in-area transitions with, or null when they are off.</summary>
    static IReadOnlyDictionary<string, string>? Poe2InAreaTags(ServerLevelsPoe2.AreaData layout) => Poe2InAreaOn ? layout.RoomTags : null;

    /// <summary>Game_POE2_CHECKPOINT_CURRENT=1 sends the current checkpoint (S→C 0x6b; off by default until the client is
    /// seen to take it); Game_POE2_CHECKPOINT_TRAVEL=0 turns the travel off (the destination list S→C wire 0x355, the
    /// area map opened by a click on a lit checkpoint, the map's pick C→S wire 0x356; on by default). The walk estimate's checkpoint footprints have their own switch in the session
    /// (Game_POE2_CHECKPOINT_BLOCK=0).</summary>
    static readonly bool Poe2CheckpointCurrent = Environment.GetEnvironmentVariable("Game_POE2_CHECKPOINT_CURRENT") == "1";
    static readonly bool Poe2CheckpointTravel = Environment.GetEnvironmentVariable("Game_POE2_CHECKPOINT_TRAVEL") != "0";

    /// <summary>Whether an area's lit checkpoints are saved with the character. An endgame map's are not: each run is a
    /// new instance, whose checkpoints start unlit; this Gateway's copy keeps them while the run lasts.</summary>
    internal static bool Poe2CheckpointsSaved(ushort area) => !Poe2Areas.EndgameAreas.Any(a => a.Hash == area);

    /// <summary>The checkpoints lit when a character enters: this Gateway's copy for the instance, else the area's saved
    /// ones.</summary>
    internal static IReadOnlyList<int>? Poe2LitCheckpoints(ushort area, IReadOnlyList<int>? instance, IReadOnlyList<SavedCheckpointsPoe2>? saved) =>
        instance ?? (Poe2CheckpointsSaved(area) ? saved?.FirstOrDefault(c => c.Area == area)?.Lit : null);

    // The log line for a change of the character's lit checkpoints: the list's last is its current one (an activation,
    // a walk by a lit one, a travel).
    static string Poe2CheckpointLine(string remote, ushort area, IReadOnlyList<int> list) =>
        $"[gateway] {remote} checkpoint {list[^1]} of area 0x{area:x4} is the current one ({list.Count} lit: {string.Join(", ", list)})";
}
