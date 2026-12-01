using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The held item dropped onto the ground (C→S 0x2b) and destroyed (C→S 0x17 /destroy), and the client messages
/// the 2026-11-30 logs showed unframed (PORTING-POE2.md, wave 108).</summary>
public class DropHeldPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Drop = Convert.FromHexString("002B00");   // live 2026-11-30 18:45:36
    const uint Main = 1, Cursor = 13;
    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom",
        1351093167, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40);
    static readonly Poe2Items.ItemType Relic = new("Metadata/Items/QuestItems/TestRelic", 7, "Test Relic",
        0x0badf00d, 1, 1, 1, 2085, ["Base", "Quest"], 1);
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new Dictionary<string, Poe2Items.ItemType>
    { [Wisdom.Id] = Wisdom, [Relic.Id] = Relic };

    static InstanceSessionPoe2 InWorld(IEnumerable<SavedItem> items, List<IReadOnlyList<SavedItem>>? saved = null,
        Poe2Areas.Area? area = null, Poe2Quests? quests = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58), itemTypes: Types,
            items: items, onItems: saved is null ? null : saved.Add, area: area, quests: quests);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] PickUp(uint inventory, uint item) =>
        Convert.FromHexString("002A00" + inventory.ToString("X8") + item.ToString("X8") + "00" + "0000");

    // C→S 0x17: route, command, wstr argument (empty).
    static byte[] Command(byte command) => [0x00, 0x17, 0x00, command, 0x00, 0x00];

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    static IReadOnlyList<string> SplitWire(string hex, out int rest) =>
        [.. InstanceSessionPoe2.Split(Convert.FromHexString(hex), out rest, Poe2WireIds.Client055f).Select(Convert.ToHexString)];

    static InstanceSessionPoe2 Holding(Poe2Items.ItemType type, int stack, List<IReadOnlyList<SavedItem>>? saved = null,
        Poe2Areas.Area? area = null, Poe2Quests? quests = null)
    {
        var session = InWorld([new SavedItem(Main, 3, 2, type.Hash, stack)], saved, area, quests);
        Assert.Equal(["00DE", "00DE"], Ids(session.Handle(PickUp(Main, session.MainInventory.Single().Id), 0)));
        Assert.NotNull(session.Held);
        return session;
    }

    // ---- Framing ----

    [Fact]
    public void The_drop_is_framed_at_three_bytes_and_the_split_goes_on_past_it()
    {
        Assert.Equal(["002B00", "001C0082249463"], SplitWire("002B00" + "001C0082249463", out int rest));
        Assert.Equal(10, rest);
        Assert.True(InstanceSessionPoe2.CanFrame(Poe2ClientMessages.DropHeldId));
    }

    [Fact]
    public void The_leave_message_carries_its_client_report()
    {
        // Live 2026-11-30 (gateway.log 18:43:41): wire 0x358, n 0x362 (u16 6 and the 0x360-byte report), then a heartbeat.
        string report = "0600" + new string('A', 0x360 * 2);
        var messages = SplitWire("035800" + "0362" + report + "001C00CBAB823F", out int rest);

        Assert.Equal(2, messages.Count);
        Assert.Equal(871, messages[0].Length / 2);
        Assert.StartsWith("03550003620600", messages[0]);   // code 0x355
        Assert.Equal("001C00CBAB823F", messages[1]);
        Assert.Equal(871 + 7, rest);
        // Cut off: wait for the rest.
        Assert.Empty(SplitWire("035800" + "0362" + "0600AAAA", out int cut));
        Assert.Equal(0, cut);
    }

    [Theory]
    [InlineData("03620000021018")]       // live 2026-11-30 17:01:36
    [InlineData("0362000003101818")]     // live 18:47:14
    [InlineData("036200000111")]         // live 17:08:09
    public void The_shop_event_log_is_framed_by_its_count_and_answered_with_nothing(string hex)
    {
        var messages = SplitWire(hex + "01FF0001", out _);

        Assert.Equal(2, messages.Count);
        Assert.Equal("035F", messages[0][..4]);   // code 0x35f
        Assert.Equal("01FF0001", messages[1]);
        Assert.Empty(InWorld([]).Handle(Convert.FromHexString(messages[0]), 1));
    }

    [Fact]
    public void A_chat_command_is_framed_by_its_wide_string_and_read()
    {
        Assert.Equal(["001700090000", "001C00ABA73B2B"], SplitWire("001700090000" + "001C00ABA73B2B", out _));
        Assert.Equal(((byte)9, ""), Poe2ClientMessages.ReadCommand(Command(9)));
        // /whois Bob: command 10, "Bob".
        Assert.Equal(((byte)10, "Bob"), Poe2ClientMessages.ReadCommand(Convert.FromHexString("0017000A0003426F62")));
        Assert.Empty(InWorld([]).Handle(Convert.FromHexString("0017000A0003426F62"), 1));   // read, nothing to answer
    }

    // ---- The drop ----

    [Fact]
    public void The_held_item_is_dropped_at_the_players_feet_and_saved_off_the_cursor()
    {
        var saved = new List<IReadOnlyList<SavedItem>>();
        var session = Holding(Wisdom, 5, saved);

        var reply = session.Handle(Drop, 1);

        Assert.Equal(["00DE", "02F7"], Ids(reply));   // the cursor's change, then the WorldItem (wire 0x2fa)
        Assert.Null(session.Held);
        var ground = Assert.Single(session.GroundItems);
        Assert.Equal((200, 200, Wisdom.Hash, 5), (ground.Value.GridX, ground.Value.GridY, ground.Value.Item.TypeHash, (int)ground.Value.Item.StackSize));
        Assert.Empty(saved[^1]);   // neither on the cursor nor in the inventory
        Assert.Empty(session.Handle(Drop, 2));   // nothing held any more
    }

    [Fact]
    public void The_dropped_item_is_picked_up_again()
    {
        var session = Holding(Wisdom, 5);
        session.Handle(Drop, 1);
        uint id = session.GroundItems.Single().Key;

        // C→S 0x1a5: the pickup interaction 0x2000c266 on the item (the player stands on it).
        var use = Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000C8" + "000000C8");
        session.Handle(use, 2);
        var tick = session.Tick(2.5);

        Assert.Contains("02FA", Ids(tick));   // the WorldItem removed
        Assert.Empty(session.GroundItems);
        var back = Assert.Single(session.MainInventory);
        Assert.Equal((Wisdom.Hash, 5), (back.Item.TypeHash, (int)back.Item.StackSize));
    }

    [Fact]
    public void A_drop_in_a_town_is_refused_and_the_item_stays_held()
    {
        var town = new Poe2Areas.Area("G1_town", 0x1234, 15, [], Town: true);
        var session = Holding(Wisdom, 5, area: town);

        Assert.Empty(session.Handle(Drop, 1));
        Assert.NotNull(session.Held);
        Assert.Empty(session.GroundItems);
    }

    // ---- /destroy ----

    [Fact]
    public void Destroy_removes_the_held_item_in_a_town_and_saves()
    {
        var saved = new List<IReadOnlyList<SavedItem>>();
        var town = new Poe2Areas.Area("G1_town", 0x1234, 15, [], Town: true);
        var session = Holding(Wisdom, 5, saved, town);

        Assert.Equal(["00DE"], Ids(session.Handle(Command(Poe2ClientMessages.DestroyCursorItemCommand), 1)));
        Assert.Null(session.Held);
        Assert.Empty(session.GroundItems);
        Assert.Empty(saved[^1]);
        Assert.Empty(session.Handle(Command(Poe2ClientMessages.DestroyCursorItemCommand), 2));   // nothing held
    }

    [Fact]
    public void A_quest_item_is_not_destroyed()
    {
        var quests = new Poe2Quests(["Held-Relic"], [], questItems: new Dictionary<string, Poe2Quests.QuestItem> { [Relic.Id] = new("Held-Relic", null) });
        var session = Holding(Relic, 1, quests: quests);

        Assert.Empty(session.Handle(Command(Poe2ClientMessages.DestroyCursorItemCommand), 1));
        Assert.Equal(Relic.Hash, session.Held!.Item.TypeHash);
    }
}
