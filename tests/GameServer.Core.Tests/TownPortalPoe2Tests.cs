using GameServer.Core.Protocol;
using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The PoE2 town portal (PORTING-POE2.md, "Town portal"): Câ†’S 0xd0 framed and answered with the BasicTownPortal
/// cast, the MultiplexPortal object and its Sâ†’C 0xb2 list; the portal back in town; travel both ways keeping the
/// instance; a Portal Scroll; one portal per character.</summary>
public class TownPortalPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Create = Convert.FromHexString("00D000");
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    static readonly ushort Clearfell = Poe2Areas.ById("G1_2")!.Hash, Camp = Poe2Areas.ById("G1_town")!.Hash;
    static readonly uint PortalType = InstanceEntities.ObjectTypeHash(PortalObjectPoe2.MetadataPath);
    static readonly uint Main = InstanceInventoriesPoe2.InventoryId(0);

    static readonly Poe2Items.ItemType Scroll = new(TownPortalPoe2.PortalScrollType, 27, "Portal Scroll", 1328218349, 1, 1, 2, 60719,
        ["Base", "Usable", "Stack"], MaxStack: 40);

    static bool Is(byte[] m, ushort id) => m.Length >= 2 && (m[0] << 8 | m[1]) == id;
    static uint ObjectOf(byte[] m) => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2));

    static InstanceSessionPoe2 Session(string character, string area = "G1_2", ulong instance = 7, (int, int, float)? spot = null,
        IEnumerable<SavedItem>? items = null, bool cost = false)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Mana: 30), walkSpeed: 10,
            area: Poe2Areas.ById(area), itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Scroll.Id] = Scroll }, items: items)
        {
            TownPortalOn = true, PortalCharacter = character, PortalInstance = instance, TownPortalSpot = spot, TownPortalCostsScroll = cost,
        };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    // Ticks the session every frame from `from` to `to` (seconds), collecting what it sends.
    static List<byte[]> Run(InstanceSessionPoe2 session, double from, double to)
    {
        var sent = new List<byte[]>();
        for (double t = from; t <= to + 1e-9; t += InstanceSessionPoe2.FrameMs / 1000.0) sent.AddRange(session.Tick(t));
        return sent;
    }

    [Fact]
    public void The_hud_message_is_framed_at_three_bytes_and_catalogued()
    {
        var split = InstanceSessionPoe2.Split(Convert.FromHexString("00D000" + "001C00DEADBEEF"), out int rest);
        Assert.Equal(["00D000", "001C00DEADBEEF"], split.Select(Convert.ToHexString));
        Assert.Equal(10, rest);
        Assert.Equal(Poe2ClientMessages.Handling.Handled, Poe2ClientMessages.Of(TownPortalPoe2.CreateId)!.Handling);
        Assert.True(TownPortalPoe2.IsCreate(Create));
    }

    [Fact]
    public void The_cast_is_the_basic_action_town_portal()
    {
        // ActionTypes BasicTownPortal HASH16 38745 (0x9759) with bit 29, as 0x142198dc0 builds the Actor's basic-action
        // skills; the client's own Interaction is 0x2000C266 the same way. 0x1759 (PoE1's & 0x3fff) named no skill.
        Assert.Equal(0x20009759u, TownPortalPoe2.CastSkillId);
        Assert.Equal(0x2000C266u, ActorSkillsPoe2.BasicActionId(49766));
        Assert.Equal(InstanceNpcsPoe2.InteractSkillId, ActorSkillsPoe2.BasicActionId(49766));
    }

    [Fact]
    public void The_cast_message_names_the_basic_action_in_place()
    {
        var session = Session("PortalBytes" + Guid.NewGuid());
        var action = Assert.Single(session.Handle(Create, 1));
        // 0x1c8, the player, header, flags 0x0408, from (200, 200), target (200, 200), skill 0x20009759, sequence 0xffff, 00.
        string cell = Convert.ToHexString(Compact(200));
        Assert.Equal("01C8" + session.PlayerId.ToString("X8") + "00000000" + "00" + "0000" + "0408"
            + cell + cell + cell + cell + "20009759" + "FFFF" + "00", Convert.ToHexString(action));
    }

    [Fact]
    public void Presses_during_the_cast_are_ignored_until_its_lock_ends()
    {
        string who = "PortalSpam" + Guid.NewGuid();
        var session = Session(who);
        Assert.Single(session.Handle(Create, 1));
        Run(session, 1, 1.2);
        Assert.Empty(session.Handle(Create, 1.2));                       // before the contact
        var opened = Run(session, 1.2, 2.6);
        Assert.Single(opened, m => Is(m, InstanceProtocolPoe2.CreateObjectId));
        uint first = session.TownPortal!.Value.Id;
        Assert.Empty(session.Handle(Create, 2.6));                       // after the contact, inside lock_cancelling
        Assert.Empty(session.Handle(Create, 1 + TownPortalPoe2.CastLockSeconds - 0.01));
        Assert.DoesNotContain(Run(session, 2.6, 3.4), m => Is(m, InstanceProtocolPoe2.CreateObjectId));
        Assert.Equal(first, session.TownPortal!.Value.Id);

        Assert.Single(session.Handle(Create, 1 + TownPortalPoe2.CastLockSeconds + 0.01));   // a new cast after the lock
    }

    [Fact]
    public void The_list_is_the_route_flags_device_and_entries_as_its_reader()
    {
        var m = TownPortalPoe2.List([new(0x1234, 0x3f70, "Ab"), new(0x99, 0)]);
        Assert.Equal("00B2" + "00" + "00" + "00" + "00" + "00000000" + "0000" + "00" + "00" + "02"
            + "00001234" + "3F70" + "0000" + "00" + "00" + "00" + Convert.ToHexString(new GameServer.Core.Protocol.Login.LoginWriter().WStr("Ab").ToArray()) + "0000"
            + "00000099" + "0000", Convert.ToHexString(m));
    }

    [Fact]
    public void The_portal_object_is_multiplex_portal_with_its_components_in_the_builds_order()
    {
        var blob = new PortalObjectPoe2(10, 20, PortalObjectPoe2.PlayerPortal).Blob();
        Assert.Equal("02" + "00" + "0A000000" + "14000000" + "00000000" + "0000" + "000000"   // flags, base data, Positioned
            + (GameServer.Core.Protocol.Poe2Build.Is100
                // 1.0: Animated, then StateMachine with portal, map_device_index, map_device_large, is_interactable, portal_state
                // and the comment after it (the client's sixth state)
                ? "00" + "0600" + Convert.ToHexString([.. Compact(1), 2, .. Compact(-1), 2, .. Compact(0), 2, .. Compact(1), 2, .. Compact(2), 2,
                    .. Compact(0), 2])
                : "0400" + Convert.ToHexString([.. Compact(1), 2, .. Compact(1), 2, .. Compact(-1), 2, .. Compact(0), 2]) + "00")
            + "01" + "01" + "02" + (Poe2Build.Is101 ? "01" : "00") + "00", Convert.ToHexString(blob));   // Portal, Transitionable, MinimapIcon, InteractionAction, tasks
    }

    static byte[] Compact(int v)
    {
        var w = new GameServer.Core.Protocol.Login.LoginWriter();
        InstanceProtocol.CompactInt(w, v);
        return w.ToArray();
    }

    [Fact]
    public void The_hud_button_casts_then_opens_a_portal_to_the_camp_beside_the_player()
    {
        string who = "PortalCast" + Guid.NewGuid();
        var session = Session(who);

        var cast = session.Handle(Create, 1);
        var action = Assert.Single(cast);
        Assert.True(Is(action, InstanceSkillsPoe2.ActionStartedId));
        Assert.Equal(TownPortalPoe2.CastSkillId, BinaryPrimitives.ReadUInt32BigEndian(action.AsSpan(action.Length - 7)));

        Assert.DoesNotContain(Run(session, 1, 2.4), m => Is(m, InstanceProtocolPoe2.CreateObjectId));
        var opened = Run(session, 2.5, 3.4);
        var create = Assert.Single(opened, m => Is(m, InstanceProtocolPoe2.CreateObjectId));
        Assert.Equal(PortalType, BinaryPrimitives.ReadUInt32BigEndian(create.AsSpan(13)));
        var lists = opened.Where(m => Is(m, TownPortalPoe2.ListId)).ToList();
        Assert.Equal(2, lists.Count);   // after the create, and once more
        Assert.True(opened.IndexOf(create) < opened.IndexOf(lists[0]));
        Assert.Equal(TownPortalPoe2.List([new(ObjectOf(create), Camp, who)]), lists[0]);

        var open = Poe2TownPortals.Of(who)!;
        Assert.Equal(new Poe2TownPortals.Open(Clearfell, 7, 203, 200, Camp), open);
        Assert.Equal((ObjectOf(create), 203, 200, Camp), session.TownPortal);
    }

    [Fact]
    public void In_a_town_nothing_is_cast_or_opened()
    {
        string who = "PortalTown" + Guid.NewGuid();
        var session = Session(who, area: "G1_town");
        Assert.Empty(session.Handle(Create, 1));
        Assert.Empty(Run(session, 1, 3));
        Assert.Null(Poe2TownPortals.Of(who));
    }

    [Fact]
    public void A_second_portal_closes_the_first()
    {
        string who = "PortalTwice" + Guid.NewGuid();
        var session = Session(who);
        session.Handle(Create, 1);
        Run(session, 1, 3.5);
        uint first = session.TownPortal!.Value.Id;

        session.Handle(Create, 4);
        var sent = Run(session, 4, 5.6);
        Assert.Contains(TownPortalPoe2.List([new(first, 0)]), sent);
        Assert.Contains(sent, m => Is(m, InstanceProtocolPoe2.RemoveObjectId) && ObjectOf(m) == first);
        Assert.NotEqual(first, session.TownPortal!.Value.Id);
    }

    [Fact]
    public void Taking_the_portal_walks_to_it_and_goes_to_the_camp()
    {
        string who = "PortalTake" + Guid.NewGuid();
        var session = Session(who);
        session.Handle(Create, 1);
        Run(session, 1, 3.5);
        uint id = session.TownPortal!.Value.Id;

        var echo = Assert.Single(session.Handle(Click(id), 4));
        Assert.True(Is(echo, InstanceSkillsPoe2.ActionStartedId));
        var sent = Run(session, 4, 5);

        Assert.Contains(InstanceProtocolPoe2.ChangeArea(Camp), sent);
        Assert.Equal(Camp, session.LeavingTo);
        Assert.Equal(new InstanceSessionPoe2.PortalTravel(0, null), session.LeavingByPortal);
        Assert.NotNull(Poe2TownPortals.Of(who));   // it stays open while the player is in town
    }

    static byte[] Walk(int dx)
    {
        var w = new LoginWriter().U16(InstanceMovementPoe2.DirectionMoveId).U8(0);
        foreach (int v in new[] { dx, 0, 0, 0 }) InstanceProtocol.CompactInt(w, v);
        return w.U8(0).ToArray();
    }

    // A session whose player stands 100 cells west of its open portal and has clicked it at 13 s: ten seconds of approach.
    static InstanceSessionPoe2 OnTheWayToAPortal(string who)
    {
        var session = Session(who + Guid.NewGuid());
        session.Handle(Create, 1);
        Run(session, 1, 3);
        session.Handle(Walk(-90), 3);
        Run(session, 3, 13);
        session.Handle(Walk(0), 13);
        Assert.Equal((100, 200), session.Walk.Cell(13));
        Assert.Single(session.Handle(Click(session.TownPortal!.Value.Id), 13));
        return session;
    }

    [Fact]
    public void Walking_away_drops_the_approach_to_a_portal()
    {
        var session = OnTheWayToAPortal("PortalLeft");
        Run(session, 13, 15);
        session.Handle(Walk(-90), 15);

        // Back from where two seconds of the approach have brought the player, and no transfer when it would have arrived.
        Assert.Equal((120, 200), session.Walk.Cell(15));
        Assert.DoesNotContain(InstanceProtocolPoe2.ChangeArea(Camp), Run(session, 15, 30));
        Assert.Null(session.LeavingTo);
        Assert.NotNull(session.TownPortal);
        Assert.Equal((-30, 200), session.Walk.Cell(30));
    }

    [Fact]
    public void A_player_who_dies_on_the_way_does_not_take_the_portal()
    {
        var session = OnTheWayToAPortal("PortalDead");
        typeof(InstanceSessionPoe2).GetField("_playerLife", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(session, 0);
        Run(session, 13, 30);
        Assert.Null(session.LeavingTo);
    }

    [Fact]
    public void The_camp_shows_the_portal_back_at_its_marker_listed_before_its_create()
    {
        string who = "PortalBack" + Guid.NewGuid();
        Poe2TownPortals.Set(who, new(Clearfell, 7, 300, 310, Camp));
        var session = Session(who, area: "G1_town", instance: 1, spot: (306, 250, 4.6f));

        var sent = Run(session, 0, 1);
        int create = sent.FindIndex(m => Is(m, InstanceProtocolPoe2.CreateObjectId));
        Assert.True(create > 0);
        uint id = ObjectOf(sent[create]);
        Assert.Equal(TownPortalPoe2.List([new(id, Clearfell, who)]), sent[create - 1]);
        Assert.Equal((id, 306, 250, Clearfell), session.TownPortal);

        session.Handle(Click(id), 2);
        var back = Run(session, 2, 14);
        Assert.Contains(InstanceProtocolPoe2.ChangeArea(Clearfell), back);
        Assert.Equal(new InstanceSessionPoe2.PortalTravel(7, (300, 310)), session.LeavingByPortal);
        Assert.Null(Poe2TownPortals.Of(who));   // the portal closes once taken back
    }

    [Fact]
    public void The_portal_stands_again_in_its_own_instance_only()
    {
        string who = "PortalAgain" + Guid.NewGuid();
        Poe2TownPortals.Set(who, new(Clearfell, 7, 210, 220, Camp));

        var same = Session(who, instance: 7);
        Assert.Contains(Run(same, 0, 1), m => Is(m, InstanceProtocolPoe2.CreateObjectId));
        Assert.Equal(210, same.TownPortal!.Value.X);

        var other = Session(who, instance: 8);
        Assert.DoesNotContain(Run(other, 0, 1), m => Is(m, InstanceProtocolPoe2.CreateObjectId));
        Assert.Null(other.TownPortal);
    }

    static readonly (int, int, float) Marker = (206, 200, 4.6f);

    // Opens a portal in the session with the HUD button, from `at` on, and returns what the character then has open.
    static Poe2TownPortals.Open OpenPortal(InstanceSessionPoe2 session, string who, double at)
    {
        Assert.Single(session.Handle(Create, at));
        Run(session, at, at + 2.5);
        return Poe2TownPortals.Of(who)!;
    }

    // Clicks the portal standing in the session and walks the few cells to it.
    static List<byte[]> TakeStanding(InstanceSessionPoe2 session, double at)
    {
        session.Handle(Click(session.TownPortal!.Value.Id), at);
        return Run(session, at, at + 2);
    }

    [Fact]
    public void A_trip_through_the_portal_returns_once_to_its_own_instance()
    {
        string who = "PortalTrip" + Guid.NewGuid(), friend = "PortalFriend" + Guid.NewGuid();
        // Two characters in the same area, each in an instance of its own.
        Poe2TownPortals.Open mine = OpenPortal(Session(who, instance: 7), who, 1), theirs = OpenPortal(Session(friend, instance: 8), friend, 1);
        Assert.Equal((7ul, 8ul), (mine.Instance, theirs.Instance));

        // Out: the default choice of town instance, by the portal back.
        var field = Session(who, instance: 7);
        Run(field, 0, 1);
        Assert.Contains(InstanceProtocolPoe2.ChangeArea(Camp), TakeStanding(field, 1));
        Assert.Equal(new InstanceSessionPoe2.PortalTravel(0, null), field.LeavingByPortal);
        Assert.Equal(mine, Poe2TownPortals.Of(who));

        // Back: the instance the portal was opened in, at its cell.
        InstanceSessionPoe2 town = Session(who, area: "G1_town", instance: 1, spot: Marker), again = Session(who, area: "G1_town", instance: 1, spot: Marker);
        Run(town, 0, 1);
        Run(again, 0, 1);
        Assert.Contains(InstanceProtocolPoe2.ChangeArea(Clearfell), TakeStanding(town, 1));
        Assert.Equal(new InstanceSessionPoe2.PortalTravel(7, (mine.X, mine.Y)), town.LeavingByPortal);
        Assert.Null(Poe2TownPortals.Of(who));

        // A second time: the same session, one that still shows the portal, and one entered since.
        Assert.DoesNotContain(TakeStanding(town, 4), m => Is(m, InstanceProtocolPoe2.ChangeAreaId));
        Assert.DoesNotContain(TakeStanding(again, 4), m => Is(m, InstanceProtocolPoe2.ChangeAreaId));
        Assert.Null(again.LeavingTo);
        var later = Session(who, area: "G1_town", instance: 1, spot: Marker);
        Run(later, 0, 1);
        Assert.Null(later.TownPortal);

        // The other character's portal was never touched, and leads to its own instance.
        Assert.Equal(theirs, Poe2TownPortals.Of(friend));
        var other = Session(friend, area: "G1_town", instance: 1, spot: Marker);
        Run(other, 0, 1);
        TakeStanding(other, 1);
        Assert.Equal(8ul, other.LeavingByPortal!.Instance);
    }

    [Theory]
    [InlineData("G1_2", 8ul)]   // the same area in another instance
    [InlineData("G1_2", 7ul)]   // the same instance, another cell
    [InlineData("G1_4", 9ul)]   // another area
    public void A_late_click_on_a_replaced_portal_back_leaves_the_new_one_open(string area, ulong instance)
    {
        string who = "PortalLate" + Guid.NewGuid();
        Poe2TownPortals.Set(who, new(Clearfell, 7, 300, 310, Camp));
        var town = Session(who, area: "G1_town", instance: 1, spot: Marker);
        Run(town, 0, 1);
        town.Handle(Click(town.TownPortal!.Value.Id), 1);

        // The character's portal is replaced while the click is still on its way.
        var replacement = OpenPortal(Session(who, area, instance), who, 1);
        Assert.DoesNotContain(Run(town, 1, 3), m => Is(m, InstanceProtocolPoe2.ChangeAreaId));
        Assert.Null(town.LeavingTo);
        Assert.Equal(replacement, Poe2TownPortals.Of(who));

        // The new portal still brings the character back to where it stands.
        var now = Session(who, area: "G1_town", instance: 1, spot: Marker);
        Run(now, 0, 1);
        TakeStanding(now, 1);
        Assert.Equal(new InstanceSessionPoe2.PortalTravel(instance, (replacement.X, replacement.Y)), now.LeavingByPortal);
    }

    [Fact]
    public void A_late_click_on_a_replaced_field_portal_does_nothing()
    {
        string who = "PortalField" + Guid.NewGuid();
        var session = Session(who);
        OpenPortal(session, who, 1);
        uint first = session.TownPortal!.Value.Id;
        var second = OpenPortal(session, who, 5);
        Assert.NotEqual(first, session.TownPortal!.Value.Id);

        session.Handle(Click(first), 8);
        Assert.DoesNotContain(Run(session, 8, 10), m => Is(m, InstanceProtocolPoe2.ChangeAreaId));
        Assert.Null(session.LeavingTo);
        Assert.Equal(second, Poe2TownPortals.Of(who));
    }

    [Fact]
    public void Only_one_call_closes_a_portal()
    {
        string who = "PortalClose" + Guid.NewGuid();
        Poe2TownPortals.Open old = new(Clearfell, 7, 300, 310, Camp), replacement = old with { Instance = 8 };
        Poe2TownPortals.Set(who, replacement);
        Assert.False(Poe2TownPortals.Close(who, old));
        Assert.Equal(replacement, Poe2TownPortals.Of(who));

        var closed = new bool[8];
        Parallel.For(0, closed.Length, i => closed[i] = Poe2TownPortals.Close(who, replacement));
        Assert.Single(closed, c => c);
        Assert.Null(Poe2TownPortals.Of(who));
        Assert.False(Poe2TownPortals.Close(who));
        Assert.False(Poe2TownPortals.Close(null));
    }

    [Fact]
    public void The_return_lands_on_walkable_ground_at_the_portal()
    {
        var at = (X: 300, Y: 310);
        Assert.Equal(at, Poe2TownPortals.Beside(at, (_, _) => true));
        var near = Poe2TownPortals.Beside(at, (x, y) => x >= 302);
        Assert.Equal(302, near.X);
        Assert.InRange(near.Y, 308, 312);
    }

    [Fact]
    public void A_portal_scroll_used_from_the_inventory_is_spent_and_opens_the_portal()
    {
        string who = "PortalScroll" + Guid.NewGuid();
        var session = Session(who, items: [new SavedItem(Main, 0, 0, Scroll.Hash, 3)]);
        uint scroll = session.MainInventory.Single().Id;
        var use = new byte[11];
        use[1] = 0x70;
        BinaryPrimitives.WriteUInt32BigEndian(use.AsSpan(3), Main);
        BinaryPrimitives.WriteUInt32BigEndian(use.AsSpan(7), scroll);

        var sent = session.Handle(use, 1);
        Assert.Contains(sent, m => m[1] == 0xde);   // the stack's change
        Assert.Contains(sent, m => Is(m, InstanceSkillsPoe2.ActionStartedId));
        Assert.Equal((ushort)2, session.MainInventory.Single().Item.StackSize);
        Run(session, 1, 3);
        Assert.NotNull(session.TownPortal);
    }

    [Fact]
    public void With_the_scroll_cost_the_button_needs_a_scroll()
    {
        var none = Session("PortalCostNone" + Guid.NewGuid(), cost: true);
        Assert.Empty(none.Handle(Create, 1));

        var one = Session("PortalCostOne" + Guid.NewGuid(), cost: true, items: [new SavedItem(Main, 0, 0, Scroll.Hash, 1)]);
        var sent = one.Handle(Create, 1);
        Assert.Contains(sent, m => Is(m, InstanceSkillsPoe2.ActionStartedId));
        Assert.Empty(one.MainInventory);
    }

    [Fact]
    public void Off_the_message_is_framed_and_ignored()
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100), walkSpeed: 10,
            area: Poe2Areas.ById("G1_2")) { PortalCharacter = "PortalOff" };
        session.Handle(AreaGenerated, 0);
        Assert.Empty(session.Handle(Create, 1));
        Assert.Empty(Run(session, 1, 3));
    }

    [Fact]
    public void The_town_of_an_area_is_its_acts()
    {
        Assert.Equal("G1_town", Poe2TownPortals.TownFor(Poe2Areas.ById("G1_4"))!.Id);
        Assert.Null(Poe2TownPortals.TownFor(Poe2Areas.ById("G1_town")));
        Assert.Equal((306, 250, 4.6f), Poe2TownPortals.Spot([new("Metadata/MiscellaneousObjects/Waypoint", null, null, 282, 252, 0),
            new(Poe2TownPortals.MarkerType, null, null, 306, 250, 4.6f)]));
    }
}
