using System.Buffers.Binary;
using System.Text;
using GameServer.Data.Terrain.Generation;

namespace GameServer.Data.Tests;

/// <summary>The campaign past Act 1 read from the game's tables (PORTING-POE2.md wave 90, Poe2Campaign): made-up
/// WorldAreas, CaravanStops and QuestFlags rows at the offsets the client reads.</summary>
public class Poe2CampaignTests
{
    /// <summary>Writes a .datc64: the row count, the fixed rows, the 0xbb marker, then the strings and lists, whose
    /// offsets count from the marker.</summary>
    internal sealed class Dat(int rowSize)
    {
        readonly List<byte[]> _rows = [];
        readonly List<byte> _var = [0xbb, 0xbb, 0xbb, 0xbb, 0xbb, 0xbb, 0xbb, 0xbb];

        public byte[] Row()
        {
            var row = new byte[rowSize];
            _rows.Add(row);
            return row;
        }

        public void String(byte[] row, int at, string s)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(row.AsSpan(at), (ulong)_var.Count);
            _var.AddRange(Encoding.Unicode.GetBytes(s + "\0\0"));
        }

        /// <summary>A list of <paramref name="size"/>-byte entries: each the row index, padded with zeros.</summary>
        public void List(byte[] row, int at, int size, params int[] indexes)
        {
            BinaryPrimitives.WriteUInt64LittleEndian(row.AsSpan(at), (ulong)indexes.Length);
            BinaryPrimitives.WriteUInt64LittleEndian(row.AsSpan(at + 8), (ulong)_var.Count);
            foreach (int i in indexes)
            {
                var entry = new byte[size];
                BinaryPrimitives.WriteUInt64LittleEndian(entry, (ulong)i);
                _var.AddRange(entry);
            }
        }

        public static void Ref(byte[] row, int at, int? index) =>
            BinaryPrimitives.WriteUInt64LittleEndian(row.AsSpan(at), index is int i ? (ulong)i : 0xfefefefefefefefe);

        public byte[] ToArray()
        {
            var data = new List<byte>(BitConverter.GetBytes(_rows.Count));
            foreach (var r in _rows) data.AddRange(r);
            data.AddRange(_var);
            return [.. data];
        }
    }

    // Rows: 0 G1_town, 1 G2_1, 2 G2_town, 3 G2_2, 4 G2_WorldMap, 5 G3_1 (no topologies), 6 P1_Town, 7 G4_town.
    internal static byte[] WorldAreas()
    {
        var dat = new Dat(0x130);
        void Area(string id, int act, bool town, int level, ushort hash, int topologies, params int[] connections)
        {
            var r = dat.Row();
            dat.String(r, 0, id);
            dat.String(r, 8, id + " name");
            BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(0x10), act);
            r[0x14] = (byte)(town ? 1 : 0);
            r[0x15] = 1;
            dat.List(r, 0x16, 8, connections);
            BinaryPrimitives.WriteInt32LittleEndian(r.AsSpan(0x26), level);
            BinaryPrimitives.WriteUInt16LittleEndian(r.AsSpan(0x2a), hash);
            dat.List(r, 0x60, 16, [.. Enumerable.Range(0, topologies)]);
        }
        Area("G1_town", 1, true, 15, 0x3f70, 1, 1);
        Area("G2_1", 2, false, 16, 0xf9cf, 1, 0, 2, 2);
        Area("G2_town", 2, true, 22, 0x6a61, 1, 1, 3, 1, 3);
        Area("G2_2", 2, false, 17, 0x9539, 1, 2, 5, 2);
        Area("G2_WorldMap", 2, false, 1, 0x1111, 1);
        Area("G3_1", 3, false, 30, 0x7aec, 0, 3);
        Area("P1_Town", 6, true, 45, 0x1644, 1);
        Area("G4_town", 4, true, 42, 0xd423, 1, 2);
        return dat.ToArray();
    }

    // Stop 0 by G2_1; stop 1 by G2_2, reaching G3_1 too and needing quest flag row 1.
    internal static byte[] CaravanStops()
    {
        var dat = new Dat(0xa8);
        var a = dat.Row();
        Dat.Ref(a, 0, 1);
        Dat.Ref(a, 0x28, null);
        dat.List(a, 0x68, 16);
        var b = dat.Row();
        Dat.Ref(b, 0, 3);
        Dat.Ref(b, 0x28, 1);
        dat.List(b, 0x68, 16, 5);
        return dat.ToArray();
    }

    internal static byte[] QuestFlags()
    {
        var dat = new Dat(8);
        foreach (string id in new[] { "Visited-G1_2", "CaravanToTraitorsPassage" }) dat.String(dat.Row(), 0, id);
        return dat.ToArray();
    }

    internal static byte[]? Read(string path) => path switch
    {
        "Data/Balance/WorldAreas.datc64" => WorldAreas(),
        "Data/Balance/CaravanStops.datc64" => CaravanStops(),
        "Data/Balance/QuestFlags.datc64" => QuestFlags(),
        _ => null,
    };

    [Fact]
    public void World_areas_rows_read_at_the_clients_offsets()
    {
        var rows = Poe2Campaign.WorldAreas(WorldAreas());

        Assert.Equal(8, rows.Count);
        var g2_2 = rows[3];
        Assert.Equal(("G2_2", "G2_2 name", 2, false, 17, (ushort)0x9539, 1), (g2_2.Id, g2_2.Name, g2_2.Act, g2_2.IsTown, g2_2.Level, g2_2.Hash, g2_2.Topologies));
        Assert.Equal(["G2_town", "G3_1", "G2_town"], g2_2.Connections);
        Assert.True(rows[2].IsTown);
    }

    [Fact]
    public void Later_campaign_areas_leave_out_act_one_world_maps_and_areas_without_topologies()
    {
        var areas = Poe2Campaign.LaterActs(Poe2Campaign.WorldAreas(WorldAreas()));

        Assert.Equal(["G2_1", "G2_town", "G2_2", "P1_Town", "G4_town"], areas.Select(a => a.Id));
        var town = areas[1];
        Assert.Equal(((ushort)0x6a61, (byte)22, true, 2), (town.Hash, town.Level, town.Town, town.Act));
        Assert.Equal(["G2_1", "G2_2", "G2_1", "G2_2"], town.Connections);
    }

    [Fact]
    public void The_caravan_stops_name_their_area_quest_flag_and_other_areas_and_find_their_town()
    {
        var (areas, caravan) = Poe2Campaign.Load(Read);

        Assert.Equal(5, areas.Count);
        Assert.NotNull(caravan);
        Assert.Equal("G2_town", caravan.Town);
        Assert.Equal([(0, "G2_1", (string?)null), (1, "G2_2", "CaravanToTraitorsPassage")], caravan.Stops.Select(s => (s.Index, s.Area, s.QuestFlag)));
        Assert.Equal(["G3_1"], caravan.Stops[1].Also!);
        Assert.Equal(1, caravan.Serving("G3_1")!.Index);
        Assert.Equal(0, caravan.Serving("G2_1")!.Index);
        Assert.Null(caravan.Serving("G1_town"));
    }

    [Fact]
    public void Without_world_areas_nothing_is_served()
    {
        var (areas, caravan) = Poe2Campaign.Load(_ => null);

        Assert.Empty(areas);
        Assert.Null(caravan);
    }
}
