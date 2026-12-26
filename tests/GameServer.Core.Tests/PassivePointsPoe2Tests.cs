using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2's passive point totals: the quest flags' passive and weapon set points (QuestStaticRewards, sent in
/// S→C 0x3a), the Gateway's extra points and the nodes' SkillPointsGranted (PORTING-POE2.md, wave 28 follow-up).</summary>
public class PassivePointsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Goodbye = Convert.FromHexString("00A400");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    static byte[] Allocate(ushort node) =>
        new GameServer.Core.Protocol.Login.LoginWriter().U16(InstancePassivesPoe2.AllocateId).U8(0).U16(node).U8(0).U16(0).U8(0).ToArray();

    const ushort MeleeDamage = 0x0f60, Book = 0x1111;
    static readonly Poe2Passives Nodes = new(new Dictionary<ushort, Poe2Passives.Node>
    {
        [MeleeDamage] = new(MeleeDamage, "melee_damage1", "Melee Damage", []),
        [Book] = new(Book, "skill_points1", "Two points", [], Points: 2),
    });

    static readonly string[] Flags = ["Visited-G1_town", "UnaSkillBookUsed", "G5_6_7_FishCaught", "UnaIntroduced", "SpiritDraught1Used", "ManorGargoyleUsed"];
    const uint SpiritKey = 16095;

    static readonly Dictionary<string, Poe2Quests.PassiveReward> Rewards = new()
    {
        ["UnaSkillBookUsed"] = new(2, 2),
        ["G5_6_7_FishCaught"] = new(1, 0),
        ["UnaIntroduced"] = new(2, 2),   // invented, so a dialogue option grants points in the test
        ["SpiritDraught1Used"] = new(0, 0, [("base_spirit", SpiritKey, 30)]),
        ["ManorGargoyleUsed"] = new(0, 0, [("base_maximum_life", 118, 20)]),
    };

    static readonly Poe2Quests Quests = new(Flags, [new("G1_town", 0x3f70, 1, true)],
        new Dictionary<string, string[]> { ["G1_town"] = ["Visited-G1_town"] }, passiveRewards: Rewards);

    static readonly Poe2Areas.Area Town = Poe2Areas.ById("G1_town")!;
    static readonly string[] NpcComponents =
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"];

    static ServerObjectPoe2 Una(int x, int y) => new("Metadata/NPC/Four_Act1/Una", x, y, NpcComponents, SharedStates: [1])
    {
        StateDefaults = [("visible", 1)],
        Talks = new Dictionary<int, NpcTalk> { [0] = new(0, "Gossip", Start: ["UnaIntroduced"], Finish: "UnaIntroduced") },
    };

    static InstanceSessionPoe2 Session(IEnumerable<string>? flags = null, ushort extra = 0, int level = 1, IEnumerable<int>? passives = null,
        params ServerObjectPoe2[] objects) =>
        new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6, Experience: (uint)(level - 1)), walkSpeed: 10,
            levelStarts: [0, 1, 2, 3, 4, 5, 6, 7, 8, 9],
            serverObjects: objects, questFlags: flags, quests: Quests, area: Town, questPassivePoints: extra, passiveNodes: Nodes,
            passives: passives);

    static byte[] Tree(byte level, ushort questPoints, ushort weaponSetPoints, params ushort[] nodes) =>
        InstancePassivesPoe2.CharacterPassives(level, 6, nodes, [], questPoints: questPoints, weaponSetPoints: weaponSetPoints);

    [Fact]
    public void The_quest_table_reads_the_rewards_and_sums_those_of_the_flags_set()
    {
        Assert.Equal(new Poe2Quests.PassiveReward(3, 2), Quests.PassivePoints(["UnaSkillBookUsed", "G5_6_7_FishCaught", "Visited-G1_town"]));
        Assert.Equal(new Poe2Quests.PassiveReward(0, 0), Quests.PassivePoints([]));
        Assert.Equal(new Poe2Quests.PassiveReward(0, 0), Poe2Quests.Empty.PassivePoints(["UnaSkillBookUsed"]));

        string path = Path.Combine(Path.GetTempPath(), $"quests-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """
                {"flags":["A","B"],"waypoints":[],"areas":{},
                 "passiveRewards":{"A":{"points":2,"weaponSet":2},"B":{"points":1,"weaponSet":0}}}
                """);
            var loaded = Poe2Quests.Load(path);
            Assert.Equal(new Poe2Quests.PassiveReward(3, 2), loaded.PassivePoints(["A", "B"]));
            Assert.Equal(2, loaded.PassiveRewards.Count);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_quests_json_without_rewards_still_loads()
    {
        string path = Path.Combine(Path.GetTempPath(), $"quests-{Guid.NewGuid():N}.json");
        try
        {
            File.WriteAllText(path, """{"flags":["A"],"waypoints":[],"areas":{}}""");
            Assert.Empty(Poe2Quests.Load(path).PassiveRewards);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Entering_sends_the_quest_flags_points_plus_the_extra_points_and_the_weapon_set_points()
    {
        var session = Session(flags: ["UnaSkillBookUsed", "G5_6_7_FishCaught"], extra: 10, level: 5);

        var sent = session.Handle(AreaGenerated, 0);

        // 2 + 1 from the flags, 10 extra; weapon set 2 from the book.
        Assert.Contains(Tree(5, 13, 2), sent);
        Assert.Equal(13, session.QuestPassivePoints);
        Assert.Equal(2, session.WeaponSetPassivePoints);
        Assert.Equal(4 + 13, session.PassivePointsLeft);
    }

    [Fact]
    public void Quest_points_can_be_allocated_beyond_the_levels()
    {
        var session = Session(flags: ["UnaSkillBookUsed"]);
        session.Handle(AreaGenerated, 0);

        var first = session.Handle(Allocate(MeleeDamage), 0);

        Assert.Contains(Tree(1, 2, 2, MeleeDamage), first);
        Assert.Equal(1, session.PassivePointsLeft);
    }

    [Fact]
    public void A_nodes_skill_points_granted_count_towards_the_points_left()
    {
        // Level 3: two points; the node takes one and grants two.
        var session = Session(level: 3, passives: [Book]);
        session.Handle(AreaGenerated, 0);

        Assert.Equal(2 - 1 + 2, session.PassivePointsLeft);
        session.Handle(Allocate(MeleeDamage), 0);
        Assert.Equal(2, session.PassivePointsLeft);
    }

    [Fact]
    public void A_flag_with_points_set_by_a_dialogue_sends_the_tree_again_with_the_new_totals()
    {
        var session = Session(objects: [Una(210, 200)]);
        var entered = session.Handle(AreaGenerated, 0);
        Assert.Contains(Tree(1, 0, 0), entered);

        session.Handle(Click(0x1001), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        var picked = session.Handle(Option(0), 1);
        picked = [.. picked, .. session.Handle(Goodbye, 2)];

        Assert.Contains("UnaIntroduced", session.QuestFlags);
        Assert.Single(picked, m => m.AsSpan().SequenceEqual(Tree(1, 2, 2)));
        Assert.Equal(2, session.PassivePointsLeft);
    }

    [Fact]
    public void A_flag_without_points_does_not_send_the_tree()
    {
        var quests = new Poe2Quests(Flags, [new("G1_town", 0x3f70, 1, true)]);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6), walkSpeed: 10,
            serverObjects: [Una(210, 200)], quests: quests, area: Town);
        session.Handle(AreaGenerated, 0);

        session.Handle(Click(0x1001), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        var picked = session.Handle(Option(0), 1).Concat(session.Handle(Goodbye, 2));

        Assert.Contains("UnaIntroduced", session.QuestFlags);
        Assert.DoesNotContain(picked, m => m[1] == InstancePassivesPoe2.CharacterPassivesId && m[0] == 0);
    }

    [Fact]
    public void The_quest_flags_permanent_stats_go_into_the_sheet()
    {
        var without = Session();
        var with = Session(flags: ["SpiritDraught1Used", "ManorGargoyleUsed"]);

        Assert.Equal(without.Sheet.MaximumLife + 20, with.Sheet.MaximumLife);
        Assert.Contains((SpiritKey, 30), with.Sheet.Stats);
        Assert.DoesNotContain(without.Sheet.Stats, s => s.Key == SpiritKey);
        Assert.Equal([("base_spirit", SpiritKey, 30)], Quests.RewardStats(["SpiritDraught1Used", "UnaSkillBookUsed"]));
    }

    [Fact]
    public void A_flag_with_stats_set_by_a_dialogue_sends_the_stats_again_and_not_the_tree()
    {
        var quests = new Poe2Quests(Flags, [new("G1_town", 0x3f70, 1, true)], passiveRewards: new Dictionary<string, Poe2Quests.PassiveReward>
        {
            ["UnaIntroduced"] = new(0, 0, [("base_spirit", SpiritKey, 30)]),
        });
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6), walkSpeed: 10,
            serverObjects: [Una(210, 200)], quests: quests, area: Town);
        session.Handle(AreaGenerated, 0);

        session.Handle(Click(0x1001), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        var picked = session.Handle(Option(0), 1).Concat(session.Handle(Goodbye, 2)).ToList();

        // As after an equipment change: the sheet's stats with the hands' and the defences', and the pools after them.
        byte[] spirit = InstanceCombatPoe2.StatsUpdate(session.PlayerId, [(SpiritKey, 30)])[15..];
        Assert.Equal(3, picked.Count(m => m[0] == 0x01 && m[1] == 0xd3 && m.AsSpan().IndexOf(spirit) >= 0));
        Assert.Contains(InstanceCombatPoe2.LifeUpdate(session.PlayerId, session.PlayerLife), picked);
        Assert.Contains((SpiritKey, 30), session.Sheet.Stats);
        Assert.DoesNotContain(picked, m => m[1] == InstancePassivesPoe2.CharacterPassivesId && m[0] == 0);
    }
}