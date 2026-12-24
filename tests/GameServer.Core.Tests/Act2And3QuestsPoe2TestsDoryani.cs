using System.Reflection;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The end of Act 3's story in the Black Chambers as one session: Doryani with his registered scripts, his mech, the
/// conversations after the fight, and the character's next visit with the flags that were saved.</summary>
public class Act2And3QuestsPoe2TestsDoryani
{
    const string Human = "Metadata/Monsters/Doryani/DoryaniInThePast/DoryaniPast", Mech = "Metadata/Monsters/DoryaniMechSuit/DoryaniMech";
    const string Seen = "DoryaniSeen", Defeated = "DoryaniDefeated", DoryaniTalked = "DoryaniSanctumConvoOneSeen", AlvaTalked = "AlvaSanctumConvoOneSeen";
    const uint DoryaniId = 0x1006, AlvaId = 0x1007;             // after five monsters
    const int HumanLife = 9000, MechLife = 12000;
    static readonly byte[] Goodbye = Convert.FromHexString("00A400"), Resurrect = Convert.FromHexString("006C0000"), FirstOption = Convert.FromHexString("00A10000");
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    static readonly Poe2Areas.Area BlackChambers = new("G3_17", 0x7a17, 45, ["G3_16"], Act: 3);
    static readonly Poe2Quests Quests = new(["Visited-G3_17", Seen, Defeated, DoryaniTalked, AlvaTalked], [],
        entered: new Dictionary<string, string[]> { ["G3_17"] = ["Visited-G3_17"] });

    static readonly Poe2Bosses Bosses = Poe2Bosses.Parse($$"""
        {"bosses":[
          {"id":"{{Human}}","row":1,"name":"Doryani, Royal Thaumaturge","areas":[{"area":"G3_17","level":45}],"killFlag":null,"bar":true,
           "skills":[{"effect":1,"id":"MeleeAtAnimationSpeedUnique","active":"melee","castMs":1000,"levels":[[1,500,600]]}]},
          {"id":"{{Mech}}","row":2,"name":"Doryani's Triumph","areas":[{"area":"G3_17","level":45}],"killFlag":null,"bar":true,
           "skills":[{"effect":1,"id":"MeleeAtAnimationSpeedUnique","active":"melee","castMs":1000,"levels":[[1,500,600]]}]}]}
        """);

    // Stand-ins, as in Act2And3QuestsPoe2Tests: Doryani's first conversation hands over to Alva's (his script's
    // ForceInteractWithNPC). That each is offered once, and his only after the fight, is this test's own condition.
    static readonly string[] NpcComponents =
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"];
    static readonly Poe2ServerObjects.ObjectType DoryaniTalk = new("Metadata/NPC/Four_Act3/DoryaniStandIn", NpcComponents,
        Talk: [new(0, "Quests", Requires: [Defeated], Excludes: [DoryaniTalked], Start: [DoryaniTalked],
            Script: "triggerer.FinishNPCChat(); triggerer.ForceInteractWithNPC( globals.alva_chamber );")]);
    static readonly Poe2ServerObjects.ObjectType Alva = new("Metadata/NPC/Four_Act3/AlvaSanctum", NpcComponents,
        Talk: [new(0, "Quests", Requires: [DoryaniTalked], Excludes: [AlvaTalked], Start: [AlvaTalked])], NpcRow: 459);

    sealed class Visit
    {
        public readonly InstanceSessionPoe2 Session;
        public readonly List<string[]> Saves = [];
        double _now;

