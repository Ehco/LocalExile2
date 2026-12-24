using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Tests;

/// <summary>PoE2 skills: the skill list, the skill bar, skill use and its echo (PORTING-POE2.md, wave 21).</summary>
public class InstanceSkillsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    // Live 2026-11-04: Space (the dodge roll, a cell relative to the player) and a left click with Punch on monster 0x1006.
    static readonly byte[] DodgeUse = Convert.FromHexString("01A500000001030400FF0000000007FFFFFFE8");
    static readonly byte[] PunchUse = Convert.FromHexString("01A500000001020400FF0800001006000004860000052E");

    static InstanceSessionPoe2 InWorld()
    {
        var skills = Poe2StartingSkills.For(Accounts.Poe2Classes.Of(Accounts.CharacterClass.Warrior));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Skills: skills));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    [Fact]
    public void Skill_list_entries_are_64_bytes_with_the_slot_mask_after_the_id()
    {
        byte[] list = InstanceProtocolPoe2.SkillList([(0x102, 0b101)], merge: true);

        Assert.Equal(69, list.Length);
        Assert.Equal("0066000101" + "00000102" + "00" + "0500000000", Convert.ToHexString(list, 0, 15));
        Assert.All(list[15..], b => Assert.Equal(0, b));
    }

    [Fact]
    public void Dodge_roll_use_is_19_bytes_relative_to_the_player()
    {
        var use = InstanceSkillsPoe2.ReadUseSkill(DodgeUse, out int length);

        Assert.Equal(19, length);
        Assert.Equal(new UseSkillPoe2(0x103, 0x0400, 0xff, 0, null, 7, -24), use);
    }

    [Fact]
    public void Targeted_use_is_23_bytes_with_the_target_and_its_absolute_cell()
    {
        var use = InstanceSkillsPoe2.ReadUseSkill(PunchUse, out int length);

        Assert.Equal(23, length);
        Assert.Equal(new UseSkillPoe2(0x102, 0x0400, 0xff, InstanceSkillsPoe2.TargetOption, 0x1006, 1158, 1326), use);
        Assert.Null(InstanceSkillsPoe2.ReadUseSkill(PunchUse.AsSpan(0, 19), out length));
        Assert.Equal(0, length);
    }

    [Fact]
    public void Action_started_names_the_target_and_is_not_predicted()
    {
        byte[] started = InstanceSkillsPoe2.ActionStarted(0x1000, 200, 200, 1158, 1326, 0x102, 0x0400, 0x1006);

        Assert.Equal("01C8" + "00001000" + "00000000" + "00" + "0000" + "0480" + "00001006" + "80C880C88486852E"
            + "00000102" + "FFFF" + "00", Convert.ToHexString(started));
        Assert.Equal("0400", Convert.ToHexString(InstanceSkillsPoe2.ActionStarted(1, 0, 0, 0, 0, 0x103, 0x0480), 13, 2));
    }

    [Fact]
    public void Binding_a_slot_answers_a_merge_with_the_slot_mask_and_rebinding_clears_the_old_skill()
    {
        var session = InWorld();

        var bound = session.Handle(Convert.FromHexString("005C000000000102"), 1);
        var moved = session.Handle(Convert.FromHexString("005C000000000103"), 2);

        ulong otherSlots = Poe2Build.Is101 ? GamepadSkillBarPoe2Tests.PunchSlots : 0;
        Assert.Equal(Poe2Build.Is101
            ? InstanceProtocolPoe2.SkillList([(0x20002909, 0), (0x102, otherSlots | 1)], merge: true)
            : InstanceProtocolPoe2.SkillList([(0x102, 1)], merge: true), bound.Single());
        Assert.Equal(InstanceProtocolPoe2.SkillList([(0x102, otherSlots), (0x103, 1)], merge: true), moved.Single());
        Assert.Empty(session.Handle(Convert.FromHexString("005C000500000999"), 3));
    }

    [Fact]
    public void Targeted_use_of_a_granted_skill_is_echoed_from_the_player_and_others_are_not()
    {
        var session = InWorld();

        var sent = session.Handle(PunchUse, 1);

        Assert.Equal(InstanceSkillsPoe2.ActionStarted(0x1000, 200, 200, 1158, 1326, 0x102, 0x0400, 0x1006), sent.Single());
        // The dodge roll (no target, a cell relative to the player) gets its own 0x1c8 (InstanceSessionPoe2.Dodge.cs).
        Assert.Equal(InstanceSkillsPoe2.ActionStarted(0x1000, 200, 200, 207, 176, 0x103, 0x0400), session.Handle(DodgeUse, 1).Single());
        Assert.Empty(session.Handle(Convert.FromHexString("01A500000009990400FF0800001006000004860000052E"), 1));
    }

    [Fact]
    public void A_punch_at_the_ground_is_echoed_toward_its_cell()
    {
        var session = InWorld();

        // As live: Punch at (+9, -38) from the player, no target.
        var sent = session.Handle(Convert.FromHexString("01A500000001020400FF0000000009FFFFFFDA"), 1);

        Assert.Equal(InstanceSkillsPoe2.ActionStarted(0x1000, 200, 200, 209, 162, 0x102, 0x0400), sent.Single());
    }

    [Fact]
    public void Split_frames_both_lengths_of_skill_use()
    {
        var messages = InstanceSessionPoe2.Split([.. DodgeUse, .. PunchUse, .. PunchUse[..10]], out int rest);

        Assert.Equal([DodgeUse, PunchUse], messages);
        Assert.Equal(42, rest);
    }

    [Fact]
    public void Dodge_roll_record_has_its_rows_and_its_travel_distance()
    {
        var w = new BlobWriter();
        ActorSkillsPoe2.WriteRecord(w, Poe2StartingSkills.For(Accounts.Poe2Classes.Of(Accounts.CharacterClass.Warrior))[1]);
        // dodge_roll_base_travel_distance (0x457d) and dodge_roll_travel_distance (0x57fa), 46 cells: without them the
        // client's roll does not move (0x141b9abc4).
        string stats = Convert.ToHexString(new BlobWriter().Stats(
            Poe2Build.Is101 ? [(0x444c, 46), (0x5700, 46)] : Poe2Build.Is100 ? [(0x444b, 46), (0x56ff, 46)] : [(0x457d, 46), (0x57fa, 46)]).ToArray());

        Assert.Equal("03010000" + "00" + "00" + (Poe2Build.Is100 ? "AB0300000001040000" : "830300000089030000") + "00" + "00" + new string('0', 24) + "00"
            + stats + "00", Convert.ToHexString(w.ToArray()));
    }

    [Fact]
    public void Weapon_records_are_the_header_a_flag_and_three_hand_pairs_with_empty_names()
    {
        // S→C 0x324 (reader 0x141f6b3a0): object header, u8, then 3 × (u8 main type, u8 off type, wstr).
        string none = Poe2Build.Is100 ? "7D" : "77";
        Assert.Equal("0324" + "00001000" + "00000000" + "00" + "0000" + "00" + $"0D{none}00000D{none}0000{none}{none}0000",
            Convert.ToHexString(InstanceSkillsPoe2.WeaponRecords(0x1000, 13)));
        Assert.Equal((byte)1, InstanceSkillsPoe2.WeaponRecords(0x1000, 13, flag: true)[13]);
    }

    [Fact]
    public void Active_two_hand_sword_sets_the_flag_and_names_both_current_and_set_one_in_1_0()
    {
        byte[] packet = InstanceSkillsPoe2.WeaponRecords(0x1000, 16);
        // The 1.0 client needs both the flag and the stance name to animate sword skills.
        Assert.Equal(Poe2Build.Is100 ? (byte)1 : (byte)0, packet[13]);
        string sword = Poe2Build.Is100 ? "107D000C" + Convert.ToHexString("TwoHandSword"u8) : "10770000";
        Assert.Equal(sword + sword + (Poe2Build.Is100 ? "7D7D0000" : "77770000"), Convert.ToHexString(packet.AsSpan(14)));
    }

    [Fact]
    public void Inactive_two_hand_sword_only_names_its_own_set_and_leaves_the_flag_clear()
    {
        byte none = InstanceSkillsPoe2.NoWeaponType;
        byte[] packet = InstanceSkillsPoe2.WeaponRecords(0x1000, (13, none), (13, none), (16, none));
        Assert.Equal((byte)0, packet[13]);
        string expected = Poe2Build.Is100
            ? "0D7D00000D7D0000107D000C" + Convert.ToHexString("TwoHandSword"u8)
            : "0D7700000D77000010770000";
        Assert.Equal(expected, Convert.ToHexString(packet.AsSpan(14)));
    }
}
