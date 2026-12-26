using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit;

namespace GameServer.Core.Tests;

public class MinionsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Unearth = 0x0105;

    static Poe2Monster Monster(string id, ushort row, int x, uint life, int damage = 5)
    {
        var variety = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 1000,
            MaximumAttackDistance: 6, MovementSpeed: 30, MaxAgroRange: 40);
        var attack = new Poe2Monsters.Attack(damage, damage, 1000, 6, 21391, 26777);
        return new Poe2Monster(variety.Id, row, 2, new MonsterObjectPoe2(x, 200, life, MonsterObjectPoe2.BaseComponents,
            Skills: [new(ActorSkillsPoe2.FirstSkillId, 21391, 26777)]), variety, null, attack);
    }

    // A corpse 10 cells east of the player, a live zombie 20 cells east; Unearth aimed east.
    internal static InstanceSessionPoe2 InWorld()
    {
        var session = new InstanceSessionPoe2(
            new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: [new(Unearth, 1, 1, Minion: true)]),
            monsters: [Monster("Metadata/Monsters/Zombies/Corpse", 1736, 210, 0), Monster("Metadata/Monsters/Zombies/Live", 1735, 220, 30)],
            minion: Monster(Poe2Monsters.UnearthMinion, 1706, 0, 40, damage: 6), random: new Random(1));
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    internal static byte[] CastEast => Convert.FromHexString("01A500" + Unearth.ToString("X8") + "0400FF00" + "0000000A" + "00000000");

    static ushort Id(byte[] m) => (ushort)(m[0] << 8 | m[1]);

    [Fact]
    public void Unearth_raises_a_minion_on_the_players_team_from_the_corpse_in_front()
    {
        var session = InWorld();

        var cast = session.Handle(CastEast, 0);
        var raised = session.Tick(0.6);

        Assert.Equal(InstanceSkillsPoe2.ActionStartedId, Id(cast.Single()));
        Assert.Equal(InstanceProtocolPoe2.RemoveObject(session.MonsterId(0)), raised[0]);   // the corpse taken
        var create = raised.Single(m => Id(m) == InstanceProtocolPoe2.CreateObjectId);
        Assert.Single(session.MinionIds);
        // The minion's Positioned (after the create header) carries the player's team 0 with the Is Minion bit, without
        // which the client makes the player walk round its own minions.
        var blob = new MonsterObjectPoe2(210, 200, 40, MonsterObjectPoe2.BaseComponents, Team: 0x8000,
            Skills: [new(ActorSkillsPoe2.FirstSkillId, 21391, 26777)]).Blob();
        Assert.EndsWith(Convert.ToHexString(blob), Convert.ToHexString(create));
    }

    // With the cursor on the corpse the client sends the use at the corpse's object (live 2026-11-29: no raise then).
    [Fact]
    public void Unearth_on_a_corpse_raises_it()
    {
        var session = InWorld();

        session.Handle(Convert.FromHexString("01A500" + Unearth.ToString("X8") + "0400FF08" + session.MonsterId(0).ToString("X8") + "000000D2" + "000000C8"), 0);

        Assert.Contains(InstanceProtocolPoe2.RemoveObject(session.MonsterId(0)), session.Tick(0.6));
        Assert.Single(session.MinionIds);
    }

    [Fact]
    public void A_minion_goes_for_the_nearest_monster_and_hits_it_then_dies_after_its_time()
    {
        var session = InWorld();
        session.Handle(CastEast, 0);
        session.Tick(0.6);
        uint minion = session.MinionIds.Single();

        var sent = Enumerable.Range(13, 200).SelectMany(i => session.Tick(i * 0.05)).ToList();

        Assert.Contains(sent, m => Id(m) == InstanceSkillsPoe2.ActionHitId && (uint)(m[2] << 24 | m[3] << 16 | m[4] << 8 | m[5]) == minion);
        Assert.True(session.MonsterLife(1) < 30, "the zombie took the minion's hits");
        var later = Enumerable.Range(1, 40).SelectMany(i => session.Tick(10 + i * 0.25)).ToList();
        Assert.Empty(session.MinionIds);
        Assert.Contains(InstanceCombatPoe2.LifeUpdate(minion, 0), later);                // its death
        Assert.DoesNotContain(InstanceProtocolPoe2.RemoveObject(minion), later);          // its body stays, to raise again
    }

    static uint Actor(byte[] m) => (uint)(m[2] << 24 | m[3] << 16 | m[4] << 8 | m[5]);

    // The 0x1c8's target object id (flags bit 0x80), or null.
    static uint? ActionTarget(byte[] m) => (m[14] & 0x80) != 0 ? (uint)(m[15] << 24 | m[16] << 16 | m[17] << 8 | m[18]) : null;

    static Poe2Monster Crawler(byte level, uint life) => Monster(Poe2Monsters.UnearthMinion, 1706, 0, life, damage: 6) with { Level = level };

    // A corpse 10 cells east of the player, a strong zombie 35 east (25 from the minion, 35 from the player).
    [Fact]
    public void A_monster_goes_for_the_nearer_minion_and_its_hits_kill_it()
    {
        var session = new InstanceSessionPoe2(
            new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: [new(Unearth, 1, 1, Minion: true)]),
            monsters: [Monster("Metadata/Monsters/Zombies/Corpse", 1736, 210, 0), Monster("Metadata/Monsters/Zombies/Live", 1735, 235, 1000, damage: 25)],
            minion: Crawler(2, 40), random: new Random(1));
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        session.Handle(CastEast, 0);
        session.Tick(0.6);
        uint minion = session.MinionIds.Single(), zombie = session.MonsterId(1);

        var sent = Enumerable.Range(13, 200).SelectMany(i => session.Tick(i * 0.05)).ToList();

        var swings = sent.Where(m => Id(m) == InstanceSkillsPoe2.ActionStartedId && Actor(m) == zombie).Select(ActionTarget).ToList();
        Assert.Equal([minion, minion], swings.Take(2));
        Assert.Contains(InstanceCombatPoe2.LifeUpdate(minion, 15), sent);                 // 40 − 25
        int death = sent.FindIndex(m => m.SequenceEqual(InstanceCombatPoe2.LifeUpdate(minion, 0)));
        Assert.True(death >= 0, "the second hit kills it");
        Assert.Empty(session.MinionIds);
        // Then the zombie turns on the player.
        Assert.Contains(sent.Skip(death), m => Id(m) == InstanceSkillsPoe2.ActionStartedId && Actor(m) == zombie && ActionTarget(m) == session.PlayerId);
    }

    // Unearth as a socketed gem: its level's minion level, limit and duration (gems.json minionLevel 4, minionLimit 2,
    // durationMs 3000 here); the minion's type at that level is registered on entering.
    [Fact]
    public void The_gems_level_gives_the_minions_level_life_limit_and_time()
    {
        var gem = new Poe2Gems.Gem("Metadata/Items/Gem/SkillGemUnearth", 3951, "Unearth", 2721096530, 389, 390, 3, Poe2Gems.SkillKind, 1, 0, 0, 100,
            new Poe2Gems.Effect(332, "UnearthPlayer", 928848927, "unearth", "Unearth", Minion: true),
            [new Poe2Gems.Level(1, 10993, [13759], new Poe2Gems.Combat(0, 0, [], MinionLevel: 4, MinionLimit: 2, DurationMs: 3000))]);
        var table = new Poe2Gems([gem], []);
        int[] gems = [Poe2Gems.Encode(3951, 1, 0)];
        var session = new InstanceSessionPoe2(
            new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: [.. InstanceGemsPoe2.Skills(table, gems)]),
            monsters: [Monster("Metadata/Monsters/Zombies/Corpse", 1736, 210, 0), Monster("Metadata/Monsters/Zombies/Corpse", 1736, 212, 0),
                Monster("Metadata/Monsters/Zombies/Corpse", 1736, 214, 0)],
            gems: gems, gemTable: table, minionAt: level => Crawler(level, level * 10u), random: new Random(1));
        var entered = session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        Assert.Contains(InstanceProtocolPoe2.MonsterTypes([(1736, 2), (1706, 4)]), entered);

        session.Handle(Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF00" + "0000000A" + "00000000"), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);     // a click: held, it is cast again
        session.Tick(0.6);

        Assert.Equal(2, session.MinionIds.Count);                                          // three corpses, a limit of 2
        Assert.All(session.MinionIds, id => Assert.Equal(4, session.MinionLevel(id)));
        Assert.All(session.MinionIds, id => Assert.Equal(40, session.MinionLife(id)));
        session.Tick(3.0);
        Assert.Equal(2, session.MinionIds.Count);
        session.Tick(3.7);
        Assert.Empty(session.MinionIds);                                                   // 3 s after the raise
    }

    // An idle minion acts the moment a monster turns on the player, not at its own next decision.
    [Fact]
    public void Minions_react_when_a_monster_wakes_up()
    {
        // A corpse 10 cells west of the player, a zombie 35 cells east: out of the minion's aggro range (45), and only in
        // the zombie's own (40) of the player. The monsters start deciding 2 s after the arrival (at 2, 2.25 ...).
        var session = new InstanceSessionPoe2(
            new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: [new(Unearth, 1, 1, Minion: true)]),
            monsters: [Monster("Metadata/Monsters/Zombies/Corpse", 1736, 190, 0), Monster("Metadata/Monsters/Zombies/Live", 1735, 235, 1000)],
            minion: Crawler(2, 40), random: new Random(1));
        session.Handle(AreaGenerated, 0);
        session.Handle(Convert.FromHexString("01A500" + Unearth.ToString("X8") + "0400FF00" + "FFFFFFF6" + "00000000"), 0);
        session.Tick(0.6);
        uint minion = session.MinionIds.Single();
        Assert.DoesNotContain(session.Tick(1.0).Concat(session.Tick(2.2)), m => Id(m) == InstanceMovementPoe2.DirectionMoveEchoId && Actor(m) == minion);

        var woke = session.Tick(2.25);                                                    // the zombie's first decision

        Assert.Contains(woke, m => Id(m) == InstanceMovementPoe2.DirectionMoveEchoId && Actor(m) == minion);
    }
}
