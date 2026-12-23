using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A refund takes the points a node grants with it, so it may not leave the character with more points spent than
/// it has. Level 1, so the passive points are the quest's and the nodes'.</summary>
public class PassiveRulesPoe2TestsRefundBudget
{
    const byte WarriorRow = 6;
    const uint Gold = 1000;
    // All beside the start: Weapon grants 2 weapon set points, Skill 3 passive points; Tail is behind B.
    const ushort Root = 47175, Weapon = 100, Skill = 101, A = 102, B = 103, C = 104, D = 105, Tail = 106;

    static readonly Poe2PassiveTree Tree = new(new Dictionary<ushort, Poe2PassiveTree.Node>
    {
        [Root] = new(Root, [Weapon, Skill, A, B, C, D]),
        [Weapon] = new(Weapon, [Root], WeaponPoints: 2),
        [Skill] = new(Skill, [Root], Points: 3),
        [A] = new(A, [Root]), [B] = new(B, [Root, Tail]), [C] = new(C, [Root]), [D] = new(D, [Root]), [Tail] = new(Tail, [B]),
    }, new Dictionary<ushort, IReadOnlyList<int>> { [Root] = [WarriorRow] });

    static readonly Poe2Passives Nodes = new(new ushort[] { Weapon, Skill, A, B, C, D, Tail }
        .ToDictionary(n => n, n => new Poe2Passives.Node(n, $"n{n}", $"N{n}", [], Points: n == Skill ? 3 : 0)), respecPrices: [10]);

    sealed class Character(ushort questPoints, bool rules, params int[] passives)
    {
        public readonly List<IReadOnlyCollection<int>> Saves = [];
        public readonly List<string> Log = [];
        InstanceSessionPoe2? _session;

        public InstanceSessionPoe2 Session => _session ??= Enter();

