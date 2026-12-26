using System.Buffers.Binary;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>
/// S→C 0x1eb / 0x1ec against the client's reader and the Buffs component (PORTING-POE2.md "Contagion crash", build
/// 26744644): the trailing implementation list (reader 0x141f7a960, read by the row's Implementation object built in
/// 0x141dc3180: ContagionDebuff's constructor 0x14166be30 indexes it at once), no 0x1eb for a row whose implementation
/// would read past what the server sends, and the add / remove bookkeeping: no removal without an add, none twice, none
/// for an object that left the world.
/// </summary>
public class BuffMessagesPoe2Tests
{
    const uint Player = InstanceSessionPoe2.DefaultPlayerId;

    // Contagion as buffs.json has it (row 499, Implementation ContagionDebuff, 8 u32s read: buff_impls.py), and chilled.
    static readonly Poe2Buffs.Buff ContagionRow = new("contagion", 499, false, 520, 0, false, ["base_chaos_damage_taken_per_minute"],
        "ContagionDebuff", 8);
    static readonly Poe2Buffs.Buff ChilledRow = new("chilled", 1, false, 3, 1, true, ["action_speed_+%_final_from_chill"], "Chill", 0);

    static readonly Poe2Gems.Gem Contagion = SpellsPoe2Tests.SpellGem("ContagionPlayer", ["Spell", "Area", "Duration", "DamageOverTime", "Chaos"], 1000,
        [new("ContagionPlayer", [], new() { ["base_skill_effect_duration"] = 5000, ["active_skill_base_area_of_effect_radius"] = 17 },
            new() { ["base_chaos_damage_to_deal_per_minute"] = 1170 })]);

    static string Id(byte[] m) => Convert.ToHexString(m, 0, 2);

