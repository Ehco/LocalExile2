namespace GameServer.Core.World;

/// <summary>
/// The fallen Hooded One's controller (build 26744644; Agents/docs/poe2-npcs.md, "A later visit"). The Grelwood's fallen
/// Hooded One (<c>Metadata/NPC/Four_Act1/HoodedMentorOldForest</c>, NPCs row 301) preloads
/// <c>Metadata/Terrain/Gallows/Act1/1_4/Objects/HoodedMentorController</c> (BaseEvents server_only; Positioned
/// object_size 0, not blocking; Transitionable; an empty StateMachine; its client part defines the state
/// <c>questcomplete</c> and, created transitioned, sets it and <c>this.mentor.SetStateTo( questcomplete, 1 )</c>). The
/// Hooded One's own <c>create_transitioned</c> asks it: <c>controller.IfState( questcomplete, 0, lie down,
/// SetStateTo( questcomplete, 1 ) )</c>, and his questcomplete 1 hides him (<c>on_exit_state_questcomplete_0</c>).
/// <para>No room line places the controller and no client file sets <c>controller</c> or <c>mentor</c>: the server spawns
/// it and links the two as object variables, S→C 0x304 with an object value (<see
/// cref="Protocol.Instance.InstanceGealPoe2.SetValues"/>; the client's unprefixed lookup <c>0x142202c80</c> finds an
/// object's own variables). Unlinked, his create_transitioned fails in the interpreter (<c>0x142704ca0</c>, "Attempted
/// to call a function on an empty value", caught and logged by <c>0x142e552d0</c>).</para>
/// <para>The controller is created untransitioned: which flag the real server transitions it with (its questcomplete
/// would hide him) is in no client file. So he lies by the tree as before; the link only lets his script run.</para>
/// </summary>
public static class Poe2MentorController
{
    public const string Controller = "Metadata/Terrain/Gallows/Act1/1_4/Objects/HoodedMentorController";
    public const string Mentor = "Metadata/NPC/Four_Act1/HoodedMentorOldForest";

    /// <summary>The variable the Hooded One's script reads (<c>controller.IfState</c>) and the one the controller's reads
    /// (<c>this.mentor</c>).</summary>
    public const string ControllerVariable = "controller", MentorVariable = "mentor";

    /// <summary>Whether the server spawns and links the controller (env Game_POE2_MENTOR_CONTROLLER=0 turns it off).</summary>
    public static bool Enabled => Environment.GetEnvironmentVariable("Game_POE2_MENTOR_CONTROLLER") != "0";

    /// <summary>The objects with a controller placed at each fallen Hooded One's cell, just before him (so it is created
    /// first). Unchanged when the area has none.</summary>
    public static IReadOnlyList<Poe2Areas.PlacedObject> WithController(IReadOnlyList<Poe2Areas.PlacedObject> objects)
    {
        if (!objects.Any(IsMentor)) return objects;
        var result = new List<Poe2Areas.PlacedObject>(objects.Count + 1);
        foreach (var o in objects)
        {
            if (IsMentor(o)) result.Add(new Poe2Areas.PlacedObject(Controller, null, null, o.X, o.Y, o.Rotation));
            result.Add(o);
        }
        return result;
    }

    static bool IsMentor(Poe2Areas.PlacedObject o) => string.Equals(o.Type, Mentor, StringComparison.OrdinalIgnoreCase);
}
