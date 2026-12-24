using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using static GameServer.Core.Protocol.Instance.InstancePassivesPoe2;

namespace GameServer.Core.Tests;

/// <summary>The Atlas and Genesis trees' requests (PORTING-POE2.md, "The Atlas and Genesis trees' requests"): what each
/// sequence on the tree screen sends to the server on the 1.0 client, and that none of it reaches the character.</summary>
public class PassiveRulesPoe2TestsOtherTrees
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    // The character has A and B. C is free to allocate. The other trees' requests carry the same numbers on purpose: their
    // graphs number their nodes themselves.
    const ushort Root = 47175, A = 100, B = 101, C = 102, Option = 26297;
    const uint Gold = 1000;

    static readonly Poe2PassiveTree Tree = new(new Dictionary<ushort, Poe2PassiveTree.Node>
    {
        [Root] = new(Root, [A]), [A] = new(A, [Root, B]), [B] = new(B, [A, C]), [C] = new(C, [B]),
    }, new Dictionary<ushort, IReadOnlyList<int>> { [Root] = [0, 6] }, [], new Dictionary<string, int>());

    static readonly Poe2Passives Nodes = new(new Dictionary<ushort, Poe2Passives.Node>
    {
        [A] = new(A, "a", "A", []), [B] = new(B, "b", "B", []), [C] = new(C, "c", "C", []),
    }, respecPrices: [10]);

    sealed class Character
    {
        public List<string> Log { get; } = [];
        public List<IReadOnlyCollection<int>> Saved { get; } = [];
        public InstanceSessionPoe2 Session { get; }

        public Character(bool rules)
        {
            Session = new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6), passives: [A, B], onPassives: Saved.Add,
                questPassivePoints: 5, passiveNodes: Nodes, gold: Gold) { PassiveLog = Log.Add };
            Session.SetUpPassiveRules(Tree, rules);
            Session.Handle(AreaGenerated, 0);
        }

        /// <summary>The replies to what a 1.0 client sent in one read.</summary>
        public List<byte[]> Receive(string wire)
        {
            byte[] sent = Convert.FromHexString(wire);
            var messages = InstanceSessionPoe2.Split(sent, out int read, Poe2WireIds.Client100);
            Assert.Equal(sent.Length, read);
            return [.. messages.SelectMany(m => Session.Handle(m, 0))];
        }

        public void AssertUntouched()
        {
            Assert.Equal([(int)A, B], Session.Passives);
            Assert.Equal(3, Session.PassivePointsLeft);
            Assert.Equal(Gold, Session.Gold);
            Assert.Empty(Saved);
        }
    }

    /// <summary>The tree screen's pending list as the 1.0 client keeps it: a click (0x140b05c40), Cancel (0x140afcc90) and
    /// Apply (0x140afc2b0). Only what is sent matters here; the client's own checks of points and paths are left out.</summary>
    sealed class Screen(OtherTree tree, params ushort[] confirmed)
    {
        private readonly List<(ushort Node, ushort Option, bool Allocate)> _pending = [];

        public string Sent { get; private set; } = "";

        /// <summary>A click wants the node the other way round than it is shown. An entry already pending for it is taken out;
        /// a new one goes in unless that is what the server confirmed already.</summary>
        public Screen Click(ushort node, ushort option = 0, bool ctrl = false)
        {
            int at = _pending.FindIndex(p => p.Node == node);
            bool shown = at >= 0 ? _pending[at].Allocate : confirmed.Contains(node), want = !shown || option != 0;
            if (at >= 0) _pending.RemoveAt(at);
            if (want == confirmed.Contains(node)) return this;
            _pending.Add((node, option, want));
            // Ctrl applies the click at once, but only when nothing else is pending.
            return ctrl && _pending.Count == 1 ? Apply() : this;
        }

        public Screen Cancel() { _pending.Clear(); return this; }

        public Screen Apply()
        {
            foreach (var (node, option, allocate) in _pending)
                Sent += (tree, allocate) switch
                {
                    (OtherTree.Atlas, true) => $"004B00{node:X4}{option:X4}",
                    (OtherTree.Atlas, false) => $"004C00{node:X4}",
                    (_, true) => $"039100{node:X4}{option:X4}",
                    (_, false) => $"039200{node:X4}",
                };
            _pending.Clear();
            return this;
        }
    }

    public static TheoryData<OtherTree, bool> Trees => new()
    {
        { OtherTree.Atlas, false }, { OtherTree.Atlas, true }, { OtherTree.Genesis, false }, { OtherTree.Genesis, true },
    };

    static void Check(bool rules, string sent, string wire, params string[] log)
    {
        Assert.Equal(wire, sent);
        var character = new Character(rules);
        Assert.Empty(character.Receive(sent));
        Assert.Equal(log, character.Log);
        character.AssertUntouched();
    }

    static string Allocate(OtherTree tree, ushort node, ushort option = 0) => $"{(tree == OtherTree.Atlas ? "004B" : "0391")}00{node:X4}{option:X4}";

    static string Refund(OtherTree tree, ushort node) => $"{(tree == OtherTree.Atlas ? "004C" : "0392")}00{node:X4}";

    [Theory, MemberData(nameof(Trees))]
    public void Selecting_sends_nothing_until_it_is_applied(OtherTree tree, bool rules) =>
        Check(rules, new Screen(tree).Click(A).Click(C).Sent, "");

    [Theory, MemberData(nameof(Trees))]
    public void Applying_sends_one_request_for_each_node_in_order(OtherTree tree, bool rules) =>
        Check(rules, new Screen(tree).Click(A).Click(C).Apply().Sent, Allocate(tree, A) + Allocate(tree, C),
            $"{tree} tree: allocate node 100 (not kept)", $"{tree} tree: allocate node 102 (not kept)");

    [Theory, MemberData(nameof(Trees))]
    public void A_replaced_selection_is_never_sent(OtherTree tree, bool rules) =>
        Check(rules, new Screen(tree).Click(B).Click(B).Click(C).Apply().Sent, Allocate(tree, C), $"{tree} tree: allocate node 102 (not kept)");

    [Theory, MemberData(nameof(Trees))]
    public void A_cancelled_selection_is_never_sent(OtherTree tree, bool rules) =>
        Check(rules, new Screen(tree, A).Click(C).Click(A).Cancel().Apply().Sent, "");

    [Theory, MemberData(nameof(Trees))]
    public void A_confirmed_node_clicked_and_applied_is_refunded(OtherTree tree, bool rules) =>
        Check(rules, new Screen(tree, A, B).Click(B).Click(A).Click(A).Apply().Sent, Refund(tree, B), $"{tree} tree: refund node 101 (not kept)");

    [Theory, MemberData(nameof(Trees))]
    public void A_ctrl_click_is_applied_at_once_unless_others_are_pending(OtherTree tree, bool rules)
    {
        Check(rules, new Screen(tree).Click(C, ctrl: true).Sent, Allocate(tree, C), $"{tree} tree: allocate node 102 (not kept)");
        Check(rules, new Screen(tree).Click(A).Click(C, ctrl: true).Sent, "");
    }

    [Theory, MemberData(nameof(Trees))]
    public void An_option_on_these_trees_is_unresolved_and_kept_from_the_character(OtherTree tree, bool rules) =>
        Check(rules, new Screen(tree).Click(C, Option).Apply().Sent, Allocate(tree, C, Option),
            $"{tree} tree: allocate node 102 (not kept), option 26297 unresolved");

    [Theory, InlineData(false), InlineData(true)]
    public void The_atlas_reset_leaves_the_characters_tree_and_gold_alone(bool rules) =>
        Check(rules, "004D00", "004D00", "Atlas tree: refund all (not kept)");

    [Theory, InlineData(false), InlineData(true)]
    public void The_characters_own_reset_still_clears_its_tree(bool rules)
    {
        var character = new Character(rules);
        Assert.NotEmpty(character.Receive("004400"));
        Assert.Empty(character.Session.Passives);
        Assert.Equal(Gold - 20, character.Session.Gold);
        Assert.Empty(character.Log);
    }

    [Fact]
    public void The_requests_are_read_by_tree()
    {
        static OtherTreeRequest? Read(string message) => ReadOtherTree(Convert.FromHexString(message));

        Assert.Equal(new(OtherTree.Atlas, OtherTreeAction.Allocate, 0x1234, 0x66b9), Read("0046001234" + "66B9"));
        Assert.Equal(new(OtherTree.Atlas, OtherTreeAction.Refund, 0x1234), Read("0047001234"));
        Assert.Equal(new(OtherTree.Atlas, OtherTreeAction.RefundAll), Read("004800"));
        Assert.Equal(new(OtherTree.Genesis, OtherTreeAction.Allocate, 0x1234, 0x66b9), Read("0361001234" + "66B9"));
        Assert.Equal(new(OtherTree.Genesis, OtherTreeAction.Refund, 0x1234), Read("0362001234"));
        Assert.False(Read("0046001234" + "66B9")!.Resolved);
        Assert.True(Read("0046001234" + "0000")!.Resolved);
        // The Atlas's requests carry the route byte of its own connection.
        Assert.Equal(new(OtherTree.Atlas, OtherTreeAction.Refund, 0x1234), Read("0047011234"));
    }

    [Theory]
    [InlineData("003C00006400000000")]   // the character's
    [InlineData("003E00006400")]
    [InlineData("003F00")]
    [InlineData("0046000064")]           // an allocate as short as a refund
    [InlineData("00470000640000")]
    [InlineData("0048000064")]
    [InlineData("0361000064")]
    [InlineData("03620000640000")]
    [InlineData("036300")]               // no builder
    [InlineData("0046")]
    [InlineData("")]
    public void Any_other_message_is_no_request_of_these_trees(string message) => Assert.Null(ReadOtherTree(Convert.FromHexString(message)));
}
