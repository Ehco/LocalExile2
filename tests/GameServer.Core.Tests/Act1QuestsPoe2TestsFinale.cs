using System.Reflection;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The end of Act 1 over the areas it goes through, each entered with what the one before saved: Count Geonor and the
/// Putrid Wolf with their registered scripts in Ogham Manor, the camp's hand-in and the Hooded One's last options, and the
/// first steps in the Vastiri Outskirts.</summary>
public class Act1QuestsPoe2TestsFinale
{
    const string Killed = "IronCountKilled", KilledRow = "G1_15BaronBossKilled", Seen = "IronCountSeen", Arena = "IronCountArenaEntered",
        Heard = "HoodedOneEndOfActGossipSeen", Travelled = "TravelledToPlainsOfVastiri",
        RewardSeen = "MudBurrowerQuestRewardSeen", RewardTaken = "MudBurrowerQuestRewardTaken", BurrowerDone = "MudBurrowerQuestCompleted";
    const uint HoodedId = 0x1001, RenlyId = 0x1002;
    const ushort Camp = 0x3f70, Outskirts = 0xf9cf;
    const int CountLife = 9000, WolfLife = 12000;
    const byte Speak = 6, Again = 7, TravelEast = 8, Reward = 18;

    static readonly byte[] Goodbye = Convert.FromHexString("00A400"), Resurrect = Convert.FromHexString("006C0000");
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");
    static byte[] Pin(ushort hash) => Convert.FromHexString("005B" + "00" + hash.ToString("X4") + "00001002" + "00");

    const string Uncut = "Metadata/Items/Gems/SupportGemUncut";
    static readonly Dictionary<string, Poe2Items.ItemType> Types = new()
    {
        [Uncut] = new(Uncut, 0x1000, "SupportGemUncut", 0x1000, 1, 1, 1, 1, ["Base", "Usable", "Stack"]),
    };

    static readonly Poe2Quests Quests = new(
        ["Visited-G1_15", "Visited-G1_town", "Visited-G2_1", Seen, Arena, Killed, KilledRow, Heard, Travelled, BurrowerDone, RewardSeen, RewardTaken],
        [new("G1_town", Camp, 1, true), new("G2_1", Outskirts, 2, false)],
        entered: new Dictionary<string, string[]> { ["G1_15"] = ["Visited-G1_15"], ["G1_town"] = ["Visited-G1_town"], ["G2_1"] = ["Visited-G2_1"] },
        granted: new Dictionary<string, string[]> { ["G2_1"] = [Travelled] },
        offers: [new("MudBurrower", RewardTaken, [(Uncut, 4, 1)], Gold: 100)]);

    static readonly Poe2Bosses Bosses = Poe2Bosses.Parse($$"""
        {"bosses":[
          {"id":"{{Act1BossScripts.Geonor}}","row":1542,"name":"Count Geonor","areas":[{"area":"G1_15","level":15}],"killFlag":null,"bar":true,
           "skills":[{"effect":1199,"id":"MeleeAtAnimationSpeedBoss","active":"melee","castMs":1000,"levels":[[1,500,600]]}]},
          {"id":"{{Act1BossScripts.PutridWolf}}","row":1546,"name":"Geonor, the Putrid Wolf","areas":[],"killFlag":"{{KilledRow}}","bar":true,
           "skills":[{"effect":1301,"id":"MAASBaronBossSword","active":"melee","castMs":1000,"levels":[[1,510,610]]}]}]}
        """);

