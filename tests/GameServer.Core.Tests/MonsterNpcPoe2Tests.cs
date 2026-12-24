using GameServer.Core.Protocol;
using System.Text.Json;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Monster-shaped NPCs (Agents/docs/poe2-npcs.md): Lachlann the Lost in the Cemetery (NPCs row 299,
/// MonsterVarieties row 198) and Delwyn in the Hunting Grounds (693 / 2274) are objects with the monster's components and
/// the NPC's, created under a "&lt;Id&gt;@&lt;level&gt;" type that S→C 0x21 registers, and talk.</summary>
public class MonsterNpcPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    // server_objects.py's row for Lachlann (2026-12-01), cut to three of his 13 options.
    static readonly Poe2ServerObjects.ObjectType Lachlann = JsonSerializer.Deserialize<Poe2ServerObjects.ObjectType>("""
        {"id":"Metadata/Monsters/NPC/BitterGuy","components":["Positioned","Stats","ObjectMagicProperties","BaseEvents","Pathfinding","Buffs","Life","Animated","Inventories","Actor","Monster","Functions","StateMachine","NPC","Transitionable","MinimapIcon","InteractionAction","ControlZone","SectorEvents","Preload"],
         "model":"Metadata/NPC/Four_Act1/BitterGuy.ao","sharedStates":[["visible",1],["pathed",0],["boss_dead",0],["idle_talking",0]],"questFlagStates":[],
         "talk":[{"index":0,"category":"Gossip","requires":[],"excludes":[],"start":["BitterGuyQuestReceived"],"finish":"BitterGuyQuestReceived","script":"triggerer.FinishNPCChat(); triggerer.SetQuestFlag( BitterGuyQuestReceived );"},
                 {"index":1,"category":"Gossip","requires":[],"excludes":[],"start":[],"finish":"LachlannPraetorGossipSeen","script":""},
                 {"index":12,"category":"Quests","requires":["LachlannBothKeysHeldSeen"],"excludes":["BitterGuyGraveyardGateOpened"],"start":["BitterGuyGraveyardGateOpened"],"finish":null,"script":"triggerer.FinishNPCChat();"}],
         "npcRow":299,"sharedTimers":1,"monster":{"row":198,"lifeMultiplier":100},"talkFrom":"Metadata/Monsters/NPC/BitterGuy"}
        """, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    static readonly IReadOnlyList<Poe2Monsters.LevelStats> Levels =
        [.. Enumerable.Range(1, 12).Select(l => new Poe2Monsters.LevelStats(l, 10 * l, 1, 1, 1, 1, 1))];

    static ServerObjectPoe2 Placed(List<string> notes) => Assert.Single(Poe2ServerObjects.InArea(
        [new(Lachlann.Id, null, null, 1330, 1544, 0)],
        new Dictionary<string, Poe2ServerObjects.ObjectType> { [Lachlann.Id] = Lachlann }, notes, level: 9, levels: Levels));

    [Fact]
    public void Lachlann_is_placed_as_a_monster_type_at_the_area_level()
    {
        var notes = new List<string>();
        var o = Placed(notes);
        Assert.Empty(notes);
        Assert.Equal(new NpcMonsterPoe2(198, 9, 90), o.Monster);
        Assert.Equal("Metadata/Monsters/NPC/BitterGuy@9", o.CreationPath);
        Assert.True(o.IsNpc);
        Assert.Equal(1, o.SharedTimers);
        // Preload has an index on 1.0 only; SectorEvents is before it, after ControlZone.
        bool built = GameServer.Core.Protocol.Poe2Build.Is100;
        Assert.Equal(built, o.ComponentIndex("Preload") >= 0);
        Assert.Equal(18, o.ComponentIndex("SectorEvents"));
        Assert.Equal(12, o.ComponentIndex("StateMachine"));
        // Without the monster row the type is not written (the server-object writer has no Life or Actor).
        Assert.False(ServerObjectPoe2.CanSerialize(Lachlann.Id, Lachlann.Components));
    }

    [Fact]
    public void The_monster_part_of_the_blob_is_a_monster_s()
    {
        var o = Placed([]);
        byte[] blob = o.Blob();
        // The base list up to Functions as MonsterObjectPoe2 writes a normal monster without skills on the player's team.
        var monster = new MonsterObjectPoe2(1330, 1544, 90, MonsterObjectPoe2.BaseComponents, Model: o.Model, Team: 0).Blob();
        Assert.Equal(monster[..^1], blob[..(monster.Length - 1)]);
        // Then StateMachine (4 states, 1 timer), NPC, Transitionable 1, MinimapIcon, InteractionAction; ControlZone,
        // SectorEvents and Preload write nothing; the tasks byte.
        var rest = new BlobWriter().U8(4).U8(1);
        foreach (int v in new[] { 1, 0, 0, 0 }) rest.CompactI(v).U8(0x02);
        rest.U32(0).U8(0).U8(1).U8(0xff).U8(1).U8(0x02).U8(Poe2Build.Is101 ? (byte)1 : (byte)0).U8(0);
        Assert.Equal(rest.ToArray(), blob[(monster.Length - 1)..]);
    }

    [Fact]
    public void The_type_is_registered_and_a_click_talks()
    {
        var o = Placed([]);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 1330, GridY: 1540, Life: 58), walkSpeed: 10,
            serverObjects: [o]);
        var entered = session.EnterWorld();
        Assert.Contains(entered, m => m.SequenceEqual(InstanceProtocolPoe2.MonsterTypes([(198, 9)])));
        uint npc = session.ServerObjectId(0);
        Assert.Contains(entered, m => m.SequenceEqual(InstanceProtocolPoe2.CreateObject(npc,
            InstanceEntities.ObjectTypeHash("Metadata/Monsters/NPC/BitterGuy@9"), o.Blob())));

        session.Handle(AreaGenerated, 0);
        session.Handle(Click(npc), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        Assert.Equal(npc, session.TalkingTo);

        // "Introduction" (NPCTalk 251): FinishNPCChat ends the chat at once with BitterGuyQuestReceived.
        session.Handle(Option(0), 1);
        Assert.Contains("BitterGuyQuestReceived", session.QuestFlags);
        Assert.Equal(0u, session.TalkingTo);
    }

    [Theory]
    [InlineData("triggerer.FinishNPCChat(); SetStateTo(depart, 1);", "depart=1")]
    [InlineData("triggerer.FinishNPCChat();\r\nthis.SetStateTo( hide, 1);\r\nthis.SetStateTo( dialogue, 3);\r\nglobals.access_chamber_controller.spawned_npc.SetStateTo(ritual, 2);", "hide=1,dialogue=3")]
    [InlineData("globals.doryani_computer_npc.SetStateTo(computer, 2); globals.precursor_computer.Do({SetStateTo(activated, 2);});", "")]
    [InlineData("SetInstanceLocalQuestFlag( X ); SetStateTo( computer, 1 ); globals.precursor_computer.Do({SetStateTo( activated, 1 );}); triggerer.FinishNPCChat();", "computer=1")]
    public void An_option_script_sets_the_npc_s_own_states(string script, string expected) =>
        Assert.Equal(expected, string.Join(",", new NpcTalk(0, "Quests", Script: script).OwnStates.Select(s => $"{s.State}={s.Value}")));

    [Fact]
    public void Finn_s_option_sends_him_away_with_his_state()
    {
        // NPCs row 292 FinnHuntingGrounds and its NPCTalk 208 "Ominous Altars": FinishNPCChat, then SetStateTo(depart, 1)
        // (his on_state_depart_1 plays FinnWildLeavingHuntingGrounds on the client and leaves through the portal).
        var finn = new ServerObjectPoe2("Metadata/NPC/Four_Act1/FinnHuntingGrounds", 969, 862,
            ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "StateMachine"], SharedStates: [1, 0])
        {
            StateDefaults = [("emerged", 0), ("depart", 0)], NpcRow = 292,
            Talks = new Dictionary<int, NpcTalk>
            {
                [0] = new(0, "Quests", Excludes: ["CanopyQuestReceived"], Start: ["FinnHuntingGroundIntroduced"],
                    Finish: "FinnHuntingGroundIntroduced", Script: "triggerer.FinishNPCChat(); SetStateTo(depart, 1);"),
            },
        };
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 969, GridY: 858, Life: 58), walkSpeed: 10,
            serverObjects: [finn]);
        session.Handle(AreaGenerated, 0);
        uint npc = session.ServerObjectId(0);
        session.Handle(Click(npc), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        var sent = session.Handle(Option(0), 1);

        Assert.Contains("FinnHuntingGroundIntroduced", session.QuestFlags);
        // emerged keeps the server's 1: no quest-flag rule names it, so the flags set with the option do not reset it.
        Assert.Equal([1, 1], session.ServerObject(0).SharedStates);
        Assert.Contains(sent, m => m.SequenceEqual(InstanceProgressionPoe2.ComponentUpdate(npc, 6,
            session.ServerObject(0).StateMachineData())));
    }

    [Fact]
    public void Delwyn_without_a_model_or_timers_is_written_too()
    {
        var delwyn = JsonSerializer.Deserialize<Poe2ServerObjects.ObjectType>("""
            {"id":"Metadata/Monsters/NPC/Torment/TormentNPC","components":["Positioned","Stats","ObjectMagicProperties","BaseEvents","Pathfinding","Buffs","Life","Animated","Inventories","Actor","Monster","Functions","InteractionAction","NPC","MinimapIcon","StateMachine"],
             "model":null,"sharedStates":[["chase_state",0],["in_maps",0],["sacred_encounter",0]],"questFlagStates":[],"talk":[],
             "npcRow":693,"monster":{"row":2274,"lifeMultiplier":100},"talkFrom":"Metadata/Monsters/NPC/Torment/TormentNPC"}
            """, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        var notes = new List<string>();
        var o = Assert.Single(Poe2ServerObjects.InArea([new(delwyn.Id, null, null, 437, 929, 0)],
            new Dictionary<string, Poe2ServerObjects.ObjectType> { [delwyn.Id] = delwyn }, notes, level: 11, levels: Levels));
        Assert.Empty(notes);
        Assert.Equal("Metadata/Monsters/NPC/Torment/TormentNPC@11", o.CreationPath);
        Assert.NotEmpty(o.Blob());
    }
}
