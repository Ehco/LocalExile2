using System.Buffers.Binary;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The add-buff message's trailing list (CLIENT-02): its count and its end against a reader with the client's
/// field order, for the buff of an active skill (Lunar Blessing, 3 u32s) and a debuff (Contagion, 8); a row goes out only
/// with as much as its client object needs, and a row nobody measured never does. Synthetic records, no capture.</summary>
public class BuffMessagesPoe2TestsLists
{
    const uint Player = InstanceSessionPoe2.DefaultPlayerId;
    static readonly Poe2Buffs.Buff Blessing = new("wolf_lunar_blessing", 2001, false, 7, 2, true, [], "LunarBlessingBuff", 3);
    static readonly Poe2Buffs.Buff Contagion = new("contagion", 499, false, 520, 0, false, [], "ContagionDebuff", 8);
    static readonly Poe2Buffs.Buff Chilled = new("chilled", 1, false, 3, 1, true, [], "Chill", 0);
    static readonly Poe2Buffs.Buff Shocked = new("shocked", 3, false, 4, 1, true, []);

    // buffs.json as the generator wrote it while buff-lists.json was empty: every list 0.
    const string Stale = """
        [
         {"id":"chilled","row":1,"visual":3,"values":1,"extra":true,"stats":[],"implementation":"Chill","list":0},
         {"id":"shocked","row":3,"visual":4,"values":1,"extra":true,"stats":[],"implementation":"","list":0},
         {"id":"contagion","row":499,"visual":520,"values":0,"extra":false,"stats":[],"implementation":"ContagionDebuff","list":0}
        ]
        """;

    static string Id(byte[] m) => Convert.ToHexString(m, 0, 2);

