using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Finn in the Hunting Grounds and Freythorn: the "Summon Finn" points beside the ritual altars bring him
/// (Poe2QuestObjects.Summons), and his options play their talk before their FinishNPCChat() / SetStateTo(depart, 1).</summary>
public class FinnSummonPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Continue = Convert.FromHexString("00A400");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    static readonly string[] Flags =
    [
        Poe2QuestObjects.FinnHuntingGroundsSummoned, "FinnHuntingGroundIntroduced", "FinnHuntingGroundsQuestSummonIfHaveQuestSeen",
        "CanopyQuestReceived", "FinnCanopyFreythornGossipSeen", "FinnCanopyKingInTheMistsDefeatedSeen", Poe2QuestObjects.FreythornBossDefeated,
        "CanopyQuestRewardSeen", "OminousAltarsQuestRewardTaken", "Met-Finn",
    ];

    static readonly Poe2Quests Quests = new(Flags, [new("G1_town", 0x3f70, 1, true)]);

    // quest-objects.json's rows as quest_objects.py writes them (build 26744644): the three point types (1_11 SummonFinn,
    // 1_12 SummonFinn, 1_12 SummonFinnBoss: activated, visible 0, no quest-flag rule) and Finn's NPCs rows 292 / 293 with
    // NPCTalk 208-209 and 210-212.
    const string Rows = """
        [
         {"id":"Metadata/Terrain/Gallows/Act1/1_11/Objects/SummonFinn","components":["Positioned","InteractionAction","Animated","StateMachine","MinimapIcon","BaseEvents"],"model":null,"sharedStates":[["activated",0],["visible",0]],"questFlagStates":[],"talk":[],"npcRow":null},
         {"id":"Metadata/Terrain/Gallows/Act1/1_12/Objects/SummonFinn","components":["Positioned","InteractionAction","Animated","StateMachine","MinimapIcon","BaseEvents"],"model":null,"sharedStates":[["activated",0],["visible",0]],"questFlagStates":[],"talk":[],"npcRow":null},
         {"id":"Metadata/Terrain/Gallows/Act1/1_12/Objects/SummonFinnBoss","components":["Positioned","InteractionAction","Animated","StateMachine","MinimapIcon","BaseEvents"],"model":null,"sharedStates":[["activated",0],["visible",0]],"questFlagStates":[],"talk":[],"npcRow":null},
         {"id":"Metadata/NPC/Four_Act1/FinnHuntingGrounds","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon","StateMachine"],"model":"Metadata/NPC/Four_Act1/finn.ao","sharedStates":[["emerged",0],["depart",0]],"questFlagStates":[],"talk":[{"index":0,"category":"Quests","requires":[],"excludes":["CanopyQuestReceived"],"start":["FinnHuntingGroundIntroduced"],"finish":"FinnHuntingGroundIntroduced","script":"triggerer.FinishNPCChat(); SetStateTo(depart, 1);","sets":["CanopyQuestReceived"],"voiced":true},{"index":1,"category":"Quests","requires":["CanopyQuestReceived"],"excludes":[],"start":["FinnHuntingGroundsQuestSummonIfHaveQuestSeen"],"finish":"FinnHuntingGroundsQuestSummonIfHaveQuestSeen","script":"triggerer.FinishNPCChat(); SetStateTo(depart, 1);","voiced":true}],"npcRow":292},
         {"id":"Metadata/NPC/Four_Act1/FinnCanopy","components":["Positioned","Animated","BaseEvents","InteractionAction","NPC","MinimapIcon","StateMachine"],"model":"Metadata/NPC/Four_Act1/finn.ao","sharedStates":[["emerged",0],["depart",0]],"questFlagStates":[],"talk":[{"index":0,"category":"Quests","requires":[],"excludes":[],"start":["FinnCanopyFreythornGossipSeen"],"finish":"FinnCanopyFreythornGossipSeen","script":"triggerer.FinishNPCChat(); SetStateTo(depart, 1);","voiced":true},{"index":1,"category":"Quests","requires":["CanopyQuestBossDefeated"],"excludes":[],"start":["FinnCanopyKingInTheMistsDefeatedSeen"],"finish":"FinnCanopyKingInTheMistsDefeatedSeen","script":"","voiced":true},{"index":2,"category":"QuestReward","requires":["FinnCanopyKingInTheMistsDefeatedSeen"],"excludes":["OminousAltarsQuestRewardTaken"],"start":["CanopyQuestRewardSeen"],"finish":"CanopyQuestRewardSeen","script":"","offer":"TheOutcast"}],"npcRow":293}
        ]
        """;

    static readonly Lazy<IReadOnlyDictionary<string, Poe2ServerObjects.ObjectType>> Types = new(() =>
    {
        string path = Path.Combine(Path.GetTempPath(), $"quest-objects-finn-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, Rows);
        try { return Poe2QuestObjects.Load(path); }
        finally { File.Delete(path); }
    });

    // The area's objects as the Gateway gives them: each point at its room-line cell, its Finn at the same cell
    // (Poe2QuestObjects.SummonedAllies). Ids: the first server object is 0x1001.
    static InstanceSessionPoe2 Session(IEnumerable<string> flags, params string[] points)
    {
        Poe2Areas.PlacedObject[] placed = [.. points.Select((p, i) => new Poe2Areas.PlacedObject(p, "Metadata/Effects/Spells/player_portal/rig.ao", null, 210 + 10 * i, 200, 0))];
        placed = [.. placed, .. Poe2QuestObjects.SummonedAllies(placed)];
        var objects = Poe2ServerObjects.InArea(placed, Types.Value, []);
        return new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6), walkSpeed: 10,
            levelStarts: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9], serverObjects: objects, questFlags: flags, quests: Quests,
            area: Poe2Areas.ById("G1_town"));
    }

    static List<byte[]> Use(InstanceSessionPoe2 session, uint id, double at)
    {
        session.Handle(Click(id), at);
        session.Handle(InstanceCombatPoe2Tests.Release, at);
        return [.. session.Tick(at + 3)];
    }

    static byte[] Created(InstanceSessionPoe2 session, int i) => InstanceProtocolPoe2.CreateObject((uint)(0x1001 + i),
        InstanceEntities.ObjectTypeHash(session.ServerObjects[i].CreationPath), session.ServerObjects[i].Blob());

    static byte[] StatesSent(InstanceSessionPoe2 session, int i) => InstanceProgressionPoe2.ComponentUpdate((uint)(0x1001 + i),
        (byte)session.ServerObjects[i].ComponentIndex("StateMachine"), session.ServerObjects[i].StateMachineData());

    static byte[] StatesSentWith(InstanceSessionPoe2 session, int i, string state, int value) => InstanceProgressionPoe2.ComponentUpdate((uint)(0x1001 + i),
        (byte)session.ServerObjects[i].ComponentIndex("StateMachine"), session.ServerObjects[i].WithState(state, value).StateMachineData());

    [Fact]
    public void Finn_rows_load_with_the_talk_the_client_offers()
    {
        var hunting = Types.Value[Poe2QuestObjects.FinnHuntingGrounds];
        Assert.Equal(292, hunting.NpcRow);
        var ominous = hunting.Talks[0];
        // NPCTalk 208: the quest (_5 CanopyQuestReceived) is given with the finish flag; the talk (NPCTextAudio 7638) plays first.
        Assert.Equal(["FinnHuntingGroundIntroduced", "CanopyQuestReceived"], ominous.FinishFlags);
        Assert.True(ominous.TalksBeforeFinishing);
        Assert.Equal([("depart", 1)], ominous.OwnStates);
        Assert.True(ominous.Available(new HashSet<string>()));
        Assert.False(ominous.Available(new HashSet<string> { "CanopyQuestReceived" }));
        Assert.True(hunting.Talks[1].Available(new HashSet<string> { "CanopyQuestReceived" }));

        var canopy = Types.Value[Poe2QuestObjects.FinnCanopy];
        Assert.Equal(293, canopy.NpcRow);
        Assert.Equal(["Quests", "Quests", "QuestReward"], canopy.Talks.Values.OrderBy(t => t.Index).Select(t => t.Category));
        Assert.Empty(canopy.Talks[1].OwnStates);           // "The King in the Mists": he stays
        Assert.False(canopy.Talks[1].TalksBeforeFinishing);

        foreach (var t in Types.Value.Values) Assert.True(ServerObjectPoe2.CanSerialize(t.Id, t.Components), t.Id);
    }

    [Fact]
    public void A_reward_option_keeps_its_extra_flags_for_the_reward_paths_and_music_ends_at_once()
    {
        var reward = new NpcTalk(0, "QuestReward", Finish: "EyeOfTheTitanRewardSeen", Sets: ["EyeOfTheTitanUsed"], Voiced: true);
        Assert.Equal(["EyeOfTheTitanRewardSeen"], reward.FinishFlags);
        var glyph = new NpcTalk(0, "Gossip", Start: [NpcTalk.NeverSet], Sets: ["ReadClearfellPosting1"], Voiced: true);
        Assert.Equal(["ReadClearfellPosting1"], glyph.FinishFlags);
        Assert.False(new NpcTalk(0, "Music", Script: "triggerer.FinishNPCChat();", Voiced: true).TalksBeforeFinishing);
        Assert.False(new NpcTalk(0, "Quests", Script: "triggerer.FinishNPCChat();").TalksBeforeFinishing);
    }

    [Fact]
    public void The_finn_allies_stand_at_their_summon_points()
    {
        Poe2Areas.PlacedObject[] objects =
        [
            new(Poe2QuestObjects.SummonFinnHuntingGrounds, null, null, 969, 862, 1.5f),
            new(Poe2QuestObjects.SummonFinnFreythorn, null, null, 3372, 1234, 0),
            new(Poe2QuestObjects.SummonFinnBoss, null, null, 2554, 1452, 0),
            new("Metadata/NPC/Four_Act1/Finn", null, null, 1, 1, 0),
        ];
        Assert.Equal(
            [(Poe2QuestObjects.FinnHuntingGrounds, 969, 862, 1.5f), (Poe2QuestObjects.FinnCanopy, 3372, 1234, 0f), (Poe2QuestObjects.FinnCanopy, 2554, 1452, 0f)],
            Poe2QuestObjects.SummonedAllies(objects).Select(o => (o.Type, o.X, o.Y, o.Rotation)));
    }

    [Fact]
    public void Hunting_grounds_point_brings_finn_whose_talk_plays_then_gives_the_quest_and_sends_him_off()
    {
        var session = Session([], Poe2QuestObjects.SummonFinnHuntingGrounds);
        Assert.Equal(1, session.ServerObjects[0].State("visible"));       // shown: the altar beside it is not served
        var entered = session.Handle(AreaGenerated, 0);
        Assert.Contains(Created(session, 0), entered);
        Assert.DoesNotContain(Created(session, 1), entered);
        uint finn = 0x1002;
        Assert.Empty(Use(session, finn, 0));                              // not summoned: nothing to talk to

        var summoned = Use(session, 0x1001, 5);
        Assert.Equal(1, session.ServerObjects[0].State("activated"));
        Assert.Contains(StatesSent(session, 0), summoned);                 // on_state_activated_1: the portal
        // Created coming out of the portal (emerged 0: on_or_create_state_emerged_0 plays emerge_portal_01) ...
        Assert.Equal(0, session.ServerObjects[1].State("emerged"));
        Assert.Contains(Created(session, 1), summoned);
        Assert.Contains(Poe2QuestObjects.FinnHuntingGroundsSummoned, session.QuestFlags);
        // ... and emerged 1 in place at the clip's end (rig.amd emerge_portal_01, 2666 ms after the click at 5 + 3).
        Assert.DoesNotContain(StatesSentWith(session, 1, "emerged", 1), session.Tick(8 + 2.6));
        var emerged = session.Tick(8 + Poe2QuestObjects.FinnEmergeMs / 1000.0);
        Assert.Equal(1, session.ServerObjects[1].State("emerged"));
        Assert.Contains(StatesSent(session, 1), emerged);
        Assert.DoesNotContain(Created(session, 1), emerged);
        Assert.Empty(Use(session, 0x1001, 12));                            // used: no second Finn

        var talk = Use(session, finn, 15);                                 // "Ominous Altars", unheard: starts at the click
        Assert.DoesNotContain(InstanceNpcsPoe2.Talk(finn), talk);
        Assert.Contains(InstanceNpcsPoe2.Talk(finn, 0), talk);             // his lines (NPCTextAudio 7638) play
        Assert.DoesNotContain(InstanceNpcsPoe2.Talk(0), talk);
        Assert.Equal(0, session.ServerObjects[1].State("depart"));
        Assert.DoesNotContain("CanopyQuestReceived", session.QuestFlags);

        var done = session.Handle(Continue, 30);
        Assert.Contains(InstanceNpcsPoe2.Talk(0), done);                   // FinishNPCChat
        Assert.Contains("FinnHuntingGroundIntroduced", session.QuestFlags);
        Assert.Contains("CanopyQuestReceived", session.QuestFlags);        // the quest, NPCTalk 208's _5
        Assert.Equal(1, session.ServerObjects[1].State("depart"));
        Assert.Contains(StatesSent(session, 1), done);                     // on_state_depart_1: his leaving line, the portal
    }

    [Fact]
    public void With_the_quest_from_the_camp_finn_offers_his_other_ominous_altars_option()
    {
        var session = Session(["CanopyQuestReceived"], Poe2QuestObjects.SummonFinnHuntingGrounds);
        session.Handle(AreaGenerated, 0);
        Use(session, 0x1001, 0);
        Use(session, 0x1002, 5);
        Assert.Empty(session.Handle(Option(0), 10));                       // NPCTalk 208 excludes CanopyQuestReceived
        Assert.Contains(InstanceNpcsPoe2.Talk(0x1002, 1), session.Handle(Option(1), 11));
        session.Handle(Continue, 20);
        Assert.Contains("FinnHuntingGroundsQuestSummonIfHaveQuestSeen", session.QuestFlags);
        Assert.Equal(1, session.ServerObjects[1].State("depart"));
    }

    [Fact]
    public void On_a_later_entry_the_summoned_finn_waits_until_he_has_spoken_then_is_gone()
    {
        var waiting = Session([Poe2QuestObjects.FinnHuntingGroundsSummoned], Poe2QuestObjects.SummonFinnHuntingGrounds);
        Assert.Equal(1, waiting.ServerObjects[0].State("activated"));
        Assert.Equal(1, waiting.ServerObjects[1].State("emerged"));
        Assert.Contains(Created(waiting, 1), waiting.Handle(AreaGenerated, 0));

        var gone = Session([Poe2QuestObjects.FinnHuntingGroundsSummoned, "FinnHuntingGroundIntroduced"], Poe2QuestObjects.SummonFinnHuntingGrounds);
        Assert.DoesNotContain(Created(gone, 1), gone.Handle(AreaGenerated, 0));
        Assert.Empty(Use(gone, 0x1002, 1));
    }

    [Fact]
    public void Freythorn_points_each_bring_finn_for_the_instance_and_the_boss_point_shows_once_the_king_is_dead()
    {
        var session = Session([], Poe2QuestObjects.SummonFinnFreythorn, Poe2QuestObjects.SummonFinnBoss);
        Assert.Equal(0, session.ServerObjects[1].State("visible"));       // the boss altar is not cleansed yet
        session.Handle(AreaGenerated, 0);
        Assert.Empty(Use(session, 0x1002, 0));                              // hidden: no summon

        var summoned = Use(session, 0x1001, 5);
        Assert.Contains(Created(session, 2), summoned);                    // Finn at the first point
        Assert.Equal(0, session.ServerObjects[2].State("emerged"));
        session.Tick(8 + Poe2QuestObjects.FinnEmergeMs / 1000.0);
        Assert.Equal(1, session.ServerObjects[2].State("emerged"));
        Assert.DoesNotContain(session.QuestFlags, f => f.Contains("Summon", StringComparison.Ordinal));   // no flag of its own

        Use(session, 0x1003, 10);
        Assert.Contains(InstanceNpcsPoe2.Talk(0x1003, 0), session.Handle(Option(0), 15));   // "Freythorn" (NPCTextAudio 7658)
        var left = session.Handle(Continue, 20);
        Assert.Equal(1, session.ServerObjects[2].State("depart"));
        Assert.Contains(StatesSent(session, 2), left);
        Assert.Contains("FinnCanopyFreythornGossipSeen", session.QuestFlags);
        Assert.Equal(1, session.ServerObjects[0].State("activated"));      // a later flag keeps the point used

        var afterBoss = Session([Poe2QuestObjects.FreythornBossDefeated], Poe2QuestObjects.SummonFinnFreythorn, Poe2QuestObjects.SummonFinnBoss);
        Assert.Equal(1, afterBoss.ServerObjects[1].State("visible"));
        afterBoss.Handle(AreaGenerated, 0);
        var atBoss = Use(afterBoss, 0x1002, 0);
        Assert.Contains(Created(afterBoss, 3), atBoss);
        Use(afterBoss, 0x1004, 5);
        var king = afterBoss.Handle(Option(1), 10);                        // "The King in the Mists": a talk, he stays
        Assert.Contains(InstanceNpcsPoe2.Talk(0x1004, 1), king);
        afterBoss.Handle(Continue, 20);
        Assert.Contains("FinnCanopyKingInTheMistsDefeatedSeen", afterBoss.QuestFlags);
        Assert.Equal(0, afterBoss.ServerObjects[3].State("depart"));
    }

    [Fact]
    public void Quest_flags_move_only_the_states_their_rules_name()
    {
        var point = Poe2ServerObjects.Of(Types.Value[Poe2QuestObjects.SummonFinnBoss], 0, 0).WithState("activated", 1);
        var later = point.ForFlags(new HashSet<string> { Poe2QuestObjects.FreythornBossDefeated });
        Assert.Equal((1, 1), (later.State("visible"), later.State("activated")));
        Assert.Equal(0, point.ForFlags(new HashSet<string>()).State("visible"));
    }

    [Fact]
    public void The_shown_point_starts_visible_and_its_rule_hides_it_once_used()
    {
        var point = Poe2ServerObjects.Of(Types.Value[Poe2QuestObjects.SummonFinnHuntingGrounds], 0, 0);
        Assert.Equal(new (string, int)[] { ("activated", 0), ("visible", 1) }, point.StateDefaults);
        Assert.True(Poe2QuestObjects.CanSummon(point, new HashSet<string>()));
        Assert.False(Poe2QuestObjects.CanSummon(point.ForFlags(new HashSet<string> { Poe2QuestObjects.FinnHuntingGroundsSummoned }), new HashSet<string>()));
    }
}
