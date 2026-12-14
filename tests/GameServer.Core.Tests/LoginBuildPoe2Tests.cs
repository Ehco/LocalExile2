using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Login;
using GameServer.Storage;

namespace GameServer.Core.Tests;

public class LoginBuildPoe2Tests
{
    const LoginDialect Current = LoginDialect.Poe2V100;
    const LoginDirection Up = LoginDirection.ClientToServer, Down = LoginDirection.ServerToClient;

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("1.0", true)]
    [InlineData("1.0.0", true)]
    [InlineData("0.5.5", false)]
    public void Current_protocol_is_the_default_and_archived_builds_are_explicit(string? setting, bool current) =>
        Assert.Equal(current, Poe2Build.SelectProfile(setting));

    [Fact]
    public void Mistyped_build_settings_fail_instead_of_silently_using_a_different_layout() =>
        Assert.Throws<ArgumentException>(() => Poe2Build.SelectProfile("1.1"));

    // Each prefix must wait for the rest. The adjacent keepalive must remain a separate message.
    static T Check<T>(LoginDirection direction, T message, byte[] expected, LoginDialect dialect = Current)
        where T : class, ILoginMessage
    {
        Assert.Equal(expected, LoginMessage.Encode(message, dialect));
        for (int n = 0; n < expected.Length; n++)
        {
            Assert.False(LoginCodec.TryDecode(direction, expected.AsSpan(0, n), out _, out int used, dialect));
            Assert.Equal(0, used);
        }
        var stream = new LoginMessageStream(direction, dialect);
        Assert.Empty(stream.Push(expected.AsSpan(0, expected.Length - 1)));
        var pair = stream.Push([expected[^1], 0, 1]);
        Assert.False(stream.Desynced);
        Assert.Empty(stream.Undecoded);
        Assert.Equal(2, pair.Count);
        Assert.Equal(new EmptyMessage(1), pair[1]);
        var decoded = Assert.IsType<T>(pair[0]);
        Assert.Equal(message.MessageId, decoded.MessageId);
        Assert.Equal(expected, LoginMessage.Encode(decoded, dialect));
        return decoded;
    }

    [Fact]
    public void Runtime_selection_does_not_change_the_other_connections()
    {
        Assert.Equal(Poe2Build.Is100 ? Current : LoginDialect.Poe2, Poe2Build.Login);
        var request = new U32Message(0x18, 7);
        Check(Up, request, Convert.FromHexString("001A00000007"));
        Check(Up, request, Convert.FromHexString("001800000007"), LoginDialect.Poe2);
        Check(Up, new EmptyMessage(0x18), Convert.FromHexString("0018"), LoginDialect.Poe1);
        Assert.Equal("0018", Convert.ToHexString(LoginMessage.Encode(new EmptyMessage(0x18))));
        Check(Down, new U16Message(0x0d, 9), Convert.FromHexString("000D0009"), LoginDialect.Poe1);
        Check(Up, new WStringU8Message(0x0c, "Bob", 0), Convert.FromHexString("000C0003426F6200"), LoginDialect.Poe1);
    }

    [Fact]
    public void One_point_zero_reads_the_result_trailer_and_writes_the_detail_request_trailer()
    {
        var login = new LoginResultPoe2(7, 0, "a", new byte[32], 0x20, 1, [1, 2], 0x82);
        byte[] old = Convert.FromHexString("0004000000070000000161" + new string('0', 64) + "200100020102");
        Assert.Equal(0x82, Check(Down, login, [.. old, 0x82]).Extra);
        Assert.Equal(0, Check(Down, login, old, LoginDialect.Poe2).Extra);
        var detail = new CharacterDetailRequestPoe2(7, 2, 0x3c);
        Assert.Equal(detail, Check(Up, detail, Convert.FromHexString("001200000007023C")));
        Assert.Equal(0, Check(Up, detail, Convert.FromHexString("00100000000702"), LoginDialect.Poe2).Extra);
    }

    [Fact]
    public void The_extra_flags_are_per_character_before_the_level()
    {
        var a = new CharacterEntryPoe2("a", "b", 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 0x55);
        var b = a with { Name = "c", Level = 99, ExtraFlags = 0x81 };
        var list = new CharacterListPoe2(7, [a, b], 0, 3, 0x74, 0x76, [0xee], [new(0x10, -5)], 0x68, 0x6c);
        var bytes = Convert.FromHexString("0017" + "00000007" + "02"
            + "00016100016201025503" + "000000040500060007000800090A0B"
            + "00016300016201028163" + "000000040500060007000800090A0B"
            + "0003007400760001EE0100107B000000680000006C");
        var received = Check(Down, list, bytes);
        Assert.Equal(list.Entries, received.Entries);
    }

    [Fact]
    public void Unmapped_insertions_do_not_alias_an_existing_message()
    {
        foreach (ushort id in new ushort[] { 6, 7 })
        {
            Assert.True(LoginCodec.IsKnown(Up, id, LoginDialect.Poe2));
            Assert.False(LoginCodec.IsKnown(Up, id, Current));
            var stream = new LoginMessageStream(Up, Current);
            Assert.Empty(stream.Push(new LoginWriter().U16(id).ToArray()));
            Assert.True(stream.Desynced);
        }
        Assert.True(LoginCodec.IsKnown(Up, 0x1a, Current));
        Assert.False(LoginCodec.IsKnown(Up, 0x1a, LoginDialect.Poe2));
    }

    [Theory]
    [InlineData(LoginDialect.Poe2, "000C", "000D", "000F")]
    [InlineData(Current, "000E", "000F", "0011")]
    public void Delete_and_play_results_carry_the_record_id(LoginDialect dialect, string delete, string result, string playResult)
    {
        var request = new DeleteCharacterPoe2("Bob", 0, 7);
        var decoded = Check(Up, request, Convert.FromHexString(delete + "0003426F620000000007"), dialect);
        var session = new LoginServerSession(new AccountService(new JsonAccountStore())) { SteamAccount = "steam", SteamCharacter = "Bob" };
        session.Handle(new TokenLoginPoe2(0, new byte[32], new byte[32], 0, []));
        session.Handle(new U32Message(0x18, 7));
        var replies = session.Handle(decoded);
        var list = Assert.IsType<CharacterListPoe2>(replies[0]);
        Assert.Empty(list.Entries);
        Assert.Equal(7u, list.U32_70);
        var answer = Assert.IsType<ResultPoe2>(replies[1]);
        Assert.Equal(answer, Check(Down, answer, Convert.FromHexString(result + "000000000007"), dialect));
        Assert.Equal(new ResultPoe2(0x0d, LoginServerSession.ResultCharacterDoesNotExist, 7), Assert.Single(session.Handle(decoded)));
        Check(Down, new ResultPoe2(0x0f, 17, 7), Convert.FromHexString(playResult + "001100000007"), dialect);
    }
}