    // A Contagion cast at two monsters of 10 life 36 and 52 cells east: the first dies of it and spreads it to the second.
    static (InstanceSessionPoe2 Session, List<byte[]> Sent) ContagionFight(bool visual, Poe2Buffs buffs)
    {
        var s = SpellsPoe2Tests.InWorld(Contagion, 10, (240, 200), (256, 200));
        s.Buffs = buffs;
        s.ContagionDebuffVisual = visual;
        var sent = new List<byte[]>(s.Handle(Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF00" + "00000024" + "00000000"), 0));
        sent.AddRange(s.Handle(InstanceCombatPoe2Tests.Release, 0));
        for (double t = 0.033; t <= 8; t += 0.033) sent.AddRange(s.Tick(t));
        return (s, sent);
    }

    // Every 0x1ec names an (object, instance) a 0x1eb added before and not removed since; returns the ones still on.
    static HashSet<(uint, ushort)> CheckBookkeeping(IEnumerable<byte[]> sent)
    {
        var on = new HashSet<(uint, ushort)>();
        foreach (var m in sent)
        {
            if (Id(m) is not ("01EB" or "01EC")) continue;
            var key = (BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)), BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(13)));
            if (Id(m) == "01EB") Assert.True(on.Add(key), $"0x1eb of a live instance {key}");
            else Assert.True(on.Remove(key), $"0x1ec without a 0x1eb {key}");
        }
        return on;
    }

    // What the debuff plays at the death: PoE2's own effect pack on 1.0.1, before it the MiscAnimated both games share.
    static (uint Hash, uint Pack) DeathArt => Poe2Build.Is101
        ? (InstanceSessionPoe2.InvisibleMiscAnimatedHash, InstanceSessionPoe2.ContagionDeathPack) : (InstanceSessionPoe2.ContagionSpreadHash, 0);

    [Fact]
    public void The_add_buff_layout_ends_with_the_counted_implementation_list()
    {
        var empty = InstanceBuffsPoe2.AddBuff(0x1040, 7, 499, Player, 0, seconds: 5, skillId: 0x114);
        // header (u32 id, u32 0, u8 0, u16 0), u16 instance, u16 row, u32 source, u16 source skill, u16 flags 0x000a,
        // f32 5.0, the skill block (u16 0, u32 skill id, u8 0), then the u32 count 0.
        Assert.Equal("01EB" + "00001040" + "00000000" + "00" + "0000" + "0007" + "01F3" + Player.ToString("X8") + "0000" + (Poe2Build.Is100 ? "0000" : "") + "000A"
            + "40A00000" + "0000" + "00000114" + "00" + "00000000", Convert.ToHexString(empty));

        var data = InstanceSessionPoe2.ContagionDebuffData(17, 1);
        var full = InstanceBuffsPoe2.AddBuff(0x1040, 7, 499, Player, 0, seconds: 5, skillId: 0x114, data: data);
        Assert.Equal(Convert.ToHexString(empty)[..^8] + "00000008" + "00000011" + "00000000" + "00000000" + "00000000" + "00000000"
            + DeathArt.Hash.ToString("X8") + "00000000" + DeathArt.Pack.ToString("X8"), Convert.ToHexString(full));
        Assert.Equal(empty.Length + 32, full.Length);
    }

    [Fact]
    public void Contagions_debuff_is_withheld_by_default_and_the_spread_still_works()
    {
        var (s, sent) = ContagionFight(false, new Poe2Buffs([ContagionRow]));

        Assert.DoesNotContain(sent, m => Id(m) is "01EB" or "01EC");   // no add with an empty list, so no removal either
        Assert.True(s.BuffsWithheld >= 2);                               // the cast's monster and the spread's
        Assert.Equal((0, 0), (s.MonsterLife(0), s.MonsterLife(1)));      // both died of it
    }

    [Fact]
    public void Contagions_debuff_carries_its_eight_values_when_switched_on()
    {
        var (s, sent) = ContagionFight(true, new Poe2Buffs([ContagionRow]));

        var adds = sent.Where(m => Id(m) == "01EB").ToList();
        Assert.Equal(2, adds.Select(m => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2))).Distinct().Count());
        foreach (var add in adds)
        {
            var tail = add.AsSpan(add.Length - 36);
            Assert.Equal(8u, BinaryPrimitives.ReadUInt32BigEndian(tail));
            Assert.Equal(17u, BinaryPrimitives.ReadUInt32BigEndian(tail[4..]));                       // [0] the radius
            Assert.Equal(DeathArt, (BinaryPrimitives.ReadUInt32BigEndian(tail[24..]), BinaryPrimitives.ReadUInt32BigEndian(tail[32..])));   // [5], [7]
        }
        Assert.Equal(0, s.BuffsWithheld);
        Assert.Empty(CheckBookkeeping(sent));                            // every add removed once, after it
    }

    [Fact]
    public void A_row_whose_list_need_is_unknown_is_not_sent()
    {
        // buffs.json from before the "list" field: Poe2Buffs.Load reads List as null.
        var (s, sent) = ContagionFight(true, new Poe2Buffs([ContagionRow with { List = null }]));
        Assert.DoesNotContain(sent, m => Id(m) is "01EB" or "01EC");
        Assert.True(s.BuffsWithheld > 0);
    }

    [Fact]
    public void Load_reads_the_implementation_and_the_list()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                [
                 {"id":"contagion","row":499,"invisible":false,"visual":520,"values":0,"extra":false,"stats":[],"implementation":"ContagionDebuff","list":8},
                 {"id":"old","row":3,"values":0,"extra":false,"stats":[]}
                ]
                """);
            var table = Poe2Buffs.Load(path);
            Assert.Equal(("ContagionDebuff", (int?)8), (table.Find("contagion")!.Implementation, table.Find("contagion")!.List));
            Assert.Null(table.Find("old")!.List);
            Assert.False(table.Find("contagion")!.Sendable());
            Assert.True(table.Find("contagion")!.Sendable(8));
            Assert.False(table.Find("old")!.Sendable());
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void A_refresh_removes_the_shown_instance_and_a_withheld_one_is_never_removed()
    {
        var s = SpellsPoe2Tests.InWorld(Contagion, 1000, (240, 200));
        s.Buffs = new Poe2Buffs([ContagionRow, ChilledRow]);
        uint m = s.MonsterId(0);

        var first = s.ApplyBuff(m, "chilled", 2, 0, values: [-30]).ToList();
        var again = s.ApplyBuff(m, "chilled", 2, 0.5, values: [-30]).ToList();
        Assert.Equal(["01EB"], first.Select(Id));
        Assert.Equal(["01EC", "01EB"], again.Select(Id));
        Assert.Equal(first[0].AsSpan(13, 2).ToArray(), again[0].AsSpan(13, 2).ToArray());   // the old instance goes

        Assert.Empty(s.ApplyBuff(m, "contagion", 2, 0));                 // withheld: no data
        Assert.Empty(s.RemoveBuff(m, "contagion"));                      // so nothing to remove
        var all = first.Concat(again).Concat(s.RemoveBuff(m, "chilled")).ToList();
        Assert.Empty(CheckBookkeeping(all));
        Assert.Empty(s.BuffInstancesShown);
    }
}

/// <summary>A corpse a raise takes away (0x2fa) loses its buffs without a message: the client dropped them with it.</summary>
public class BuffsOfRemovedObjectsPoe2Tests
{
    [Fact]
    public void A_corpse_taken_by_unearth_gets_no_buff_removal()
    {
        var session = MinionsPoe2Tests.InWorld();
        session.Buffs = new Poe2Buffs([new Poe2Buffs.Buff("chilled", 1, false, 3, 1, true, [], "Chill", 0)]);
        uint corpse = session.MonsterId(0);
        Assert.Equal("01EB", Convert.ToHexString(session.ApplyBuff(corpse, "chilled", 3, 0, values: [-30]).Single(), 0, 2));

        var sent = new List<byte[]>(session.Handle(MinionsPoe2Tests.CastEast, 0));
        for (double t = 0.1; t <= 4; t += 0.1) sent.AddRange(session.Tick(t));

        Assert.Contains(sent, m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(corpse)));
        Assert.DoesNotContain(sent, m => Convert.ToHexString(m, 0, 2) == "01EC");
        Assert.Empty(session.BuffsOn(corpse));
    }
}
