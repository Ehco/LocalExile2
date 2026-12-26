using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The button of a click on an object, still held: what the client re-sends for it starts nothing (a ground
/// item's click is in <see cref="LootPoe2Tests"/>).</summary>
public class HeldClicksPoe2Tests
{
    const uint Interact = InstanceNpcsPoe2.InteractSkillId, Punch = 0x102, Move = InstanceSessionPoe2.ClickMoveSkill;
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Release = InstanceCombatPoe2Tests.Release;

    static string Hex(int v) => v.ToString("X8");
    static byte[] Press(uint skill, uint target, int x, int y) => Convert.FromHexString($"01A500{skill:X8}0400FF08{target:X8}{Hex(x)}{Hex(y)}");
    static byte[] PressAt(uint skill, int x, int y) => Convert.FromHexString($"01A500{skill:X8}0400FF00{Hex(x)}{Hex(y)}");
    // The client's re-send: no press flag, options bit 4; onto an object (its cell), or at the ground (from the player).
    static byte[] HeldOn(uint skill, uint target, int x, int y) => Convert.FromHexString($"01A500{skill:X8}0000FF1B{target:X8}{Hex(x)}{Hex(y)}");
    static byte[] HeldAt(uint skill, int x, int y) => Convert.FromHexString($"01A500{skill:X8}0000FF13{Hex(x)}{Hex(y)}");

    static bool Is(byte[] m, ushort id) => (m[0] << 8 | m[1]) == id;
    static bool Starts(byte[] m) => Is(m, InstanceSkillsPoe2.ActionStartedId);
    static bool Walks(byte[] m) => Is(m, InstanceMovementPoe2.DirectionMoveEchoId);

    static readonly string[] ChestComponents = ["Positioned", "BaseEvents", "Animated", "Chest", "Stats", "ObjectMagicProperties", "InteractionAction"];
    static ChestObjectPoe2 Chest(int x, bool breakable = false) =>
        Poe2Chests.Of(new("Metadata/Chests/Test", ChestComponents, "m.ao", "Test", 0, Drops: 1, Breakable: breakable), x, 200);

    static JsonElement[] State(string name) => [JsonDocument.Parse($"\"{name}\"").RootElement.Clone(), JsonDocument.Parse("0").RootElement.Clone()];

    static ServerObjectPoe2 Object(string kind, int x) => kind switch
    {
        "stash" => new(ServerObjectPoe2.StashPath, x, 200, ["Positioned", "BaseEvents", "Animated", "MinimapIcon", "InteractionAction"], Model: "s.ao"),
        "npc" => new("Metadata/NPC/Four_Act1/Una", x, 200, ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon"]),
        "waypoint" => new("Metadata/MiscellaneousObjects/Waypoint", x, 200, ["Positioned", "BaseEvents", "Animated", "HideoutDoodad", "MinimapIcon", "InteractionAction"]),
        "well" => new(ServerObjectPoe2.HealingWellPath, x, 200, ["Positioned", "BaseEvents", "InteractionAction", "Animated", "MinimapIcon"]),
        "checkpoint" => Poe2ServerObjects.Of(new(ServerObjectPoe2.CheckpointPath,
            ["Positioned", "BaseEvents", "Animated", "MinimapIcon", "StateMachine", "ControlZone", "InteractionAction"], "c.ao",
            [State("checkpoint_state"), State("reveal_minimap")]), x, 200, model: "c.ao"),
        "quest object" => Poe2ServerObjects.Of(new(Poe2QuestObjects.Stakes[x < 200 ? 1 : 0],
            ["Positioned", "BaseEvents", "Transitionable", "InteractionAction", "Animated", "MinimapIcon", "StateMachine", "Functions"], "r.ao",
            [State("stabbed"), State("ready"), State("readyresume")]), x, 200),
        _ => throw new ArgumentException(kind),
    };

    // The player at (200, 200) walking 10 cells/s.
    static InstanceSessionPoe2 Session(ServerObjectPoe2[]? objects = null, ChestObjectPoe2[]? chests = null, AreaTransitionObjectPoe2[]? exits = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48,
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))), walkSpeed: 10, random: new Random(1),
            serverObjects: objects, chests: chests, exits: exits, questFlags: ["TreeOfSoulsRunesTakenFromRenly"], area: Poe2Areas.ById("G1_2"))
            { TownPortalOn = true, PortalCharacter = "HeldClicks" + Guid.NewGuid(), PortalInstance = 7 };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        session.Tick(0);
        return session;
    }

    // Two objects of a kind at two cells, and their ids.
    static (InstanceSessionPoe2 Session, uint First, uint Second) Two(string kind, int first, int second)
    {
        if (kind == "chest")
        {
            var chests = Session(chests: [Chest(first), Chest(second)]);
            return (chests, chests.ChestId(0), chests.ChestId(1));
        }
        var session = Session([Object(kind, first), Object(kind, second)]);
        return (session, session.ServerObjectId(0), session.ServerObjectId(1));
    }

    public static TheoryData<string> Kinds => ["stash", "npc", "waypoint", "checkpoint", "quest object", "chest"];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_click_held_past_the_use_of_an_object_starts_no_skill(string kind)
    {
        var (session, id, _) = Two(kind, 203, 197);
        Assert.Single(session.Handle(Press(Interact, id, 203, 200), 1), Starts);
        Assert.NotEmpty(session.Tick(1.01));                                          // used

        Assert.Empty(session.Handle(HeldAt(Punch, 2, 0), 1.07));
        Assert.DoesNotContain(session.Tick(1.1), Starts);
        Assert.Null(session.HeldSkillId);

        session.Handle(Release, 1.2);
        Assert.Single(session.Handle(PressAt(Punch, 2, 0), 1.3), Starts);             // its own press
    }

    [Theory]
    [InlineData(true, 0x0000)]
    [InlineData(true, 0x0002)]
    [InlineData(false, 0x0000)]
    public void The_clients_own_let_go_once_the_object_is_used_does_not_let_the_button_cast(bool interactionKey, int flags)
    {
        // Live 2026-12-25 16:20:44.713 and 16:20:49.254: the orb was gone, and the button, never pressed again, cast.
        var (session, id, _) = Two("chest", 203, 197);
        session.Handle(Press(Interact, id, 203, 200), 1);
        Assert.NotEmpty(session.Tick(1.01));
        session.Handle(interactionKey ? Convert.FromHexString($"01AD00{Interact:X8}00") : Release, 1.03);

        Assert.Empty(session.Handle(Convert.FromHexString($"01A500{Punch:X8}{flags:X4}FF13{Hex(2)}{Hex(0)}"), 1.07));
        Assert.DoesNotContain(session.Tick(1.1), Starts);
        Assert.Null(session.HeldSkillId);

        Assert.Single(session.Handle(PressAt(Punch, 2, 0), 1.3), Starts);             // the next press casts
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_click_held_past_the_use_of_an_object_uses_neither_it_nor_another(string kind)
    {
        var (session, first, second) = Two(kind, 203, 197);
        // Two checkpoints this near take turns as the current one (0x6b) by themselves.
        IEnumerable<byte[]> Tick(double now) => session.Tick(now).Where(m => !Is(m, InstanceCheckpointsPoe2.CurrentCheckpointId));
        session.Handle(Press(Interact, first, 203, 200), 1);
        Assert.NotEmpty(Tick(1.01));

        Assert.Empty(session.Handle(HeldOn(Interact, first, 203, 200), 1.03));
        Assert.Empty(Tick(1.04));
        Assert.Empty(session.Handle(HeldOn(Interact, second, 197, 200), 1.07));
        Assert.Empty(Tick(1.1));

        session.Handle(Release, 1.2);
        session.Handle(Press(Interact, second, 197, 200), 1.3);
        Assert.NotEmpty(Tick(1.31));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_click_held_during_the_walk_to_an_object_leaves_the_walk_alone(string kind)
    {
        var (session, first, second) = Two(kind, 230, 197);
        session.Handle(Press(Interact, first, 230, 200), 1);

        Assert.Empty(session.Handle(HeldAt(Punch, -5, 0), 1.1));
        Assert.Empty(session.Handle(HeldAt(Move, -5, 0), 1.2));
        Assert.Empty(session.Handle(HeldOn(Interact, second, 197, 200), 1.3));
        Assert.Empty(session.Tick(2));

        var used = session.Tick(4);
        Assert.NotEmpty(used);
        Assert.DoesNotContain(used, Starts);
        Assert.InRange(session.Walk.Cell(4).X, 220, 229);                             // beside the object clicked
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void Move_on_the_clicks_button_walks_once_the_object_is_used(string kind)
    {
        var (session, id, _) = Two(kind, 203, 197);
        session.Handle(Press(Interact, id, 203, 200), 1);
        session.Tick(1.01);

        Assert.Single(session.Handle(HeldAt(Move, 0, 20), 1.07), Walks);
        session.Tick(2.07);
        Assert.Equal((200, 210), session.Walk.Cell(2.07));
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_held_attack_passing_over_an_object_goes_on(string kind)
    {
        foreach (uint skill in new[] { Interact, Punch })
        {
            var (session, id, _) = Two(kind, 203, 197);
            Assert.Single(session.Handle(PressAt(Punch, 0, 2), 1), Starts);

            Assert.Empty(session.Handle(HeldOn(skill, id, 203, 200), 1.2));

            Assert.Equal(Punch, session.HeldSkillId);
            List<byte[]> sent = [.. session.Tick(1.3), .. session.Tick(2), .. session.Tick(2.8)];
            Assert.Contains(sent, Starts);
            Assert.All(session.Chests, c => Assert.False(c.Opened));
            Assert.Equal(0u, session.TalkingTo);
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_skill_another_key_holds_goes_on_after_the_click(string kind)
    {
        var (session, id, _) = Two(kind, 203, 197);
        session.Handle(PressAt(Punch, 0, 2), 1);
        session.Handle(Press(Interact, id, 203, 200), 1.2);
        session.Tick(1.21);

        session.Handle(HeldAt(Punch, 0, 3), 1.3);                                     // the key's own re-send

        Assert.Equal((Punch, (0, 3)), (session.HeldSkillId, session.HeldAim));
    }

    [Fact]
    public void A_click_on_a_well_held_starts_no_skill()
    {
        var (session, id, _) = Two("well", 203, 197);
        session.Handle(Press(Interact, id, 203, 200), 1);
        session.Tick(1.01);                                                           // nothing to fill

        Assert.Empty(session.Handle(HeldAt(Punch, 2, 0), 1.07));
        Assert.Null(session.HeldSkillId);
    }

    [Fact]
    public void The_live_stash_click_opens_it_once()
    {
        // Live 14:30:10.446 the click (flags 0400), 24 ms later the same object again with flags 0002: opened twice.
        var (session, id, _) = Two("stash", 203, 197);
        session.Handle(Press(Interact, id, 203, 200), 1);
        Assert.Single(session.Tick(1.001));

        foreach (string options in new[] { "18", "08" })                              // the log does not show them
            Assert.Empty(session.Handle(Convert.FromHexString($"01A500{Interact:X8}0002FF{options}{id:X8}{Hex(203)}{Hex(200)}"), 1.024));
        Assert.Empty(session.Tick(1.032));
    }

    [Fact]
    public void A_click_on_stairs_held_during_the_walk_and_past_the_arrival_starts_nothing()
    {
        ushort manor = Poe2Areas.ById("G1_15")!.Hash;
        var session = Session(chests: [Chest(197)], exits: [new(230, 200, manor, InAreaTarget: (400, 400)), new(400, 400, manor, InAreaTarget: (230, 200))]);
        Assert.Single(session.Handle(Press(Interact, session.ExitId(0), 230, 200), 1), Walks);

        Assert.Empty(session.Handle(HeldAt(Punch, 2, 0), 1.1));
        Assert.Empty(session.Handle(HeldAt(Move, -5, 0), 1.2));
        Assert.Empty(session.Handle(HeldOn(Interact, session.ChestId(0), 197, 200), 1.3));
        for (int i = 14; i <= 50; i++) session.Tick(i * 0.1);
        Assert.Equal((400, 400), session.InAreaTaken.Single().To);

        Assert.Empty(session.Handle(HeldAt(Punch, 2, 0), 5.1));
        Assert.Empty(session.Handle(HeldOn(Interact, session.ExitId(1), 400, 400), 5.2));
        session.Handle(Release, 5.3);
        Assert.Single(session.Handle(PressAt(Punch, 2, 0), 5.4), Starts);
    }

    [Fact]
    public void Move_held_over_stairs_still_walks_to_them()
    {
        ushort manor = Poe2Areas.ById("G1_15")!.Hash;
        var session = Session(exits: [new(230, 200, manor, InAreaTarget: (400, 400)), new(400, 400, manor, InAreaTarget: (230, 200))]);
        session.Handle(PressAt(Move, 0, 20), 1);

        Assert.Single(session.Handle(HeldOn(Move, session.ExitId(0), 230, 200), 1.1), Walks);
        for (int i = 12; i <= 60; i++) session.Tick(i * 0.1);
        Assert.Single(session.InAreaTaken);
    }

    [Fact]
    public void A_click_on_a_lift_held_past_the_ride_starts_nothing()
    {
        var lift = new AreaTransitionObjectPoe2(203, 200, 0xc351, InAreaTarget: (600, 600)) { Lift = new("Metadata/Test/Lift", 111, 5, 0.5, 0.5, null) };
        var session = Session(exits: [lift]);
        session.Handle(Press(Interact, session.ExitId(0), 203, 200), 1);
        for (int i = 11; i <= 30; i++) session.Tick(i * 0.1);
        Assert.Single(session.InAreaTaken);

        Assert.Empty(session.Handle(HeldAt(Punch, 2, 0), 3.1));
    }

    [Fact]
    public void A_held_attack_passing_over_a_lift_does_not_ride_it()
    {
        var lift = new AreaTransitionObjectPoe2(203, 200, 0xc351, InAreaTarget: (600, 600)) { Lift = new("Metadata/Test/Lift", 111, 5, 0.5, 0.5, null) };
        var session = Session(exits: [lift]);
        session.Handle(PressAt(Punch, 0, 2), 1);

        Assert.Empty(session.Handle(HeldOn(Punch, session.ExitId(0), 203, 200), 1.2));
        for (int i = 13; i <= 40; i++) session.Tick(i * 0.1);

        Assert.Empty(session.InAreaTaken);
        Assert.Equal(Punch, session.HeldSkillId);
    }

    [Fact]
    public void A_click_on_the_way_to_another_area_held_starts_no_skill()
    {
        var session = Session(exits: [new(260, 200, Poe2Areas.ById("G1_town")!.Hash)]);
        Assert.Single(session.Handle(Press(Interact, session.ExitId(0), 260, 200), 1), Walks);

        Assert.Empty(session.Handle(HeldAt(Punch, 2, 0), 1.07));
        Assert.Null(session.HeldSkillId);
        for (int i = 11; i <= 120 && session.LeavingTo is null; i++) session.Tick(i * 0.1);
        Assert.Equal(Poe2Areas.ById("G1_town")!.Hash, session.LeavingTo);
    }

    [Fact]
    public void Move_held_over_a_way_out_of_the_area_does_not_leave()
    {
        var session = Session(exits: [new(260, 200, Poe2Areas.ById("G1_town")!.Hash)]);
        session.Handle(PressAt(Move, 0, 20), 1);
        session.Handle(HeldOn(Move, session.ExitId(0), 210, 200), 1.1);
        session.Handle(HeldAt(Move, 0, 20), 1.2);
        for (int i = 13; i <= 60; i++) session.Tick(i * 0.1);
        Assert.Null(session.LeavingTo);
    }

    [Fact]
    public void A_click_on_a_town_portal_held_during_the_walk_still_takes_it()
    {
        var session = Session();
        session.Handle(Convert.FromHexString("00D000"), 1);
        for (int i = 10; i <= 40; i++) session.Tick(i * 0.1);
        session.Handle(PressAt(Move, 0, 20), 4);
        session.Handle(Release, 4);
        for (int i = 40; i <= 70; i++) session.Tick(i * 0.1);
        var portal = session.TownPortal!.Value;
        Assert.Single(session.Handle(Press(Interact, portal.Id, portal.X, portal.Y), 7), Starts);

        Assert.Empty(session.Handle(HeldAt(Punch, 2, 0), 7.1));
        Assert.Empty(session.Handle(HeldAt(Move, 0, 20), 7.2));
        for (int i = 73; i <= 110; i++) session.Tick(i * 0.1);

        Assert.Equal(portal.LeadsTo, session.LeavingTo);
    }

    [Fact]
    public void A_held_attack_moved_onto_a_breakable_breaks_it_but_not_after_a_click()
    {
        var session = Session(chests: [Chest(202, breakable: true), Chest(197)]);
        session.Handle(PressAt(Punch, 0, 2), 1);
        Assert.Single(session.Handle(HeldOn(Punch, session.ChestId(0), 202, 200), 2), Starts);
        session.Tick(4);
        Assert.Equal([0], session.OpenedChests);

        session = Session(chests: [Chest(202, breakable: true), Chest(197)]);
        session.Handle(Press(Interact, session.ChestId(1), 197, 200), 1);
        session.Tick(1.01);
        Assert.Empty(session.Handle(HeldOn(Punch, session.ChestId(0), 202, 200), 1.1));
        session.Tick(4);
        Assert.Equal([1], session.OpenedChests);
    }

    [Fact]
    public void An_attack_pressed_on_a_breakable_goes_on_while_its_button_is_held()
    {
        var session = Session(chests: [Chest(202, breakable: true)]);
        session.Handle(Press(Punch, session.ChestId(0), 202, 200), 1);
        session.Tick(3);
        Assert.Equal([0], session.OpenedChests);

        Assert.Single(session.Handle(HeldAt(Punch, 2, 0), 3.1), Starts);              // the barrel gone: the ground under it
        Assert.Equal(Punch, session.HeldSkillId);
    }
}
