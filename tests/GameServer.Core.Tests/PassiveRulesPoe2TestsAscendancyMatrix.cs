using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using Branch = GameServer.Core.World.Poe2PassiveTree.Ascendancy;
using Session = GameServer.Core.Protocol.Instance.InstanceSessionPoe2;

namespace GameServer.Core.Tests;

/// <summary>Exercise the choice handlers across class rows, including classes sharing a start or class number.</summary>
public class PassiveRulesPoe2TestsAscendancyMatrix
{
    const string Points = "AscendancyPoints1", Have = Poe2PassiveTree.HaveAscendancyFlag, Respec = Poe2PassiveTree.CanRespecFlag;
    const uint Gold = 50000;
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A000000000000000000");

    sealed record Catalog(Poe2PassiveTree Tree, Poe2Passives Nodes);
    static readonly Catalog Example = ExampleTree();
    static readonly Lazy<Catalog> Local = new(LoadStage);

    // Two classes share a root. The second branch needs a free node before the first paid node.
    static Catalog ExampleTree()
    {
        var tree = new Poe2PassiveTree(new Dictionary<ushort, Poe2PassiveTree.Node>
        {
            [100] = new(100, [200, 300, 400]),
            [200] = new(200, [100, 201], 10, AscendancyStart: true),
            [201] = new(201, [200], 10),
            [300] = new(300, [100, 301], 11, AscendancyStart: true),
            [301] = new(301, [300, 302], 11, Free: true),
            [302] = new(302, [301], 11),
            [400] = new(400, [100, 401], 12, AscendancyStart: true),
            [401] = new(401, [400], 12),
        }, new Dictionary<ushort, IReadOnlyList<int>> { [100] = [1, 7] },
        [
            new(10, "A1", "A1", 1, 1), new(11, "A3", "A3", 1, 3), new(12, "B1", "B1", 7, 1)
        ], new Dictionary<string, int> { [Points] = 2 });
        var nodes = new ushort[] { 201, 301, 302, 401 }.ToDictionary(n => n, n => new Poe2Passives.Node(n, $"N{n}", $"N{n}", []));
        return new(tree, new Poe2Passives(nodes, respecPrices: [10]));
    }

