using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2's progression rules (wave 107): the death penalty, the level 95+ penalty, the class's numbers per
/// level, and the area instance's monsters across entries.</summary>
public class ProgressionRulesPoe2Tests
{
    // ExperienceLevels' first rows and the last two (build 26744644, the same as data/tables/ExperienceLevels.json).
    static readonly uint[] Starts = BuildStarts();

    static uint[] BuildStarts()
    {
        var s = new uint[100];
        uint[] first = [0, 525, 1760, 3781, 7184];
        for (int i = 0; i < 100; i++) s[i] = i < first.Length ? first[i] : first[^1] + (uint)(i - 4) * 10_000_000u;
        s[98] = 4_000_000_000; s[99] = 4_250_334_444;
        return s;
    }

    static readonly Poe2Areas.Area Clearfell = new("G1_2", 0x9875, 2, []);
    static readonly Poe2Areas.Area Map = new("MapCrypt", 0x1234, 65, [], Act: 10);
    static readonly Poe2Areas.Area EndgameTown = new("G_Endgame_Town", 0x4321, 65, [], Town: true, Act: 10);

    [Fact]
    public void Only_endgame_areas_outside_towns_cost_experience_on_death()
    {
        Assert.True(Poe2ProgressionRules.DeathPenaltyApplies(Map));
        Assert.False(Poe2ProgressionRules.DeathPenaltyApplies(Clearfell));
        Assert.False(Poe2ProgressionRules.DeathPenaltyApplies(EndgameTown));
        Assert.False(Poe2ProgressionRules.DeathPenaltyApplies(new Poe2Areas.Area("P1_1", 1, 50, [], Act: 6)));   // an interlude
        Assert.False(Poe2ProgressionRules.DeathPenaltyApplies(null));
    }

    [Fact]
    public void A_death_loses_a_tenth_of_the_level_but_never_the_level()
    {
        // Level 2 spans 525..1760: a tenth is 123.
        Assert.Equal(123u, Poe2ProgressionRules.DeathExperienceLoss(525 + 500, Starts));
        Assert.Equal(100u, Poe2ProgressionRules.DeathExperienceLoss(525 + 100, Starts));   // only down to the level's start
        Assert.Equal(0u, Poe2ProgressionRules.DeathExperienceLoss(525, Starts));
        Assert.Equal(0u, Poe2ProgressionRules.DeathExperienceLoss(4_250_334_444, Starts));   // level 100
        Assert.Equal(0u, Poe2ProgressionRules.DeathExperienceLoss(1000, []));
    }

    [Fact]
    public void From_level_95_kills_give_less()
    {
        Assert.Equal(1, Poe2ProgressionRules.HighLevelFactor(94));
        Assert.Equal(1 / 1.1, Poe2ProgressionRules.HighLevelFactor(95), 9);
        Assert.Equal(1 / 1.6, Poe2ProgressionRules.HighLevelFactor(100), 9);
        Assert.Equal(1000u, Poe2ProgressionRules.WithHighLevelFactor(1000, 90));
        Assert.Equal(833u, Poe2ProgressionRules.WithHighLevelFactor(1000, 96));
        Assert.Equal(1u, Poe2ProgressionRules.WithHighLevelFactor(1, 100));
    }

