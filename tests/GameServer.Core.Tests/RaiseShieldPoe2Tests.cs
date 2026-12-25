using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Raise Shield (PORTING-POE2.md): a shield grants it, it is one held animation, and it blocks the hits that come
/// from the front.</summary>
public class RaiseShieldPoe2Tests
{
    const uint Grant = Poe2StartingSkills.OffHandGrantedSkillId, OffHand = Poe2Equipment.Offhand1Row + 1;
    const string Zombie = "Metadata/Monsters/Test/Zombie";
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    static readonly string[] Types = ["Channel", "ShieldSkill", "UsableWhileMoving", "Attack", "Hit", "Area", "Physical", "Melee", "ActiveBlock"];

    static readonly Poe2Items.ItemType Shield = new("Metadata/Items/Armours/Shields/FourShieldStr1", 2492, "Splintered Tower Shield", 3183614851,
        2, 4, 1, 42481, ["Base", "Mods", "Armour", "Sockets"], ItemClass: 26, Stance: 9, Wieldable: 12, ClassName: "TowerShield",
        Implicits: [new("ShieldImplicitDisplayRaiseShield1", 50721, [])], Block: 1);
    static readonly Poe2Items.ItemType Focus = Shield with { Id = "Metadata/Items/Armours/Focii/FourFocus1", Hash = 77, ClassName = "Focus", Implicits = null, Block = null };

    // gems.json, build 1.0.1.
    static readonly Poe2Gems Gems = new([new("Metadata/Items/Gem/SkillGemShieldBlock", 4045, "Raise Shield", 3564806899, 420, 421, 4,
        Poe2Gems.SkillKind, 1, 0, 0, 0, new(373, "ShieldBlockPlayer", 475738795, "shield_block", "Raise Shield", CastMs: 1000, Types: Types,
            Sets: [new("ShieldBlockPlayer", ["can_perform_skill_while_moving", "active_skill_does_not_decay_heavy_stun_during_action"],
                new Dictionary<string, int> { ["base_minimum_channel_time_ms"] = 250, ["active_skill_heavy_stun_decay_after_action_delay_ms"] = 2000,
                    ["movement_speed_+%_final_while_performing_action"] = -50, ["movement_speed_acceleration_+%_per_second_while_performing_action"] = 160,
                    ["movement_speed_while_performing_action_locked_duration_%"] = 50, ["active_skill_override_turn_duration_ms"] = 100 })]),
        [new(1, 12552, [15958], new(0, 0, [new(-2000, 0)]))], SkillTypes: Types, Weapons: [12, 28, 29, 27])], []);

    // A block roll never comes up: the shield's own chance is 1 % and every roll is 99.
    sealed class NoBlock : Random { public override int Next(int max) => max - 1; }

    static InstanceSessionPoe2 World(Poe2Items.ItemType? offHand, int zombieX = 205, IEnumerable<int>? slots = null, int damage = 3)
    {
        var sheet = Poe2CharacterStats.For(Warrior, 1);
        var variety = new Poe2Monsters.Variety(Zombie, 1736, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 1000,
            MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var zombie = new Poe2Monster(Zombie, 1736, 2, new MonsterObjectPoe2(zombieX, 200, 20, MonsterObjectPoe2.BaseComponents), variety,
            new Poe2Monsters.LevelStats(2, 20, 10, 10, Accuracy: 0, Evasion: 0, Armour: 0), new(damage, damage, 1000, 7, 21391, 26777));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(200, 200, (uint)sheet.MaximumLife, ClassRow: Warrior.Index, Stats: sheet.Stats,
                Skills: Poe2StartingSkills.For(Warrior)), monsters: [zombie], random: new Random(1), gemTable: Gems, skillSlots: slots,
            itemTypes: new[] { Shield, Focus }.ToDictionary(t => t.Id), items: offHand is null ? [] : [new(OffHand, 0, 0, offHand.Hash, 1)])
        { CombatRules = true, CombatRandom = new NoBlock() };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
        session.Tick(0);
        return session;
    }

    static byte[] Use(int x, int y) => new LoginWriter().U16(0x1a5).U8(0).U32(Grant).U16(0x0400).U8(0xff).U8(0).U32((uint)x).U32((uint)y).ToArray();
    static readonly byte[] Release = [0x01, 0xac, 0x00];
    static IEnumerable<ushort> Ids(IEnumerable<byte[]> sent) => sent.Select(m => BinaryPrimitives.ReadUInt16BigEndian(m));
    static byte[] PickUp(uint inventory, uint item) => Convert.FromHexString("003900" + inventory.ToString("X8") + item.ToString("X8") + "00000000FF0000");
    static byte[] Place(uint inventory) => Convert.FromHexString("003800" + inventory.ToString("X8") + "000000000000000000FF0000");