    static Catalog LoadStage()
    {
        string root = Path.GetFullPath(Environment.GetEnvironmentVariable("LE2_STAGE")!);
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "manifest.json")));
        Assert.False(manifest.RootElement.GetProperty("partial").GetBoolean());
        Assert.Equal(Poe2Build.Profile, manifest.RootElement.GetProperty("profile").GetString());
        var tree = Poe2PassiveTree.Load(Path.Combine(root, Poe2PassiveTree.DefaultPath));
        var nodes = Poe2Passives.Load(Path.Combine(root, Poe2Passives.DefaultPath), Path.Combine(root, Poe2Passives.DefaultPricesPath));
        Assert.True(nodes.Count > 0, "Missing staged passives.");
        Assert.True(nodes.RefundCost(1) > 0, "Missing level-one refund price.");
        return new(tree, nodes);
    }

    static Catalog Data(bool staged) => staged ? Local.Value : Example;

    // Enumerate ordinary first choices independently of the server's eligibility check.
    static IEnumerable<(bool Staged, Branch[] Choices)> Catalogs()
    {
        foreach (bool staged in new[] { false, true })
        {
            if (staged && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LE2_STAGE"))) continue;
            var choices = Data(staged).Tree.Ascendancies.Where(a => !a.Disabled && a.Base is null && !a.Name.Contains("DNT")
                && Poe2Classes.Rows.Any(c => c.Index == a.Character)).ToArray();
            Assert.NotEmpty(choices);
            yield return (staged, choices);
        }
    }

    public enum First { Unearned, UnearnedChange, TrialOnly, SpendAndRepeat }
    public enum Change { WrongWindow, MissingEarnedFlag, NoPermission, ShortOfGold, Paid }

    public static IEnumerable<object[]> EligibilityCases() =>
        from catalog in Catalogs() from choice in catalog.Choices from row in Poe2Classes.Rows
        select new object[] { catalog.Staged, choice.Row, row.Index };

    public static IEnumerable<object[]> FirstCases() =>
        from catalog in Catalogs() from choice in catalog.Choices from scenario in Enum.GetValues<First>()
        select new object[] { catalog.Staged, choice.Row, scenario };

    public static IEnumerable<object[]> ChangeCases() =>
        from catalog in Catalogs() from source in catalog.Choices from target in catalog.Choices
        where source.Character == target.Character && source.Row != target.Row
        from scenario in Enum.GetValues<Change>()
        select new object[] { catalog.Staged, source.Row, target.Row, scenario };

    // Re-enter using only the callbacks a session would persist. Never open a player database.
    sealed class Save(Catalog data, byte character, string[] flags)
    {
        int[] _passives = [];
        public string[] Flags = flags;
        public uint Balance = Gold;

        public Session Enter()
        {
            var s = new Session(new PlayerObjectPoe2(200, 200, Life: 80, Mana: 70, ClassRow: character),
                passives: _passives, onPassives: p => _passives = [.. p], passiveNodes: data.Nodes,
                questFlags: Flags, onQuestFlags: f => Flags = [.. f], gold: Balance, onProgress: (_, g) => Balance = g);
            s.SetUpPassiveRules(data.Tree, rules: true, ascendancy: true);
            s.Handle(AreaGenerated, 0);
            return s;
        }

        public void Expect(Session current, int classNo, int left, uint gold, string[] expectedFlags, params ushort[] nodes)
        {
            var records = nodes.Select(n => (int)n).ToList();
            if (classNo != 0) records.Add(Poe2Passives.EncodeAscendancy(checked((byte)classNo)));
            foreach (var s in new[] { current, Enter() })
            {
                Assert.Equal(classNo, s.AscendancyClass);
                Assert.Equal(expectedFlags.Contains(Points) ? 2 : 0, s.AscendancyPoints);
                Assert.Equal(left, s.AscendancyPointsLeft);
                Assert.Equal(gold, s.Gold);
                Assert.Equal(expectedFlags.Order(), s.QuestFlags.Order());
                Assert.Equal(records.Order(), s.Passives.Order());
            }
        }
    }

    static void Select(Session s, int row, bool change = false) =>
        s.Handle(new LoginWriter().U16(change ? InstancePassivesPoe2.AscendancyChoiceId : InstancePassivesPoe2.FirstAscendancyChoiceId)
            .U8(0).U8(checked((byte)row)).ToArray(), 1);

    static void Allocate(Session s, ushort id) =>
        s.Handle(new LoginWriter().U16(InstancePassivesPoe2.AllocateId).U8(0).U16(id).U8(0).U16(0).U8(0).ToArray(), 2);

    static ushort[] SpendOne(Session s, Catalog data, Branch branch)
    {
        var tree = data.Tree;
        var start = Assert.Single(tree.ClassRoots(branch.Character!.Value).SelectMany(r => tree.Find(r)!.Adjacent)
            .Distinct().Select(tree.Find), n => n is { AscendancyStart: true } && n.Ascendancy == branch.Row);
        var frontier = new Queue<ushort>(start!.Adjacent);
        var taken = new List<ushort>();
        while (frontier.TryDequeue(out ushort id))
        {
            if (tree.Find(id) is not { } n || n.Ascendancy != branch.Row || n.AscendancyStart
                || n.Option || n.MultipleChoice || taken.Contains(id)) continue;
            Assert.NotNull(data.Nodes.Find(id));
            Allocate(s, id);
            Assert.Contains((int)id, s.Passives);
            taken.Add(id);
            if (!n.Free) return [.. taken];
            foreach (ushort next in n.Adjacent) frontier.Enqueue(next);
        }
        throw new InvalidOperationException($"No paid node reachable from branch {branch.Row}.");
    }

    [Theory, MemberData(nameof(EligibilityCases))]
    public void Only_the_owning_class_can_choose(bool staged, int row, byte character)
    {
        var data = Data(staged);
        var branch = data.Tree.AscendancyAt(row)!;
        var save = new Save(data, character, [Points]);
        var s = save.Enter();
        Select(s, row);
        if (branch.Character == character) save.Expect(s, branch.ClassNo, 2, Gold, [Points, Have]);
        else save.Expect(s, 0, 2, Gold, [Points]);
    }

    [Theory, MemberData(nameof(FirstCases))]
    public void First_choice_respects_trial_progress_and_spent_points(bool staged, int row, First scenario)
    {
        var data = Data(staged);
        var branch = data.Tree.AscendancyAt(row)!;
        var save = new Save(data, checked((byte)branch.Character!.Value), scenario switch
        {
            First.TrialOnly => [Poe2PassiveTree.FirstTrialFlag],
            First.SpendAndRepeat => [Points],
            _ => []
        });
        var s = save.Enter();
        Select(s, row, change: scenario == First.UnearnedChange);
        if (scenario == First.SpendAndRepeat)
        {
            var nodes = SpendOne(s, data, branch);
            save.Expect(s, branch.ClassNo, 1, Gold, [Points, Have], nodes);
            Select(s, row);
            Select(s, row, change: true);
            Allocate(s, nodes[^1]);
            save.Expect(s, branch.ClassNo, 1, Gold, [Points, Have], nodes);
        }
        else if (scenario == First.TrialOnly)
            save.Expect(s, branch.ClassNo, 0, Gold, [Poe2PassiveTree.FirstTrialFlag, Have]);
        else save.Expect(s, 0, 0, Gold, []);
    }

    [Theory, MemberData(nameof(ChangeCases))]
    public void Changing_branch_refunds_nodes_and_charges_once_or_preserves_everything(bool staged, int from, int to, Change scenario)
    {
        var data = Data(staged);
        var source = data.Tree.AscendancyAt(from)!;
        var save = new Save(data, checked((byte)source.Character!.Value), [Points]);
        var s = save.Enter();
        Select(s, from);
        var nodes = SpendOne(s, data, source);
        save.Expect(s, source.ClassNo, 1, Gold, [Points, Have], nodes);

        string[] flags = scenario switch
        {
            Change.MissingEarnedFlag => [Points, Respec],
            Change.NoPermission => [Points, Have],
            _ => [Points, Have, Respec]
        };
        uint price = checked((uint)data.Nodes.RefundCost(1) * 5);
        uint balance = scenario == Change.ShortOfGold ? price - 1 : Gold;
        save.Flags = flags;
        save.Balance = balance;
        s = save.Enter();
        Select(s, to, change: scenario != Change.WrongWindow);
        if (scenario == Change.Paid)
        {
            int target = data.Tree.AscendancyAt(to)!.ClassNo;
            save.Expect(s, target, 2, balance - price, flags);
            Select(s, to, change: true);
            save.Expect(s, target, 2, balance - price, flags);
        }
        else save.Expect(s, source.ClassNo, 1, balance, flags, nodes);
    }
}
