using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The server's GEAL on the client's objects: a client Function's call (S→C 0x2ba) and GEAL variables
/// (S→C 0x304), and the <c>/geal</c> test command.</summary>
public class GealPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    [Theory]
    // The client's own table of the argument names (0x142f20658 / 0x142f1cb78) holds these hashes.
    [InlineData("arg1", 0xb22c108du)]
    [InlineData("arg2", 0xc3b3360au)]
    [InlineData("arg3", 0x7d88c44fu)]
    [InlineData("arg4", 0x0970b5a0u)]
    [InlineData("arg5", 0x0ab92f68u)]
    [InlineData("arg6", 0xc6f130b4u)]
    public void Names_hash_as_the_client_hashes_them(string name, uint hash) =>
        Assert.Equal(hash, InstanceGealPoe2.NameHash(name));

    [Fact]
    public void A_call_without_arguments_names_the_object_and_the_function()
    {
        var m = InstanceGealPoe2.CallFunction(0x1005, "first_encounter");
        string hash = InstanceGealPoe2.NameHash("first_encounter").ToString("X8");

        // id, header (object, u32, u8, u16), kind 1, compact id 0x1005 (0x80 | 0x10, 0x05), hash, mask 0.
        Assert.Equal("02BA" + "00001005" + "00000000" + "00" + "0000" + "01" + "9005" + hash + "00", Convert.ToHexString(m));
    }

    [Fact]
    public void An_object_argument_is_a_count_type_1_and_big_endian_ids()
    {
        var m = InstanceGealPoe2.CallFunction(0x40, "PlayFirstEncounterLineStory", InstanceGealPoe2.Value.Object(0x1000));

        // compact id 0x40 in one byte; mask bit 0 (arg1): count 1, type 1, the player's id.
        Assert.Equal("0140" + InstanceGealPoe2.NameHash("PlayFirstEncounterLineStory").ToString("X8") + "01" + "0101" + "00001000",
            Convert.ToHexString(m, 13, m.Length - 13));
    }

    [Fact]
    public void Missing_arguments_leave_their_bit_clear_and_integers_are_type_0xb_big_endian()
    {
        var m = InstanceGealPoe2.CallFunction(1, "f", null, InstanceGealPoe2.Value.Int(-2));

        Assert.Equal("02" + "010B" + "FFFFFFFE", Convert.ToHexString(m, m.Length - 7, 7));
    }

    [Fact]
    public void Variables_are_a_compact_length_and_little_endian_hash_and_value()
    {
        var m = InstanceGealPoe2.SetVariables(0x1005, ("pre_fight_dialogue_1", 3));
        var hash = BitConverter.GetBytes(InstanceGealPoe2.NameHash("pre_fight_dialogue_1"));   // little-endian

        Assert.Equal("0304" + "00001005" + "00000000" + "00" + "0000" + "0C" + "01" + Convert.ToHexString(hash) + "00"
            + "01" + "0B" + "03000000", Convert.ToHexString(m));
    }

    static byte[] Chat(string text) => new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr(text).U8(0).ToArray();

    static InstanceSessionPoe2 Session(params ServerObjectPoe2[] objects) =>
        new(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30), walkSpeed: 10, serverObjects: objects, random: new Random(1));

    static ServerObjectPoe2 Delwyn(int x, int y) => new(Poe2ClientFunctions.Delwyn, x, y, ["Positioned", "Animated", "BaseEvents"]);

    static ushort Id(byte[] m) => (ushort)(m[0] << 8 | m[1]);

    [Fact]
    public void The_geal_command_calls_the_function_on_the_nearest_object_with_the_player_as_arg1()
    {
        var session = Session(Delwyn(300, 200), Delwyn(210, 200));
        session.Handle(AreaGenerated, 0);

        var sent = session.Handle(Chat("/geal PlayFirstEncounterLineStory"), 0);

        var call = Assert.Single(sent, m => Id(m) == InstanceGealPoe2.CallFunctionId);
        Assert.Equal(InstanceGealPoe2.CallFunction(session.ServerObjectId(1), "PlayFirstEncounterLineStory",
            InstanceGealPoe2.Value.Object(session.PlayerId)), call);
        Assert.DoesNotContain(sent, m => Id(m) == InstanceGealPoe2.SetVariablesId);
    }

    [Fact]
    public void A_function_sends_its_rolled_variable_first_only_on_supported_builds()
    {
        var session = Session();
        var f = Poe2ClientFunctions.Of(Poe2ClientFunctions.Geonor, "first_encounter")!;

        for (int n = 0; n < 20; n++)
        {
            var sent = session.CallClientFunction(0x1234, f).ToList();
            if (Poe2Build.Is100)
            {
                // No known variable packet for 1.0. Only the call itself is sent.
                Assert.Equal(InstanceGealPoe2.CallFunction(0x1234, "first_encounter"), Assert.Single(sent));
                continue;
            }
            Assert.Equal(2, sent.Count);
            Assert.Equal(InstanceGealPoe2.SetVariablesId, Id(sent[0]));
            int value = BitConverter.ToInt32(sent[0], sent[0].Length - 4);
            Assert.InRange(value, 1, 3);
            Assert.Equal(InstanceGealPoe2.CallFunction(0x1234, "first_encounter"), sent[1]);
        }
    }

    [Fact]
    public void The_geal_command_says_when_no_object_has_the_function()
    {
        var session = Session(Delwyn(210, 200));
        session.Handle(AreaGenerated, 0);

        var sent = session.Handle(Chat("/geal interloper"), 0);

        Assert.DoesNotContain(sent, m => Id(m) == InstanceGealPoe2.CallFunctionId);
        Assert.Contains(sent, m => Id(m) == InstanceShopPoe2.ChatLineId);
    }

    [Fact]
    public void The_catalogue_names_each_function_once_per_owner()
    {
        Assert.Equal(Poe2ClientFunctions.All.Count, Poe2ClientFunctions.All.Select(f => (f.Owner.ToLowerInvariant(), f.Name)).Distinct().Count());
        Assert.Equal(Poe2ClientFunctions.Argument.None, Poe2ClientFunctions.Of(Poe2ClientFunctions.Delwyn, "PlayerDeathAudio")!.Arg);
        Assert.Null(Poe2ClientFunctions.Of(Poe2ClientFunctions.Geonor, "PlayFirstEncounterLineStory"));
    }
}