    [Fact]
    public void A_shield_grants_Raise_Shield_and_a_focus_does_not()
    {
        var skill = Assert.Single(World(Shield).PlayerSkills, s => s.Id == Grant);
        Assert.Equal((12552u, 15958u), (skill.EffectsPerLevelRow, skill.StatSetsPerLevelRow));
        Assert.Equal(Poe2StartingSkills.WeaponSetOneSource, skill.Source);      // unarmed too: the shield is in the hand record
        Assert.DoesNotContain(World(Focus).PlayerSkills, s => s.Id == Grant);
        Assert.DoesNotContain(World(null).PlayerSkills, s => s.Id == Grant);
    }

    [Fact]
    public void Taking_the_shield_off_and_on_removes_and_adds_the_skill()
    {
        var s = World(Shield);
        s.Handle(PickUp(OffHand, s.Worn[Poe2Equipment.Offhand1Row].Single().Id), 1);
        Assert.DoesNotContain(s.PlayerSkills, k => k.Id == Grant);
        var on = s.Handle(Place(OffHand), 1);
        Assert.Contains(s.PlayerSkills, k => k.Id == Grant);
        // The skill list that goes with it holds the skill, so the client can put it on the bar.
        var list = Assert.Single(on, m => m[0] == 0 && m[1] == 0x66);
        Assert.Contains(Grant.ToString("X8"), Convert.ToHexString(list));
    }

    [Fact]
    public void Its_place_on_the_skill_bar_is_kept_for_the_next_area()
    {
        int saved = 4 << 24 | (int)Grant;
        var enter = World(Shield, slots: [saved]).EnterWorld().Single(m => m.Length > 2 && m[0] == 0 && m[1] == 0x66);
        int at = Convert.ToHexString(enter).IndexOf(Grant.ToString("X8"), StringComparison.Ordinal);
        Assert.True(at > 0);
        Assert.Contains("1", Convert.ToHexString(enter)[(at + 8)..(at + 18)]);   // the mask of slot 4
    }

    [Fact]
    public void Held_it_is_one_action_that_ends_when_the_button_is_let_go()
    {
        var s = World(Shield, zombieX: 260);
        Assert.Single(Ids(s.Handle(Use(20, 0), 1)), id => id == InstanceSkillsPoe2.ActionStartedId);
        var held = new List<byte[]>();
        for (double t = 1; t < 3; t += 0.033) held.AddRange(s.Tick(t));
        Assert.DoesNotContain(held, m => BinaryPrimitives.ReadUInt16BigEndian(m) is InstanceSkillsPoe2.ActionStartedId or InstanceSkillsPoe2.FinishChannelId);
        Assert.True(s.ShieldRaised(3));
        Assert.Contains(InstanceSkillsPoe2.FinishChannelId, Ids(s.Handle(Release, 3)));
        Assert.False(s.ShieldRaised(3));
    }

    [Fact]
    public void A_tap_plays_the_minimum_channel_time()
    {
        var s = World(Shield, zombieX: 260);
        s.Handle(Use(20, 0), 1);
        Assert.DoesNotContain(InstanceSkillsPoe2.FinishChannelId, Ids(s.Handle(Release, 1.05)));
        Assert.True(s.ShieldRaised(1.1));
        Assert.DoesNotContain(InstanceSkillsPoe2.FinishChannelId, Ids(s.Tick(1.2)));
        Assert.Contains(InstanceSkillsPoe2.FinishChannelId, Ids(s.Tick(1.26)));
        Assert.False(s.ShieldRaised(1.26));
    }

    [Theory]
    [InlineData(20, false)]    // facing the zombie: every hit is blocked
    [InlineData(-20, true)]    // facing away: they land
    public void Raised_it_blocks_the_hits_from_the_front(int aim, bool hurt)
    {
        var s = World(Shield);
        int life = s.PlayerLife;
        s.Handle(Use(aim, 0), 0.01);
        for (double t = 0.033; t < 4; t += 0.033) s.Tick(t);
        Assert.NotEqual(InstanceSessionPoe2.DefenceOutcome.None, s.LastDefence);   // it did swing
        Assert.Equal(hurt, s.PlayerLife < life);

        // Lowered, the zombie's hits land again.
        s.Handle(Release, 4);
        life = s.PlayerLife;
        for (double t = 4.3; t < 8; t += 0.033) s.Tick(t);
        Assert.True(s.PlayerLife < life);
    }