        public Visit(params string[] flags)
        {
            Poe2Monster Boss(string id, ushort row, int life, bool dormant)
            {
                var v = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: ["boss_life_bar", "disable_life_bar", "first_aggro", "dead"],
                    AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 3, MaxAgroRange: 60, AttackEffect: 1, AttackLevels: [[1, 500, 600]]);
                var level = new Poe2Monsters.LevelStats(45, 1, 1, 10, 0, 0, 0);
                return new(id, row, 45, new MonsterObjectPoe2(205, 200, (uint)life, v.Components, SharedStates: v.SharedStates), v, level, Poe2Monsters.AttackOf(v, level))
                { Dormant = dormant };
            }
            // As the Gateway places them: him, his script's adds and the one he hands over to, kept back.
            var script = InstanceSessionPoe2.BossScripts.Find(Human)!;
            int mechs = script.Adds.Where(a => a.Variety == Mech).Sum(a => a.Count) + (script.NextVariety == Mech ? 1 : 0);
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5_000_000, Mana: 30,
                    Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))), walkSpeed: 10,
                monsters: [Boss(Human, 1, HumanLife, false), .. Enumerable.Range(0, mechs).Select(_ => Boss(Mech, 2, MechLife, true))],
                serverObjects: [Poe2ServerObjects.Of(DoryaniTalk, 210, 200), Poe2ServerObjects.Of(Alva, 211, 200)],
                questFlags: flags, quests: Quests, area: BlackChambers, random: new Random(3), onQuestFlags: f => Saves.Add([.. f]))
            { BossTable = Bosses, LaterActsTravel = true };
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
        }

        public string[] Flags => [.. Session.QuestFlags.Where(f => !f.StartsWith("Visited-")).Order()];
        public int[] Awake => [.. Enumerable.Range(1, 4).Where(i => !Session.IsDormant(i) && Session.MonsterLife(i) > 0)];

        public void Until(Func<bool> done, double limit = 15)
        {
            for (double end = _now + limit; !done();) { Assert.True(_now < end, $"not reached by {_now}"); Run(0.05); }
        }

        public void Run(double seconds)
        {
            for (double end = _now + seconds; _now < end - 1e-9;) { _now = Math.Round(_now + 0.05, 2); Session.Tick(_now); }
        }

        public void Kill(int boss)
        {
            Until(() =>
            {
                if (Session.MonsterLife(boss) > 0) Session.DamageMonsterQuietly(boss, 1_000_000, _now).ToList();
                return Session.MonsterLife(boss) == 0;
            }, 40);
        }

        public void Hurt(int boss, int damage) => Session.DamageMonsterQuietly(boss, damage, _now).ToList();

        public void DieAndResurrect()
        {
            typeof(InstanceSessionPoe2).GetField("_playerLife", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(Session, 0);
            Run(0.05);
            Session.Handle(Resurrect, _now);
        }

        public IReadOnlyList<byte[]> Talk(int npc)
        {
            Session.Handle(Click(DoryaniId + (uint)npc), _now);
            Session.Handle(InstanceCombatPoe2Tests.Release, _now);
            Run(2);
            Assert.Equal(DoryaniId + (uint)npc, Session.TalkingTo);
            return Choose();
        }

        public IReadOnlyList<byte[]> Choose() => Session.Handle(FirstOption, _now);

        public void Leave() => Session.Handle(Goodbye, _now);
    }

    [Fact]
    public void The_fight_the_conversations_and_the_next_visit_keep_the_quest_in_order()
    {
        var visit = new Visit();
        visit.Until(() => visit.Session.BossFighting(0));
        Assert.Equal([Seen], visit.Flags);

        // The first phase, interrupted: he is whole again, his mech stays away, and nothing is credited.
        visit.Hurt(0, HumanLife / 4);
        visit.DieAndResurrect();
        Assert.Equal((false, HumanLife), (visit.Session.BossFighting(0), visit.Session.MonsterLife(0)));
        Assert.Empty(visit.Awake);
        Assert.Equal([Seen], visit.Flags);

        visit.Until(() => visit.Session.BossFighting(0));
        visit.Kill(0);
        Assert.Equal([Seen], visit.Flags);                      // the human phase alone is no kill
        int mech = Assert.Single(visit.Awake);

        // Nor is the mech's fight, interrupted; the same one stands there again, whole.
        visit.Until(() => visit.Session.BossFighting(mech));
        visit.Hurt(mech, MechLife / 4);
        visit.DieAndResurrect();
        Assert.Equal((mech, MechLife, 0), (Assert.Single(visit.Awake), visit.Session.MonsterLife(mech), visit.Session.MonsterLife(0)));
        Assert.Equal([Seen], visit.Flags);
        Assert.DoesNotContain(InstanceNpcsPoe2.Talk(AlvaId), visit.Talk(0));    // no conversation before the end
        visit.Leave();
        Assert.Equal([Seen], visit.Flags);

        visit.Until(() => visit.Session.BossFighting(mech));
        int saves = visit.Saves.Count;
        visit.Kill(mech);
        visit.Run(3);
        Assert.Equal([Defeated, Seen], visit.Flags);
        Assert.Equal(saves + 1, visit.Saves.Count);
        Assert.Empty(visit.Awake);                              // no other one follows

        // His conversation goes over into Alva's; each is had once.
        Assert.Equal(InstanceNpcsPoe2.Talk(AlvaId), visit.Talk(0)[^1]);
        Assert.Equal(AlvaId, visit.Session.TalkingTo);
        visit.Choose();
        visit.Leave();
        string[] all = [AlvaTalked, Defeated, DoryaniTalked, Seen];
        Assert.Equal(all, visit.Flags);
        Assert.Equal(all, visit.Saves[^1].Where(f => !f.StartsWith("Visited-")).Order());
        saves = visit.Saves.Count;
        for (int again = 0; again < 2; again++)
        {
            visit.Talk(1);
            visit.Leave();
            visit.Talk(0);
            Assert.NotEqual(AlvaId, visit.Session.TalkingTo);
            visit.Leave();
        }
        Assert.Equal((saves, 4), (visit.Saves.Count, visit.Flags.Length));

        // The next visit, with what was saved: the fight may be had again, but it changes nothing.
        var next = new Visit(visit.Saves[^1]);
        Assert.Equal(all, next.Flags);
        next.Until(() => next.Session.BossFighting(0));
        next.Kill(0);
        next.Kill(Assert.Single(next.Awake));
        next.Talk(0);
        Assert.NotEqual(AlvaId, next.Session.TalkingTo);
        next.Leave();
        next.Talk(1);
        next.Leave();
        Assert.Equal(all, next.Flags);
        Assert.Empty(next.Saves);
    }

    // A visit left between the two phases: only the start of the fight is kept, and the next one begins with him again.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_visit_left_before_the_end_keeps_only_that_he_was_seen(bool mechWoken)
    {
        var visit = new Visit();
        visit.Until(() => visit.Session.BossFighting(0));
        if (mechWoken) visit.Kill(0); else visit.Hurt(0, HumanLife / 4);

        var next = new Visit(visit.Saves[^1]);
        Assert.Equal([Seen], next.Flags);
        Assert.Equal((HumanLife, 0), (next.Session.MonsterLife(0), next.Awake.Length));
        next.Until(() => next.Session.BossFighting(0));
        Assert.Empty(next.Saves);
        next.Kill(0);
        next.Kill(Assert.Single(next.Awake));
        Assert.Equal([Defeated, Seen], next.Flags);
        Assert.Single(next.Saves);
    }
}