    // The conditions, flags and scripts of the options as server-objects.json has them.
    static readonly string[] NpcComponents =
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"];
    static readonly Poe2ServerObjects.ObjectType Hooded = new("Metadata/NPC/Four_Act1/HoodedMentor", NpcComponents,
        Talk:
        [
            new(Speak, "Quests", Requires: [Killed], Excludes: [Travelled], Start: [Heard], Finish: Heard, Voiced: true),
            new(Again, "Quests", Requires: [Travelled], Start: [Heard], Finish: Heard,
                Script: "triggerer.EnableWaypoint(G2_1); triggerer.FinishNPCChat();", Voiced: true),
            new(TravelEast, "Quests", Requires: [Heard], Excludes: ["Visited-G2_1"], Sets: [Travelled],
                Script: "triggerer.EnableWaypoint(G2_1); triggerer.AreaTransitionTo(G2_1, false, 0.1); triggerer.FinishNPCChat();"),
        ], NpcRow: 279);
    static readonly Poe2ServerObjects.ObjectType Renly = new("Metadata/NPC/Four_Act1/Renly", NpcComponents,
        Talk: [new(Reward, "QuestReward", Requires: [BurrowerDone], Excludes: [RewardTaken], Start: [RewardSeen], Offer: "MudBurrower")]);

    /// <summary>What the character keeps between areas.</summary>
    sealed class Saved
    {
        public string[] Flags = [BurrowerDone], Waypoints = ["G1_town"];
        public IReadOnlyList<SavedItem> Items = [];
        public int FlagSaves, WaypointSaves;
        public string[] Quest => [.. Flags.Where(f => !f.StartsWith("Visited-")).Order()];
    }

    sealed class Visit
    {
        public readonly InstanceSessionPoe2 Session;
        double _now;

