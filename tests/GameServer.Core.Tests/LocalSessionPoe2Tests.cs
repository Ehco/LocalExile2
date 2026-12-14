using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Storage;

namespace GameServer.Core.Tests;

/// <summary>Run in separate test processes with Game_POE2_BUILD unset and set to 0.5.5.
/// The instance layouts are selected at process start. All sessions and saves here are in memory.</summary>
public class LocalSessionPoe2Tests
{
    static ushort Id(byte[] bytes) => BinaryPrimitives.ReadUInt16BigEndian(bytes);

    [Fact]
    public void Login_play_walk_and_move_an_item_then_rejoin_the_same_character()
    {
        bool current = Poe2Build.Is100;
        var dialect = Poe2Build.Login;
        var ids = current ? Poe2WireIds.Client100 : Poe2WireIds.Client055f;
        var accounts = new AccountService(new JsonAccountStore());
        var scroll = new Poe2Items.ItemType("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom",
            1351093167, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40);
        var items = new Dictionary<string, Poe2Items.ItemType> { [scroll.Id] = scroll };
        const string name = "Wanderer";

        // Exercise both login codecs and the real session handler, with a deterministic local assignment.
        InstanceSessionPoe2 Join(uint ticket, bool first)
        {
            var auth = new LoginServerSession(accounts)
            {
                SteamAccount = "localtest", SteamCharacter = name, Assign = _ => (0x3f70, ticket),
            };
            var up = new LoginMessageStream(LoginDirection.ClientToServer, dialect);
            var down = new LoginMessageStream(LoginDirection.ServerToClient, dialect);
            List<ILoginMessage> Exchange(ILoginMessage request, int sentId, params int[] replyIds)
            {
                var wire = LoginMessage.Encode(request, dialect);
                Assert.Equal(sentId, (int)Id(wire));
                var replies = auth.Handle(Assert.Single(up.Push(wire))).Select(m => LoginMessage.Encode(m, dialect)).ToArray();
                Assert.Equal(replyIds, replies.Select(m => (int)Id(m)));
                var messages = down.Push([.. replies.SelectMany(m => m)]);
                Assert.Equal(replyIds.Length, messages.Count);
                Assert.Empty(down.Undecoded);
                return messages;
            }

            var login = Exchange(new TokenLoginPoe2(0, new byte[32], new byte[32], 0, []), 5, 4, current ? 0x1d : 0x1b);
            var result = Assert.IsType<LoginResultPoe2>(login[0]);
            Assert.Equal(LoginServerSession.ResultOk, result.Result);
            Assert.NotEmpty(Assert.IsType<LeagueListPoe2>(login[1]).Leagues);
            if (first) Assert.True(accounts.SetItems(name, [new SavedItem(1, 0, 0, scroll.Hash, 7)]).Ok);
            var list = Assert.IsType<CharacterListPoe2>(Assert.Single(Exchange(new U32Message(0x18, result.U32_10),
                current ? 0x1a : 0x18, current ? 0x17 : 0x15)));
            Assert.Equal(name, Assert.Single(list.Entries).Name);
            var play = new PlayPoe2(0, [new U32Pair(0, list.U32_70)]);
            var assignment = Assert.IsType<InstanceInfoPoe2>(Assert.Single(Exchange(play, current ? 0x10 : 0x0e, current ? 0x16 : 0x14)));
            Assert.Equal(ticket, assignment.U32_38);
            Assert.Equal(0x3f70, assignment.AreaHash);
            Assert.Equal(name, auth.CharacterName);
            var character = accounts.FindCharacter(name)!;
            Assert.Equal(character.Id, auth.CharacterId);
            return new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30),
                walkSpeed: 10, itemTypes: items, items: character.Items,
                onItems: saved => Assert.True(accounts.SetItems(character.Name, saved).Ok)) { WaitForClient = current };
        }

        IReadOnlyList<byte[]> Send(InstanceSessionPoe2 session, string hex, double now)
        {
            var wire = Convert.FromHexString(hex);
            var message = Assert.Single(InstanceSessionPoe2.Split(wire, out int consumed, ids));
            Assert.Equal(wire.Length, consumed);
            return session.Handle(message, now);
        }

        void Enter(InstanceSessionPoe2 session)
        {
            var entry = Send(session, (current ? "00A6" : "009A") + "003533F5D53A64F181", 0);
            Assert.True(session.InWorld);
            int[] expected = current
                ? [0x29, 0x31b, 0xec, 0xeb, 0x28, 0x319, 0x71, 0x3f, 0x2fc]
                : [0x24, 0x2fa, 0xdf, 0xde, 0x23, 0x2f8, 0x66, 0x3a, 0x2db];
            Assert.Equal(expected, entry.Select(m => (int)Id(ids.ToWire(m))));
            const int width = InstanceInventoriesPoe2.AddInventoryLength;
            var grids = ids.ToWire(entry[2], width);
            Assert.Equal(((current ? 134 : 121) + 4) * width, grids.Length);
            for (int i = 0; i < grids.Length; i += width)
                Assert.Equal(expected[2], (int)BinaryPrimitives.ReadUInt16BigEndian(grids.AsSpan(i)));
            Assert.Equal(33, entry[5][2]);
            Send(session, current ? "023C00" : "022100", 0.01);
            var frame = ids.ToWire(Assert.Single(new Poe2FrameClock(0).End(0.033)));
            Assert.Equal(current ? 0x318 : 0x2f7, (int)Id(frame));
            Assert.Equal(current ? 3 : 2, frame.Length);
        }

        var world = Join(123, true);
        Enter(world);
        string move = current ? "006E" : "0063";
        var start = Assert.Single(Send(world, move + "0080B400000000", 1));
        Assert.Equal(current ? 0x6f : 0x64, (int)Id(ids.ToWire(start)));
        var stop = Assert.Single(Send(world, move + "000000000000", 2));
        Assert.Equal(InstanceMovementPoe2.DirectionMoveEcho(world.PlayerId, 0, 0, 210, 200), stop);

        var stack = Assert.Single(world.MainInventory);
        Assert.Equal(0, stack.X);
        Send(world, (current ? "002F" : "002A") + $"0000000001{stack.Id:X8}000000", 3);
        Assert.NotNull(world.Held);
        Send(world, (current ? "0031" : "002C") + "00000000010000000300000002000000", 4);
        Assert.Null(world.Held);
        var rejoined = Join(456, false);
        Enter(rejoined);
        Assert.Equal(new SavedItem(1, 3, 2, scroll.Hash, 7), Assert.Single(rejoined.SavedItems));
    }
}
