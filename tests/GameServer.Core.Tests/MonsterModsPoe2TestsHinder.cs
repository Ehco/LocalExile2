using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>BOSS-08: a rare monster's Hinder aura (Agents/docs/poe2-hinder-aura.md): who can roll it, whom it reaches,
/// and what it does to the player's speed, the client's and the walk estimate's.</summary>
public class MonsterModsPoe2TestsHinder
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] East = Move(1), West = Move(-1);
    static readonly byte[] RollKeyUp = Convert.FromHexString("02E60000");
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    const string Zombie = "Metadata/Monsters/Zombies/CourtGuardZombieUnarmed";
    const string Potency = "base_slow_potency_+%", NoPotency = "slows_have_no_potency_on_you", NoPotencySprinting = "slows_have_no_potency_on_you_while_sprinting",
        Immune = "immune_to_hinder", CannotBe = "you_cannot_be_hindered", KeepsBase = "movement_speed_cannot_be_reduced_below_base";
    const uint Player = InstanceSessionPoe2.DefaultPlayerId, FirstMonster = 0x1001;
    const ushort Node = 0x0f60, Spare = 0x5c12, HinderRow = 498;

    static Poe2MonsterRarity.Mod Aura(string id, ushort hash, string buff, int radius, int level = 5, bool allies = false, (string, int, int)[]? stats = null) =>
        new(id, hash, "TBD", true, level, ["MonsterModSpecialAura"], stats ?? [], [("magic", 0), ("default", 1)], true)
        { AuraBuff = buff, AuraRadius = radius, AuraAllies = allies };

    static readonly Poe2MonsterRarity.Mod Hinder = Aura("MonsterHinderAura1", 6873, "generic_buff_aura", 36);
    static readonly Poe2MonsterRarity.Mod Temporal = Aura("MonsterTemporalAura1", 39398, "archnemesis_time_bubble", 32, stats: [("action_speed_-%_final_from_temporal_bubble", 25, 25)]);
    static readonly Poe2MonsterRarity.Mod NoRecovery = Aura("MonsterPreventRecoveryAura1", 41035, "monster_aura_executioner", 42, stats: [("cannot_recover_life_or_energy_shield_above_%", 50, 50)]);
    static readonly Poe2MonsterRarity.Mod FlaskDrain = Aura("MonsterFlaskRemovalAura1", 35909, "monster_flask_drain_aura", 36, stats: [("generate_x_charges_for_any_flask_per_minute", -3, -3)]);
    // The same shared buff on another mod: no Hinder.
    static readonly Poe2MonsterRarity.Mod Blinding = Aura("MonsterBlindingAura1", 0x1234, "generic_buff_aura", 35);

    static Poe2MonsterRarity.Table Table() => new(new Dictionary<MonsterRarity, IReadOnlyList<(string, int)>>(),
        [Hinder, Temporal, NoRecovery, FlaskDrain, Blinding], [], [], new Dictionary<string, IReadOnlyList<string>> { [Zombie] = ["undead"] });

    static readonly Poe2Buffs BuffTable = new([new Poe2Buffs.Buff("hinder", HinderRow, false, 538, 2, true, ["hinder_movement_speed_+%_final"])]);

    static Poe2Monster Rare(int x, int y, params Poe2MonsterRarity.Mod[] mods) => Poe2MonsterRarity.With(
        new Poe2Monster(Zombie, 1736, 2, new MonsterObjectPoe2(x, y, 1000, MonsterObjectPoe2.BaseComponents)),
        Poe2MonsterRarity.Create(Table(), MonsterRarity.Rare, [.. mods.Select(m => new ItemMod(ModSection.Explicit, m.Hash, [.. m.Stats.Select(s => s.Min)]))], []), visuals: false);

    // The warrior at (500, 500), its speed raised by this many percent, with an allocated passive of these stats.
    static InstanceSessionPoe2 InWorld(Poe2Monster[] monsters, int movement = 0, (string Id, int Value)[]? passive = null, bool visuals = true,
        double speed = DirectionWalk.DefaultSpeed, IReadOnlyList<ChestObjectPoe2>? chests = null, uint experience = 0)
    {
        var player = new PlayerObjectPoe2(GridX: 500, GridY: 500, Life: 100, ClassRow: Warrior.Index, Skills: Poe2StartingSkills.For(Warrior), Experience: experience,
            Stats: movement == 0 ? null : [(Poe2CharacterStats.MovementVelocityPermyriad, movement * 100)]);
        var session = new InstanceSessionPoe2(player, walkSpeed: speed * (100 + movement) / 100, monsters: [.. monsters], random: new Random(1), chests: chests,
            levelStarts: [0, 30, 100], questPassivePoints: 5,
            passiveNodes: new Poe2Passives(new Dictionary<ushort, Poe2Passives.Node>
            {
                [Node] = new(Node, "n", "n", [.. (passive ?? []).Select((p, i) => (p.Id, 0x7000u + (uint)i, p.Value))]),
                [Spare] = new(Spare, "s", "s", [("melee_damage_+%", 100, 10)]),
            }),
            passives: passive is null ? null : [Poe2Passives.Encode(Node, 0)])
        { Buffs = BuffTable, MonsterModVisuals = visuals };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    // What goes out for the player's speed: every one of its stat lists.
    static IEnumerable<byte[]> Speed(int permyriad, bool sprinting = false) => InstanceCombatPoe2.PlayerStatsUpdate(Player,
        [(InstanceSessionPoe2.IsSprintingStat, sprinting ? 1 : 0), (InstanceSessionPoe2.MoveSpeedFromSprintStat, sprinting ? 50 : 0),
            (Poe2CharacterStats.MovementVelocityPermyriad, permyriad)]);

    // The debuff, and its end. Each rare's glow has taken a buff number before it.
    static byte[] Debuff(int rares = 1, uint from = FirstMonster) => InstanceBuffsPoe2.AddBuff(Player, (ushort)(rares + 1), HinderRow, from, values: [-30, 1], extra: 0);
    static byte[] DebuffEnds(int rares = 1) => InstanceBuffsPoe2.RemoveBuff(Player, (ushort)(rares + 1));

    // C→S 0x63 in lockstep: a direction, no cell.
    static byte[] Move(int dx)
    {
        var w = new LoginWriter().U16(InstanceMovementPoe2.DirectionMoveId).U8(0);
        InstanceProtocol.CompactInt(w, dx); InstanceProtocol.CompactInt(w, 0);
        InstanceProtocol.CompactInt(w, 0); InstanceProtocol.CompactInt(w, 0);
        return w.U8(0).ToArray();
    }

    // C→S 0x1a5 with a target object at a cell.
    static byte[] UseOn(uint skill, uint target, int x, int y) =>
        Convert.FromHexString($"01A500{skill:X8}0400FF08{target:X8}{x:X8}{y:X8}");

    // The stat lists of the player among some messages (a dying monster is sent one too).
    static IEnumerable<byte[]> PlayerLists(IEnumerable<byte[]> sent)
    {
        string head = Convert.ToHexString(InstanceCombatPoe2.StatsUpdate(Player, []))[..12];
        return sent.Where(m => Convert.ToHexString(m).StartsWith(head));
    }

    static byte[] RollEast() => Convert.FromHexString("01A500" + Poe2StartingSkills.DodgeRollId.ToString("X8") + "0400FF00" + "00000001" + "00000000");

    static void Close(double expected, double actual) => Assert.Equal(expected, actual, 6);

    // ---- The affix ----

    [Fact]
    public void Hinder_is_the_only_enemy_aura_a_rare_can_roll_and_only_with_the_switch()
    {
        var seen = new HashSet<string>();
        for (int seed = 0; seed < 100; seed++)
        {
            seen.UnionWith(Poe2MonsterRarity.Roll(Table(), Zombie, 5, MonsterRarity.Rare, new Random(seed), count: 3, full: true).ModIds);
            Assert.Empty(Poe2MonsterRarity.Roll(Table(), Zombie, 5, MonsterRarity.Rare, new Random(seed), count: 3, full: false).ModIds);
            Assert.Empty(Poe2MonsterRarity.Roll(Table(), Zombie, 4, MonsterRarity.Rare, new Random(seed), count: 3, full: true).ModIds);
            Assert.Empty(Poe2MonsterRarity.Roll(Table(), Zombie, 5, MonsterRarity.Magic, new Random(seed), full: true).ModIds);
        }
        Assert.Equal([Hinder.Id], seen);
        foreach (var other in new[] { Temporal, NoRecovery, FlaskDrain, Blinding }) Assert.False(Poe2MonsterModEffects.Supported(other));
    }

    [Fact]
    public void Without_the_data_files_aura_it_has_the_templates_radius()
    {
        var old = Hinder with { AuraBuff = null, AuraRadius = 0, AuraAllies = true };
        Assert.Equal(new Poe2MonsterModEffects.Aura("generic_buff_aura", 36, false), Poe2MonsterModEffects.AuraOf(old));
        Assert.True(Poe2MonsterModEffects.Supported(old));
    }

    // ---- Whom it reaches ----

    [Theory]
    [InlineData(33, 0, true)]                                               // 36 units, 3.6 metres, are 33.1 cells
    [InlineData(34, 0, false)]
    [InlineData(0, -33, true)]
    [InlineData(23, 23, true)]                                              // 32.5: a circle, not a square
    [InlineData(24, 24, false)]                                             // 33.9
    public void It_reaches_3_6_metres(int dx, int dy, bool reached)
    {
        var session = InWorld([Rare(500 + dx, 500 + dy, Hinder)]);
        var sent = session.Tick(0.1);

        Assert.Equal(reached, session.Hindered);
        Assert.Equal(reached ? [Debuff(), .. Speed(-3000)] : [], sent);
        Close(DirectionWalk.DefaultSpeed * (reached ? 0.7 : 1), session.Walk.Speed);
        Assert.Empty(session.Tick(0.2));                                    // said once
    }

    [Fact]
    public void Another_aura_of_the_shared_buff_hinders_nobody()
    {
        var session = InWorld([Rare(505, 500, Blinding, Temporal)]);
        Assert.Empty(session.Tick(0.1));
        Assert.False(session.Hindered);
    }

    [Fact]
    public void The_debuff_names_the_monster_it_comes_from()
    {
        var session = InWorld([Rare(501, 500, Blinding), Rare(560, 500, Hinder), Rare(510, 500, Hinder)]);
        Assert.Equal([Debuff(3, FirstMonster + 2), .. Speed(-3000)], session.Tick(0.1));
    }

    [Fact]
    public void The_player_walks_at_seven_tenths_inside_and_at_its_own_speed_again_outside()
    {
        var session = InWorld([Rare(480, 500, Hinder)]);                    // its edge at 513.1
        session.Tick(0.01);
        session.Handle(East, 0.01);
        session.Tick(0.41);
        Assert.Equal((500 + (int)(0.5 + 0.4 * 25.9), 500), session.Walk.Cell(0.41));   // 510

        List<byte[]> sent = [];
        double left = 0;
        for (double t = 0.42; left == 0 && t < 2; t += 0.01)
            if (session.Tick(t) is { Count: > 0 } change) (sent, left) = ([.. change], t);
        Assert.Equal([DebuffEnds(), .. Speed(0)], sent);
        Assert.Equal((514, 500), session.Walk.Cell(left));
        Assert.Equal(DirectionWalk.DefaultSpeed, session.Walk.Speed);       // all of it, no rounding left behind
        Assert.InRange(session.Walk.Cell(left + 1).X, 550, 551);

        session.Handle(West, left + 1);
        for (double t = left + 1; t < left + 2.2; t += 0.01) session.Tick(t);   // back in after 1.03 s
        Assert.True(session.Hindered);
        Close(25.9, session.Walk.Speed);
    }

    [Fact]
    public void Two_bearers_hinder_no_more_than_one_and_the_last_to_die_ends_it()
    {
        var session = InWorld([Rare(510, 500, Hinder), Rare(490, 500, Hinder)]);
        Assert.Equal([Debuff(2), .. Speed(-3000)], session.Tick(0.1));

        session.DamageMonsterQuietly(0, 100000, 0.2).ToList();
        Assert.Empty(session.Tick(0.21));
        Assert.True(session.Hindered);
        Close(25.9, session.Walk.Speed);

        session.DamageMonsterQuietly(1, 100000, 0.3).ToList();
        Assert.Equal([DebuffEnds(2), .. Speed(0)], session.Tick(0.31));
        Assert.False(session.Hindered);
        Assert.Equal(DirectionWalk.DefaultSpeed, session.Walk.Speed);
    }

    [Fact]
    public void The_players_death_ends_it_and_it_is_back_with_the_player()
    {
        var session = InWorld([Rare(510, 500, Hinder)]);
        session.Tick(0.1);
        session.BossHitPlayer(0, _ => true, (1000, 1000), 0.2).ToList();
        Assert.Equal(0, session.PlayerLife);

        var sent = session.Tick(0.25);
        Assert.Contains(DebuffEnds(), sent);
        Assert.Contains(Speed(0).First(), sent);
        Assert.False(session.Hindered);

        session.Handle(Convert.FromHexString("006C0000"), 1);               // at the area's start, where the bearer still is
        session.Tick(1.1);
        Assert.True(session.Hindered);
    }

    [Fact]
    public void The_next_area_knows_nothing_of_it()
    {
        var exit = new AreaTransitionObjectPoe2(540, 500, 0x1234);
        var player = new PlayerObjectPoe2(GridX: 500, GridY: 500, Life: 100, ClassRow: Warrior.Index, Skills: Poe2StartingSkills.For(Warrior));
        var session = new InstanceSessionPoe2(player, exits: [exit], monsters: [Rare(530, 500, Hinder)]) { Buffs = BuffTable, MonsterModVisuals = true };
        var own = session.Handle(AreaGenerated, 0)[1];
        session.Tick(0.1);
        session.Handle(East, 0.1);
        for (double t = 0.2; session.LeavingTo is null && t < 5; t += 0.05) session.Tick(t);
        Assert.NotNull(session.LeavingTo);
        Assert.True(session.Hindered);                                      // it leaves hindered

        var next = new InstanceSessionPoe2(player, monsters: [Rare(700, 500, Hinder)]) { Buffs = BuffTable, MonsterModVisuals = true };
        Assert.Equal(own, next.Handle(AreaGenerated, 0)[1]);
        Assert.Empty(next.Tick(0.1));
        Assert.Equal(DirectionWalk.DefaultSpeed, next.Walk.Speed);
    }

    [Fact]
    public void With_the_visuals_off_the_speed_still_goes_out_but_no_debuff()
    {
        var session = InWorld([Rare(510, 500, Hinder)], visuals: false);
        Assert.Equal(Speed(-3000), session.Tick(0.1));
        session.DamageMonsterQuietly(0, 100000, 0.2).ToList();
        Assert.Equal(Speed(0), session.Tick(0.21));
    }

    // ---- What it does to the speed ----

    [Theory]
    [InlineData(10, -2300)]                                                 // 1.1 × 0.7
    [InlineData(15, -2000)]                                                 // 0.805: a whole percent, a half away from 0
    [InlineData(35, -600)]                                                  // 0.945: −5.5
    [InlineData(50, 500)]
    public void It_multiplies_the_players_own_increase(int movement, int permyriad)
    {
        var session = InWorld([Rare(510, 500, Hinder)], movement);
        Assert.Equal([Debuff(), .. Speed(permyriad)], session.Tick(0.1));
        Close(DirectionWalk.DefaultSpeed * (10000 + permyriad) / 10000, session.Walk.Speed);
    }

    public static TheoryData<string, int, int, bool, int> Stats => new()
    {
        { Potency, -50, 0, true, -1500 },
        { Potency, -8, 0, true, -2700 },                                    // 27.6 is cut to 27
        { Potency, -100, 0, true, 0 },
        { Potency, -130, 0, true, 0 },                                      // never a faster player
        { Potency, 20, 0, true, -3600 },
        { NoPotency, 1, 0, true, 0 },
        { NoPotencySprinting, 1, 0, true, -3000 },                          // it does not sprint
        { Immune, 1, 0, false, 0 },
        { CannotBe, 1, 0, false, 0 },
        { KeepsBase, 1, 0, true, 0 },
        { KeepsBase, 1, 20, true, 0 },                                      // 1.2 × 0.7 is 0.84
        { KeepsBase, 1, 50, true, 500 },
        { KeepsBase, 1, -10, true, -1000 },                                 // its own penalty stays
    };

    [Theory]
    [MemberData(nameof(Stats))]
    public void The_players_stats_can_weaken_or_prevent_it(string stat, int value, int movement, bool hindered, int permyriad)
    {
        var session = InWorld([Rare(510, 500, Hinder)], movement, [(stat, value)]);
        session.Tick(0.1);
        Assert.Equal(hindered, session.Hindered);
        Assert.Equal(hindered ? ["hinder"] : [], session.BuffsOn(Player));
        Close(DirectionWalk.DefaultSpeed * (10000 + permyriad) / 10000, session.Walk.Speed);
    }

    [Fact]
    public void A_sprint_adds_its_half_before_the_slow()
    {
        var session = InWorld([Rare(560, 500, Hinder)], movement: 10);      // from 527 on
        session.Handle(East, 0);
        session.Handle(RollEast(), 0);
        session.Tick(0.25);
        session.Tick(0.5);
        Assert.Equal((true, false), (session.Sprinting, session.Hindered));
        var sent = new List<byte[]>();
        for (double t = 0.55; !session.Hindered && t < 2; t += 0.01) sent = [.. session.Tick(t)];
        Assert.Equal([Debuff(), .. Speed(1200, sprinting: true)], sent);    // 1.6 × 0.7
        Close(DirectionWalk.DefaultSpeed * 1.12, session.Walk.Speed);

        Assert.Equal(Speed(-2300), session.Handle(Convert.FromHexString("01AD000000010300"), 0.8));
        Close(DirectionWalk.DefaultSpeed * 0.77, session.Walk.Speed);
    }

    [Fact]
    public void A_sprint_begun_while_hindered_is_slowed_from_its_start()
    {
        var session = InWorld([Rare(520, 500, Hinder)], passive: [(NoPotencySprinting, 1)]);
        session.Tick(0);
        session.Handle(East, 0);
        session.Handle(RollEast(), 0);
        session.Tick(0.4);
        Assert.Equal(Speed(500, sprinting: true), PlayerLists(session.Tick(0.5)));
        Assert.Equal(Speed(5000, sprinting: true), session.Tick(0.53));     // the stat that counts only in a sprint
        Close(DirectionWalk.DefaultSpeed * 1.5, session.Walk.Speed);
    }

    [Theory]
    [InlineData(false, 0, 38)]                                              // 46 × √0.7
    [InlineData(false, 10, 40)]                                             // 46 × √0.77
    [InlineData(true, 0, 47)]                                               // sprinting: 46 × √1.05
    public void A_roll_goes_as_far_as_the_speed_the_client_has(bool sprinting, int movement, int cells)
    {
        var session = InWorld([Rare(500, 510, Hinder), Rare(540, 510, Hinder)], movement);
        session.Tick(0);
        double at = 0;
        if (sprinting)
        {
            session.Handle(East, 0);
            session.Handle(RollEast(), 0);
            session.Tick(0.5);
            session.Tick(at = 0.53);
        }
        Assert.Equal((true, sprinting), (session.Hindered, session.Sprinting));
        int from = session.Walk.Cell(at).X;
        session.Handle(RollEast(), at);
        Assert.Equal(cells, session.RollEnd!.Value.X - from);
        session.Handle(RollKeyUp, at);
    }

    [Fact]
    public void The_walk_to_a_chest_takes_as_much_longer()
    {
        var chest = Poe2Chests.Of(new("Metadata/Chests/MossyChest11", ["Positioned", "BaseEvents", "Animated", "Chest", "Stats", "ObjectMagicProperties", "InteractionAction"],
            "m.ao", "Chest", 25, Drops: 0), 518, 500);
        double Opens(params Poe2Monster[] monsters)
        {
            var session = InWorld(monsters, chests: [chest], speed: 10);
            session.Tick(0);
            session.Handle(UseOn(0x2000C266, FirstMonster + (uint)monsters.Length, 518, 500), 0);
            for (double t = 0; t < 5; t += 0.01)
            {
                session.Tick(t);
                if (session.Chests[0].Opened) return t;
            }
            return double.NaN;
        }
        double own = Opens(), slow = Opens(Rare(510, 500, Hinder));
        Assert.InRange(slow / own, 1.41, 1.45);                             // ÷ 0.7
    }

    // ---- The other messages with the player's stats ----

    // The sheet a list was made from, with the slow in its speed.
    static IEnumerable<byte[]> Slowed(IReadOnlyList<(uint Key, int Value)> stats, int permyriad = -3000) =>
        InstanceCombatPoe2.PlayerStatsUpdate(Player, [.. stats, (Poe2CharacterStats.MovementVelocityPermyriad, permyriad)]);

    static readonly (string Id, uint Key, int Value) SparePoint = ("melee_damage_+%", 100, 10);

    [Fact]
    public void An_allocated_passive_does_not_take_the_slow_off_the_client()
    {
        byte[] allocate = new LoginWriter().U16(InstancePassivesPoe2.AllocateId).U8(0).U16(Spare).U8(0).U16(0).U8(0).ToArray();
        var sheet = Poe2CharacterStats.For(Warrior, 1, [SparePoint]).Stats;

        var free = InWorld([]).Handle(allocate, 0.2);
        Assert.Equal(InstanceCombatPoe2.PlayerStatsUpdate(Player, sheet), PlayerLists(free));

        var session = InWorld([Rare(510, 500, Hinder)]);
        session.Tick(0.1);
        Assert.Equal(Slowed(sheet), PlayerLists(session.Handle(allocate, 0.2)));

        session = InWorld([Rare(520, 500, Hinder)]);                        // the same in a sprint: 1.5 × 0.7
        session.Tick(0);
        session.Handle(East, 0);
        session.Handle(RollEast(), 0);
        session.Tick(0.5);
        Assert.Equal((true, true), (session.Sprinting, session.Hindered));
        Assert.Equal(Slowed(sheet, 500), PlayerLists(session.Handle(allocate, 0.55)));
    }

    [Fact]
    public void Nor_does_a_cosmetic_with_a_stat()
    {
        const uint wings = 0x44444444;
        var session = InWorld([Rare(510, 500, Hinder)]);
        session.SetUpShop(0, [wings], new Poe2Microtransactions([new("Wings", 12, wings, "")]), null);
        session.SetUpCosmetics([], null);
        session.CosmeticLooks = new([new(10, "Back Attachment", 7, 7, false)], [new(wings, 0x0d04, 0, [7], [(5001, 1)])]);
        session.Tick(0.1);
        byte[] pick = new LoginWriter().U16(InstanceShopPoe2.PickCosmeticId).U8(0).U8(10).U32(13).U8(0).ToArray();   // the shop's row + 1
        Assert.Equal(Slowed([(5001, 1)]), PlayerLists(session.Handle(pick, 0.2)));
    }

    [Fact]
    public void Nor_does_a_new_level()
    {
        var prey = new Poe2Monster(Zombie, 1736, 2, new MonsterObjectPoe2(502, 500, 1, MonsterObjectPoe2.BaseComponents),
            new Poe2Monsters.Variety(Zombie, 1736, [.. MonsterObjectPoe2.BaseComponents], ExperienceMultiplier: 150), new Poe2Monsters.LevelStats(2, 1, 0, 18, 0, 0, 0));
        var session = InWorld([Rare(510, 500, Hinder), prey], experience: 10);
        session.Tick(0.1);
        session.Handle(UseOn(0x102, FirstMonster + 1, 502, 500), 0.2);      // a punch
        session.Handle(InstanceCombatPoe2Tests.Release, 0.2);
        var kill = session.Tick(2);
        Assert.Equal(2, session.Level);
        Assert.Equal(Slowed(Poe2CharacterStats.For(Warrior, 2).Stats), PlayerLists(kill));
    }

    [Fact]
    public void Nor_does_a_change_of_equipment()
    {
        var ring = new Poe2Items.ItemType("Metadata/Items/Rings/FourRing1", 2583, "Iron Ring", 3693964635, 1, 1, 1, 36880, ["Base", "LocalStats", "Mods", "Sockets"]);
        const uint ring1 = 7;
        var player = new PlayerObjectPoe2(GridX: 500, GridY: 500, Life: 100, ClassRow: Warrior.Index, Skills: Poe2StartingSkills.For(Warrior));
        var session = new InstanceSessionPoe2(player, monsters: [Rare(510, 500, Hinder)], itemTypes: new Dictionary<string, Poe2Items.ItemType> { [ring.Id] = ring },
            mods: new Poe2ModTable([new("RingTest", 200, "t", Poe2ModTable.Suffix, 1, 0, ["t"], [new("base_maximum_life", 1, 10)], [("ring", 1), ("default", 0)])]),
            items: [new SavedItem(ring1, 0, 0, ring.Hash, 1, Rarity: 1, Mods: [new SavedMod(200, [10])])]);
        session.Handle(AreaGenerated, 0);
        session.Tick(0.1);
        uint id = session.Worn[Poe2Equipment.Ring1Row].Single().Id;

        var sent = session.Handle(Convert.FromHexString("003900" + ring1.ToString("X8") + id.ToString("X8") + "00000000FF0000"), 0.2);
        var lists = PlayerLists(sent).ToList();
        Assert.Equal(3, lists.Count);
        // The movement speed is the lists' last entry.
        byte[] tail = InstanceCombatPoe2.StatsUpdate(Player, [(Poe2CharacterStats.MovementVelocityPermyriad, -3000)]);
        Assert.All(lists, m => Assert.EndsWith(Convert.ToHexString(tail[15..]), Convert.ToHexString(m)));
    }
}
