using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Tests;

/// <summary>The PoE2 client's instance opening and the first S→C messages (PORTING-POE2.md, waves 7–8).</summary>
public class InstanceOpeningPoe2Tests
{
    // The first bytes the PoE2 Steam client (0.5.5e) sent to 127.0.0.1:6112 after login 0x14 with ticket 1, 2026-11-03.
    private static readonly byte[] RealOpening = Convert.FromHexString("000F00000001000E12BEA056029C953E6AE9B7C87F0000010000000004");
    // Replay the same synthetic ticket with the two 1.0 message IDs.
    private static readonly byte[] Opening100 = Convert.FromHexString("001400000001001312BEA056029C953E6AE9B7C87F0000010000000004");
    private static byte[] SelectedOpening => Poe2Build.Is100 ? Opening100 : RealOpening;

    [Fact]
    public void Opening_for_the_selected_build_parses_as_ticket_then_hello()
    {
        var o = InstanceOpeningPoe2.TryRead(SelectedOpening)!;
        Assert.Equal(1u, o.Ticket);
        Assert.Equal("12BEA056029C953E", Convert.ToHexString(o.Digest));
        Assert.Equal(0x6AE9B7C8u, o.Time); // 3 s after the login server's 0x1b time, 1793701829
        Assert.Equal((0x7F000001u, 0u), (o.Address, o.U32_28));
        Assert.Equal(4, o.Flag);
        Assert.Equal((false, false, false, false), (o.Bit4, o.Bit5, o.Bit6, o.Bit7));
    }

    [Fact]
    public void Last_byte_packs_the_flag_in_the_low_nibble_and_four_bools_above()
    {
        byte[] wire = [.. SelectedOpening];
        wire[^1] = 0xa7;
        var o = InstanceOpeningPoe2.TryRead(wire)!;
        Assert.Equal(7, o.Flag);
        Assert.Equal((false, true, false, true), (o.Bit4, o.Bit5, o.Bit6, o.Bit7));
    }

    [Fact]
    public void Opening_needs_all_29_bytes_and_the_selected_ticket_id()
    {
        Assert.Equal(29, InstanceOpeningPoe2.Length);
        Assert.Null(InstanceOpeningPoe2.TryRead(SelectedOpening.AsSpan(0, 28)));
        Assert.Throws<InvalidDataException>(() => InstanceOpeningPoe2.TryRead(Poe2Build.Is100 ? RealOpening : Opening100));
        byte[] bad = [.. SelectedOpening];
        bad[1] = 0x0e;
        Assert.Throws<InvalidDataException>(() => InstanceOpeningPoe2.TryRead(bad));
    }

    [Fact]
    public void Poe1_parser_does_not_accept_the_poe2_opening()
    {
        Assert.Null(InstanceProtocol.TryReadOpening(RealOpening));
    }

    [Fact]
    public void Area_instance_moved_to_0x1e_and_follows_the_poe2_writer()
    {
        // Writer 0x14211cb00: id, u8 +0x10, u32 id, u16 area, wstr, u32 seed, u8 +0x2a, u8 +0x2c, u8 +0x2b, u8 +0x30,
        // bytes[3] flags +0x2d, u8 level +0x28, u8 +0x29, u8 +0x34, u32 +0x24, vec16<u32> +0x70, vec16<u8> +0x88,
        // u8 list +0x58, vec16<u16> +0xe8, u8 list +0x100, vec16<u16> +0x118 (flag-gated parts off).
        byte[] wire = new AreaInstancePoe2(InstanceId: 0x01020304, AreaHash: 0x3f70, Seed: 7, Level: 2, Text: "a", B10: 9, U24: 0x11223344).Encode();
        Assert.Equal("001E" + "09" + "01020304" + "3F70" + "000161" + "00000007" + "03" + "00" + "02" + "23" + "000000" + "02" + "00" + "3C"
            + "11223344" + "0000" + "0000" + "00" + "0000" + "00" + "0000", Convert.ToHexString(wire));
        // The scene the area is entered in is +0x29, the byte after the level.
        Assert.Equal("001E00" + "00000001" + "6A61" + "0000" + "00000007" + "03000223" + "000000" + "00" + "0D" + "3C" + "00000000" + "00000000000000000000",
            Convert.ToHexString(new AreaInstancePoe2(InstanceId: 1, AreaHash: 0x6a61, Seed: 7, Level: 0, MiniQuestState: 13).Encode()));
    }

    [Fact]
    public void Area_instance_defaults_encode_the_Clearfell_opening_fields()
    {
        byte[] wire = new AreaInstancePoe2(InstanceId: 1, AreaHash: 0x3f70, Seed: 7, Level: 0).Encode();
        Assert.Equal("001E00" + "00000001" + "3F70" + "0000" + "00000007" + "03000223" +
            "000000" + "00" + "00" + "3C" + "00000000" + "00000000000000000000", Convert.ToHexString(wire));
    }

    [Fact]
    public void Start_encryption_carries_one_byte_on_poe2()
    {
        // Live 2026-11-03: after a bare 00 11 the client took our first encrypted byte as a 0x11 field and decrypted from
        // the second ("Unable to deserialise packet with pid 6628/40109. Last PID was 17" both match that offset exactly).
        Assert.Equal(Poe2Build.Is100 ? new byte[] { 0, 0x16, 0 } : [0, 0x11, 0], InstanceProtocolPoe2.StartEncryption());
    }
}