        public Visit(Saved saved, Poe2Areas.Area area, bool travel = false, Poe2Monster[]? monsters = null, params Poe2ServerObjects.ObjectType[] npcs)
        {
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5_000_000, Mana: 30,
                    Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))), walkSpeed: 10,
                monsters: monsters, itemTypes: Types, items: saved.Items, onItems: i => saved.Items = i,
                serverObjects: [.. npcs.Select((t, i) => Poe2ServerObjects.Of(t, 210 + i, 200))],
                questFlags: saved.Flags, waypoints: saved.Waypoints, quests: Quests, area: area, random: new Random(3),
                onQuestFlags: f => { saved.Flags = [.. f]; saved.FlagSaves++; },
                onWaypoints: w => { saved.Waypoints = [.. w]; saved.WaypointSaves++; })
            { BossTable = Bosses, QuestTravel = travel };
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
        }

        public void Run(double seconds)
        {
            for (double end = _now + seconds; _now < end - 1e-9;) { _now = Math.Round(_now + 0.05, 2); Session.Tick(_now); }
        }

        public void Until(Func<bool> done, double limit = 20)
        {
            for (double end = _now + limit; !done(); Run(0.05)) Assert.True(_now < end, $"not reached by {_now}");
        }

        public void Hurt(int boss, int damage) => Session.DamageMonsterQuietly(boss, damage, _now).ToList();

        public void CountToWolf()
        {
            Until(() => Session.BossFighting(0));
            Until(() => { Hurt(0, CountLife); return !Session.IsDormant(1); });
        }

        public void KillWolf() => Until(() => { if (Session.MonsterLife(1) > 0) Hurt(1, WolfLife); return Session.MonsterLife(1) == 0; }, 40);

        public void DieAndResurrect()
        {
            typeof(InstanceSessionPoe2).GetField("_playerLife", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Session, 0);
            Run(0.05);
            Session.Handle(Resurrect, _now);
        }

        public void Open(uint npc)
        {
            Session.Handle(Click(npc), _now);
            Session.Handle(InstanceCombatPoe2Tests.Release, _now);
            Until(() => Session.TalkingTo == npc);
        }

        public IReadOnlyList<byte[]> Choose(byte option) => Session.Handle([0x00, 0xA1, 0x00, option], _now);
        public IReadOnlyList<byte[]> Leave() => Session.Handle(Goodbye, _now);
        public IReadOnlyList<byte[]> World(ushort to) => Session.Handle(Pin(to), _now);
    }

    static Visit Manor(Saved saved) => new(saved, Poe2Areas.ById("G1_15")!,
        monsters: [Boss(Act1BossScripts.Geonor, 1542, CountLife, false), Boss(Act1BossScripts.PutridWolf, 1546, WolfLife, true)]);
    static Visit InCamp(Saved saved, bool travel) => new(saved, Poe2Areas.ById("G1_town")!, travel, null, Hooded, Renly);
    static Visit Vastiri(Saved saved) => new(saved, new("G2_1", Outskirts, 16, ["G1_town"], Act: 2));

    static Poe2Monster Boss(string id, ushort row, int life, bool dormant)
    {
        var v = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"],
            SharedStates: ["boss_life_bar", "first_aggro", "dead", "sitting", "big_wolf_time", "seen_intro", "seen_phase_change", "removed"],
            AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 4, MaxAgroRange: 60, AttackEffect: 1, AttackLevels: [[1, 500, 600]]);
        var level = new Poe2Monsters.LevelStats(15, 1, 1, 10, 0, 0, 0);
        return new(id, row, 15, new MonsterObjectPoe2(205, 200, (uint)life, v.Components, SharedStates: v.SharedStates), v, level, Poe2Monsters.AttackOf(v, level))
        { Dormant = dormant };
    }

    static int Count(IEnumerable<byte[]> sent, ushort id) => sent.Count(m => (m[0] << 8 | m[1]) == id);

    // Neither the choice nor the World panel gets a character east who has not finished; nothing is saved by trying.
    static void AssertHeldBack(Saved saved, bool travel)
    {
        var camp = InCamp(saved, travel);
        var before = (string.Join(",", saved.Flags), string.Join(",", saved.Waypoints), saved.FlagSaves, saved.WaypointSaves);
        camp.Open(HoodedId);
        foreach (byte option in new[] { Speak, Again, TravelEast }) Assert.Empty(camp.Choose(option));
        camp.Leave();
        Assert.Empty(camp.World(Outskirts));
        Assert.Null(camp.Session.LeavingTo);
        Assert.Equal(before, (string.Join(",", saved.Flags), string.Join(",", saved.Waypoints), saved.FlagSaves, saved.WaypointSaves));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_finale_leads_from_the_wolf_through_the_camp_to_the_Vastiri_Outskirts(bool travel)
    {
        var saved = new Saved();
        var first = Manor(saved);
        first.CountToWolf();
        first.Until(() => first.Session.BossFighting(1));
        first.Hurt(1, WolfLife / 4);
        first.DieAndResurrect();
        Assert.Equal([Arena, Seen, BurrowerDone], saved.Quest);         // the Count's end and a lost fight finish nothing
        AssertHeldBack(saved, travel);

        // The hand-in is open all the same, and paid once.
        var camp = InCamp(saved, travel);
        camp.Open(RenlyId);
        uint gold = camp.Session.Gold;
        camp.Choose(Reward);
        Assert.Equal(gold + 100, camp.Session.Gold);
        Assert.Single(saved.Items);

        var second = Manor(saved);
        second.CountToWolf();
        Assert.DoesNotContain(Killed, saved.Flags);
        second.KillWolf();
        string[] finished = [KilledRow, Arena, Killed, Seen, BurrowerDone, RewardSeen, RewardTaken];
        Assert.Equal(finished.Order(), saved.Quest);

        // Travel East comes after the conversation, once it has been heard to its end.
        camp = InCamp(saved, travel);
        camp.Open(HoodedId);
        Assert.Empty(camp.Choose(TravelEast));
        Assert.Contains(InstanceNpcsPoe2.Talk(HoodedId, Speak), camp.Choose(Speak));
        Assert.DoesNotContain(Heard, saved.Flags);
        camp.Leave();
        Assert.Equal(finished.Append(Heard).Order(), saved.Quest);
        Assert.Equal((0, null), (saved.WaypointSaves, camp.Session.LeavingTo));
        Assert.Empty(camp.World(Outskirts));

        var sent = camp.Choose(TravelEast);
        Assert.Contains(InstanceNpcsPoe2.Talk(0), sent);
        Assert.Equal((1, travel ? 1 : 0), (Count(sent, 0x5a), Count(sent, InstanceProtocolPoe2.ChangeAreaId)));
        Assert.Equal(["G1_town", "G2_1"], saved.Waypoints.Order());
        Assert.Equal(finished.Append(Heard).Append(Travelled).Order(), saved.Quest);
        if (!travel)
        {
            // The switch is off: the option may be had again, with nothing new, and the World panel makes the journey.
            Assert.Null(camp.Session.LeavingTo);
            int flagSaves = saved.FlagSaves;
            camp.Open(HoodedId);
            Assert.Equal([InstanceNpcsPoe2.Talk(0)], camp.Choose(TravelEast));
            Assert.Equal((1, flagSaves), (saved.WaypointSaves, saved.FlagSaves));
            Assert.Equal([InstanceProtocolPoe2.ChangeArea(Outskirts)], camp.World(Outskirts));
        }
        Assert.Equal((Outskirts, true), (camp.Session.LeavingTo, camp.Session.LeavingAtWaypoint));
        Assert.Empty(camp.World(Outskirts));                            // on the way already
        Assert.Equal(1, saved.WaypointSaves);

        var east = Vastiri(saved);
        Assert.Contains("Visited-G2_1", saved.Flags);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(Camp)], east.World(Camp));

        AssertNothingLeftToDo(saved, travel);
    }

    // Back in the camp, and in the Manor: what is done stays done and is not given again.
    static void AssertNothingLeftToDo(Saved saved, bool travel)
    {
        string[] flags = [.. saved.Flags.Order()], waypoints = [.. saved.Waypoints.Order()];
        int flagSaves = saved.FlagSaves, waypointSaves = saved.WaypointSaves;
        var camp = InCamp(saved, travel);
        camp.Open(HoodedId);
        Assert.Empty(camp.Choose(TravelEast));
        Assert.Empty(camp.Choose(Speak));
        camp.Choose(Again);
        Assert.Equal(0, Count(camp.Leave(), 0x5a));
        camp.Open(RenlyId);
        uint gold = camp.Session.Gold;
        Assert.Empty(camp.Choose(Reward));
        Assert.Equal(gold, camp.Session.Gold);
        Assert.Single(camp.Session.MainInventory);
        Assert.Null(camp.Session.LeavingTo);
        camp.Leave();

        var manor = Manor(saved);
        manor.CountToWolf();
        manor.KillWolf();
        Assert.Equal(flags, saved.Flags.Order());
        Assert.Equal(waypoints, saved.Waypoints.Order());
        Assert.Equal((flagSaves, waypointSaves), (saved.FlagSaves, saved.WaypointSaves));
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(Outskirts)], camp.World(Outskirts));
    }

    // Talk left before its end, and a character who logs off with the way open but not taken.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_reload_in_the_camp_keeps_the_steps_taken_and_the_way_east(bool travel)
    {
        var saved = new Saved { Flags = [Killed, Seen, Arena] };
        var camp = InCamp(saved, travel);
        camp.Open(HoodedId);
        camp.Choose(Speak);                                             // the connection ends before Continue
        camp = InCamp(saved, travel);
        camp.Open(HoodedId);
        Assert.Empty(camp.Choose(TravelEast));
        camp.Choose(Speak);
        camp.Leave();

        camp = InCamp(saved, travel);
        camp.Open(HoodedId);
        camp.Choose(TravelEast);
        Assert.Equal(travel ? Outskirts : null, camp.Session.LeavingTo);

        // The area was never entered: the option is still there and gives the waypoint no second time.
        camp = InCamp(saved, travel);
        camp.Open(HoodedId);
        var sent = camp.Choose(TravelEast);
        Assert.Equal((0, travel ? 1 : 0), (Count(sent, 0x5a), Count(sent, InstanceProtocolPoe2.ChangeAreaId)));
        Assert.Equal((1, travel ? Outskirts : null), (saved.WaypointSaves, camp.Session.LeavingTo));
        Assert.DoesNotContain("Visited-G2_1", saved.Flags);
        Assert.Equal([InstanceProtocolPoe2.ChangeArea(Outskirts)], InCamp(saved, travel).World(Outskirts));
    }
}
