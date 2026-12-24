using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A node picked on the client's own Atlas (WORLD-10): its Location names no node of the server's layout, so it
/// never opens a map or takes a waystone. The same choices by /atlas run for comparison. Poe2Endgame and the served areas
/// are global, as in <see cref="EndgamePoe2Tests"/>.</summary>
[Collection(nameof(LaterActsPoe2Tests))]
public sealed class EndgamePoe2TestsAtlasLocations : IDisposable
{
    static readonly Poe2Areas.Area Hub = new("G_Endgame_Town", 6510, 65, [], Town: true, Act: 10);
    static readonly Poe2Areas.Area Savanna = new("MapSavanna", 0x2345, 65, [], Act: 10);
    static readonly Poe2Items.ItemType Waystone = new("Metadata/Items/MapKeys/MapKeyTier3", 803, "Waystone (Tier 3)", 0x5a5a5a5a, 1, 1, 1, 1,
        ["Base"], WaystoneTier: 3);

    readonly Poe2Atlas.State _atlas;
    readonly Poe2Atlas.Node _completed, _revealed, _locked;
    readonly List<string> _log = [];

    public EndgamePoe2TestsAtlasLocations()
    {
        Poe2Endgame.Reset();
        Poe2Areas.ServeEndgame([Hub, Savanna]);
        (Poe2Endgame.Rules, Poe2Endgame.Enabled, Poe2Endgame.OpenToAll) = (new Poe2Atlas.Rules(Hub.Id, ["Grass"],
            [new(Savanna.Id, new Dictionary<string, int> { ["Grass"] = 25 })], new Dictionary<string, IReadOnlyList<string>>()), true, false);
        _atlas = Poe2Endgame.StateOf("Exile")!;
        _completed = _atlas.Runnable[0];
        _atlas.Complete(_completed.Id);
        // A neighbour of the completed node, and a neighbour of that one which is still hidden.
        (_revealed, _locked) = (
            from r in _completed.Links.Select(id => _atlas.Layout.Nodes[id]).Where(n => _atlas.CanRun(n.Id))
            from l in r.Links.Select(id => _atlas.Layout.Nodes[id]).Where(n => !_atlas.IsRevealed(n.Id))
            select (r, l)).First();
    }

    public void Dispose()
    {
        Poe2Endgame.Reset();
        Poe2Areas.ServeEndgame([]);
        (Poe2Endgame.Rules, Poe2Endgame.Enabled, Poe2Endgame.OpenToAll) = (null, false, false);
    }

    [Fact]
    public void A_node_picked_on_the_clients_atlas_opens_no_map_and_takes_no_waystone()
    {
        var session = Session();
        int[] before = [.. _atlas.Completed];
        // The numbers of a revealed, a locked and a completed node of the server's, as a cell and as an id; the client's own
        // hub and one of its neighbours; and the ends of the range.
        (int X, int Y)[] picks =
        [
            .. new[] { _revealed, _locked, _completed }.SelectMany(n => new[] { (n.Q, n.R), (n.Id, 0), (0, n.Id) }),
            (8, 7), (9, 4), (0, 0), (-54, 26), (int.MinValue, int.MaxValue),
        ];
        foreach (var (x, y) in picks)
        {
            _log.Clear();
            byte[] answer = Assert.Single(session.Handle(Traverse(x, y), 1));

            Assert.Equal(InstanceShopPoe2.ChatLine("This Atlas node is not linked to the server's Atlas: no map was opened and no waystone used. See /atlas."), answer);
            Assert.Contains($"({x}, {y})", Assert.Single(_log));
            Assert.Equal(1, Waystones(session));
            Assert.Null(session.LeavingTo);
            Assert.Null(session.EnteringMap);
            Assert.Null(Poe2Endgame.OpenOf("Exile"));
            Assert.Equal(before, _atlas.Completed);
        }
        // The command still runs the revealed node afterwards.
        session.Handle(Chat($"/atlas run {_revealed.Id}"), 1);
        Assert.Equal((_revealed.Id, 0), (session.EnteringMap!.Node, Waystones(session)));
    }

    [Fact]
    public void By_command_a_locked_or_completed_node_keeps_the_waystone_and_the_revealed_one_takes_it()
    {
        foreach (int node in new[] { _locked.Id, _completed.Id, 0, -1, _atlas.Layout.Nodes.Count })
        {
            var refused = Session();
            Assert.Single(refused.Handle(Chat($"/atlas run {node}"), 1));
            Assert.Equal(1, Waystones(refused));
            Assert.Null(refused.LeavingTo);
            Assert.Null(Poe2Endgame.OpenOf("Exile"));
        }

        var session = Session();
        var sent = session.Handle(Chat($"/atlas run {_revealed.Id}"), 1);
        Assert.Equal(InstanceProtocolPoe2.ChangeArea(Savanna.Hash), sent[^1]);
        Assert.Equal((_revealed.Id, 0), (session.EnteringMap!.Node, Waystones(session)));
    }

    [Fact]
    public void A_node_picked_while_a_map_is_open_takes_none_of_its_portals()
    {
        Session().Handle(Chat($"/atlas run {_revealed.Id}"), 1);
        var open = Poe2Endgame.OpenOf("Exile");
        var back = Session();

        Assert.Single(back.Handle(Traverse(_revealed.Q, _revealed.R), 1));

        Assert.Equal(open, Poe2Endgame.OpenOf("Exile"));
        Assert.Null(back.LeavingTo);
        Assert.Equal(1, Waystones(back));
    }

    [Fact]
    public void Without_the_endgame_the_message_is_split_off_and_not_answered()
    {
        Assert.Empty(Session(on: false).Handle(Traverse(8, 7), 1));
        Assert.Empty(_log);
        // 1.0 sends it as 0x106; what follows it in the same packet is still read.
        byte[] wire = [.. Convert.FromHexString("010600" + "FFFFFFCA" + "0000001A"), 0x01, 0x06, 0x00, 0, 0, 0, 8, 0, 0, 0, 7];
        var split = InstanceSessionPoe2.Split(wire, out int rest, Poe2WireIds.Client100);
        Assert.Equal(wire.Length, rest);
        Assert.Equal([new InstanceAtlasPoe2.Location(-54, 26), new(8, 7)], split.Select(m => InstanceAtlasPoe2.ReadTraverse(m)!.Value));
        Assert.Null(InstanceAtlasPoe2.ReadTraverse(split[0].AsSpan(..^1)));
        Assert.Null(InstanceAtlasPoe2.ReadTraverse(Convert.FromHexString("00F900" + "00000008" + "00000007")));
    }

    static byte[] Traverse(int x, int y) => new LoginWriter().U16(InstanceAtlasPoe2.TraverseId).U8(0).U32((uint)x).U32((uint)y).ToArray();

    static byte[] Chat(string text) => new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr(text).U8(0).ToArray();

    static int Waystones(InstanceSessionPoe2 session) => session.MainInventory.Count(e => e.Item.TypeHash == Waystone.Hash);

    // In the hub with one waystone.
    InstanceSessionPoe2 Session(bool on = true)
    {
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6,
            Skills: [.. Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))]);
        var session = new InstanceSessionPoe2(player, walkSpeed: 10, questFlags: ["EndGameAvailable"], quests: Poe2Quests.Empty, area: Hub,
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Waystone.Id] = Waystone },
            items: [new SavedItem(1, 0, 0, Waystone.Hash, 1)], random: new Random(1))
        { EndgameOn = on, EndgameCharacter = "Exile", EndgameLog = _log.Add };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return session;
    }
}
