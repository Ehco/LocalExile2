using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The PoE2 client's walk-in range test (0x141dd8ed0, its parameters from the action 0x141986570, the Melee
/// action's maximum distance 0x141a17520), and a monster's swing started by it (PORTING-POE2.md, "The client's walk-in
/// range test").</summary>
public class ClientReachPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly Poe2ClientReach.Body Guard = Poe2ClientReach.Body.Monster(3);

    [Fact]
    public void The_player_body_is_characters_positioned_and_a_monster_takes_its_variety_size()
    {
        Assert.Equal(new Poe2ClientReach.Body(0, 4, 3), Poe2ClientReach.Player);
        Assert.Equal(4, Poe2ClientReach.Player.Size);
        Assert.Equal(new Poe2ClientReach.Body(3, 0, 3), Guard);
    }

    [Fact]
    public void A_rotting_guard_swings_at_the_player_from_its_attack_distance_less_one_plus_the_player_targeting_size()
    {
        // MaximumAttackDistance 7; the player's body (4) is larger than its targeting size (3), so the Melee range is at
        // least 3 + 4 − 3 + 2 = 6; 7 stands. In range up to (7 − 1 + 3)² = 81 cells², whole cells.
        int max = Poe2ClientReach.MeleeMaximumDistance(7, 0, Guard, Poe2ClientReach.Player);
        Assert.Equal(7, max);
        Assert.Equal(9, Poe2ClientReach.Reach(max, Guard, Poe2ClientReach.Player));
        Assert.True(Poe2ClientReach.InRange((0, 0), (9, 0), 0, max, Guard, Poe2ClientReach.Player));
        Assert.False(Poe2ClientReach.InRange((0, 0), (9, 1), 0, max, Guard, Poe2ClientReach.Player));
        Assert.False(Poe2ClientReach.InRange((0, 0), (10, 0), 0, max, Guard, Poe2ClientReach.Player));
    }

    [Fact]
    public void A_big_monster_with_a_short_attack_reaches_as_far_as_its_body_touches()
    {
        var big = Poe2ClientReach.Body.Monster(6);
        int max = Poe2ClientReach.MeleeMaximumDistance(2, 0, big, Poe2ClientReach.Player);
        Assert.Equal(6 + 4 - 3 + 2, max);
        Assert.Equal(11, Poe2ClientReach.Reach(max, big, Poe2ClientReach.Player));    // 9 − 1 + 3; the touch is 3 + 1 + 6
        // Against another monster (targeting size = its body) the Melee range is not raised; the bodies' touch still is.
        var other = Poe2ClientReach.Body.Monster(2);
        Assert.Equal(2, Poe2ClientReach.MeleeMaximumDistance(2, 0, big, other));
        Assert.True(Poe2ClientReach.InRange((0, 0), (9, 0), 0, 2, big, other));     // (2 + 1 + 6)² = 81
        Assert.False(Poe2ClientReach.InRange((0, 0), (10, 0), 0, 2, big, other));
    }

    [Fact]
    public void Closer_than_the_minimum_less_the_targeting_size_is_out_of_range()
    {
        // MinimumAttackDistance 6: (6 − 1 − 3)² = 4.
        Assert.False(Poe2ClientReach.InRange((0, 0), (1, 1), 6, 12, Guard, Poe2ClientReach.Player));
        Assert.True(Poe2ClientReach.TooClose((0, 0), (1, 1), 6, Poe2ClientReach.Player));
        Assert.True(Poe2ClientReach.InRange((0, 0), (2, 0), 6, 12, Guard, Poe2ClientReach.Player));
        Assert.False(Poe2ClientReach.TooClose((0, 0), (2, 0), 6, Poe2ClientReach.Player));
        // A minimum of 1 or less has no lower bound.
        Assert.True(Poe2ClientReach.InRange((0, 0), (0, 0), 1, 12, Guard, Poe2ClientReach.Player));
    }

    [Fact]
    public void A_blocked_line_counts_only_when_it_is_blocked_within_the_targeting_size_of_the_target()
    {
        // Beyond the touch (3 + 1 + 3 = 7) and within the maximum (12 − 1 + 3 = 14).
        Assert.True(Poe2ClientReach.InRange((0, 0), (12, 0), 0, 12, Guard, Poe2ClientReach.Player, lineBlockedAt: (_, _) => (10, 0)));
        Assert.False(Poe2ClientReach.InRange((0, 0), (12, 0), 0, 12, Guard, Poe2ClientReach.Player, lineBlockedAt: (_, _) => (5, 0)));
        Assert.True(Poe2ClientReach.InRange((0, 0), (12, 0), 0, 12, Guard, Poe2ClientReach.Player, needsLineOfSight: false,
            lineBlockedAt: (_, _) => (5, 0)));
        // Bodies touching need no line.
        Assert.True(Poe2ClientReach.InRange((0, 0), (7, 0), 0, 12, Guard, Poe2ClientReach.Player, lineBlockedAt: (_, _) => (1, 0)));
    }

    // A monster of ObjectSize 6 and MaximumAttackDistance 2, 11 cells east of the player: the client starts its swing
    // there (its body touches the player's), the old reach (2 + 2 cells) did not.
    static InstanceSessionPoe2 BigMonster(bool clientReach)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Test/Big", 600, [.. MonsterObjectPoe2.BaseComponents],
            AttackSpeed: 1500, MaximumAttackDistance: 2, MovementSpeed: 7, MaxAgroRange: 40, ObjectSize: 6);
        var attack = new Poe2Monsters.Attack(10, 10, 1500, 2, 21391, 26777);
        var monster = new Poe2Monster(variety.Id, 600, 4, new MonsterObjectPoe2(211, 200, 20, MonsterObjectPoe2.BaseComponents),
            variety, null, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5800,
            Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))), monsters: [monster], random: new Random(1))
        {
            MonsterClientReach = clientReach,
        };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static bool IsAction(byte[] m) => m[0] == 0x01 && m[1] == 0xc8;

    [Fact]
    public void A_monster_swings_where_the_client_test_holds()
    {
        Assert.Contains(BigMonster(clientReach: true).Tick(0), IsAction);
        Assert.DoesNotContain(BigMonster(clientReach: false).Tick(0), IsAction);
    }
}
