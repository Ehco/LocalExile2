using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Wave 101: the passive tree's weapon set nodes, the client's point rules and connections, the ascendancy,
/// the other trees' choose / confirm and the passives' increased damage (PORTING-POE2.md, wave 101).</summary>
public class PassiveRulesPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const byte WarriorRow = 6;
    // The Warrior's start (the Marauder / Warrior root of the real graph), a path A - B - C from it, D beside A, and
    // Weapon Master-like W (100 weapon set points) beside the start.
    const ushort Root = 47175, A = 100, B = 101, C = 102, D = 103, W = 104;
    // Titan's start S (row 3, ClassNo 1) and a node T behind it; Warbringer's start S2 (row 4) and U behind it.
    const ushort S = 200, T = 201, S2 = 300, U = 301, OptionNode = 202, FreeNode = 203;
    const uint DamageKey = 0x50;

    static readonly Poe2PassiveTree Tree = new(new Dictionary<ushort, Poe2PassiveTree.Node>
    {
        [Root] = new(Root, [A, D, W, S, S2]),
        [A] = new(A, [Root, B, D]),
        [B] = new(B, [A, C]),
        [C] = new(C, [B]),
        [D] = new(D, [Root, A]),
        [W] = new(W, [Root], WeaponPoints: 100),
        [S] = new(S, [Root, T], Ascendancy: 3, AscendancyStart: true),
        [T] = new(T, [S, OptionNode, FreeNode], Ascendancy: 3),
        [OptionNode] = new(OptionNode, [T], Ascendancy: 3, Option: true),
        [FreeNode] = new(FreeNode, [T], Ascendancy: 3, Free: true),
        [S2] = new(S2, [Root, U], Ascendancy: 4, AscendancyStart: true),
        [U] = new(U, [S2], Ascendancy: 4),
    }, new Dictionary<ushort, IReadOnlyList<int>> { [Root] = [0, WarriorRow] },
    [new(3, "Warrior1", "Titan", WarriorRow, 1), new(4, "Warrior2", "Warbringer", WarriorRow, 2), new(7, "Ranger2", "Piscator", 2, 2, Disabled: true)],
    new Dictionary<string, int> { ["AscendancyPoints1"] = 2, ["AscendancyPoints2"] = 2 });

    static readonly Poe2Passives Nodes = new(new Dictionary<ushort, Poe2Passives.Node>
    {
        [A] = new(A, "a", "A", [("damage_+%", DamageKey, 10)]),
        [B] = new(B, "b", "B", [("damage_+%", DamageKey, 10)]),
        [C] = new(C, "c", "C", []),
        [D] = new(D, "d", "D", []),
        [W] = new(W, "w", "Weapon Master", []),
        [T] = new(T, "t", "T", []),
        [U] = new(U, "u", "U", []),
    }, respecPrices: [10]);

    static byte[] Allocate(ushort node, byte set = 0, ushort choice = 0) =>
        new LoginWriter().U16(InstancePassivesPoe2.AllocateId).U8(0).U16(node).U8(set).U16(choice).U8(0).ToArray();

    static byte[] Refund(ushort node) => new LoginWriter().U16(InstancePassivesPoe2.RefundId).U8(0).U16(node).U8(0).ToArray();

    static byte[] Chat(string text) => new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr(text).U8(0).ToArray();

    static InstanceSessionPoe2 InWorld(ushort points, bool rules = true, bool ascendancy = false, IEnumerable<string>? flags = null,
        IEnumerable<int>? passives = null, List<IReadOnlyCollection<int>>? saved = null, uint gold = 1000, bool damage = false)
    {
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: WarriorRow);
        var session = new InstanceSessionPoe2(player, passives: passives, onPassives: saved is null ? null : saved.Add,
            questPassivePoints: points, passiveNodes: Nodes, gold: gold, questFlags: flags);
        session.SetUpPassiveRules(Tree, rules, ascendancy, damage);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    // The 0x3a the session sends (the first message of a reply).
    static byte[] TreeOf(IReadOnlyList<byte[]> reply) => Assert.Single(reply, m => m[0] == 0 && m[1] == InstancePassivesPoe2.CharacterPassivesId);

    [Fact]
    public void The_client_counts_weapon_set_nodes_once_for_both_sets_and_ascendancy_nodes_apart()
    {
        // Two main nodes, two on set I, one on set II: 2 + max(2, 1) passive points, 2 weapon set points.
        var spent = Tree.Spend(new Dictionary<ushort, byte> { [A] = 0, [B] = 0, [C] = 1, [D] = 1, [W] = 2 });
        Assert.Equal(4, spent.Passive);
        Assert.Equal(2, spent.WeaponSet);
        Assert.Equal(100, spent.GrantedWeaponSet);
        // Ascendancy nodes cost no passive point; the option and the free node no ascendancy point either.
        var asc = Tree.Spend(new Dictionary<ushort, byte> { [A] = 0, [T] = 0, [OptionNode] = 0, [FreeNode] = 0 });
        Assert.Equal(1, asc.Passive);
        Assert.Equal(1, asc.Ascendancy);
    }

    [Fact]
    public void A_node_must_reach_the_class_start_and_a_weapon_set_node_through_its_own_set()
    {
        Assert.Empty(Tree.Unconnected(new Dictionary<ushort, byte> { [A] = 0, [B] = 0 }, WarriorRow, 0));
        Assert.Equal([B], Tree.Unconnected(new Dictionary<ushort, byte> { [B] = 0, [C] = 0, [D] = 0 }, WarriorRow, 0).Where(n => n == B));
        // B on set I behind A on set II: B is cut off; behind A on set I it is fine.
        Assert.Contains(B, Tree.Unconnected(new Dictionary<ushort, byte> { [A] = 2, [B] = 1 }, WarriorRow, 0));
        Assert.Empty(Tree.Unconnected(new Dictionary<ushort, byte> { [A] = 1, [B] = 1 }, WarriorRow, 0));
        // A main node behind a weapon set node is cut off.
        Assert.Contains(B, Tree.Unconnected(new Dictionary<ushort, byte> { [A] = 1, [B] = 0 }, WarriorRow, 0));
        // Another class's start reaches nothing.
        Assert.Contains(A, Tree.Unconnected(new Dictionary<ushort, byte> { [A] = 0 }, 2, 0));
    }

    [Fact]
    public void Ascendancy_nodes_reach_only_the_characters_ascendancy_start()
    {
        var titan = new Dictionary<ushort, byte> { [T] = 0 };
        Assert.Empty(Tree.Unconnected(titan, WarriorRow, 1));
        Assert.Contains(T, Tree.Unconnected(titan, WarriorRow, 2));
        Assert.Contains(T, Tree.Unconnected(titan, WarriorRow, 0));
        Assert.Equal("Titan", Tree.AscendancyOf(WarriorRow, 1)?.Name);
        Assert.Null(Tree.AscendancyOf(WarriorRow, 0));
        Assert.Equal(4, Tree.AscendancyPoints(["AscendancyPoints1", "AscendancyPoints2", "Other"]));
    }

    [Fact]
    public void With_the_rules_a_weapon_set_node_is_kept_echoed_and_saved()
    {
        var saved = new List<IReadOnlyCollection<int>>();
        var session = InWorld(3, saved: saved);
        session.Handle(Allocate(W), 0);              // 100 weapon set points

        var reply = session.Handle(Allocate(A, set: 1), 0);

        // The +0x18 list: (A, set 1), (W, 0).
        Assert.Contains("0002" + "006401" + "006800", Convert.ToHexString(TreeOf(reply)));
        Assert.Equal(new Dictionary<ushort, byte> { [A] = 1 }, session.PassiveWeaponSets);
        Assert.Contains(Poe2Passives.EncodeWeaponSet(A, 1), saved[^1]);
        Assert.Equal(1, session.PassivePointsLeft);
        Assert.Equal(99, session.WeaponSetPointsLeft);
    }

    [Fact]
    public void Without_weapon_set_points_a_weapon_set_node_is_refused()
    {
        var session = InWorld(3);

        var reply = session.Handle(Allocate(A, set: 2), 0);

        Assert.Single(reply);
        Assert.Empty(session.Passives);
    }

    [Fact]
    public void A_weapon_set_nodes_stats_count_only_while_its_set_is_in_use()
    {
        var session = InWorld(3);
        session.Handle(Allocate(W), 0);
        session.Handle(Allocate(A, set: 2), 0);
        Assert.DoesNotContain(session.Sheet.Stats, s => s.Key == DamageKey);

        var reply = session.Handle(new LoginWriter().U16(InstanceEquipmentPoe2.SwapWeaponSetId).U8(0).U8(1).ToArray(), 0);

        Assert.Contains((DamageKey, 10), session.Sheet.Stats);
        Assert.NotEmpty(reply);
        // Back on set I the stat goes out as 0.
        var back = session.Handle(new LoginWriter().U16(InstanceEquipmentPoe2.SwapWeaponSetId).U8(0).U8(0).ToArray(), 0);
        Assert.DoesNotContain(session.Sheet.Stats, s => s.Key == DamageKey);
        Assert.Contains(back, m => m.SequenceEqual(InstanceCombatPoe2.PlayerStatsUpdate(InstanceSessionPoe2.DefaultPlayerId,
            [.. session.Sheet.Stats, (DamageKey, 0)]).First()));
    }

    // A on the main tree, B on set I and D on set II: each its own defences and charge stats. The keys are made up.
    const uint ArmourKey = 0x7001, EvasionKey = 0x7002, FireKey = 0x7003, ColdKey = 0x7004, PowerKey = 0x7005, DurationKey = 0x7006;
    static readonly Poe2Passives SetNodes = new(new Dictionary<ushort, Poe2Passives.Node>
    {
        [A] = new(A, "a", "A", [("base_physical_damage_reduction_rating", ArmourKey, 100), ("max_power_charges", PowerKey, 1),
            ("endurance_charge_on_kill_%", 0x7007, 100)]),
        [B] = new(B, "b", "B", [("base_physical_damage_reduction_rating", ArmourKey, 200), ("base_fire_damage_resistance_%", FireKey, 30),
            ("max_power_charges", PowerKey, 1), ("add_frenzy_charge_on_kill_%_chance", 0x7008, 100)]),
        [D] = new(D, "d", "D", [("base_evasion_rating", EvasionKey, 500), ("base_cold_damage_resistance_%", ColdKey, 40),
            ("max_power_charges", PowerKey, 3), ("power_charge_duration_+%", DurationKey, 100), ("add_power_charge_on_kill_%_chance", 0x7009, 100)]),
    });
    static readonly int[] SetAllocations = [A, B, D, Poe2Passives.EncodeWeaponSet(B, 1), Poe2Passives.EncodeWeaponSet(D, 2)];

    static byte[] Swap(byte set) => new LoginWriter().U16(InstanceEquipmentPoe2.SwapWeaponSetId).U8(0).U8(set).ToArray();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]   // the sets of a save count without the rules too
    public void The_sheet_the_defences_and_the_charges_follow_a_swap_inside_the_cached_stats_time(bool rules)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: WarriorRow),
            passives: SetAllocations, passiveNodes: SetNodes);
        session.SetUpPassiveRules(Tree, rules);
        session.Handle(AreaGenerated, 0);

        // Every read is within CombatStatsSeconds of the first one, so only a swap can renew the stats.
        const double first = 1, second = 1.1, third = 1.2;
        Assert.True(third - first < InstanceSessionPoe2.CombatStatsSeconds);
        SetOne(first);
        session.Handle(Swap(1), second);
        SetTwo(second);
        session.Handle(Swap(0), third);
        SetOne(third);

        void SetOne(double now) => Check(now, armour: 300, evasion: 0, fire: 30, cold: 0, addedPower: 2, duration: 0);
        void SetTwo(double now) => Check(now, armour: 100, evasion: 500, fire: 0, cold: 40, addedPower: 4, duration: 100);

        void Check(double now, int armour, int evasion, int fire, int cold, int addedPower, int duration)
        {
            int Sheet(uint key) => session.Sheet.Stats.Where(s => s.Key == key).Sum(s => s.Value);
            int Combat(string id) => session.CombatStats(now).GetValueOrDefault(id);
            (int, int, int, int, int, int) expected = (armour, evasion, fire, cold, addedPower, duration);
            Assert.Equal(expected, (Sheet(ArmourKey), Sheet(EvasionKey), Sheet(FireKey), Sheet(ColdKey), Sheet(PowerKey), Sheet(DurationKey)));
            Assert.Equal(expected, (Combat("base_physical_damage_reduction_rating"), Combat("base_evasion_rating"),
                Combat("base_fire_damage_resistance_%"), Combat("base_cold_damage_resistance_%"), Combat("max_power_charges"),
                Combat("power_charge_duration_+%")));
            Assert.Equal(armour, session.PlayerArmour(now));
            Assert.Equal(Poe2CombatRules.PlayerBaseEvasion + evasion, session.PlayerEvasion(now));
            Assert.Equal((fire, cold), (session.PlayerResistance(Poe2DamageType.Fire, now), session.PlayerResistance(Poe2DamageType.Cold, now)));

            session.GainCharges(ChargeTypePoe2.Power, 20, now);
            Assert.Equal(SkillChargesPoe2.BaseMaximum + addedPower, session.Charges(ChargeTypePoe2.Power, now));
            double ends = now + SkillChargesPoe2.BaseSeconds * (100 + duration) / 100;
            Assert.Equal(SkillChargesPoe2.BaseMaximum + addedPower, session.Charges(ChargeTypePoe2.Power, ends - 0.01));
            Assert.Equal(0, session.Charges(ChargeTypePoe2.Power, ends + 0.01));
        }
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1, 0, 1)]
    [InlineData(2, 1, 0)]
    public void A_kill_gives_the_charges_of_the_main_tree_and_the_set_in_use(int swaps, int frenzy, int power)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, [.. MonsterObjectPoe2.BaseComponents]);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(210, 200, 1, MonsterObjectPoe2.BaseComponents), variety);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: WarriorRow,
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))),
            monsters: [zombie], random: new Random(1), passives: SetAllocations, passiveNodes: SetNodes);
        session.SetUpPassiveRules(Tree, true);
        session.Handle(AreaGenerated, 0);
        for (int i = 1; i <= swaps; i++) session.Handle(Swap((byte)(i % 2)), 0);

        session.Handle(Convert.FromHexString("01A500000001020400FF08000010010000" + "00D2" + "000000C8"), 0);   // Punch
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);

        Assert.Equal((1, frenzy, power), (session.Charges(ChargeTypePoe2.Endurance, 1), session.Charges(ChargeTypePoe2.Frenzy, 1),
            session.Charges(ChargeTypePoe2.Power, 1)));
    }

    [Fact]
    public void With_the_rules_an_unconnected_node_is_refused_and_a_path_in_order_is_taken()
    {
        var session = InWorld(5);
        session.Handle(Allocate(B), 0);
        Assert.Empty(session.Passives);

        session.Handle(Allocate(A), 0);
        session.Handle(Allocate(B), 0);
        session.Handle(Allocate(C), 0);
        Assert.Equal([A, B, C], session.Passives.Select(p => (ushort)p));
    }

    [Fact]
    public void With_the_rules_a_refund_that_cuts_nodes_off_is_refused()
    {
        var session = InWorld(5);
        foreach (var n in new[] { A, B, C }) session.Handle(Allocate(n), 0);

        var reply = session.Handle(Refund(B), 0);
        Assert.Equal(1000u, session.Gold);
        Assert.Equal(3, session.Passives.Count);
        Assert.Contains(reply, m => m.SequenceEqual(InstancePassivesPoe2.Gold(1000)));

        session.Handle(Refund(C), 0);
        session.Handle(Refund(B), 0);
        Assert.Equal([A], session.Passives.Select(p => (ushort)p));
        Assert.Equal(980u, session.Gold);
    }

    [Fact]
    public void Without_the_rules_the_old_behaviour_stays()
    {
        var session = InWorld(5, rules: false);
        var reply = session.Handle(Allocate(B, set: 1), 0);
        // Taken unconnected, on the main tree (the set byte not echoed).
        Assert.Contains("0001" + "006500", Convert.ToHexString(TreeOf(reply)));
        Assert.Empty(session.PassiveWeaponSets);
        Assert.Equal([], session.Handle(new LoginWriter().U16(InstancePassivesPoe2.AscendancyChoiceId).U8(0).U8(3).ToArray(), 0));
        Assert.Equal(0, session.AscendancyClass);
    }

    // Beside the start: an attribute node, a notable with choices (Formative Years), a multiple choice node, whose option is
    // a node of its own, a node that adds choices to attribute nodes (Traveller's Wisdom) and NoRow, which the graph has
    // without a passive skill.
    const ushort Attribute = 400, Years = 401, Multiple = 402, OptionBeside = 403, Wisdom = 404, NoRow = 405;
    // What the nodes with choices are allocated as: passive skills without a place in the graph.
    const ushort Strength = 26297, Dexterity = 14927, MoreDamage = 46793, Blackguard = 19496, Nowhere = 9999;

    static readonly Poe2PassiveTree ChoiceTree = new(new Dictionary<ushort, Poe2PassiveTree.Node>
    {
        [Root] = new(Root, [A, D, W, Attribute, Years, Multiple, Wisdom, NoRow]),
        [A] = new(A, [Root]),
        [D] = new(D, [Root]),
        [W] = new(W, [Root], WeaponPoints: 100),
        [Attribute] = new(Attribute, [Root]),
        [Years] = new(Years, [Root]),
        [Multiple] = new(Multiple, [Root, OptionBeside], MultipleChoice: true),
        [OptionBeside] = new(OptionBeside, [Multiple], Option: true),
        [Wisdom] = new(Wisdom, [Root]),
        [NoRow] = new(NoRow, [Root]),
    }, new Dictionary<ushort, IReadOnlyList<int>> { [Root] = [WarriorRow] });

    static readonly Poe2Passives ChoiceNodes = new(new Dictionary<ushort, Poe2Passives.Node>
    {
        [A] = new(A, "a", "A", [("damage_+%", DamageKey, 10)]),
        [D] = new(D, "d", "D", [("damage_+%", DamageKey, 500)]),
        [W] = new(W, "w", "Weapon Master", []),
        [Attribute] = new(Attribute, "attributes1", "Attribute", [], Attribute: true, Choices: [Strength, Dexterity]),
        [Years] = new(Years, "years", "Formative Years", [], Choices: [Blackguard]),
        [Multiple] = new(Multiple, "multiple", "Path Seeker", []),
        [OptionBeside] = new(OptionBeside, "option", "Path of the Warrior", [("damage_+%", DamageKey, 3)]),
        [Wisdom] = new(Wisdom, "wisdom", "Traveller's Wisdom", [], AttributeChoices: [MoreDamage]),
        [Blackguard] = new(Blackguard, "blackguard", "Blackguard Training", [("damage_+%", DamageKey, 500)]),
        [Strength] = new(Strength, "generic_attribute_strength", "Strength", [("base_strength", Poe2CharacterStats.Strength, 5)]),
        [Dexterity] = new(Dexterity, "generic_attribute_dexterity", "Dexterity", [("base_dexterity", Poe2CharacterStats.Dexterity, 5)]),
        [MoreDamage] = new(MoreDamage, "pathfinder_alternate_generic_attribute_damage", "Damage", [("damage_+%", DamageKey, 5)]),
    });

    static InstanceSessionPoe2 Choosing(List<IReadOnlyCollection<int>> saved, List<string> log, Poe2PassiveTree? tree = null, Poe2Passives? nodes = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: WarriorRow),
            onPassives: saved.Add, questPassivePoints: 9, passiveNodes: nodes ?? ChoiceNodes) { PassiveLog = log.Add };
        session.SetUpPassiveRules(tree ?? ChoiceTree, true);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    [Fact]
    public void An_attribute_node_takes_an_attribute_and_later_another_for_the_same_point()
    {
        List<IReadOnlyCollection<int>> saved = [];
        List<string> log = [];
        var session = Choosing(saved, log);
        var (strength, dexterity) = (session.Sheet.Strength, session.Sheet.Dexterity);

        session.Handle(Allocate(Attribute, choice: Strength), 0);
        Assert.Equal((strength + 5, dexterity, 8), (session.Sheet.Strength, session.Sheet.Dexterity, session.PassivePointsLeft));
        Assert.Equal([Poe2Passives.Encode(Attribute, Strength)], saved[^1]);

        session.Handle(Allocate(Attribute, choice: Dexterity), 0);
        Assert.Equal((strength, dexterity + 5, 8), (session.Sheet.Strength, session.Sheet.Dexterity, session.PassivePointsLeft));
        Assert.Equal([Poe2Passives.Encode(Attribute, Dexterity)], saved[^1]);
        Assert.Empty(log);
    }

    [Fact]
    public void Other_nodes_with_choices_multiple_choice_options_and_added_attribute_choices_are_taken()
    {
        List<string> log = [];
        var session = Choosing([], log);

        session.Handle(Allocate(Years, choice: Blackguard), 0);
        Assert.Contains((DamageKey, 500), session.Sheet.Stats);
        session.Handle(Allocate(Multiple), 0);
        session.Handle(Allocate(OptionBeside), 0);   // costs no point
        Assert.Contains((DamageKey, 503), session.Sheet.Stats);
        session.Handle(Allocate(Wisdom), 0);
        session.Handle(Allocate(Attribute, choice: MoreDamage), 0);
        Assert.Contains((DamageKey, 508), session.Sheet.Stats);
        Assert.Equal(5, session.PassivePointsLeft);
        Assert.Empty(log);

        // What Traveller's Wisdom adds is for attribute nodes only.
        session.Handle(Allocate(Years, choice: MoreDamage), 0);
        Assert.Equal("passive refused: node 401: 46793 is not one of its choices", Assert.Single(log));
        Assert.Contains((DamageKey, 508), session.Sheet.Stats);
    }

    [Theory]
    // Nodes: one nobody has, one with a passive skill but no place in the graph, one the graph has without a passive skill.
    [InlineData(Nowhere, 0, 0, "not in the tree")]
    [InlineData(Strength, 0, 0, "not in the tree")]
    [InlineData(NoRow, 0, 0, "no passive skill")]
    // Sets: there are two.
    [InlineData(D, 3, 0, "no weapon set 3")]
    [InlineData(D, 255, 0, "no weapon set 255")]
    [InlineData(A, 3, 0, "no weapon set 3")]
    // Choices: none for an ordinary or a multiple choice node, one of its own for a node that has them.
    [InlineData(D, 0, Strength, "26297 is not one of its choices")]
    [InlineData(A, 0, D, "103 is not one of its choices")]
    [InlineData(Attribute, 0, 0, "0 is not one of its choices")]
    [InlineData(Attribute, 0, D, "103 is not one of its choices")]
    [InlineData(Attribute, 0, Attribute, "400 is not one of its choices")]
    [InlineData(Attribute, 0, Nowhere, "9999 is not one of its choices")]
    [InlineData(Attribute, 0, MoreDamage, "46793 is not one of its choices")]
    [InlineData(Attribute, 1, Blackguard, "19496 is not one of its choices")]
    [InlineData(Years, 0, 0, "0 is not one of its choices")]
    [InlineData(Years, 0, Strength, "26297 is not one of its choices")]
    [InlineData(Multiple, 0, OptionBeside, "403 is not one of its choices")]
    public void An_unknown_node_a_wrong_set_or_a_foreign_choice_changes_nothing(int node, int set, int choice, string why)
    {
        List<IReadOnlyCollection<int>> saved = [];
        List<string> log = [];
        var session = Choosing(saved, log);
        session.Handle(Allocate(W), 0);
        session.Handle(Allocate(A, set: 1), 0);
        byte[] before = TreeOf(session.Handle(Allocate(Attribute, choice: Strength), 0));
        var state = State();

        var reply = session.Handle(Allocate((ushort)node, (byte)set, (ushort)choice), 0);

        // The tree goes back as it was, so the client undoes the click, and nothing else is sent.
        Assert.Equal(before, Assert.Single(reply));
        Assert.Equal(state, State());
        Assert.Equal(new Dictionary<ushort, byte> { [A] = 1 }, session.PassiveWeaponSets);
        Assert.Equal($"passive refused: node {node}: {why}", Assert.Single(log));

        (int, int, int, string, string) State() => (saved.Count, session.PassivePointsLeft, session.WeaponSetPointsLeft,
            string.Join(' ', session.Passives), string.Join(' ', session.Sheet.Stats));
    }

    [Fact]
    public void Without_the_tree_or_the_passive_skills_only_what_is_known_is_checked()
    {
        // No tree: nothing says which nodes there are, so they are taken with their choice, on one of the two sets.
        List<string> log = [];
        var session = Choosing([], log, tree: Poe2PassiveTree.Empty);
        session.Handle(Allocate(Nowhere, choice: D), 0);
        Assert.Equal([Poe2Passives.Encode(Nowhere, D)], session.Passives);
        session.Handle(Allocate(A, set: 3), 0);
        Assert.Equal([Poe2Passives.Encode(Nowhere, D)], session.Passives);
        Assert.Equal("passive refused: node 100: no weapon set 3", Assert.Single(log));

        // The tree without the passive skills: the nodes and connections are checked, the choices cannot be.
        log.Clear();
        session = Choosing([], log, nodes: Poe2Passives.Empty);
        session.Handle(Allocate(Attribute, choice: Strength), 0);
        session.Handle(Allocate(Nowhere), 0);
        session.Handle(Allocate(OptionBeside), 0);
        Assert.Equal([Poe2Passives.Encode(Attribute, Strength)], session.Passives);
        Assert.Equal(["passive refused: node 9999: not in the tree", "passive refused: node 403: not connected"], log);

        // Passive skills from before their choices were written: the nodes are checked, the choices cannot be.
        log.Clear();
        session = Choosing([], log, nodes: new(new Dictionary<ushort, Poe2Passives.Node>
        {
            [Attribute] = new(Attribute, "attributes1", "Attribute", [], Attribute: true),
            [Years] = new(Years, "years", "Formative Years", []),
        }));
        session.Handle(Allocate(Attribute, choice: Strength), 0);
        session.Handle(Allocate(Years, choice: Blackguard), 0);
        session.Handle(Allocate(NoRow), 0);
        Assert.Equal([Poe2Passives.Encode(Attribute, Strength), Poe2Passives.Encode(Years, Blackguard)], session.Passives);
        Assert.Equal("passive refused: node 405: no passive skill", Assert.Single(log));
    }

    [Fact]
    public void The_ascendancy_choice_sets_the_class_byte_and_its_points()
    {
        var saved = new List<IReadOnlyCollection<int>>();
        var session = InWorld(2, ascendancy: true, flags: ["AscendancyPoints1"], saved: saved);

        var reply = session.Handle(new LoginWriter().U16(InstancePassivesPoe2.AscendancyChoiceId).U8(0).U8(3).ToArray(), 0);

        string tree = Convert.ToHexString(TreeOf(reply));
        // 0x3a: quest points 2, ascendancy points 2, weapon set 0, level 1, class 6 | 1 << 5.
        Assert.StartsWith("003A00" + "0002" + "0002" + "0000" + "01" + "26", tree);
        Assert.Equal(1, session.AscendancyClass);
        Assert.Contains(Poe2Passives.EncodeAscendancy(1), saved[^1]);

        session.Handle(Allocate(T), 0);
        Assert.Contains((int)T, session.Passives);
        Assert.Equal(1, session.AscendancyPointsLeft);
        Assert.Equal(2, session.PassivePointsLeft);   // no passive point spent
        // Another ascendancy's node is refused.
        session.Handle(Allocate(U), 0);
        Assert.DoesNotContain((int)U, session.Passives);
    }

    [Fact]
    public void Ascendancy_nodes_need_points_and_a_change_of_ascendancy_drops_them()
    {
        var session = InWorld(2, ascendancy: true);
        session.Handle(Chat("/ascendancy Titan"), 0);
        session.Handle(Allocate(T), 0);
        Assert.DoesNotContain((int)T, session.Passives);   // no ascendancy point

        session = InWorld(2, ascendancy: true, flags: ["AscendancyPoints1"]);
        session.Handle(Chat("/ascendancy titan"), 0);
        session.Handle(Allocate(T), 0);
        Assert.Contains((int)T, session.Passives);
        var reply = session.Handle(Chat("/ascendancy 2"), 0);
        Assert.Equal(2, session.AscendancyClass);
        Assert.DoesNotContain((int)T, session.Passives);
        Assert.Contains(reply, m => m[1] == InstanceShopPoe2.ChatLineId);
    }

    [Fact]
    public void A_disabled_or_foreign_ascendancy_is_refused()
    {
        var session = InWorld(2, ascendancy: true);
        session.Handle(new LoginWriter().U16(InstancePassivesPoe2.AscendancyChoiceId).U8(0).U8(7).ToArray(), 0);
        session.Handle(new LoginWriter().U16(InstancePassivesPoe2.AscendancyChoiceId).U8(0).U8(99).ToArray(), 0);
        Assert.Equal(0, session.AscendancyClass);
    }

    [Fact]
    public void A_saved_ascendancy_and_weapon_sets_come_back()
    {
        var session = InWorld(5, ascendancy: true, passives: [A, B, Poe2Passives.EncodeWeaponSet(B, 2), Poe2Passives.EncodeAscendancy(1)]);
        Assert.Equal(1, session.AscendancyClass);
        Assert.Equal(new Dictionary<ushort, byte> { [B] = 2 }, session.PassiveWeaponSets);
        Assert.Equal([A, B, Poe2Passives.EncodeWeaponSet(B, 2), Poe2Passives.EncodeAscendancy(1)], session.Passives);
    }

    [Fact]
    public void Saved_records_are_no_nodes_and_grant_no_stats()
    {
        int[] saved = [A, Poe2Passives.EncodeWeaponSet(B, 1), B, Poe2Passives.EncodeAscendancy(3), Poe2Passives.EncodeWeaponSet(C, 2)];
        var (nodes, sets, ascendancy) = Poe2Passives.Split(saved);
        Assert.Equal([A, B], nodes.Keys);
        Assert.Equal(new Dictionary<ushort, byte> { [B] = 1 }, sets);   // C is not allocated
        Assert.Equal(3, ascendancy);
        Assert.True(Poe2Passives.IsRecord(Poe2Passives.EncodeAscendancy(3)));
        Assert.False(Poe2Passives.IsRecord(A));
        // Set I in use: A's and B's stats; set II: A's only.
        Assert.Equal(2, Nodes.ModifiersOf(saved, 0).Count());
        Assert.Single(Nodes.ModifiersOf(saved, 1));
        Assert.Empty(Nodes.Modifiers([(1, B)]));
    }

    [Fact]
    public void The_other_trees_choose_and_confirm_are_read()
    {
        Assert.Equal(((ushort)0x1234, (ushort)0x66b9, false), InstancePassivesPoe2.ReadChoose(Convert.FromHexString("0046001234" + "66B9")));
        Assert.Equal(((ushort)0x1234, (ushort)0, true), InstancePassivesPoe2.ReadChoose(Convert.FromHexString("0361001234" + "0000")));
        Assert.Equal(((ushort)0x1234, false), InstancePassivesPoe2.ReadConfirm(Convert.FromHexString("0047001234")));
        Assert.Equal(((ushort)0x1234, true), InstancePassivesPoe2.ReadConfirm(Convert.FromHexString("0362001234")));
        Assert.Null(InstancePassivesPoe2.ReadChoose(Convert.FromHexString("0047001234")));
        Assert.Equal((byte)3, InstancePassivesPoe2.ReadAscendancyChoice(Convert.FromHexString("00410003")));
        Assert.Null(InstancePassivesPoe2.ReadAscendancyChoice(Convert.FromHexString("004100")));
        Assert.Equal(0x26, InstancePassivesPoe2.ClassByte(6, 1));
        Assert.Equal(7, new InstancePassivesPoe2.Allocate(1, 7, 0, 0).WeaponSet);

        var session = InWorld(1);
        Assert.Empty(session.Handle(Convert.FromHexString("0361001234" + "0000"), 0));
    }

    [Fact]
    public void The_passives_increased_damage_counts_by_the_skills_types()
    {
        var stats = new Dictionary<string, int>
        {
            ["damage_+%"] = 10, ["attack_damage_+%"] = 20, ["spell_damage_+%"] = 30, ["melee_damage_+%"] = 5,
            ["physical_damage_+%"] = 7, ["projectile_damage_+%"] = 11, ["area_damage_+%"] = 3, ["attack_area_damage_+%"] = 1,
        };
        Assert.Equal(10 + 20 + 7 + 5, InstanceSessionPoe2.PassiveDamageIncrease(stats, attack: true, spell: false, melee: true, projectile: false, area: false));
        Assert.Equal(10 + 30 + 11 + 3, InstanceSessionPoe2.PassiveDamageIncrease(stats, attack: false, spell: true, melee: false, projectile: true, area: true));
        Assert.Equal(10, InstanceSessionPoe2.PassiveDamageIncrease(stats, false, false, false, false, false));
    }

    [Fact]
    public void The_generated_tree_matches_the_client_data_when_present()
    {
        // The repository's data/ (gitignored: only a checkout with generated data runs this).
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "GameServer.slnx"))) dir = dir.Parent;
        string path = dir is null ? Poe2PassiveTree.DefaultPath : Path.Combine(dir.FullName, Poe2PassiveTree.DefaultPath);
        if (!File.Exists(path)) return;
        var tree = Poe2PassiveTree.Load(path);
        Assert.True(tree.Count > 5000);
        Assert.Contains((ushort)47175, tree.ClassRoots(WarriorRow));
        Assert.Equal(["Titan", "Warbringer", "Smith of Kitava"], tree.Ascendancies.Where(a => a.Character == WarriorRow).Select(a => a.Name));
        Assert.Equal(8, tree.AscendancyPoints(["AscendancyPoints1", "AscendancyPoints2", "AscendancyPoints3", "AscendancyPoints4"]));
        // Every ascendancy start sits beside its class's start.
        foreach (var start in Enumerable.Range(0, 65536).Select(i => tree.Find((ushort)i)).OfType<Poe2PassiveTree.Node>().Where(n => n.AscendancyStart))
            Assert.Contains(start.Adjacent, n => tree.Find(n) is { } r && r.Ascendancy is null);
    }
}
