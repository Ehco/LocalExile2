using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The Bloated Miller's fight reset in the middle of his roar, by the player's death and by the arena's timeout: the
/// Drowned already risen go, those still due do not rise, and the next roar raises all ten again, killed ones too.</summary>
public class BossResetPoe2TestsMiller
{
    const string Miller = Act1BossScripts.Miller, Drowned = Act1BossScripts.MillerDrowned, Roar = "GTSwollenMillerZombieSummon";
    const int Count = 10;
    const uint BossId = 0x1001;
    static readonly byte[] Resurrect = Convert.FromHexString("006C0000");
    static readonly Poe2Monsters.LevelStats Level = new(5, 40, 10, 10, 0, 0, 0);

    // The roar as bosses.py writes it (GeometryTrigger 492: ten waves of one point in 2 s).
    const string Json = """
        {"bosses":[{"id":"Metadata/Monsters/SwollenMiller/SwollenMillerBoss","row":1,"name":"The Bloated Miller","areas":[{"area":"G1_1","level":5}],
          "killFlag":null,"bar":true,"skills":[
           {"effect":1199,"id":"MeleeAtAnimationSpeedBoss","active":"melee","castMs":1000,"levels":[[1,500,600]]},
           {"effect":1848,"id":"SSMMillerZombieHoardSpawn","active":"summon_specific_monsters_on_target","castMs":1000,"levels":[[1,0,0]]},
           {"effect":6212,"id":"GTSwollenMillerZombieSummon","active":"geometry_trigger","castMs":1000,"levels":[[1,0,0]],"animation":"SummonMinion",
            "trigger":{"row":492,"effect":1848,"effectId":"SSMMillerZombieHoardSpawn","waves":10,"durationMs":2000,"shape":4,"origin":2,"outer":70,
             "inner":25,"arc":0,"direction":7,"turn":0,"mode":2,"angle":{"type":2,"mirror":false,"count":1,"growth":0.0,"step":0},
             "distance":{"type":1,"mirror":false,"count":1,"growth":0.0,"step":0},"exponent":0,"delayMs":0,"addOuter":false,"jitter":0,
             "statScaled":false,"noReachCheck":false,"retry":true,"offset":[0,0],"randomOffset":0,"followsSpeed":false}}]}]}
        """;

    // His roar's clip, 928 ms to the contact. It is 1.5 s long here, so that he decides again halfway through the waves.
    static readonly Poe2AnimationClips Clips = new(
        new Dictionary<string, Poe2AnimationClips.Variety>
        {
            [Miller] = new(["miller.ao"], false, true,
                new Dictionary<string, Poe2AnimationClips.Key> { ["SummonMinion"] = new([new Poe2AnimationClips.Entry("get_angry_01")]) }),
        },
        new Dictionary<string, Poe2AnimationClips.Rig>
        {
            ["miller.ao"] = new(null, new() { ["get_angry_01"] = new(1500, new() { ["contact"] = [928] }) }),
        },
        []);

    sealed class Fight
    {
        public readonly InstanceSessionPoe2 Session;
        public double Now;
        public readonly List<double> Hurt = [];