    [Fact]
    public void The_class_gains_twelve_life_and_four_mana_per_level_and_no_attributes()
    {
        var warrior = Poe2Classes.Of(CharacterClass.Warrior);
        var one = Poe2CharacterStats.For(warrior, 1);
        var ten = Poe2CharacterStats.For(warrior, 10);
        // Characters BaseMaxLife 16 + 12 + 2 × 15 strength; BaseMaxMana 30 + 4 + 2 × 7 intelligence.
        Assert.Equal((58, 48), (one.MaximumLife, one.MaximumMana));
        Assert.Equal((58 + 9 * 12, 48 + 9 * 4), (ten.MaximumLife, ten.MaximumMana));
        Assert.Equal((one.Strength, one.Dexterity, one.Intelligence), (ten.Strength, ten.Dexterity, ten.Intelligence));
    }

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    // A level 2 player 500 experience into its level, next to a zombie that kills it with one hit.
    static (InstanceSessionPoe2 Session, List<uint> Saved) Dying(Poe2Areas.Area area, bool rules)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var attack = new Poe2Monsters.Attack(500, 500, 2000, 7, 21391, 26777);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(205, 200, 20, MonsterObjectPoe2.BaseComponents),
            variety, null, attack);
        var saved = new List<uint>();
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Experience: 1025,
            Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))), monsters: [zombie], random: new Random(1),
            levelStarts: Starts, area: area, onProgress: (experience, _) => saved.Add(experience))
        { ProgressionRules = rules };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return (session, saved);
    }

    static List<byte[]> Die(InstanceSessionPoe2 session)
    {
        session.Tick(0);   // the swing
        var sent = session.Tick(1).ToList();   // the hit and the death screen
        sent.AddRange(session.Tick(1.1));      // the death watch
        sent.AddRange(session.Tick(1.2));
        Assert.Equal(0, session.PlayerLife);
        return sent;
    }

    [Fact]
    public void A_death_in_a_map_loses_experience_and_saves_it()
    {
        var (session, saved) = Dying(Map, rules: true);

        var sent = Die(session);

        Assert.Equal(1025u - 123u, session.Experience);
        Assert.Equal(2, session.Level);
        Assert.Single(sent, m => m.AsSpan().SequenceEqual(InstanceProgressionPoe2.PlayerExperience(InstanceSessionPoe2.DefaultPlayerId, 902)));
        Assert.Equal([902u], saved);
    }

    [Fact]
    public void A_death_in_the_campaign_or_with_the_rules_off_loses_nothing()
    {
        foreach (var (area, rules) in new[] { (Clearfell, true), (Map, false) })
        {
            var (session, saved) = Dying(area, rules);
            var sent = Die(session);
            Assert.Equal(1025u, session.Experience);
            Assert.Empty(saved);
            Assert.DoesNotContain(sent, m => m[0] == 0x02 && m[1] == 0xf9);
        }
    }

    sealed class FakeClock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    static Poe2Monster Monster(int x) => new("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
        new MonsterObjectPoe2(x, 200, 20, MonsterObjectPoe2.BaseComponents), null, null, null);

    [Fact]
    public void Re_entering_an_instance_keeps_its_killed_monsters_dead()
    {
        var clock = new FakeClock();
        var memory = new Poe2InstanceMonsters(clock, TimeSpan.FromMinutes(6));
        int rolls = 0;
        IReadOnlyList<Poe2Monster> Roll() { rolls++; return [Monster(10), Monster(20), Monster(30)]; }

        var first = memory.Enter("9875|7", Roll);
        Assert.True(first.Rolled);
        memory.Leave(first, i => i == 1);   // the second one was killed

        clock.Now += TimeSpan.FromMinutes(5);
        var second = memory.Enter("9875|7", Roll);
        Assert.False(second.Rolled);
        Assert.Equal([10, 30], second.Monsters.Select(m => m.Object.GridX));
        memory.Leave(second, i => i == 1);  // now the third (index 1 of this visit)

        var third = memory.Enter("9875|7", Roll);
        Assert.Equal([10], third.Monsters.Select(m => m.Object.GridX));
        Assert.Equal(2, memory.Killed("9875|7"));
        Assert.Equal(1, rolls);
        memory.Leave(third, _ => false);

        // Another instance of the area is its own.
        Assert.Equal(3, memory.Enter("9875|8", Roll).Monsters.Count);
    }

    [Fact]
    public void An_instance_empty_for_its_lifetime_is_rolled_again()
    {
        var clock = new FakeClock();
        var memory = new Poe2InstanceMonsters(clock, TimeSpan.FromMinutes(6));
        int rolls = 0;
        IReadOnlyList<Poe2Monster> Roll() { rolls++; return [Monster(10), Monster(20)]; }

        var visit = memory.Enter("9875|7", Roll);
        memory.Leave(visit, _ => true);
        clock.Now += TimeSpan.FromMinutes(6);

        var again = memory.Enter("9875|7", Roll);
        Assert.True(again.Rolled);
        Assert.Equal(2, again.Monsters.Count);
        Assert.Equal(2, rolls);
    }

    [Fact]
    public void An_instance_with_a_player_in_it_does_not_expire()
    {
        var clock = new FakeClock();
        var memory = new Poe2InstanceMonsters(clock, TimeSpan.FromMinutes(6));
        var a = memory.Enter("k", () => [Monster(10)]);
        var b = memory.Enter("k", () => [Monster(99)]);   // a second connection (a relog before the first one closed)
        memory.Leave(a, _ => true);
        clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(1, memory.Count);
        memory.Leave(b, _ => false);
        Assert.Equal(1, memory.Killed("k"));
    }
}
