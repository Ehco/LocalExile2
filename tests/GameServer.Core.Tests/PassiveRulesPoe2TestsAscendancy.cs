using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Who may choose and change an ascendancy (PORTING-POE2.md, "Earning and changing an ascendancy"), with the
/// messages of the 1.0 client's ascendancy window: what a refused, a first, a repeated and a changed choice leave of the
/// nodes, the points, the class, the gold and the save.</summary>
public class PassiveRulesPoe2TestsAscendancy
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const byte Witch = 1, Infernalist = 12, BloodMage = 13, Lich = 14, AbyssalLich = 15, Stormweaver = 16;
    const byte InfernalistClass = 1, LichClass = 3;
    // The class start with a main node. The Infernalist's start with a node, a free one and one that offers an option; the
    // Lich's with a node.
    const ushort Root = 1000, Main = 100, Start = 200, Node = 201, Free = 202, Offer = 203, Option = 204, LichStart = 300, LichNode = 301;
    const string Trial = "G2_2SaltGolemBossKilled", Points = "AscendancyPoints1", Respec = "CanRespecAscendancy", Have = "HaveAscendancy";
    const uint Gold = 1000;
    const int Price = 10;

    static readonly Poe2PassiveTree Tree = new(new Dictionary<ushort, Poe2PassiveTree.Node>
    {
        [Root] = new(Root, [Main, Start, LichStart]),
        [Main] = new(Main, [Root]),
        [Start] = new(Start, [Root, Node, Free, Offer], Ascendancy: Infernalist, AscendancyStart: true),
        [Node] = new(Node, [Start], Ascendancy: Infernalist),
        [Free] = new(Free, [Start], Ascendancy: Infernalist, Free: true),
        [Offer] = new(Offer, [Start, Option], Ascendancy: Infernalist, MultipleChoice: true),
        [Option] = new(Option, [Offer], Ascendancy: Infernalist, Option: true),
        [LichStart] = new(LichStart, [Root, LichNode], Ascendancy: Lich, AscendancyStart: true),
        [LichNode] = new(LichNode, [LichStart], Ascendancy: Lich),
    }, new Dictionary<ushort, IReadOnlyList<int>> { [Root] = [Witch] },
    [
        new(Infernalist, "Witch1", "Infernalist", Witch, InfernalistClass), new(BloodMage, "Witch2", "Blood Mage", Witch, 2, Disabled: true),
        new(Lich, "Witch3", "Lich", Witch, LichClass), new(AbyssalLich, "Witch3b", "Abyssal Lich", Witch, 6, Base: Lich),
        new(Stormweaver, "Sorceress1", "Stormweaver", 7, 1),
    ], new Dictionary<string, int> { [Points] = 2 });

    static readonly Poe2Passives Nodes = new(new[] { Main, Node, Free, Offer, Option, LichNode }
        .ToDictionary(n => n, n => new Poe2Passives.Node(n, $"n{n}", $"N{n}", [])), respecPrices: [Price]);

    /// <summary>A Witch as the Gateway keeps it: <see cref="Reload"/> enters again with what the session saved.</summary>
    sealed class Character
    {
        IReadOnlyCollection<int> _passives = [];
        IReadOnlyCollection<string> _flags;
        uint _gold;
        readonly bool _on;

        public List<string> Log { get; } = [];
        public int Saves { get; private set; }
        public InstanceSessionPoe2 Session { get; private set; }

        public Character(IEnumerable<string> flags, uint gold = Gold, bool on = true)
        {
            (_flags, _gold, _on) = ([.. flags], gold, on);
            Session = Enter();
        }

        InstanceSessionPoe2 Enter()
        {
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: Witch),
                passives: _passives, onPassives: p => { _passives = [.. p]; Saves++; }, questPassivePoints: 5, passiveNodes: Nodes, gold: _gold,
                onProgress: (_, gold) => { _gold = gold; Saves++; }, questFlags: _flags, onQuestFlags: f => { _flags = [.. f]; Saves++; })
            { PassiveLog = Log.Add };
            session.SetUpPassiveRules(Tree, rules: true, ascendancy: _on);
            session.Handle(AreaGenerated, 0);
            return session;
        }

        public void Reload() => Session = Enter();

        public Character With(params ushort[] nodes)
        {
            foreach (ushort n in nodes)
                Session.Handle(new LoginWriter().U16(InstancePassivesPoe2.AllocateId).U8(0).U16(n).U8(0).U16(0).U8(0).ToArray(), 0);
            Assert.All(nodes, n => Assert.Contains((int)n, Session.Passives));
            (Saves, _) = (0, Log.RemoveAll(_ => true));
            return this;
        }

        /// <summary>The replies to what a 1.0 client sent in one read.</summary>
        public List<byte[]> Receive(string wire)
        {
            byte[] sent = Convert.FromHexString(wire);
            var messages = InstanceSessionPoe2.Split(sent, out int read, Poe2WireIds.Client100);
            Assert.Equal(sent.Length, read);
            return [.. messages.SelectMany(m => Session.Handle(m, 0))];
        }

        /// <summary>The window's choice by a character without an ascendancy, and by one that has one.</summary>
        public List<byte[]> Choose(byte row) => Receive($"004500{row:X2}");

        public List<byte[]> Change(byte row) => Receive($"004600{row:X2}");

        /// <summary>The state now and after entering again.</summary>
        public void Expect(byte ascendancy, int pointsLeft, uint gold, bool have, params ushort[] nodes)
        {
            for (int entered = 0; entered < 2; entered++)
            {
                Assert.Equal(ascendancy, Session.AscendancyClass);
                Assert.Equal(nodes.Select(n => (int)n), Session.Passives.Where(p => !Poe2Passives.IsRecord(p)));
                Assert.Equal(pointsLeft, Session.AscendancyPointsLeft);
                Assert.Equal(gold, Session.Gold);
                Assert.Equal(have, Session.QuestFlags.Contains(Have));
                Reload();
            }
        }
    }

    static byte[] GoldLine(uint gold) => InstancePassivesPoe2.Gold(gold);

    static byte ClassByteOf(IEnumerable<byte[]> reply) =>
        Assert.Single(reply, m => m[0] == 0 && m[1] == InstancePassivesPoe2.CharacterPassivesId)[10];

    [Theory]
    [InlineData("0045")]
    [InlineData("0046")]
    public void A_choice_no_trial_earned_is_refused(string id)
    {
        var c = new Character([Respec, Have]).With(Main);

        var reply = c.Receive($"{id}00{Infernalist:X2}");

        Assert.Equal(Witch, ClassByteOf(reply));   // the tree again, without an ascendancy: the client's own is undone
        Assert.Equal("ascendancy choice row 12 refused: no trial done", Assert.Single(c.Log));
        Assert.Equal(0, c.Saves);
        c.Expect(ascendancy: 0, pointsLeft: 0, Gold, have: true, Main);
    }

    [Theory]
    [InlineData(Trial, 0)]    // Rattlecage is dead: the quest log sends the player to the altar
    [InlineData(Points, 2)]
    public void A_trial_earns_the_first_choice(string flag, int points)
    {
        var c = new Character([flag]).With(Main);

        var reply = c.Choose(Lich);

        Assert.Equal(Witch | LichClass << 5, ClassByteOf(reply));
        Assert.StartsWith("ascendancy by row 14: Lich", Assert.Single(c.Log));
        c.Expect(LichClass, points, Gold, have: true, Main);
    }

    [Fact]
    public void The_same_choice_again_changes_nothing()
    {
        var c = new Character([Points, Respec]);
        c.Choose(Infernalist);
        c.With(Node);

        Assert.Equal(Witch | InfernalistClass << 5, ClassByteOf(c.Choose(Infernalist)));   // a second click before the reply
        Assert.Equal(Witch | InfernalistClass << 5, ClassByteOf(c.Change(Infernalist)));

        Assert.Equal(0, c.Saves);
        c.Expect(InfernalistClass, pointsLeft: 1, Gold, have: true, Node);
    }

    public static TheoryData<string, string[], uint, string> ForbiddenChanges => new()
    {
        { $"004600{Lich:X2}", [Points], Gold, "no change without CanRespecAscendancy" },
        { $"004600{Lich:X2}", [Points, Trial, "AscendancyPoints2"], Gold, "no change without CanRespecAscendancy" },
        { $"004600{Lich:X2}", [Points, Respec], 5 * Price - 1, "the change costs 50 gold" },
        { $"004500{Lich:X2}", [Points, Respec], Gold, "the character has one" },
        { $"004600{AbyssalLich:X2}", [Points, Respec], Gold, "no trial gives it" },
        { $"004600{BloodMage:X2}", [Points, Respec], Gold, "not one of the class's" },     // disabled
        { $"004600{Stormweaver:X2}", [Points, Respec], Gold, "not one of the class's" },   // the Sorceress's
        { "0046007F", [Points, Respec], Gold, "not one of the class's" },
    };

    [Theory, MemberData(nameof(ForbiddenChanges))]
    public void A_change_that_is_not_allowed_leaves_the_nodes_and_the_gold(string wire, string[] flags, uint gold, string why)
    {
        var c = new Character(flags, gold);
        c.Choose(Infernalist);
        c.With(Main, Node, Free);

        var reply = c.Receive(wire);

        Assert.Equal(Witch | InfernalistClass << 5, ClassByteOf(reply));
        Assert.EndsWith("refused: " + why, Assert.Single(c.Log));
        Assert.Equal(0, c.Saves);
        c.Expect(InfernalistClass, pointsLeft: 1, gold, have: true, Main, Node, Free);
    }

    [Fact]
    public void An_allowed_change_costs_the_refund_of_the_old_nodes()
    {
        // The node and the option at five times the level's price; the free one and the one that offers it cost nothing.
        var c = new Character([Points, Respec], gold: 100);
        c.Choose(Infernalist);
        c.With(Main, Node, Free, Offer, Option);
        Assert.Equal(0, c.Session.AscendancyPointsLeft);

        var reply = c.Change(Lich);

        Assert.Equal(Witch | LichClass << 5, ClassByteOf(reply));
        Assert.Contains(GoldLine(0), reply);
        c.Expect(LichClass, pointsLeft: 2, gold: 0, have: true, Main);
        c.With(LichNode);
        c.Expect(LichClass, pointsLeft: 1, gold: 0, have: true, Main, LichNode);
    }

    [Fact]
    public void A_change_without_nodes_is_free()
    {
        var c = new Character([Points, Respec], gold: 0);
        c.Choose(Infernalist);
        c.Change(Lich);
        c.Expect(LichClass, pointsLeft: 2, gold: 0, have: true);
    }

    [Fact]
    public void An_ascendancy_a_quest_gives_is_no_first_choice()
    {
        var c = new Character([Trial, Points, Respec]);
        c.Choose(AbyssalLich);
        Assert.Equal("ascendancy choice row 15 refused: no trial gives it", Assert.Single(c.Log));
        c.Expect(ascendancy: 0, pointsLeft: 2, Gold, have: false);
    }

    [Fact]
    public void An_ascendancy_nodes_refund_costs_five_times_as_much()
    {
        static string Refund(ushort node) => $"004300{node:X4}00";
        var c = new Character([Points]);
        c.Choose(Infernalist);
        c.With(Main, Node, Free);
        c.Receive(Refund(Main));
        Assert.Equal(Gold - Price, c.Session.Gold);
        c.Receive(Refund(Free));
        Assert.Equal(Gold - Price, c.Session.Gold);
        c.Receive(Refund(Node));
        c.Expect(InfernalistClass, pointsLeft: 2, Gold - 6 * Price, have: true);

        c = new Character([Points], gold: 5 * Price - 1);
        c.Choose(Infernalist);
        c.With(Node);
        Assert.Contains(GoldLine(5 * Price - 1), c.Receive(Refund(Node)));
        c.Expect(InfernalistClass, pointsLeft: 1, 5 * Price - 1, have: true, Node);
    }

    [Fact]
    public void A_saved_test_class_does_not_unlock_a_paid_change_without_the_earned_flag()
    {
        var c = new Character([Points, Respec]);
        var command = new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr("/ascendancy Infernalist").U8(0).ToArray();
        c.Session.Handle(command, 0);
        c.With(Main, Node);
        c.Reload();

        var reply = c.Change(Lich);

        Assert.Equal(Witch | InfernalistClass << 5, ClassByteOf(reply));
        Assert.EndsWith("refused: no change without HaveAscendancy", Assert.Single(c.Log));
        Assert.Equal(0, c.Saves);
        c.Expect(InfernalistClass, pointsLeft: 1, Gold, have: false, Main, Node);
    }

    [Fact]
    public void The_test_command_asks_for_nothing_and_says_so()
    {
        static byte[] Chat(string text) => new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr(text).U8(0).ToArray();
        var c = new Character([], gold: 0);

        var reply = c.Session.Handle(Chat("/ascendancy Infernalist"), 0);

        Assert.Contains(InstanceShopPoe2.ChatLine("Ascendancy: Infernalist (test command: trial and gold not checked)."), reply);
        Assert.StartsWith("ascendancy by /ascendancy Infernalist: Infernalist", Assert.Single(c.Log));
        c.Expect(InfernalistClass, pointsLeft: 0, gold: 0, have: false);
        // It grants nothing the window would go by.
        c.Change(Lich);
        Assert.Equal(InfernalistClass, c.Session.AscendancyClass);
        c.Session.Handle(Chat("/ascendancy Lich"), 0);
        c.Expect(LichClass, pointsLeft: 0, gold: 0, have: false);
    }

    [Theory]
    [InlineData("0045")]
    [InlineData("0046")]
    public void With_the_switch_off_the_choice_is_ignored(string id)
    {
        var c = new Character([Trial, Points, Respec], on: false);
        Assert.Empty(c.Receive($"{id}00{Infernalist:X2}"));
        Assert.EndsWith("ignored (Game_POE2_ASCENDANCY off)", Assert.Single(c.Log));
        Assert.Equal(0, c.Saves);
        c.Expect(ascendancy: 0, pointsLeft: 2, Gold, have: false);
    }
}
