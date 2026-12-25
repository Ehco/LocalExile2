using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>How a character earns The Ziggurat Refuge without Game_POE2_ENDGAME_OPEN: Doryani's "A Chance to Rebuild" after
/// the Beast (NPCTalk of build 27491293, the only option that gives one of <see cref="Poe2Endgame.UnlockFlags"/>;
/// Agents/docs/poe2-endgame-unlock.md).</summary>
[Collection(nameof(LaterActsPoe2Tests))]   // both change Poe2Areas' static tables
public class EndgamePoe2TestsUnlock : IDisposable
{
    static readonly Poe2Areas.Area Hub = new("G_Endgame_Town", 6510, 65, [], Town: true, Act: 10);
    static readonly Poe2Areas.Area Nexus = new("G6_6_2", 0xcdd8, 64, ["G6_6_1", "G_Endgame_Town"], Act: 6);
    static readonly Poe2Areas.Area Town = new("G6_town", 0xa973, 64, ["G6_1"], Town: true, Act: 6);
    const string Given = "DoryaniGoToZigguratEndgameSeen", Spoken = "A6BeastDoryaniSpokenTo", Visited = "Visited-G_Endgame_Town", Travelled = "TravelledToEGZiggurat";

    // Every flag of The Edge of Oblivion's last steps, but the one that opens the hub.
    static readonly string[] Late = ["Visited-G6_6_2", "Act6BeastBossSeen", "Act6BeastKilledJustNow", "A6BeastMovedToBeach", "Beast_Killed", "InterludesComplete3"];

    static readonly Poe2Quests Quests = new([.. Late, Given, Spoken, Visited, Travelled, "Visited-G6_Town"], [],
        entered: new Dictionary<string, string[]> { ["G_Endgame_Town"] = [Visited], ["G6_6_2"] = ["Visited-G6_6_2"], ["G6_town"] = ["Visited-G6_Town"] },
        granted: new Dictionary<string, string[]> { ["G_Endgame_Town"] = [Given] });

    static readonly Poe2ServerObjects.ObjectType Doryani = new("Metadata/NPC/Four_Act6/DoryaniEndgameTransition",
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon"],
        Talk: [new(0, "Quests", Excludes: [Spoken], Start: [Spoken], Finish: Spoken, Sets: [Given]),
            new(1, "Quests", Requires: [Spoken], Script: "globals.endgame_transition.TriggerInteraction( triggerer );", Sets: [Travelled])], NpcRow: 1153);

    static readonly byte[] HubPin = Convert.FromHexString("005B00196E0000100200"), Continue = Convert.FromHexString("00A400");

    public EndgamePoe2TestsUnlock()
    {
        Poe2Endgame.Reset();
        Poe2Areas.ServeEndgame([Hub]);
        (Poe2Endgame.Rules, Poe2Endgame.Enabled, Poe2Endgame.OpenToAll) =
            (new("G_Endgame_Town", ["Grass"], [], new Dictionary<string, IReadOnlyList<string>>()), true, false);
    }

    public void Dispose()
    {
        Poe2Endgame.Reset();
        Poe2Areas.ServeEndgame([]);
        (Poe2Endgame.Rules, Poe2Endgame.Enabled, Poe2Endgame.OpenToAll) = (null, false, false);
    }

