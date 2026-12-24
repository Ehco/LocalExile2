using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>COMBAT-08: how far a roll goes with a longer base, after a recent roll or not, and while surrounded
/// (Agents/docs/poe2-dodge-roll-distance.md): the distance in the roll's skill record and the walk estimate's.</summary>
public class DodgeRollPoe2TestsDistance
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    const string Base = "dodge_roll_base_travel_distance", Recent = "dodge_roll_travel_distance_+_if_dodge_rolled_recently",
        NotRecent = "dodge_roll_travel_distance_+_if_not_dodge_rolled_recently", WhileSurrounded = "dodge_roll_travel_distance_+_while_surrounded",
        Fewer = "required_enemies_to_be_considered_surrounded_offset", Always = "always_is_surrounded";
    const ushort Node = 0x0f60, RingMod = 200;
    const uint Ring1 = 7;

    static readonly Poe2Items.ItemType Club = new("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace1",
        2040, "Wooden Club", 1886603766, 2, 3, 1, 52869, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Weapon", "Quality", "Sockets"],
        ItemClass: 12, Weapon: new(6, 10, 690, 13, 500), StartingClasses: [6], Attack: new(400, 400), Wieldable: 5, ClassName: "One Hand Mace");
    static readonly Poe2Items.ItemType Ring = new("Metadata/Items/Rings/FourRing1", 2583, "Iron Ring", 3693964635, 1, 1, 1, 36880, ["Base", "LocalStats", "Mods", "Sockets"]);

    // The warrior at (200, 200) with an allocated passive of these stats, still monsters at these cells, and a ring.
    static InstanceSessionPoe2 InWorld((string Id, int Value)[]? passive = null, (int X, int Y)[]? monsters = null, int? ring = null,
        int movement = 0, Func<int, int, bool>? walkable = null, SavedItem[]? items = null)
    {
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, ClassRow: Warrior.Index, Skills: Poe2StartingSkills.For(Warrior),
            Stats: movement == 0 ? null : [(Poe2CharacterStats.MovementVelocityPermyriad, movement * 100)]);
        var session = new InstanceSessionPoe2(player, walkable: walkable, random: new Random(1),
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Ring.Id] = Ring, [Club.Id] = Club },
            mods: new Poe2ModTable([new("RingTest", RingMod, "t", Poe2ModTable.Suffix, 1, 0, ["t"], [new(Base, 1, 10)], [("ring", 1), ("default", 0)])]),
            items: [.. ring is { } value ? new SavedItem[] { new(Ring1, 0, 0, Ring.Hash, 1, Rarity: 1, Mods: [new SavedMod(RingMod, [value])]) } : [], .. items ?? []],
            monsters: monsters?.Select(m => new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
                new MonsterObjectPoe2(m.X, m.Y, 50, MonsterObjectPoe2.BaseComponents))).ToList(),
            passiveNodes: passive is null ? null : new Poe2Passives(new Dictionary<ushort, Poe2Passives.Node>
                { [Node] = new(Node, "n", "n", [.. passive.Select((p, i) => (p.Id, 0x7000u + (uint)i, p.Value))]) }),
            passives: passive is null ? null : [Poe2Passives.Encode(Node, 0)]);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] RollAt(int x, int y) => Convert.FromHexString("01A5" + "00" + Poe2StartingSkills.DodgeRollId.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8"));

    static byte[] Record(int start, int travel) => InstanceGemsPoe2.ActorSkills(0x1000, [Poe2StartingSkills.For(Warrior).Single(s => s.Id == Poe2StartingSkills.DodgeRollId) with
        { Stats = [(InstanceSessionPoe2.DodgeRollBaseTravelDistanceStat, start), (InstanceSessionPoe2.DodgeRollTravelDistanceStat, travel)] }]);

    // Rolls east: the cells it goes, and what goes to the client before the roll's own action.
    static (int Cells, List<byte[]> Before) Roll(InstanceSessionPoe2 session, double now)
    {
        session.Tick(now);
        int from = session.Walk.Cell(now).X;
        var sent = session.Handle(RollAt(1, 0), now).ToList();
        Assert.Equal(InstanceSkillsPoe2.ActionStarted(0x1000, from, 200, from + 1, 200, Poe2StartingSkills.DodgeRollId, 0x0400), sent[^1]);
        Assert.Equal(200, session.RollEnd!.Value.Y);
        return (session.RollEnd!.Value.X - from, sent[..^1]);
    }

    [Theory]
    [InlineData(0.95)]
    [InlineData(3.9)]
    [InlineData(4.1)]
    [InlineData(60)]
    public void An_unmodified_roll_goes_46_cells_every_time_and_sends_its_record_never(double again)
    {
        var session = InWorld();
        Assert.Equal((46, 0), (Roll(session, 0).Cells, Roll(session, again).Before.Count));
        Assert.Equal(46, Roll(session, again + 1).Cells);
    }

    [Theory]
    [InlineData(0.95, 36)]
    [InlineData(3.99, 36)]
    [InlineData(4.0, 66)]
    [InlineData(60, 66)]
    public void A_repeat_inside_four_seconds_takes_the_recent_part_and_one_after_them_the_other(double again, int cells)
    {
        var session = InWorld([(NotRecent, 20), (Recent, -10)]);

        var first = Roll(session, 0);
        Assert.Equal(66, first.Cells);
        Assert.Equal([Record(46, 66)], first.Before);

        var second = Roll(session, again);
        Assert.Equal(cells, second.Cells);
        Assert.Equal(cells == 66 ? [] : [Record(46, 36)], second.Before);
    }

    [Fact]
    public void Each_roll_starts_the_four_seconds_again()
    {
        var session = InWorld([(NotRecent, 20)]);
        Assert.Equal([66, 46, 46, 66], new[] { 0, 3, 6, 10.0 }.Select(t => Roll(session, t).Cells));
    }

    [Fact]
    public void A_roll_that_is_refused_is_no_recent_roll()
    {
        var session = InWorld([(NotRecent, 20)]);
        Roll(session, 0);
        Assert.Empty(session.Handle(RollAt(1, 0), 0.5));                    // during the first
        Assert.Equal(66, Roll(session, 4.2).Cells);
    }

    [Fact]
    public void A_longer_base_goes_out_once_and_holds_until_it_comes_off()
    {
        var session = InWorld(ring: 5);

        var first = Roll(session, 0);
        Assert.Equal(51, first.Cells);
        Assert.Equal([Record(51, 51)], first.Before);
        Assert.Empty(Roll(session, 2).Before);

        uint id = session.Worn[Poe2Equipment.Ring1Row].Single().Id;
        Assert.NotEmpty(session.Handle(Convert.FromHexString("003900" + Ring1.ToString("X8") + id.ToString("X8") + "00000000FF0000"), 4));
        var bare = Roll(session, 5);
        Assert.Equal(46, bare.Cells);
        Assert.Equal([Record(46, 46)], bare.Before);
    }

    [Fact]
    public void Every_part_adds_up_before_the_movement_speed_which_counts_once()
    {
        (string, int)[] parts = [(Base, 4), (NotRecent, 10), (WhileSurrounded, 5), (Always, 1)];
        var session = InWorld(parts, movement: 10);

        var roll = Roll(session, 0);
        Assert.Equal((int)(65 * Math.Sqrt(1.1)), roll.Cells);               // 68
        Assert.Equal([Record(50, 65)], roll.Before);                        // the client adds the speed itself
    }

    [Fact]
    public void The_shortest_roll_is_ten_cells()
    {
        var roll = Roll(InWorld([(NotRecent, -40)]), 0);
        Assert.Equal(10, roll.Cells);
        Assert.Equal([Record(46, 6)], roll.Before);
    }

    static (int, int)[] Around(int count, int distance) => [.. new[] { (0, distance), (0, -distance), (-distance, 0), (distance, 0), (0, distance - 1), (0, 1 - distance) }
        .Take(count).Select(d => (200 + d.Item1, 200 + d.Item2))];

    [Theory]
    [InlineData(5, 20, 0, 51)]
    [InlineData(4, 20, 0, 46)]
    [InlineData(6, 20, 0, 51)]
    [InlineData(5, 27, 0, 51)]                                              // three metres are 27.6 cells
    [InlineData(4, 28, 0, 46)]
    [InlineData(5, 28, 0, 46)]                                              // one of the five, a cell nearer, is inside
    [InlineData(3, 20, -2, 51)]
    [InlineData(2, 20, -2, 46)]
    [InlineData(1, 20, -9, 51)]                                             // never none
    [InlineData(0, 20, -9, 46)]
    public void Five_enemies_within_three_metres_surround(int count, int distance, int offset, int cells) =>
        Assert.Equal(cells, Roll(InWorld([(WhileSurrounded, 5), (Fewer, offset)], Around(count, distance)), 0).Cells);

    [Fact]
    public void The_dead_do_not_surround_and_each_roll_looks_again()
    {
        var session = InWorld([(WhileSurrounded, 5)], Around(5, 20));
        session.DamageMonsterQuietly(2, 1000, 0).ToList();
        Assert.Equal(46, Roll(session, 0).Cells);

        session = InWorld([(WhileSurrounded, 5)], Around(5, 20));
        Assert.Equal(51, Roll(session, 0).Cells);
        Assert.Equal(46, Roll(session, 2).Cells);                           // 51 cells away from them
    }

    [Fact]
    public void A_wall_still_stops_the_longer_roll()
    {
        var session = InWorld([(NotRecent, 20)], walkable: (x, _) => x <= 250);
        Assert.Equal(50, Roll(session, 0).Cells);
        session.Tick(1);
        Assert.Equal((250, 200), session.Walk.Cell(1));
    }

    [Fact]
    public void A_turn_in_the_middle_spends_only_what_is_left_of_the_distance()
    {
        var session = InWorld([(NotRecent, 20)]);
        session.Handle(Move(1, 0), 0);
        session.Handle(RollAt(1, 0), 0);
        session.Handle(Convert.FromHexString("02E60000"), 0.1);             // the key let go: no sprint
        session.Tick(0.5);
        var middle = session.Walk.Cell(0.5);
        Assert.Equal((233, 200), middle);
        session.Handle(Move(1, 1), 0.5);
        var end = session.RollEnd!.Value;
        Assert.True(end.Y > 205);
        Assert.InRange(Math.Sqrt(Math.Pow(end.X - middle.X, 2) + Math.Pow(end.Y - middle.Y, 2)), 32, 34);
    }

    // C→S 0x63 in lockstep: a direction, no cell.
    static byte[] Move(int dx, int dy)
    {
        var w = new Protocol.Login.LoginWriter().U16(InstanceMovementPoe2.DirectionMoveId).U8(0);
        InstanceProtocol.CompactInt(w, dx); InstanceProtocol.CompactInt(w, dy);
        InstanceProtocol.CompactInt(w, 0); InstanceProtocol.CompactInt(w, 0);
        return w.U8(0).ToArray();
    }

    [Fact]
    public void Changing_the_weapon_keeps_the_rolls_record()
    {
        var session = InWorld([(Base, 4)], items: [new SavedItem(3, 0, 0, Club.Hash, 1)]);
        Roll(session, 0);
        var record = session.PlayerSkills.Single(s => s.Id == Poe2StartingSkills.DodgeRollId);
        Assert.Equal([50, 50], record.Stats!.Select(s => s.Value));

        Assert.NotEmpty(session.Handle([0x00, 0xfe, 0x00, 1], 2));          // the other weapon set, empty
        Assert.Equal(record, session.PlayerSkills.Single(s => s.Id == Poe2StartingSkills.DodgeRollId));
        Assert.Empty(Roll(session, 3).Before);
    }
}
