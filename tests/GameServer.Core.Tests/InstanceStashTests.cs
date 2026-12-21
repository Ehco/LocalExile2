using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Tests;

public class InstanceStashTests
{
    [Fact]
    public void Tab_record_follows_the_client_reader()
    {
        var tab = new InstanceStash.Tab(Index: 2, Name: "Ab", Inventory: 0x802, Type: 7, R: 1, G: 2, B: 3,
            Flags: InstanceStash.TabFlags.Premium, Position: 2, Id: "x");
        string hex = Convert.ToHexString(InstanceStash.WriteTab(new(), tab).ToArray());
        Assert.Equal("00000802" + "00000000" + "0002" + "4162" + "0001" + "78" + "0002" + "02" + "00" + "FFFF" + "010203" + "07", hex);
    }

    [Fact]
    public void Affinities_and_loaded_set_their_flags_and_bytes()
    {
        var tab = new InstanceStash.Tab(0, "", 0x800, 0, 0, 0, 0, Affinities: 1, Loaded: true);
        string hex = Convert.ToHexString(InstanceStash.WriteTab(new(), tab).ToArray());
        // flags 0x40 (affinities follow) and 0x02 in the second byte (loaded); the bitset raw (little-endian).
        Assert.EndsWith("0000" + "40" + "02" + "FFFF" + "000000" + "00" + "01000000", hex);
    }
}
