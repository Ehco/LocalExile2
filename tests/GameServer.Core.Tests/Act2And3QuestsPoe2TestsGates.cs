using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The Halani Gates' three tracker flags (Agents/docs/poe2-halani-gates.md): the server sets none of them, and
/// Jamanra's fight there moves the quest on whichever of them the character has. Named after
/// <see cref="Act2And3QuestsPoe2Tests"/> so its filter runs both.</summary>
public class Act2And3QuestsPoe2TestsGates
{
    const string First = "G2_3FirstGateOpened", Second = "G2_3SecondGateOpened", Third = "G2_3ThirdGateBrokenSeen";
    const string Jamanra = "Metadata/Monsters/PerennialKingHumanBoss";
    static readonly string[] Won = ["DesertSandstormSeen", "OpenTheDesertGatesKilledBoss", "OpenTheDesertGatesSeenBoss"];

    static readonly Poe2Bosses Table = Poe2Bosses.Parse("""
        {"bosses": [
         {"id":"Metadata/Monsters/PerennialKingHumanBoss","row":706,"name":"Jamanra, the Risen King","areas":[{"area":"G2_3","level":20}],
          "killFlag":"G2_3PerennialKingKilled","bar":true,"lifeMultiplier":203,"damageMultiplier":281,
          "skills":[{"effect":200,"id":"MeleeAtAnimationSpeed","active":"melee","castMs":1000,"levels":[[1,900,950]]}]}
        ]}
        """);

    [Theory]
    [InlineData]
    [InlineData(First)]
    [InlineData(Second)]                 // out of order
    [InlineData(First, Second, Third)]
    public void Jamanras_fight_moves_the_quest_on_with_any_gate_flags(params string[] gates)
    {
        var level = new Poe2Monsters.LevelStats(20, 158, 29.93, 100, 0, 0, 0);
        var v = new Poe2Monsters.Variety(Jamanra, 706, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"],
            SharedStates: ["boss_life_bar", "hidden", "dead"], AttackSpeed: 1650, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 3,
            MaxAgroRange: 60, AttackEffect: 7, AttackLevels: [[1, 700, 800]]);
        var attack = Poe2Monsters.AttackOf(v, level);
        var boss = new Poe2Monster(Jamanra, 706, 20, new MonsterObjectPoe2(205, 200, 1000, v.Components, SharedStates: v.SharedStates,
            Skills: Poe2Bosses.SkillsFor(Table.Find(Jamanra)!, 20, attack)), v, level, attack);
        var saved = new List<string[]>();
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000,
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))), monsters: [boss], random: new Random(3),
            questFlags: gates, onQuestFlags: f => saved.Add([.. f])) { BossTable = Table, LaterActsTravel = true };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);

        var damage = typeof(InstanceSessionPoe2).GetMethod("DamageMonsterQuietly",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
        for (int tick = 0; tick <= 240; tick++)
        {
            double t = tick * 0.05;
            session.Tick(t);
            if (tick >= 8 && session.MonsterLife(0) > 0) _ = ((IEnumerable<byte[]>)damage.Invoke(session, [0, 5000, t])!).ToList();
        }

        Assert.Equal(0, session.MonsterLife(0));
        Assert.Equal(Won, session.QuestFlags.Intersect(Won).Order());
        // The gates' own flags are left as they were, also in the save.
        Assert.Equal(gates.Order(), session.QuestFlags.Intersect([First, Second, Third]).Order());
        Assert.Equal(session.QuestFlags.Order(), saved[^1].Order());
    }
}
