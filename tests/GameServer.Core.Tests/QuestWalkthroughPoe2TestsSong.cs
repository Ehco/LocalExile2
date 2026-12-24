using System.Text.Json;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2: Una's song opens the Grim Tangle's roots 8 seconds after it starts, not with it (the Delay of her
/// option's script, NPCTalk 163 of build 27491293), and a player who does not stay for it is not shut out.</summary>
public class QuestWalkthroughPoe2TestsSong
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Continue = Convert.FromHexString("00A400");
    static byte[] Option(int index) => Convert.FromHexString("00A100" + index.ToString("X2"));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    const string Released = "TreeOfSoulsMentorReleased", Summoned = "UnaGrimTangleSummonAllySummoned", Song = "UnaGrimTangleOpenRoots",
        Unblocked = "GrimTangleRootsUnblocked", Roots = "Metadata/QuestObjects/Four_Act1/GrimTangleRootsBlocking";

    static JsonElement[] State(params object[] values) => [.. values.Select(v => JsonSerializer.SerializeToElement(v))];

    // Her option as the 1.0 table has it: the flag of the song at once, the roots' flag for every player 8 seconds later.
    const string SongScript = """
        ForEachPlayer( ( player ) { IfQuestFlagSet( player, TreeOfSoulsMentorReleased, (){ player.SetQuestFlag( UnaGrimTangleOpenRoots ); } ); } );
        Delay( 2.0, {ForEachOfType( "Metadata/QuestObjects/Four_Act1/GrimTangleRoots", (){ DirtyStateMachine(); } );});
        DirtyStateMachine();
        triggerer.FinishNPCChat();
        Delay( 8.0, { ForEachPlayer( ( player ) { IfQuestFlagSet( player, TreeOfSoulsMentorReleased, (){ player.SetQuestFlag( GrimTangleRootsUnblocked ); } ); } ); } );
        """;

    static readonly Poe2ServerObjects.ObjectType SummonPoint = new(Poe2QuestObjects.SummonAllyGrimTangle,
        ["Positioned", "InteractionAction", "Animated", "StateMachine", "MinimapIcon", "BaseEvents", "ControlZone"], null,
        [State("activated", 0), State("visible", 1), State("initial_hide", 1)]);

    static Poe2ServerObjects.ObjectType Una(string script = SongScript, string[]? excludes = null) => new(Poe2QuestObjects.UnaGrimTangle,
        ["Positioned", "Animated", "BaseEvents", "InteractionAction", "NPC", "MinimapIcon", "Transitionable", "StateMachine"], null,
        [State("spawned", 0), State("sing", 0)], [State("sing", 1, Song)],
        Talk: [new(0, "Quests", Requires: [Released], Excludes: excludes ?? [Song], Start: [Song], Finish: Song, Script: script, Voiced: true)],
        NpcRow: 286);

    static readonly Poe2ServerObjects.ObjectType RootsType = new(Roots, ["Positioned", "BaseEvents", "Animated"], "r.ao",
        Blocking: new Poe2QuestBlocking.Keys(6, Unblock: Unblocked));

    static readonly Poe2Quests Quests = new([Released, Summoned, Song, Unblocked, "Other"], [new("G1_town", 0x3f70, 1, true)]);

    sealed class Saved { public List<IReadOnlyCollection<string>> Flags = []; }

    // The Grim Tangle's entrance: the player south of the four roots, Una beside it, the way on to the Cemetery north of
    // them. The ids: the exit first, then the summon point 0x1002, Una 0x1003, the roots.
    static InstanceSessionPoe2 Session(Saved saved, IEnumerable<string>? flags = null, Poe2ServerObjects.ObjectType? una = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 426, GridY: 345, Life: 58), walkSpeed: 10,
            exits: [new AreaTransitionObjectPoe2(426, 290, Poe2Areas.ById("G1_7")!.Hash)],
            serverObjects: [Poe2ServerObjects.Of(SummonPoint, 432, 345), Poe2ServerObjects.Of(una ?? Una(), 432, 345),
                .. new[] { 408, 417, 426, 435 }.Select(x => Poe2ServerObjects.Of(RootsType, x, 330))],
            questFlags: flags ?? [Released, Summoned], quests: Quests, area: Poe2Areas.ById("G1_6"),
            onQuestFlags: list => saved.Flags.Add([.. list]));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    // Una talked to from `at`: her lines heard until Continue, 6 seconds later, which starts the song.
    static IReadOnlyList<byte[]> Sing(InstanceSessionPoe2 session, double at)
    {
        session.Handle(Click(0x1003), at);
        session.Handle(InstanceCombatPoe2Tests.Release, at);
        session.Tick(at + 3);
        session.Handle(Option(0), at + 4);
        return session.Handle(Continue, at + 6);
    }

    static byte[] FlagsMessage(InstanceSessionPoe2 session) =>
        InstanceQuestsPoe2.PlayerQuestFlags(InstanceSessionPoe2.DefaultPlayerId, Quests.FlagRows(session.QuestFlags));

    [Fact]
    public void The_roots_open_eight_seconds_into_the_song_and_the_way_on_with_them()
    {
        var saved = new Saved();
        var session = Session(saved);

        Sing(session, 0);                                          // the song from 6 s on

        Assert.Contains(Song, session.QuestFlags);
        Assert.Equal(1, session.ServerObjects[1].State("sing"));
        Assert.DoesNotContain(Unblocked, session.QuestFlags);
        Assert.All(saved.Flags, f => Assert.DoesNotContain(Unblocked, f));

        // Walking north at once: held in front of the roots (their footprint starts at 336) until the cue.
        session.Walk.Place(426, 345, 6);
        session.Walk.Turn(0, -1, 6);
        for (double now = 6.1; now < 13.95; now += 0.1) session.Tick(now);
        Assert.Equal((426, 337), session.Walk.Cell(13.95));
        Assert.True(session.QuestBlocked(426, 330));
        Assert.Null(session.LeavingTo);
        int saves = saved.Flags.Count;

        var cue = session.Tick(14);

        Assert.Contains(Unblocked, session.QuestFlags);
        Assert.Equal([FlagsMessage(session)], cue);                // the client opens its own collision from this
        Assert.Equal(saves + 1, saved.Flags.Count);
        Assert.Contains(Unblocked, saved.Flags[^1]);
        Assert.False(session.QuestBlocked(426, 330));

        // The walk goes on through them to the exit.
        var walked = new List<byte[]>();
        for (double now = 14.1; now < 22 && session.LeavingTo is null; now += 0.1) walked.AddRange(session.Tick(now));
        Assert.Equal(Poe2Areas.ById("G1_7")!.Hash, session.LeavingTo);
        Assert.DoesNotContain(FlagsMessage(session), walked);      // once
        Assert.Equal(saves + 1, saved.Flags.Count);
    }

    [Fact]
    public void Asking_again_neither_restarts_nor_hurries_the_cue()
    {
        var saved = new Saved();
        var session = Session(saved);
        session.Handle(Click(0x1003), 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        session.Tick(3);
        session.Handle(Option(0), 4);
        session.Handle(Option(0), 5);                              // twice before her lines end
        session.Handle(Continue, 6);
        session.Handle(Continue, 6.5);                             // and twice after
        int saves = saved.Flags.Count;

        Sing(session, 6.6);                                        // and once more during the song: 12.6
        Assert.Equal(saves, saved.Flags.Count);

        Assert.DoesNotContain(FlagsMessage(session), session.Tick(13.9));
        Assert.DoesNotContain(Unblocked, session.QuestFlags);
        session.Tick(14);
        Assert.Contains(Unblocked, session.QuestFlags);
        for (double now = 14.1; now < 30; now += 0.1) session.Tick(now);
        Assert.Equal(saves + 1, saved.Flags.Count);
    }

    [Fact]
    public void A_player_who_left_during_the_song_finds_the_roots_open()
    {
        var saved = new Saved();
        var left = Session(saved);
        Sing(left, 0);
        left.LeaveFor(Poe2Areas.ById("G1_town")!.Hash);
        for (double now = 6.1; now < 20; now += 0.1) left.Tick(now);
        Assert.DoesNotContain(Unblocked, saved.Flags[^1]);         // the song was not heard to the cue

        // Una's option is gone with her flag, so nothing else could open them.
        var back = new Saved();
        var session = Session(back, saved.Flags[^1]);
        Assert.False(session.ServerObjects[1].Talks[0].Available(session.QuestFlags));
        Assert.Contains(Unblocked, session.QuestFlags);
        Assert.False(session.QuestBlocked(426, 330));
        Assert.Contains(Unblocked, back.Flags[^1]);

        // And the next time there is nothing left to set.
        var third = new Saved();
        Assert.False(Session(third, back.Flags[^1]).QuestBlocked(426, 330));
        Assert.Empty(third.Flags);
    }

    [Fact]
    public void Entering_opens_nothing_before_the_song()
    {
        var saved = new Saved();
        var session = Session(saved);
        for (double now = 0.1; now < 20; now += 0.1) session.Tick(now);

        Assert.DoesNotContain(Unblocked, session.QuestFlags);
        Assert.True(session.QuestBlocked(426, 330));
    }

    [Fact]
    public void An_option_that_can_be_picked_again_sets_nothing_on_entering()
    {
        // Aoife's (NPCTalk 2128): AoifeHide 3.4 s after she leaves, and nothing excludes her option.
        const string Leaves = "triggerer.FinishNPCChat(); SetStateTo(depart, 1); Delay( 3.4, { triggerer.SetQuestFlag( Other ); } );";
        var session = Session(new Saved(), [Released, Summoned, Song], Una(Leaves, excludes: []));
        Assert.DoesNotContain("Other", session.QuestFlags);

        Sing(session, 0);                                          // the script at 6 s: due at 9.4
        session.Handle(Click(0x1003), 6.1);
        session.Handle(InstanceCombatPoe2Tests.Release, 6.1);
        session.Tick(7);
        session.Handle(Option(0), 7.1);
        session.Handle(Continue, 8);                               // and again: the first one's time stands
        session.Tick(9.3);
        Assert.DoesNotContain("Other", session.QuestFlags);
        session.Tick(9.5);
        Assert.Contains("Other", session.QuestFlags);
    }

    [Theory]
    [InlineData("triggerer.FinishNPCChat(); triggerer.SetQuestFlag( Other );", 0)]
    [InlineData("triggerer.FinishNPCChat(); triggerer.Delay( 1, {SetQuestFlag(Other);});", 1)]
    [InlineData("Delay( 2.5, { if( x ) { y(); } } ); triggerer.FinishNPCChat(); SetQuestFlag( Other );", 0)]
    [InlineData("triggerer.FinishNPCChat(); Delay( 4, { DirtyStateMachine(); Delay( 5, { SetQuestFlag( Other ); } ); } );", 9)]
    [InlineData("triggerer.FinishNPCChat(); Delay( 4, { Delay( 5, { DirtyStateMachine(); } ); SetQuestFlag( Other ); } );", 4)]
    public void A_script_sets_a_flag_when_the_delays_around_it_are_over(string script, double seconds)
    {
        var session = Session(new Saved(), una: Una(script));
        Sing(session, 0);

        if (seconds > 0)
        {
            session.Tick(6 + seconds - 0.05);
            Assert.DoesNotContain("Other", session.QuestFlags);
            session.Tick(6 + seconds + 0.05);
        }
        Assert.Contains("Other", session.QuestFlags);
    }
}
