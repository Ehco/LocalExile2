using System.Text.Json;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The lore objects (Poe2LoreObjects): their gates start open, their walls light up once read, and one with
/// nothing to read opens no window.</summary>
public class LoreObjectsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Continue = Convert.FromHexString("00A400");
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    static Poe2ServerObjects.ObjectType Type(string id, string extra, string states, string rules, string talk) =>
        JsonSerializer.Deserialize<Poe2ServerObjects.ObjectType>($$"""
            {"id":"{{id}}","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon","{{extra}}"],
             "model":null,"sharedStates":{{states}},"questFlagStates":{{rules}},"talk":[{{talk}}],"npcRow":1}
            """, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    static string Text(string sets, string requires = "") =>
        $$"""{"index":0,"category":"Glyph","requires":[{{requires}}],"excludes":[],"start":[],"finish":null,"script":"","sets":["{{sets}}"],"voiced":true}""";

    static InstanceSessionPoe2 At(Poe2ServerObjects.ObjectType type)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 1330, GridY: 1544, Life: 58), walkSpeed: 10,
            serverObjects: [Poe2ServerObjects.Of(type, 1333, 1544)]);
        session.Handle(AreaGenerated, 0);
        session.Handle(Click(session.ServerObjectId(0)), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        return session;
    }

    [Theory]
    [InlineData("Metadata/NPC/Four_Act1/VampireGlyphAct1", "unlocked")]
    [InlineData("Metadata/NPC/Four_Act5/NunLandmarkGlyph", "targetable")]
    [InlineData("Metadata/NPC/Four_Act5/PietyLetterGlyph", "conquerors")]
    public void A_locked_lore_object_starts_open(string id, string gate)
    {
        var type = Type(id, "StateMachine", $"""[["{gate}",0],["minimap_revealed",0]]""", "[]", Text("Read"));
        var placed = Poe2ServerObjects.Of(type, 1, 1);
        Assert.Equal([1, 0], placed.SharedStates);
        Assert.Equal([1, 0], placed.ForFlags(new HashSet<string> { "Read" }).SharedStates);
        Assert.True(At(type).Tick(1).Count > 0);
    }

    [Fact]
    public void Only_a_lore_objects_own_gate_is_opened()
    {
        // FaustusBoatGlyph's kind: the state is a quest flag's. And an NPC that is no lore object keeps its .ot's default.
        var ruled = Type("Metadata/NPC/Four_Act5/X", "StateMachine", """[["unlocked",0]]""", """[["unlocked",1,"KeyUsed"]]""", Text("Read"));
        Assert.Equal([0], Poe2ServerObjects.Of(ruled, 1, 1).ForFlags(new HashSet<string>()).SharedStates);
        Assert.Equal([1], Poe2ServerObjects.Of(ruled, 1, 1).ForFlags(new HashSet<string> { "KeyUsed" }).SharedStates);
        var npc = Type("Metadata/NPC/Four_Act5/Y", "StateMachine", """[["unlocked",0]]""", "[]", """{"index":0,"category":"Gossip"}""");
        Assert.Equal([0], Poe2ServerObjects.Of(npc, 1, 1).SharedStates);
        Assert.Null(Poe2ServerObjects.Of(npc, 1, 1).TransitionFlag);
    }

    [Fact]
    public void A_glyph_wall_lights_up_once_read_and_stays_lit()
    {
        var type = Type("Metadata/NPC/Four_Act2/TitanValleyGlyph", "Transitionable", "[]", "[]", Text("TitanValleyGlyphRead"));
        var wall = Poe2ServerObjects.Of(type, 1, 1);
        Assert.Equal(1, wall.ForFlags(new HashSet<string>()).TransitionState);
        Assert.Equal(2, wall.ForFlags(new HashSet<string> { "TitanValleyGlyphRead" }).TransitionState);

        var session = At(type);
        uint npc = session.ServerObjectId(0);
        Assert.Contains(InstanceNpcsPoe2.Talk(npc, 0), session.Tick(1));
        var closed = session.Handle(Continue, 2);
        Assert.Contains("TitanValleyGlyphRead", session.QuestFlags);
        Assert.Contains(InstanceNpcsPoe2.Talk(0), closed);
        // In place (0x2f9: the client plays on_transition), not created again (0x2f7).
        Assert.Contains(closed, m => m is [0x02, 0xf9, ..]);
        Assert.DoesNotContain(closed, m => m is [0x02, 0xf7, ..]);
    }

    [Fact]
    public void An_architects_diary_is_created_clickable()
    {
        var type = Type("Metadata/NPC/League/Incursion/ArchitectDiaryGlyph1", "Transitionable", "[]", "[]", Text("Read"));
        Assert.Equal(2, Poe2ServerObjects.Of(type, 1, 1).ForFlags(new HashSet<string>()).TransitionState);
    }

    [Fact]
    public void A_sign_with_nothing_to_read_opens_no_window()
    {
        // The Hunting Grounds' signpost (NPCTalk 2248): its one text needs NEVER_SET.
        var session = At(Type("Metadata/NPC/Four_Act1/HuntingGroundsSignpostGlyph", "MinimapIcon", "[]", "[]", Text("Read", "\"NEVER_SET\"")));
        Assert.DoesNotContain(session.Tick(1), m => m is [0x00, 0xa3, ..]);
        Assert.Equal(0u, session.TalkingTo);
    }
}