    static InstanceSessionPoe2 InWorld(Poe2Buffs buffs)
    {
        var s = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58)) { Buffs = buffs };
        s.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return s;
    }

    static Poe2Buffs Load(string json)
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, json);
            return Poe2Buffs.Load(path);
        }
        finally { File.Delete(path); }
    }

    // One 0x1eb from the reader's position on, in the client's field order; the row says what the message leaves out.
    static (ushort Row, List<uint> Values, List<uint> List) ReadAdd(ref LoginReader r, Func<ushort, Poe2Buffs.Buff> rowOf)
    {
        Assert.Equal(InstanceBuffsPoe2.AddBuffId, r.U16());
        r.U32(); r.U32(); r.U8(); r.U16();                          // the object header
        r.U16();                                                    // the instance
        ushort row = r.U16();
        r.U32(); r.U16();                                           // the source and its skill
        if (Poe2Build.Is100) r.U16();
        ushort flags = r.U16();
        Assert.Equal(0, flags & 1);                                 // the aura source block is never sent
        if ((flags & 0x02) != 0) r.U32();
        if ((flags & 0x80) != 0) r.U32();
        if ((flags & 0x04) != 0) r.U16();
        if ((flags & 0x08) != 0) { r.U16(); r.U32(); r.U8(); }
        if ((flags & 0x10) != 0) r.U16();
        if ((flags & 0x20) != 0) r.U8();
        var def = rowOf(row);
        if (def.Extra) r.U16();
        List<uint> values = [], list = [];
        for (int i = 0; i < def.Values; i++) values.Add(r.U32());
        uint count = r.U32();
        for (uint i = 0; i < count && !r.Short; i++) list.Add(r.U32());
        return (row, values, list);
    }

    static void ReadRemove(ref LoginReader r, ushort instance)
    {
        Assert.Equal(InstanceBuffsPoe2.RemoveBuffId, r.U16());
        r.U32(); r.U32(); r.U8(); r.U16();
        Assert.Equal(instance, r.U16());
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(3, false)]
    [InlineData(3, true)]
    [InlineData(8, true)]
    public void The_next_message_starts_right_after_the_counted_list(int length, bool everyField)
    {
        uint[] list = [.. Enumerable.Range(0, length).Select(i => 0x01EB01ECu + (uint)i)];   // looks like message ids
        var rows = new[] { Blessing, Contagion }.ToDictionary(b => (ushort)b.Row);
        byte[] first = everyField
            ? InstanceBuffsPoe2.AddBuff(Player, 7, (ushort)Blessing.Row, Player, 0, seconds: 8, stacks: 3, skillId: 0x114, visual: 9, rate: 2,
                values: [5, 6], extra: 0, data: list)
            : InstanceBuffsPoe2.AddBuff(Player, 7, (ushort)Blessing.Row, Player, values: [5, 6], extra: 0, data: list);
        byte[] second = InstanceBuffsPoe2.AddBuff(0x1001, 8, (ushort)Contagion.Row, Player, data: list);
        var r = new LoginReader([.. first, .. InstanceBuffsPoe2.RemoveBuff(Player, 7), .. second]);

        var read = ReadAdd(ref r, row => rows[row]);
        Assert.Equal(first.Length, r.Position);
        Assert.Equal((ushort)Blessing.Row, read.Row);
        Assert.Equal([5u, 6u], read.Values);
        Assert.Equal(list, read.List);
        ReadRemove(ref r, 7);
        var debuff = ReadAdd(ref r, row => rows[row]);
        Assert.Equal(((ushort)Contagion.Row, 0), (debuff.Row, debuff.Values.Count));
        Assert.Equal(list, debuff.List);
        Assert.False(r.Short);
        Assert.Equal(first.Length + InstanceBuffsPoe2.RemoveBuff(Player, 7).Length + second.Length, r.Position);
    }

    [Theory]
    [InlineData("wolf_lunar_blessing", 3)]
    [InlineData("contagion", 8)]
    public void A_buff_goes_out_with_the_length_its_object_needs_and_not_with_less(string id, int need)
    {
        var table = new Poe2Buffs([Blessing, Contagion, Chilled]);
        uint[] list = [.. Enumerable.Range(1, need).Select(i => (uint)i)];

        var s = InWorld(table);
        Assert.Empty(s.ApplyBuff(Player, id, 5, 0));
        Assert.Empty(s.ApplyBuff(Player, id, 5, 0, data: list[..^1]));
        Assert.Equal(2, s.BuffsWithheld);
        Assert.True(s.HasBuff(Player, id, 0));                        // the server still has it
        Assert.Empty(s.RemoveBuff(Player, id));                     // and the client gets no removal of what it never saw

        var add = Assert.Single(s.ApplyBuff(Player, id, 5, 1, data: list));
        var r = new LoginReader(add);
        Assert.Equal(list, ReadAdd(ref r, row => table.FindRow(row)!).List);
        Assert.Equal(add.Length, r.Position);
        Assert.Equal(2, s.BuffsWithheld);

        var later = new List<byte[]>();
        for (double t = 1.1; t < 8; t += 0.1) later.AddRange(s.Tick(t).Where(m => Id(m) is "01EB" or "01EC"));
        var end = new LoginReader(Assert.Single(later));
        ReadRemove(ref end, BinaryPrimitives.ReadUInt16BigEndian(add.AsSpan(13)));
        Assert.False(s.HasBuff(Player, id, 8));
    }

    [Fact]
    public void An_object_that_checks_the_length_gets_its_buff_with_an_empty_list()
    {
        var s = InWorld(new Poe2Buffs([Contagion, Chilled]));
        var add = Assert.Single(s.ApplyBuff(Player, "chilled", 2, 0, values: [-30]));
        var r = new LoginReader(add);
        Assert.Empty(ReadAdd(ref r, _ => Chilled).List);
        Assert.Equal(add.Length, r.Position);
        Assert.Equal(0, s.BuffsWithheld);
    }

    [Fact]
    public void A_table_without_a_single_need_was_not_measured()
    {
        var table = Load(Stale);
        Assert.Equal((null, null, (int?)0), (table.Find("contagion")!.List, table.Find("chilled")!.List, table.Find("shocked")!.List));
        Assert.Equal(2, table.Unmeasured);

        var s = InWorld(table);
        Assert.Empty(s.ApplyBuff(Player, "contagion", 5, 0));       // an empty list here stops the client
        Assert.Empty(s.ApplyBuff(Player, "contagion", 5, 0, data: new uint[8]));
        Assert.Empty(s.ApplyBuff(Player, "chilled", 5, 0));
        Assert.Equal("01EB", Id(Assert.Single(s.ApplyBuff(Player, "shocked", 5, 0))));   // no object: nothing reads the list
    }

    [Fact]
    public void A_measured_table_keeps_its_zeros_and_an_implementation_it_does_not_know_stays_unknown()
    {
        var table = Load(Stale.Replace("\"ContagionDebuff\",\"list\":0", "\"ContagionDebuff\",\"list\":8", StringComparison.Ordinal)
            .Replace("\n]", ",\n {\"id\":\"new\",\"row\":5000,\"implementation\":\"AddedByAnUpdate\",\"list\":null}\n]", StringComparison.Ordinal));
        Assert.Equal((8, 0, 0), (table.Find("contagion")!.List, table.Find("chilled")!.List, table.Find("shocked")!.List));
        Assert.Null(table.Find("new")!.List);
        Assert.Equal(1, table.Unmeasured);
        Assert.False(table.Find("new")!.Sendable(100));
        Assert.True(table.Find("chilled")!.Sendable());
        Assert.Equal((0, 0), (Poe2Buffs.Empty.Unmeasured, new Poe2Buffs([Contagion, Chilled]).Unmeasured));
    }
}
