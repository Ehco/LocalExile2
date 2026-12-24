using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Tests;

/// <summary>Wave 93's protocol audit on Steam build 26744644: the ids and layouts it checked against the client's
/// builders and readers (the reader's reads in order, from the factories 0x142180510 and 0x142197070).</summary>
public class ProtocolAuditPoe2Tests
{
    static IReadOnlyList<string> SplitWire(string hex, out int rest) =>
        [.. InstanceSessionPoe2.Split(Convert.FromHexString(hex), out rest, Poe2WireIds.Client055f).Select(Convert.ToHexString)];

    // ---- C→S: the Genesis Tree's requests ----

    [Fact]
    public void The_genesis_trees_allocate_and_refund_are_wire_0x364_and_0x365()
    {
        // 0x1409a5390 sends wire 0x364 with 0x46's class (u8 route, u16, u16) and wire 0x365 with 0x47's (u8 route, u16).
        var ids = Poe2WireIds.Client055f;
        Assert.Equal(0x364, ids.ToWire(InstancePassivesPoe2.GenesisAllocateId));
        Assert.Equal(0x365, ids.ToWire(InstancePassivesPoe2.GenesisRefundId));
        Assert.Equal(7, InstancePassivesPoe2.OtherAllocateLength);
        Assert.Equal(5, InstancePassivesPoe2.OtherRefundLength);
    }

    [Fact]
    public void An_allocate_then_a_refund_then_a_heartbeat_split_at_their_own_lengths()
    {
        var messages = SplitWire("036400" + "3455" + "66B9" + "036500" + "3455" + "001C00ABA73B2B", out int rest);

        Assert.Equal(["0361003455" + "66B9", "0362003455", "001C00ABA73B2B"], messages);
        Assert.Equal(19, rest);
    }

    [Fact]
    public void Wire_0x363_has_no_client_builder_and_is_not_framed()
    {
        // Before wave 93 code 0x360 (wire 0x363) was framed as the 7-byte allocate; the client never sends it.
        Assert.Empty(SplitWire("036300345566B9", out int rest));
        Assert.Equal(0, rest);
    }

    // ---- S→C layouts checked against the readers ----

    [Fact]
    public void Mana_is_the_life_components_pool_1()
    {
        // Handler 0x141d9c120: pool 0 → +0x1a8, 1 → +0x200, 2 → +0x240, 3 → +0x298, 4 → +0x2e0, 5 → +0x330. The constructor
        // 0x141d93aa0 gives +0x1a8, +0x200 and +0x240 the stats 0x584, 0x585, 0x586: life_, mana_ and
        // energy_shield_recovery_per_minute.
        Assert.Equal(0, InstanceCombatPoe2.LifePool);
        Assert.Equal(1, InstanceCombatPoe2.ManaPool);
        Assert.Equal(2, InstanceCombatPoe2.EnergyShieldPool);
        Assert.Equal(0xF1, InstanceCombatPoe2.LifeUpdate(1, 5, InstanceCombatPoe2.ManaPool)[13]);
    }

    [Fact]
    public void The_weapon_records_are_a_flag_then_three_hand_pairs_with_a_wide_string()
    {
        // Wire 0x327, reader 0x141f79f90: header, u8, then 3 × (u8 main, u8 off, wstr at 0x141d08540: u16 count).
        byte[] m = InstanceSkillsPoe2.WeaponRecords(0x1000, (37, 0x77), (37, 0x77), (0x77, 0x77));

        Assert.Equal(13 + 1 + 3 * 4, m.Length);
        Assert.Equal("00" + "25770000" + "25770000" + "77770000", Convert.ToHexString(m, 13, m.Length - 13));
    }

    [Fact]
    public void A_stats_update_is_a_list_byte_a_compact_count_and_compact_pairs()
    {
        // 0x1d3, reader 0x141f7ca50: header, u8 list, compact count (0x1408746f0), per stat compact key, compact signed
        // value (0x141d09160: the 14-bit form's sign is bit 0x20 of its first byte).
        byte[] m = InstanceCombatPoe2.StatsUpdate(0x1000, [(0x2733, -5), (3, 300)], 0x40);

        Assert.Equal("40" + "02" + "A733" + "7B" + "03" + "812C", Convert.ToHexString(m, 13, m.Length - 13));
    }

    [Fact]
    public void A_move_to_is_four_u32_then_three_bytes()
    {
        // 0x1e0, reader 0x141f7c130: header, 4 × u32, 3 × u8.
        Assert.Equal(13 + 16 + 3, InstanceMovementPoe2.MoveTo(0x1000, 10, 20, 0.5f).Length);
        // 0x1dd, reader 0x141f7bdb0: header, 4 × u32.
        Assert.Equal(13 + 16, InstanceMovementPoe2.Teleport(0x1000, 10, 20).Length);
    }

    [Fact]
    public void An_actor_animation_is_a_u32_then_a_u16()
    {
        // 0x1fc, reader 0x141f796c0: header, u32, u16.
        Assert.Equal(Poe2Build.Is100 ? 20 : 19, StunPoe2.ActorAnimation(0x1000, 0.4f, StunPoe2.TakeHitAnimation).Length);
    }

    [Fact]
    public void A_buff_with_a_duration_and_a_rate_reads_them_in_the_readers_order()
    {
        // 0x1eb, reader 0x141f7a960: after the u16 flags, bit 0's block, bit 1's f32, bit 7's f32, bit 2's u16, bit 3's
        // u16 u32 u8, bit 4's u16; a u32 count closes it.
        byte[] m = InstanceBuffsPoe2.AddBuff(0x1000, 7, 9, seconds: 2f, rate: 1f, stacks: 3);
        string tail = Convert.ToHexString(m, 13, m.Length - 13);

        Assert.Equal("0007" + "0009" + "00000000" + "0000" + (Poe2Build.Is100 ? "0000" : "") + "0086" + "40000000" + "3F800000" + "0003" + "00000000", tail);
    }

    [Fact]
    public void The_guild_member_removal_is_a_route_byte_and_a_wide_string()
    {
        // 0x16b, the "u8, wstr" class 0x1434fb5a8 (reader 0x141f46870 → 0x141d08540).
        byte[] m = InstanceGuildPoe2.MemberRemoved("AB");
        Assert.Equal("016B000002", Convert.ToHexString(m, 0, 5));
        // The characters themselves are LoginWriter.WStr's (the 0x168 member list uses the same, seen live).
        Assert.Equal(m.Length, new GameServer.Core.Protocol.Login.LoginWriter().U16(InstanceGuildPoe2.MemberRemovedId).U8(0).WStr("AB").ToArray().Length);
    }
}
