using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Wave 103, the Act 2 and Act 3 quest audit (Poe2LaterQuests): the quest bosses' seen and kill flags, the
/// items handed to Zarka, Shambrin and Oswald, the "held before" flags, Act 3's forced dialogues, Oswald's transition and
/// the flags entering an area grants. Everything runs only with the later acts (LaterActsTravel, Game_POE2_LATER_ACTS=1).</summary>
public class Act2And3QuestsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Goodbye = Convert.FromHexString("00A400");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");
    static readonly uint Main = InstanceInventoriesPoe2.InventoryId(0);

    static readonly string[] NpcComponents =
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"];

    const string Ruby = "Metadata/Items/QuestItems/Gallows/Act2/EyeOfTheTitan", Hammer = "Metadata/Items/QuestItems/Gallows/Act3/VaalForgermasterHammer",
        Barya = "Metadata/Items/QuestItems/Sanctum/SanctumKeyQuest";

    static Poe2Items.ItemType Type(string id, uint hash) => new(id, (int)(hash & 0xffff), id[(id.LastIndexOf('/') + 1)..], hash, 1, 1, 1, 1, ["Base", "Quest"]);

    static readonly Dictionary<string, Poe2Items.ItemType> Types = new()
    {
        [Ruby] = Type(Ruby, 0x5000),
        [Hammer] = Type(Hammer, 0x5001),
        [Barya] = Type(Barya, 0x5002),
    };

    static readonly string[] Flags =
    [
        "FlameRubyHeld", "ZarkaA2RubyReceived", "EyeOfTheTitanUsed", "TreasureVaultHamerHeld", "TreasureVaultHamerDelivered",
        "SanctumIntroNewHaveQuestTexts", "SanctumKeyHeldBefore", "DoryaniSanctumConvoOneSeen", "AlvaSanctumConvoOneSeen",
        "OswaldG3IntroSeen", "Visited-G2_town", "Visited-G2_13", "Visited-G2_11", "MarakethMysticVastiriOutskirtsArduraCaravanUnlocked",
        "SanctumIntroZarkaAncientTrialSeen", "NEVER_SET", "Visited-G1_town", "Visited-G1_1", "MillerDefeated",
    ];

    static readonly Poe2Quests Quests = new(Flags, [],
        entered: new Dictionary<string, string[]>
        {
            ["G2_town"] = ["Visited-G2_town"], ["G2_13"] = ["Visited-G2_13"], ["G2_11"] = ["Visited-G2_11"], ["G2_1"] = ["Visited-G2_1"],
            ["G1_town"] = ["Visited-G1_town"], ["G1_1"] = ["Visited-G1_1"],
        },
        granted: new Dictionary<string, string[]>
        {
            // quests.json as quests.py wrote it (wave 97).
            ["G2_town"] = ["MarakethMysticVastiriOutskirtsArduraCaravanUnlocked", "Visited-G2_11", "Visited-G2_13"],
            ["G2_11"] = ["NEVER_SET"], ["G2_13"] = ["SanctumIntroZarkaAncientTrialSeen"], ["G2_1"] = ["TravelledToPlainsOfVastiri"],
            ["G1_town"] = ["MillerDefeated", "Visited-G1_1"],
        },
        questItems: new Dictionary<string, Poe2Quests.QuestItem>
        {
            [Ruby] = new("FlameRubyHeld", "EyeOfTheTitanUsed"),
            [Hammer] = new("TreasureVaultHamerHeld", null),
            [Barya] = new("SanctumIntroNewHaveQuestTexts", null),
        });

    static readonly Poe2Areas.Area G2Town = new("G2_town", 0x6a61, 32, ["G2_1", "G2_11", "G2_13", "G3_1"], Town: true, Act: 2);

    // NPCTalk rows of build 26744644 (MarakethMystic #4, OswaldZigguratEncampment #0 / #11, DoryaniPast #0's script on a
    // stand-in, AlvaSanctum #0).
    static readonly Poe2ServerObjects.ObjectType Zarka = new("Metadata/NPC/Four_Act2/MarakethMystic", NpcComponents,
        Talk: [new(4, "Quests", Requires: ["FlameRubyHeld"], Excludes: ["ZarkaA2RubyReceived"], Start: ["ZarkaA2RubyReceived"], Finish: "ZarkaA2RubyReceived")],
        NpcRow: 331);

    static readonly Poe2ServerObjects.ObjectType Oswald = new("Metadata/NPC/Four_Act3/OswaldZigguratEncampment", NpcComponents,
        Talk:
        [
            new(0, "Gossip", Excludes: ["OswaldG3IntroSeen"], Start: ["OswaldG3IntroSeen"], Finish: "OswaldG3IntroSeen",
                Script: "triggerer.FinishNPCChat(); triggerer.SetQuestFlag( OswaldG3IntroSeen ); DirtyTransition();"),
            new(11, "Quests", Requires: ["TreasureVaultHamerHeld"], Start: ["TreasureVaultHamerDelivered"], Finish: "TreasureVaultHamerDelivered",
                Script: "globals.craftingbenchthreetoone.DirtyTransition();"),
        ], NpcRow: 403);

    static readonly Poe2ServerObjects.ObjectType DoryaniTalk = new("Metadata/NPC/Four_Act3/DoryaniStandIn", NpcComponents,
        Talk: [new(0, "Quests", Start: ["DoryaniSanctumConvoOneSeen"], Script: "triggerer.FinishNPCChat(); triggerer.ForceInteractWithNPC( globals.alva_chamber );")]);

    static readonly Poe2ServerObjects.ObjectType AlvaSanctum = new("Metadata/NPC/Four_Act3/AlvaSanctum", NpcComponents,
        Talk: [new(0, "Quests", Requires: ["DoryaniSanctumConvoOneSeen"], Start: ["AlvaSanctumConvoOneSeen"])], NpcRow: 459);

    // Rathbreaker as BossesAct2And3Poe2Tests serves him (bosses.py's shape; the rows are stand-ins).
    const string RathbreakerJson = """
        {"bosses": [
         {"id":"Metadata/Monsters/HyenaMonster/RathbreakerBoss","row":705,"name":"Rathbreaker","areas":[{"area":"G2_1","level":16}],
          "killFlag":"G2_1RathbreakerBossKilled","bar":true,"lifeMultiplier":203,"damageMultiplier":281,
          "skills":[{"effect":200,"id":"MeleeAtAnimationSpeedBoss","active":"melee","castMs":1000,"levels":[[1,900,950]]},{"effect":201,"id":"RathbreakerCharge","active":"drive_by_charge","castMs":1000,"levels":[[1,901,951]],"cooldownMs":8000},{"effect":202,"id":"GARathbreakerEnrageSlam","active":"geometry_attack","castMs":1000,"levels":[[1,902,952]],"cooldownMs":5000},{"effect":203,"id":"GARathbreakerChargeSlash","active":"geometry_attack","castMs":1000,"levels":[[1,903,953]]},{"effect":204,"id":"EGHyenaDogpileBig","active":"execute_geal","castMs":1433,"levels":[[1,904,954]]},{"effect":205,"id":"GTRathbreakerBossSpawnPack","active":"geometry_trigger","castMs":1000,"levels":[[1,905,955]]},{"effect":206,"id":"TCRathbreakerDrivebyCharge","active":"table_charge","castMs":1000,"levels":[[1,906,956]],"cooldownMs":8000},{"effect":207,"id":"GARathbreakerSpearRain","active":"geometry_attack","castMs":1000,"levels":[[1,907,957]]},{"effect":208,"id":"GTRathbreakerSpearRainCascade","active":"geometry_trigger","castMs":1000,"levels":[[1,908,958]]},{"effect":209,"id":"EAARathbreakerLacerateSlam","active":"empty_action_attack","castMs":1000,"levels":[[1,909,959]],"cooldownMs":15000},{"effect":210,"id":"GARathbreakerLacerateLeft","active":"geometry_attack","castMs":1000,"levels":[[1,910,960]]},{"effect":211,"id":"GARathbreakerSlam","active":"geometry_attack","castMs":1000,"levels":[[1,911,961]]},{"effect":212,"id":"GARathbreakerLacerateRight","active":"geometry_attack","castMs":1000,"levels":[[1,912,962]]}]}
        ]}
        """;

    static InstanceSessionPoe2 Session(bool later, IEnumerable<string> flags, IEnumerable<SavedItem>? items, params Poe2ServerObjects.ObjectType[] types) =>
        new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30, ClassRow: 6), walkSpeed: 10,
            levelStarts: [0, 1, 2], itemTypes: Types, items: items,
            serverObjects: [.. types.Select((t, i) => Poe2ServerObjects.Of(t, 210 + i, 200))],
            questFlags: flags, quests: Quests, area: G2Town) { LaterActsTravel = later };

    static void Open(InstanceSessionPoe2 session, uint npc)
    {
        session.Handle(AreaGenerated, 0);
        session.Handle(Click(npc), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
    }

    [Fact]
    public void The_quest_bosses_set_the_trackers_seen_and_kill_flags()
    {
        Assert.Equal(["RathbreakerSeen"], Poe2LaterQuests.SeenFlags("Metadata/Monsters/HyenaMonster/RathbreakerBoss"));
        Assert.Equal(["RathbreakerDefeated"], Poe2LaterQuests.KillFlags("Metadata/Monsters/HyenaMonster/RathbreakerBossCampaignSTANDALONE"));
        Assert.Equal(["OpenTheDesertGatesKilledBoss", "DesertSandstormSeen"], Poe2LaterQuests.KillFlags("Metadata/Monsters/PerennialKingHumanBoss"));
        Assert.Equal(["A2PerennialKingSlain", "PerennialKingFinalDefeated"], Poe2LaterQuests.KillFlags("Metadata/Monsters/PerennialKingStage2/PerennialKing"));
        Assert.Equal(["DoryaniDefeated"], Poe2LaterQuests.KillFlags("Metadata/Monsters/DoryaniMechSuit/DoryaniMech"));
        Assert.Empty(Poe2LaterQuests.KillFlags("Metadata/Monsters/Doryani/DoryaniInThePast/DoryaniPast"));   // hands over to the mech
        Assert.Empty(Poe2LaterQuests.SeenFlags("Metadata/Monsters/NoSuchBoss"));
        Assert.Empty(Poe2LaterQuests.SeenFlags(null));
        // Every boss with quest flags has a script (the fight's start and death set them).
        Assert.All(Poe2LaterQuests.Bosses.Keys, v => Assert.NotNull(InstanceSessionPoe2.BossScripts.Find(v)));
        Assert.All(Poe2LaterQuests.BossQuestItems.Keys, v => Assert.NotNull(InstanceSessionPoe2.BossScripts.Find(v)));
    }

    [Fact]
    public void Giving_zarka_the_flame_ruby_uses_it_only_with_the_later_acts()
    {
        var ruby = new SavedItem(Main, 0, 0, Types[Ruby].Hash, 1);
        var on = Session(true, ["FlameRubyHeld"], [ruby], Zarka);
        Open(on, 0x1001);
        on.Handle(Option(4), 2);
        var sent = on.Handle(Goodbye, 3);

        Assert.Contains("ZarkaA2RubyReceived", on.QuestFlags);
        Assert.Contains("EyeOfTheTitanUsed", on.QuestFlags);   // "Take the Horn of the Vastiri" needs it
        Assert.DoesNotContain("FlameRubyHeld", on.QuestFlags);
        Assert.Empty(on.MainInventory);
        Assert.Contains(sent, m => m[1] == 0xde);

        var off = Session(false, ["FlameRubyHeld"], [ruby], Zarka);
        Open(off, 0x1001);
        off.Handle(Option(4), 2);
        off.Handle(Goodbye, 3);
        Assert.Contains("ZarkaA2RubyReceived", off.QuestFlags);
        Assert.DoesNotContain("EyeOfTheTitanUsed", off.QuestFlags);
        Assert.Single(off.MainInventory);
    }

    [Fact]
    public void Oswald_takes_the_hammer_and_is_shown_once_met()
    {
        var hammer = new SavedItem(Main, 0, 0, Types[Hammer].Hash, 1);
        var session = Session(true, ["TreasureVaultHamerHeld"], [hammer], Oswald);
        Assert.Equal(1, session.ServerObjects[0].TransitionState);   // hidden until his introduction (Renly's rule)
        Open(session, 0x1001);
        session.Handle(Option(11), 2);
        session.Handle(Goodbye, 3);

        Assert.Contains("TreasureVaultHamerDelivered", session.QuestFlags);
        Assert.DoesNotContain("TreasureVaultHamerHeld", session.QuestFlags);
        Assert.Empty(session.MainInventory);

        Assert.Equal(2, Session(true, ["OswaldG3IntroSeen"], null, Oswald).ServerObjects[0].TransitionState);
    }

    static readonly Poe2Bosses RathbreakerTable = Poe2Bosses.Parse(RathbreakerJson);
    static readonly Poe2Monsters.LevelStats Level16 = new(16, 158, 29.93, 100, 0, 0, 0);

    static InstanceSessionPoe2 Fight(bool later)
    {
        const string id = "Metadata/Monsters/HyenaMonster/RathbreakerBoss";
        var v = new Poe2Monsters.Variety(id, 705, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"],
            SharedStates: ["boss_life_bar", "hidden", "dead"], AttackSpeed: 1650, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 3,
            MaxAgroRange: 60, AttackEffect: 7, AttackLevels: [[1, 700, 800]]);
        var attack = Poe2Monsters.AttackOf(v, Level16);
        var boss = new Poe2Monster(id, 705, 16, new MonsterObjectPoe2(205, 200, 1000, v.Components, SharedStates: v.SharedStates,
            Skills: Poe2Bosses.SkillsFor(RathbreakerTable.Find(id)!, 16, attack)), v, Level16, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000,
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))),
            monsters: [boss], random: new Random(3)) { BossTable = RathbreakerTable, LaterActsTravel = later };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        for (double t = 0; t <= 0.3; t += 0.05) session.Tick(t);
        _ = ((IEnumerable<byte[]>)typeof(InstanceSessionPoe2).GetMethod("DamageMonsterQuietly",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(session, [0, 5000, 0.4])!).ToList();
        for (double t = 0.45; t <= 12; t += 0.05)
        {
            session.Tick(t);
            if (session.MonsterLife(0) > 0)
                _ = ((IEnumerable<byte[]>)typeof(InstanceSessionPoe2).GetMethod("DamageMonsterQuietly",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(session, [0, 5000, t])!).ToList();
        }
        return session;
    }

    [Fact]
    public void Rathbreakers_fight_and_death_set_earning_passages_flags_only_with_the_later_acts()
    {
        var on = Fight(true);
        Assert.Equal(0, on.MonsterLife(0));
        Assert.Contains("RathbreakerSeen", on.QuestFlags);
        Assert.Contains("RathbreakerDefeated", on.QuestFlags);   // Zarka's "Earning Passage" (MarakethVastiriOutskirts #1)
        Assert.Contains("G2_1RathbreakerBossKilled", on.QuestFlags);

        var off = Fight(false);
        Assert.Equal(0, off.MonsterLife(0));
        Assert.Contains("G2_1RathbreakerBossKilled", off.QuestFlags);
        Assert.DoesNotContain("RathbreakerSeen", off.QuestFlags);
        Assert.DoesNotContain("RathbreakerDefeated", off.QuestFlags);
    }

    [Fact]
    public void Implied_flags_cover_the_hand_overs_and_the_keys_held_before()
    {
        Assert.Equal(["SanctumIntroNewHaveQuestTexts", "SanctumKeyHeldBefore"], Poe2LaterQuests.WithImplied(["SanctumIntroNewHaveQuestTexts"]));
        Assert.Equal(["ZarkaA2TusksReceived", "MastodonTusksUnavailable", "X"], Poe2LaterQuests.WithImplied(["ZarkaA2TusksReceived", "X", "MastodonTusksUnavailable"]));
        Assert.Equal(["X"], Poe2LaterQuests.WithImplied(["X"]));
    }

    [Fact]
    public void Doryanis_force_interact_opens_alvas_dialogue_in_the_black_chambers()
    {
        var on = Session(true, [], null, DoryaniTalk, AlvaSanctum);
        Open(on, 0x1001);
        var sent = on.Handle(Option(0), 2);
        Assert.Equal(InstanceNpcsPoe2.Talk(0x1002), sent[^1]);
        Assert.Equal(0x1002u, on.TalkingTo);

        var off = Session(false, [], null, DoryaniTalk, AlvaSanctum);
        Open(off, 0x1001);
        Assert.DoesNotContain(InstanceNpcsPoe2.Talk(0x1002), off.Handle(Option(0), 2));
        Assert.Equal("alva_chamber", Poe2QuestTriggers.ForcedGlobal("triggerer.ForceInteractWithNPC( globals.alva_chamber );"));
        Assert.Null(Poe2QuestTriggers.ForcedNpc("triggerer.ForceInteractWithNPC( globals.alva_chamber );"));   // not an Act 1 global
    }

    [Fact]
    public void Boarding_the_caravan_grants_neither_a_gated_stops_visit_nor_never_set()
    {
        var session = Session(true, [], null);

        Assert.Contains("MarakethMysticVastiriOutskirtsArduraCaravanUnlocked", session.QuestFlags);
        Assert.Contains("Visited-G2_town", session.QuestFlags);
        Assert.DoesNotContain("Visited-G2_13", session.QuestFlags);   // "Find a Relic Altar" before any Barya
        Assert.DoesNotContain("Visited-G2_11", session.QuestFlags);
        Assert.Empty(Poe2LaterQuests.Granted(Quests, new("G2_11", 0x1111, 30, ["G2_town"], Act: 2)));
        // Act 1's camp is unchanged: Visited-G1_1 (the World panel's pin) and MillerDefeated.
        Assert.Equal(["MillerDefeated", "Visited-G1_1"], Poe2LaterQuests.Granted(Quests, new("G1_town", 0x3f70, 15, ["G1_1", "G1_2"], Town: true, Act: 1)));
    }
}
