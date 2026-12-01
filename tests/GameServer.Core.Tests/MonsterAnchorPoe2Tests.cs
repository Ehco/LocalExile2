using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The server's monster estimate taken from the client's own view of the monster (a skill use that targets it
/// carries the object's grid cell, 0x14211ee50 → 0x14211ef20), and an action that lasts its clip on the client
/// (PORTING-POE2.md, "Monster positions on the client's view").</summary>
public class MonsterAnchorPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WitchSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));

    static InstanceSessionPoe2 InWorld(Action<InstanceSessionPoe2>? setup, params (int X, int Y)[] at)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 60,
            ObjectSize: 3);
        var attack = new Poe2Monsters.Attack(10, 10, 2000, 7, 21391, 26777);
        var monsters = at.Select(c => new Poe2Monster(variety.Id, 1736, 2,
            new MonsterObjectPoe2(c.X, c.Y, 20, MonsterObjectPoe2.BaseComponents), variety, null, attack)).ToArray();
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5800, Skills: WitchSkills),
            walkable: (_, _) => true, monsters: monsters, random: new Random(1));
        setup?.Invoke(session);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static byte[] UseOn(uint skill, uint target, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF08" + target.ToString("X8") + x.ToString("X8") + y.ToString("X8"));

    [Fact]
    public void A_standing_estimate_is_put_on_the_client_cell_and_loses_its_drift()
    {
        var walk = new MonsterWalk(100, 100, 10);
        walk.Go((110, 100), 0);
        walk.Tick(1);   // stopped at (110, 100)
        walk.Displace((111, 100), 1);
        Assert.True(walk.Drift > 0);

        walk.Anchor((104, 98), 2);

        Assert.Equal((104.0, 98.0), walk.Position(2));
        Assert.Equal((104.0, 98.0), walk.Position(5));
        Assert.Equal(0, walk.Drift);
        Assert.False(walk.Walking);
    }

    [Fact]
    public void A_walking_estimate_goes_on_to_its_leg_end_from_the_client_cell_at_the_same_speed()
    {
        var walk = new MonsterWalk(0, 0, 10);
        walk.Go((100, 0), 0);
        Assert.Equal((20.0, 0.0), walk.Position(2));

        walk.Anchor((15, 0), 2);   // the client lags 5 cells behind

        Assert.True(walk.Walking);
        Assert.Equal((15.0, 0.0), walk.Position(2));
        Assert.Equal((25.0, 0.0), walk.Position(3));
        Assert.Equal((100, 0), walk.To);
        Assert.Equal(10.5, walk.Arrive, 6);
        // The next correction goes out from the client's own cell, so it bends nothing on the client.
        Assert.Equal(new MonsterWalk.Order(180, 0, 25, 0), walk.Go((100, 0), 3, correction: 0));
    }

    [Fact]
    public void A_use_on_a_monster_puts_the_server_estimate_where_the_client_shows_it()
    {
        var session = InWorld(null, (230, 200));
        uint monster = session.MonsterId(0);
        uint spark = WitchSkills[0].Id;
        Assert.Equal((230, 200), session.MonsterCell(0, 0));

        session.Handle(UseOn(spark, monster, 226, 203), 0.1);

        Assert.Equal((226, 203), session.MonsterCell(0, 0.1));
        Assert.Equal(0, session.MonsterDrift(0));
    }

    [Fact]
    public void The_interaction_and_the_switch_leave_the_estimate_alone()
    {
        var session = InWorld(null, (230, 200));
        uint monster = session.MonsterId(0);
        session.Handle(UseOn(InstanceNpcsPoe2.InteractSkillId, monster, 226, 203), 0.1);
        Assert.Equal((230, 200), session.MonsterCell(0, 0.1));

        var off = InWorld(s => s.MonsterAnchorEnabled = false, (230, 200));
        off.Handle(UseOn(WitchSkills[0].Id, off.MonsterId(0), 226, 203), 0.1);
        Assert.Equal((230, 200), off.MonsterCell(0, 0.1));
    }

    [Fact]
    public void An_action_lasts_its_clip_when_the_variety_times_actions_by_the_animation()
    {
        var clips = Poe2AnimationClips.Parse("""
            {
              "build": "26744644",
              "rigs": { "m.ao": { "amd": "x", "clips": { "roar_01": { "length": 2400 }, "idle_01": { "length": 1000 } } } },
              "varieties": {
                "Metadata/Monsters/Plant": { "aos": ["m.ao"], "slowToIdle": false, "usesAnimationLength": true,
                  "acts": { "SpellBuffFire": { "pool": [{ "clip": "roar_01" }] } } },
                "Metadata/Monsters/Timed": { "aos": ["m.ao"], "slowToIdle": false, "usesAnimationLength": false,
                  "acts": { "SpellBuffFire": { "pool": [{ "clip": "roar_01" }] } } }
              }
            }
            """);

        // roar_01 has no contact event, so it times no hit, but the client's action still lasts its 2.4 s.
        Assert.Null(clips.Swing("Metadata/Monsters/Plant", "SpellBuffFire", 0x8001, null, (1, 0), (1, 0), 1.0, false).Timing);
        Assert.Equal(2.4, clips.ActionSeconds("Metadata/Monsters/Plant", "SpellBuffFire", 0x8001, null, 1.0));
        Assert.Equal(1.0, clips.ActionSeconds("Metadata/Monsters/Timed", "SpellBuffFire", 0x8001, null, 1.0));
        Assert.Null(clips.ActionSeconds("Metadata/Monsters/Plant", "Melee", 0x8001, null, 1.0));
    }
}