        InstanceSessionPoe2 Enter()
        {
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: WarriorRow),
                passives: passives, onPassives: Saves.Add, questPassivePoints: questPoints, passiveNodes: Nodes, gold: Gold) { PassiveLog = Log.Add };
            session.SetUpPassiveRules(Tree, rules);
            session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
            return session;
        }

        public IReadOnlyList<byte[]> Refund(ushort node) =>
            Session.Handle(new LoginWriter().U16(InstancePassivesPoe2.RefundId).U8(0).U16(node).U8(0).ToArray(), 0);

        public void Allocate(ushort node, byte set = 0) =>
            Session.Handle(new LoginWriter().U16(InstancePassivesPoe2.AllocateId).U8(0).U16(node).U8(set).U16(0).U8(0).ToArray(), 0);

        public ushort[] Allocated => [.. Session.Passives.Where(p => !Poe2Passives.IsRecord(p)).Select(p => (ushort)p)];

        public void Refused(ushort node, string why)
        {
            var (before, saves, gold) = (Session.Passives, Saves.Count, Session.Gold);
            var reply = Refund(node);
            Assert.Equal(before, Session.Passives);
            Assert.Equal((saves, gold), (Saves.Count, Session.Gold));
            // The tree and the gold go back, so the client undoes the refund.
            Assert.Equal(2, reply.Count);
            Assert.Equal((0, InstancePassivesPoe2.CharacterPassivesId), (reply[0][0], reply[0][1]));
            Assert.Equal(InstancePassivesPoe2.Gold(gold), reply[1]);
            Assert.Equal($"passive refused: refund of {node} would leave {why}", Log[^1]);
        }

        public void Taken(ushort node)
        {
            var (saves, gold) = (Saves.Count, Session.Gold);
            Refund(node);
            Assert.DoesNotContain(node, Allocated);
            Assert.Equal((saves + 1, gold - 10), (Saves.Count, Session.Gold));
            Assert.Equal(Session.Passives, Saves[^1]);
        }
    }

    static int Set(ushort node, byte set) => Poe2Passives.EncodeWeaponSet(node, set);

    [Fact]
    public void A_node_whose_weapon_set_points_are_in_use_stays_until_they_are_free()
    {
        var character = new Character(4, rules: true);
        character.Allocate(Weapon);
        character.Allocate(A, 1);
        character.Allocate(B, 2);
        Assert.Equal((2, 1), (character.Session.PassivePointsLeft, character.Session.WeaponSetPointsLeft));

        character.Refused(Weapon, "1 weapon set points too many spent");
        character.Taken(A);
        character.Refused(Weapon, "1 weapon set points too many spent");   // set II still uses one
        character.Taken(B);
        character.Taken(Weapon);

        Assert.Empty(character.Allocated);
        Assert.Equal((4, 0), (character.Session.PassivePointsLeft, character.Session.WeaponSetPointsLeft));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]   // the passive points are counted without the rules too
    public void A_node_whose_passive_points_are_in_use_stays_until_they_are_free(bool rules)
    {
        var character = new Character(1, rules);
        foreach (ushort n in new[] { Skill, A, B, C }) character.Allocate(n);
        Assert.Equal(0, character.Session.PassivePointsLeft);

        character.Refused(Skill, "2 passive points too many spent");
        character.Taken(A);
        character.Refused(Skill, "1 passive points too many spent");
        character.Taken(B);
        character.Taken(Skill);

        Assert.Equal([C], character.Allocated);
        Assert.Equal(0, character.Session.PassivePointsLeft);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Refunding_every_node_gives_all_points_back(bool rules)
    {
        var character = new Character(1, rules, Weapon, Skill, A, B, Set(A, 1), Set(B, 1));

        character.Session.Handle(new LoginWriter().U16(InstancePassivesPoe2.RefundAllId).U8(0).ToArray(), 0);

        Assert.Empty(character.Session.Passives);
        Assert.Empty(Assert.Single(character.Saves));
        Assert.Equal((1, 0, Gold - 40), (character.Session.PassivePointsLeft, character.Session.WeaponSetPointsLeft, character.Session.Gold));
    }

    [Fact]
    public void An_overdrawn_save_may_only_move_towards_its_points()
    {
        // Three on set I with Weapon's two weapon set points, six passive points spent with four.
        var character = new Character(1, true, Weapon, Skill, A, B, C, D, Set(A, 1), Set(C, 1), Set(D, 1));
        Assert.Equal((-2, -1), (character.Session.PassivePointsLeft, character.Session.WeaponSetPointsLeft));

        character.Refused(Skill, "4 passive points too many spent");
        character.Refused(Weapon, "3 weapon set points too many spent");   // though it frees a passive point
        character.Taken(B);       // the weapon set points stay overdrawn as they were
        Assert.Equal((-1, -1), (character.Session.PassivePointsLeft, character.Session.WeaponSetPointsLeft));
        character.Taken(A);
        Assert.Equal((0, 0), (character.Session.PassivePointsLeft, character.Session.WeaponSetPointsLeft));
        character.Refused(Skill, "2 passive points too many spent");
    }

    [Fact]
    public void A_refund_that_leaves_an_overdrawn_pool_as_it_was_is_taken()
    {
        // One on each set shares its passive point with the other, so either alone frees none.
        var character = new Character(1, true, Weapon, A, B, Set(A, 1), Set(B, 2));
        Assert.Equal(-1, character.Session.PassivePointsLeft);

        character.Taken(A);

        Assert.Equal(-1, character.Session.PassivePointsLeft);
        Assert.Equal([Weapon, B], character.Allocated);
    }

    [Fact]
    public void Without_the_rules_the_weapon_set_points_are_not_counted()
    {
        var character = new Character(4, false, Weapon, A, Set(A, 1));
        character.Taken(Weapon);
        Assert.Equal([A], character.Allocated);
    }

    [Fact]
    public void A_refund_that_cuts_a_node_off_is_still_refused_with_points_to_spare()
    {
        var character = new Character(9, true, B, Tail);
        character.Refused(B, $"node {Tail} unconnected");
        character.Taken(Tail);
        character.Taken(B);
    }
}