    static InstanceSessionPoe2 Session(Poe2Areas.Area area, IEnumerable<string> flags, List<string[]> saved, bool endgame = true)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, ClassRow: 6), walkSpeed: 10,
            serverObjects: area == Nexus ? [Poe2ServerObjects.Of(Doryani, 210, 200)] : [], questFlags: flags, quests: Quests, area: area,
            onQuestFlags: f => saved.Add([.. f])) { EndgameOn = endgame, EndgameCharacter = "Exile", LaterActsTravel = true };
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return session;
    }

    static IReadOnlyList<byte[]> OpenTalk(InstanceSessionPoe2 session, byte option = 0)
    {
        uint npc = session.ServerObjectId(0);
        session.Handle(Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + npc.ToString("X8") + "000000D2" + "000000C8"), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(1);
        return session.Handle([0, 0xA1, 0, option], 1);
    }

    static bool Leaves(InstanceSessionPoe2 session)
    {
        var sent = session.Handle(HubPin, 2);
        bool travels = sent.Any(m => m.AsSpan().SequenceEqual(InstanceProtocolPoe2.ChangeArea(Hub.Hash)));
        Assert.Equal(travels ? Hub.Hash : null, session.LeavingTo);
        return travels;
    }

    [Fact]
    public void The_last_steps_alone_do_not_open_the_hub()
    {
        Assert.False(Leaves(Session(Town, [], [])));
        Assert.False(Leaves(Session(Town, Late, [])));
        Assert.False(Leaves(Session(Nexus, Late, [])));
        Assert.False(Leaves(Session(Town, [.. Late, Spoken], [])));   // only the option's own flag
    }

    [Fact]
    public void Doryanis_talk_opens_the_hub_once_it_is_heard()
    {
        var saved = new List<string[]>();
        var session = Session(Nexus, Late, saved);
        OpenTalk(session);
        Assert.DoesNotContain(saved, f => f.Contains(Given));
        session.Handle(Continue, 2);
        Assert.Contains(Given, saved[^1]);
        Assert.Contains(Spoken, saved[^1]);
        Assert.True(Leaves(session));
    }

    [Fact]
    public void The_unlock_survives_a_reconnect_before_and_after_the_first_visit()
    {
        var saved = new List<string[]>();
        var session = Session(Nexus, Late, saved);
        OpenTalk(session);
        session.Handle(Continue, 2);

        Assert.True(Leaves(Session(Town, saved[^1], [])));   // back before any visit

        var visit = new List<string[]>();
        Session(Hub, saved[^1], visit);
        Assert.Contains(Visited, visit[^1]);
        Assert.True(Leaves(Session(Town, visit[^1], [])));
        Assert.True(Leaves(Session(Town, [Visited], [])));   // the visit is enough by itself
        Assert.False(Poe2Endgame.OpenToAll);
    }

    static bool Has(IEnumerable<byte[]> sent, byte[] message) => sent.Any(m => m.AsSpan().SequenceEqual(message));

    [Fact]
    public void Travel_to_Utzaal_closes_the_dialogue_and_goes_to_the_hub()
    {
        var saved = new List<string[]>();
        var session = Session(Nexus, Late, saved);
        OpenTalk(session);
        session.Handle(Continue, 2);   // "A Chance to Rebuild" heard: the options again

        var sent = session.Handle([0, 0xA1, 0, 1], 3);
        Assert.True(Has(sent, InstanceNpcsPoe2.Talk(0)));
        Assert.False(Has(sent, InstanceNpcsPoe2.Talk(session.ServerObjectId(0), 1)));   // it has no line to play
        Assert.Equal(InstanceProtocolPoe2.ChangeArea(Hub.Hash), sent[^1]);
        Assert.Equal(Hub.Hash, session.LeavingTo);
        Assert.True(session.LeavingAtWaypoint);
        Assert.Contains(Travelled, saved[^1]);

        // Picked again while leaving: no second change area.
        Assert.False(Has(session.Handle([0, 0xA1, 0, 1], 3), InstanceProtocolPoe2.ChangeArea(Hub.Hash)));

        // After a reconnect the option is there again, with the flag it set.
        Assert.True(Has(OpenTalk(Session(Nexus, saved[^1], []), 1), InstanceProtocolPoe2.ChangeArea(Hub.Hash)));
    }

    [Fact]
    public void Travel_to_Utzaal_waits_for_the_talk_and_the_endgame()
    {
        foreach (var session in new[] { Session(Nexus, Late, []), Session(Nexus, [.. Late, Spoken], []), Session(Nexus, [.. Late, Spoken, Given], [], endgame: false) })
        {
            Assert.False(Has(OpenTalk(session, 1), InstanceProtocolPoe2.ChangeArea(Hub.Hash)));
            Assert.Null(session.LeavingTo);
        }
    }
}