    // ---- Turning, walking and the gem tab (client 1.0.1, read statically) ----

    const uint Player = 0x42;
    static bool Checked => Poe2Build.Is101;   // the record's stats, the orientation message and the nested gem are read on 1.0.1 only

    static byte[] ReAim(int x, int y) => new LoginWriter().U16(0x1a8).U8(0).U32((uint)x).U32((uint)y).U32(Grant).ToArray();
    static byte[] ReAimAt(uint monster) => new LoginWriter().U16(0x1aa).U8(0).U32(monster).U32(Grant).ToArray();
    static byte[] Move(int dx, int dy)
    {
        var w = new LoginWriter().U16(0x63).U8(0);
        foreach (int v in new[] { dx, dy, 0, 0 }) InstanceProtocol.CompactInt(w, v);
        return w.U8(0).ToArray();
    }

    // The orientations sent for the player: the angle in degrees and the lock.
    static (int Angle, bool Locked)[] Facings(IEnumerable<byte[]> sent, uint player) =>
        [.. sent.Where(m => m.Length == 18 && BinaryPrimitives.ReadUInt16BigEndian(m) == InstanceMovementPoe2.OrientationId
                && BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) == player)
            .Select(m => ((int)Math.Round(BinaryPrimitives.ReadSingleBigEndian(m.AsSpan(13)) * 180 / Math.PI), m[17] == 1))];

    static List<byte[]> Run(InstanceSessionPoe2 s, double from, double to)
    {
        var sent = new List<byte[]>();
        for (double t = from; t < to; t += 0.033) sent.AddRange(s.Tick(t));
        return sent;
    }

    static double Travel((int X, int Y) from, (int X, int Y) to) => Math.Sqrt(Math.Pow(to.X - from.X, 2) + Math.Pow(to.Y - from.Y, 2));

    [Fact]
    public void The_orientation_message_is_the_header_a_big_endian_angle_and_the_lock()
    {
        Assert.Equal("01DF" + "00000042" + "00000000" + "00" + "0000" + "3FC90FDB" + "01",
            Convert.ToHexString(InstanceMovementPoe2.Orientation(Player, 5, 0, locked: true)));          // east: π/2
        Assert.Equal((0f, 0), Read(0, -3));
        Assert.Equal(((float)Math.PI, 0), Read(0, 3));
        Assert.Equal(((float)(1.5 * Math.PI), 0), Read(-3, 0));
        Assert.Equal(((float)(1.75 * Math.PI), 0), Read(-3, -3));                                        // never negative
        Assert.Equal(0x1f4, Poe2WireIds.Client101.ToWire(InstanceMovementPoe2.OrientationId));

        static (float, int) Read(int dx, int dy)
        {
            var m = InstanceMovementPoe2.Orientation(Player, dx, dy, locked: false);
            return (BinaryPrimitives.ReadSingleBigEndian(m.AsSpan(13)), m[17]);
        }
    }

    [Fact]
    public void Its_record_tells_the_client_that_it_walks_with_it_at_half_speed()
    {
        if (!Checked) return;
        var stats = Assert.Single(World(Shield).PlayerSkills, s => s.Id == Grant).RecordStats!;
        Assert.Contains((0x4616u, 1), stats);         // can_perform_skill_while_moving
        Assert.Contains((0x460fu, -50), stats);       // movement_speed_+%_final_while_performing_action
        Assert.Contains((0x4651u, 160), stats);       // its acceleration per second
        Assert.Contains((0x45a9u, 100), stats);       // the turn's duration
        Assert.DoesNotContain(stats, e => e.Key == 0x4d0d);
        Assert.Equal(stats.Count, stats.Select(e => e.Key).Distinct().Count());
    }

    [Fact]
    public void The_player_turns_with_the_cursor_while_it_is_held()
    {
        if (!Checked) return;
        var s = World(Shield, zombieX: 260);
        var up = s.Handle(Use(20, 0), 1);
        Assert.Equal([(90, true)], Facings(up, s.PlayerId));
        Assert.True(up.ToList().FindIndex(m => m[0] == 0x01 && m[1] == 0xc8) < up.Count - 1);            // after the action
        Assert.Empty(Facings(Run(s, 1.01, 1.5), s.PlayerId));                                            // nothing while it is still

        // The client ignores an orientation while it is locked: unlocked first, then locked again.
        Assert.Equal([(180, false), (180, true)], Facings(s.Handle(ReAim(0, 20), 1.5), s.PlayerId));
        Assert.Empty(Facings(s.Handle(ReAim(0, 30), 1.6), s.PlayerId));                                  // further off, the same way
        // Onto the zombie, east.
        Assert.Equal([(90, false), (90, true)], Facings(s.Handle(ReAimAt(s.MonsterId(0)), 1.7), s.PlayerId));
        Assert.Equal([(90, false)], Facings(s.Handle(Release, 3), s.PlayerId));
        Assert.Empty(Facings(Run(s, 3.01, 4), s.PlayerId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_side_it_blocks_turns_with_the_cursor(bool towards)
    {
        var s = World(Shield);
        s.Handle(Use(towards ? -20 : 20, 0), 0.01);
        s.Handle(ReAim(towards ? 20 : -20, 0), 0.05);
        int life = s.PlayerLife;
        Run(s, 0.06, 4);
        Assert.NotEqual(InstanceSessionPoe2.DefenceOutcome.None, s.LastDefence);
        Assert.Equal(towards, s.PlayerLife == life);
    }

    [Fact]
    public void Walking_with_it_up_is_at_half_speed_and_keeps_it_up_and_facing_the_cursor()
    {
        if (!Checked) return;
        var s = World(Shield, zombieX: 1000);
        s.Handle(Move(0, 100), 1);
        Run(s, 1.01, 2);
        double full = Travel((200, 200), s.Walk.Cell(2));

        s.Handle(Use(20, 0), 2);
        var start = s.Walk.Cell(2);
        var walking = s.Handle(Move(0, 100), 2.5);                                                       // a new direction message does not end it
        Assert.Contains(walking, m => m[0] == 0x00 && m[1] == 0x64);
        var sent = Run(s, 2.51, 4);
        Assert.True(s.ShieldRaised(4));
        Assert.DoesNotContain(InstanceSkillsPoe2.FinishChannelId, Ids(sent));
        Assert.Empty(Facings(sent, s.PlayerId));                                                         // still locked to the cursor
        Assert.InRange(Travel(start, s.Walk.Cell(4)) / 2, full * 0.5 - 1, full * 0.5 + 1);

        // Let go: the speed is back within a third of a second.
        s.Handle(Release, 4);
        Run(s, 4.01, 4.4);
        start = s.Walk.Cell(4.4);
        Run(s, 4.41, 5.4);
        Assert.InRange(Travel(start, s.Walk.Cell(5.4)), full - 1.5, full + 1.5);
    }

    [Fact]
    public void A_tap_and_a_step_right_after_it_still_lowers_it()
    {
        if (!Checked) return;
        var s = World(Shield, zombieX: 1000);
        s.Handle(Use(20, 0), 1);
        s.Handle(Release, 1.05);
        Assert.Empty(Facings(s.Handle(Move(0, 100), 1.1), s.PlayerId));
        Assert.True(s.ShieldRaised(1.2));
        var sent = Run(s, 1.2, 1.5);
        Assert.Contains(InstanceSkillsPoe2.FinishChannelId, Ids(sent));
        Assert.Equal([(90, false)], Facings(sent, s.PlayerId));
        Assert.False(s.ShieldRaised(1.5));
    }

    [Fact]
    public void A_dodge_roll_ends_it_and_the_unlock_comes_before_the_roll()
    {
        if (!Checked) return;
        var s = World(Shield, zombieX: 1000);
        s.Handle(Use(20, 0), 1);
        Run(s, 1.01, 2);
        s.Handle(Release, 2);
        s.Handle(Use(20, 0), 2.5);
        Run(s, 2.51, 3);
        var roll = s.Handle(new LoginWriter().U16(0x1a5).U8(0).U32(Poe2StartingSkills.DodgeRollId).U16(0x0400).U8(0xff).U8(0)
            .U32(0).U32(20).ToArray(), 3).ToList();
        int unlock = roll.FindIndex(m => m[0] == 0x01 && m[1] == 0xdf), action = roll.FindIndex(m => m[0] == 0x01 && m[1] == 0xc8);
        Assert.True(unlock >= 0 && action > unlock, $"{unlock} {action}");
        Assert.Equal([(90, false)], Facings(roll, s.PlayerId));
        Assert.False(s.ShieldRaised(3.01));
    }

    [Fact]
    public void Another_skill_ends_it()
    {
        if (!Checked) return;
        var s = World(Shield, zombieX: 1000);
        s.Handle(Use(20, 0), 1);
        Run(s, 1.01, 2);
        var sent = s.Handle(new LoginWriter().U16(0x1a5).U8(0).U32(Poe2StartingSkills.PunchId).U16(0x0400).U8(0xff).U8(0)
            .U32(0).U32(2).ToArray(), 2).Concat(Run(s, 2.01, 2.5)).ToList();
        int unlock = sent.FindIndex(m => m[0] == 0x01 && m[1] == 0xdf), action = sent.FindIndex(m => m[0] == 0x01 && m[1] == 0xc8);
        Assert.True(unlock >= 0 && action > unlock, $"{unlock} {action}");
        Assert.False(s.ShieldRaised(2.5));
    }

    [Fact]
    public void Taking_the_shield_off_ends_it()
    {
        if (!Checked) return;
        var s = World(Shield, zombieX: 1000);
        s.Handle(Move(0, 100), 1);
        s.Handle(Use(20, 0), 1);
        Run(s, 1.01, 2);
        var sent = s.Handle(PickUp(OffHand, s.Worn[Poe2Equipment.Offhand1Row].Single().Id), 2);
        Assert.Equal([(90, false)], Facings(sent, s.PlayerId));
        Assert.Contains(InstanceSkillsPoe2.FinishChannelId, Ids(sent));
        var after = Run(s, 2.01, 2.4);
        Assert.Empty(Facings(after, s.PlayerId));
        Assert.DoesNotContain((ushort)InstanceSkillsPoe2.ActionStartedId, Ids(after));                   // the button still held starts nothing
        var start = s.Walk.Cell(2.4);
        Assert.InRange(Travel(start, s.Walk.Cell(3.4)), 34, 40);                                       // full speed
    }

    [Fact]
    public void A_stun_unlocks_the_player_and_the_held_button_raises_it_again_afterwards()
    {
        if (!Checked) return;
        var s = World(Shield, damage: 15);
        s.StunMessages = true;
        s.Handle(Use(-20, 0), 0.01);                                                                    // facing away: the hit lands
        double t = 0.033;
        for (; t < 3 && !s.PlayerStunned(t); t += 0.033)
        {
            var sent = s.Tick(t);
            if (!s.PlayerStunned(t)) continue;
            Assert.Equal([(270, false)], Facings(sent, s.PlayerId));
            Assert.False(s.ShieldRaised(t));
        }
        Assert.True(s.PlayerStunned(t));
        var again = new List<(int, bool)>();
        for (t += 0.033; t < 6 && !s.ShieldRaised(t); t += 0.033) again.AddRange(Facings(s.Tick(t), s.PlayerId));
        Assert.True(s.PlayerLife > 0);
        Assert.Equal([(270, true)], again);
    }

    [Fact]
    public void Death_unlocks_the_player()
    {
        if (!Checked) return;
        var s = World(Shield, damage: 5000);
        s.Handle(Use(-20, 0), 0.01);
        var sent = Run(s, 0.033, 3);
        Assert.True(s.PlayerLife <= 0);
        Assert.Equal([(270, false)], Facings(sent, s.PlayerId));
        Assert.False(s.ShieldRaised(3));
    }

    // The client's skill panel makes a worn item's rows from the skill gems nested in the item's Mods component.
    [Fact]
    public void A_shield_goes_out_with_a_nested_Raise_Shield_gem_and_nothing_of_it_is_kept_in_the_item()
    {
        if (!Checked) return;
        var worn = World(Shield).Worn[Poe2Equipment.Offhand1Row].Single().Item;
        Assert.Null(worn.InherentSkill);
        // u32 type (little-endian), u16 flags, then Base (u16 art, u8, u8, u16, u8), SkillGem (i32 experience, u32, u32, u8, u8, u16),
        // Quality, Sockets.
        string gem = Convert.ToHexString(new Item(3564806899, ["Base", "SkillGem", "Quality", "Sockets"], 44893).Payload());
        string wire = Convert.ToHexString(worn.Payload());
        Assert.Contains("01" + gem + "00", wire);                                                       // one nested item, then the empty second list
        string plain = Convert.ToHexString((worn with { Mods = [] }).Payload());
        Assert.DoesNotContain(gem, plain);
        Assert.DoesNotContain(gem, Convert.ToHexString((worn with { Mods = [new ItemMod(ModSection.Explicit, 50721, [])] }).Payload()));
        Assert.DoesNotContain(gem, Convert.ToHexString((worn with { Identified = false }).Payload()));
    }
}