        // The Miller at (215, 200) with his own arena and Drowned, and the roar as his only move.
        public Fight(double? resetAfter = null, bool bossAdds = false)
        {
            var script = Act1BossScripts.MillerScript;
            var roar = script.Phases[0].Moves.Single(m => m.Effect == Roar);
            Assert.Equal((Drowned, Count), Assert.Single(script.Adds));
            var table = Poe2Bosses.Parse(Json);
            Poe2Monster Monster(string id, ushort row, uint life, bool dormant)
            {
                string[] states = ["boss_life_bar", "disable_life_bar", "first_aggro", "dead"];
                var v = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: states,
                    AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 3, MaxAgroRange: 60, AttackEffect: 1,
                    AttackLevels: [[1, 500, 600]]);
                var attack = Poe2Monsters.AttackOf(v, Level);
                IReadOnlyList<GrantedSkillPoe2> skills = table.Find(id) is { } boss ? Poe2Bosses.SkillsFor(boss, 5, attack) : [Poe2Monsters.Skill(attack!)];
                return new Poe2Monster(id, row, 5, new MonsterObjectPoe2(215, 200, life, v.Components, SharedStates: states, Skills: skills),
                    v, Level, attack) { Dormant = dormant };
            }
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 500_000,
                    Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))),
                monsters: [Monster(Miller, 1, 100_000, false), .. Enumerable.Range(0, Count).Select(_ => Monster(Drowned, 2, 50, true))],
                random: new Random(3)) { BossTable = table, AnimationClips = Clips };
            Session.OverrideBoss(Miller, new BossScriptPoe2 { Intro = script.Intro, Phases = [new BossPhasePoe2("one") { Moves = [roar] }],
                Arena = new() { RadiusCells = script.Arena!.RadiusCells, ResetAfterSeconds = resetAfter ?? script.Arena.ResetAfterSeconds } });
            if (bossAdds) Session.OverrideBoss(Drowned, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one")] });
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
        }

        public int Awake => Enumerable.Range(1, Count).Count(k => !Session.IsDormant(k));
        public int Alive => Enumerable.Range(1, Count).Count(k => Session.MonsterLife(k) > 0);

        public List<byte[]> Step(double seconds = 0.01)
        {
            Now = Math.Round(Now + seconds, 2);
            int life = Session.PlayerLife;
            var sent = Session.Tick(Now).ToList();
            if (Session.PlayerLife < life) Hurt.Add(Now);
            return sent;
        }

        public List<byte[]> Until(Func<bool> done, double limit)
        {
            var sent = new List<byte[]>();
            double end = Now + limit;
            while (!done())
            {
                Assert.True(Now < end, $"not reached by {Now}");
                sent.AddRange(Step());
            }
            return sent;
        }

        public void For(double seconds) { double end = Now + seconds - 1e-9; while (Now < end) Step(); }

        // The first `killed` Drowned risen die.
        public void Kill(int killed)
        {
            foreach (int k in Enumerable.Range(1, Count).Where(k => !Session.IsDormant(k)).Take(killed).ToList())
                Session.DamageMonsterQuietly(k, 1000, Now).ToList();
            Assert.Equal(Awake - killed, Alive);
        }

        public List<byte[]> DieAndReturn()
        {
            typeof(InstanceSessionPoe2).GetField("_playerLife", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(Session, 0);
            Step();
            return [.. Session.Handle(Resurrect, Now)];
        }
    }

    static int Removed(IEnumerable<byte[]> sent, int k) => sent.Count(m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(BossId + (uint)k)));

    // A whole roar from the reset on: none before it, then the ten, once.
    static void WholeRoar(Fight fight)
    {
        Assert.Equal(0, fight.Awake);
        Assert.Equal(0, fight.Alive);
        fight.Until(() => fight.Session.BossFighting(0), 10);
        Assert.Equal(0, fight.Awake);
        double started = fight.Now;
        fight.Until(() => fight.Awake == Count, 6);
        Assert.InRange(fight.Now - started, 0.928 + 1.8, 0.928 + 1.8 + 3);
        Assert.Equal(Count, fight.Alive);
        Assert.All(Enumerable.Range(1, Count), k => Assert.Equal(50, fight.Session.MonsterLife(k)));
        Assert.True(fight.Session.BossFighting(0));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(5)]
    public void Dying_halfway_through_the_roar_leaves_no_Drowned_and_the_next_roar_raises_all(int killed)
    {
        var fight = new Fight();
        for (int attempt = 0; attempt < 3; attempt++)
        {
            fight.Until(() => fight.Awake == 5, 20);
            fight.Kill(killed);
            var reset = fight.DieAndReturn();
            Assert.False(fight.Session.BossFighting(0));
            Assert.Equal(0, fight.Awake);
            Assert.All(Enumerable.Range(1, Count), k => Assert.Equal(k <= 5 ? 1 : 0, Removed(reset, k)));
            fight.Hurt.Clear();
            // Past the first roar's other five, all due within a second: none rises, and no swing of the gone ones lands.
            if (attempt < 2) { fight.For(0.9); Assert.Equal(0, fight.Awake); Assert.Empty(fight.Hurt); }
        }
        WholeRoar(fight);
    }

    // Not an add but a boss of its own (a second stage): what the player has defeated does not come back.
    [Fact]
    public void A_defeated_boss_the_fight_woke_stays_defeated()
    {
        var fight = new Fight(bossAdds: true);
        fight.Until(() => fight.Awake == 5, 20);
        fight.Kill(2);
        var reset = fight.DieAndReturn();
        Assert.Equal(3, Enumerable.Range(1, Count).Sum(k => Removed(reset, k)));
        Assert.Equal((2, 0), (fight.Awake, fight.Alive));
        fight.Until(() => fight.Awake == Count, 20);
        Assert.Equal(Count - 2, fight.Alive);
    }

    // A corpse the player's skill took is gone from the client: the reset does not remove it a second time.
    [Fact]
    public void A_used_corpse_is_removed_once_and_rises_again()
    {
        var fight = new Fight();
        fight.Until(() => fight.Awake == 5, 20);
        fight.Kill(2);
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        object Call(string name, params object?[] args) => typeof(InstanceSessionPoe2).GetMethod(name, Private)!.Invoke(fight.Session, args)!;
        for (int time = 0; time < 2; time++)
        {
            var dead = Enumerable.Range(1, Count).Where(n => !fight.Session.IsDormant(n) && fight.Session.MonsterLife(n) == 0).ToList();
            int k = time == 0 ? dead[0] : dead[^1];                       // the second time another one
            var used = (byte[])Call("UseCorpse", Call("PickCorpse", BossId + (uint)k, (200, 200), fight.Now));
            Assert.Equal(InstanceProtocolPoe2.RemoveObject(BossId + (uint)k), used);
            var reset = fight.DieAndReturn();
            Assert.All(Enumerable.Range(1, 5), n => Assert.Equal(n == k ? 0 : 1, Removed(reset, n)));
            WholeRoar(fight);
            fight.Kill(Count);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void Leaving_the_arena_during_the_roar_ends_it_and_the_next_one_raises_all(int killed)
    {
        // One second for his eight, so that it runs out during the roar he starts at the same decision.
        var fight = new Fight(resetAfter: 1);
        var session = fight.Session;
        fight.Until(() => session.BossFighting(0), 5);
        session.Walk.SetCell(200, 400, fight.Now);
        fight.Until(() => fight.Awake == 3, 6);
        fight.Kill(killed);
        var sent = fight.Until(() => !session.BossFighting(0), 1);
        Assert.Equal(0, fight.Awake);
        Assert.All(Enumerable.Range(1, Count), k => Assert.Equal(k <= 3 ? 1 : 0, Removed(sent, k)));
        fight.Hurt.Clear();
        fight.For(4);                                                     // past the seven waves still due
        Assert.Equal(0, fight.Awake);
        Assert.Empty(fight.Hurt);

        session.Walk.SetCell(200, 200, fight.Now);
        WholeRoar(fight);
        // Reset once more after the roar: the fight can still be played.
        session.Walk.SetCell(200, 400, fight.Now);
        fight.Until(() => !session.BossFighting(0), 5);
        session.Walk.SetCell(200, 200, fight.Now);
        WholeRoar(fight);
    }
}
