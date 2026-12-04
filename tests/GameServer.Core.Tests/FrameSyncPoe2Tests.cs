using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The lockstep frames as long as the time they cover (Poe2FrameClock) and the player's own timed work at its
/// time (InstanceSessionPoe2.FrameSync.cs; Agents/docs/poe2-hit-latency.md). The client queues each frame end (wire 0x2f7)
/// with the length the last 0x2f5 (wire 0x2f8) set (intake 0x1421439a0, world +0x124), runs a frame once its accumulator
/// covers that frame's length and caps the accumulator at the next length (0x14213fac0, 0x14213fdca).</summary>
public sealed class FrameSyncPoe2Tests
{
    static readonly byte[] End = InstanceProtocolPoe2.FrameEnd();
    static byte[] Length(byte ms) => InstanceProtocolPoe2.FrameLength(ms);

    [Fact]
    public void A_frame_on_the_beat_is_just_its_end()
    {
        var clock = new Poe2FrameClock(10.0);
        Assert.Equal([End], clock.End(10.033));
        Assert.Equal(10.033, clock.WorldEnd, 9);
        Assert.Equal(InstanceSessionPoe2.FrameMs, clock.Setting);
    }

    [Fact]
    public void A_longer_frame_carries_its_length_and_a_shorter_one_goes_back_to_the_beat()
    {
        var clock = new Poe2FrameClock(0);
        // 34 ms since the start: the client's +0x124 is set to 34 for this end and stays (a longer cap does no harm).
        Assert.Equal([Length(34), End], clock.End(0.0345));
        Assert.Equal(34, clock.Setting);
        // 31 ms more: set, ended, and back to the beat, so a client waiting for frames banks a whole beat (0x14213fdca).
        Assert.Equal([Length(31), End, Length(33)], clock.End(0.0655));
        Assert.Equal(33, clock.Setting);
        // The half milliseconds are carried, not lost: 65 ms of world for 65.5 ms of time, then 33 at 98.6.
        Assert.Equal(0.065, clock.WorldEnd, 9);
        Assert.Equal([End], clock.End(0.0986));
    }

    [Fact]
    public void Answers_go_in_a_frame_of_their_own_one_millisecond_long()
    {
        var clock = new Poe2FrameClock(0);
        byte[] answer = [0x01, 0xc8, 0xaa];
        // 20.4 ms into the beat: the frame in progress ends 1 ms short (19 ms), the answer, a 1 ms frame, the beat again.
        var sent = clock.Flush(0.0204, [answer]);
        Assert.Equal([Length(19), End, Length(33), answer, Length(1), End, Length(33)], sent);
        Assert.Equal(0.020, clock.WorldEnd, 9);
        // The beat's next end covers the rest: 33 ms after the start, 13 ms.
        Assert.Equal([Length(13), End, Length(33)], clock.End(0.0331));
        Assert.Equal(0.033, clock.WorldEnd, 9);
    }

    [Fact]
    public void Answers_right_after_a_frame_end_need_no_frame_before_them()
    {
        var clock = new Poe2FrameClock(0);
        clock.End(0.033);
        byte[] answer = [0x00, 0x64];
        Assert.Equal([answer, Length(1), End, Length(33)], clock.Flush(0.0335, [answer]));
        Assert.Empty(clock.Flush(0.04, []));
    }

    [Fact]
    public void A_stall_longer_than_a_frame_can_say_is_sent_over_the_next_frames()
    {
        var clock = new Poe2FrameClock(0);
        Assert.Equal([Length(255), End], clock.End(0.300));
        Assert.Equal([Length(45), End], clock.End(0.300));
        Assert.Equal(0.300, clock.WorldEnd, 9);
    }

    // ---- The player's due work -------------------------------------------------------------------------------------

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] LetGo = Convert.FromHexString("01AC00");
    const string Witch = "Metadata/Characters/Int/IntFour";
    const uint Spark = InstanceGemsPoe2.FirstGemSkillId;
    const double SparkRelease = 0.386 * 0.7 / 0.75;   // Spark's contact at 386 ms of its 750 ms clip, asked for 0.7 s

    static readonly string Clips = $$"""
        {
          "animations": {"Spark": [299, true]},
          "effects": {"SparkPlayer": "Spark"},
          "stances": [],
          "classes": {"{{Witch}}": "IntFour.act"},
          "characters": {"IntFour.act": {"Unarmed": {"Spark": 0} } },
          "chains": [[[{"clip": "spark|02"}]]],
          "clips": {"spark|02": {"length": 750, "contact": [386], "lock": [[300, 700]]} }
        }
        """;

    // A Witch with Spark whose release (cast start + contact) is recorded, as the spell engine schedules it.
    static (InstanceSessionPoe2 Session, List<double> Releases) Caster()
    {
        var gem = SpellsPoe2Tests.SpellGem("SparkPlayer", ["Spell", "Projectile"], 700, [new("SparkPlayer", [], [], [])], mana: 5) with { Row = 900 };
        var table = new Poe2Gems([gem], []);
        int[] slots = [Poe2Gems.Encode(900, 1, 0)];
        var witch = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50, Mana: 100, ClassRow: 1,
            Skills: [.. witch, .. InstanceGemsPoe2.Skills(table, slots, InstanceGemsPoe2.HandOf(witch))]);
        var session = new InstanceSessionPoe2(player, random: new Random(1), gems: slots, gemTable: table)
        {
            PlayerClips = Poe2PlayerClips.Parse(Clips),
            QueuePlayerActions = true,
        };
        session.Handle(AreaGenerated, 0);
        var releases = new List<double>();
        session.OverrideSkill("SparkPlayer", new SkillBehaviourPoe2((s, cast) =>
        {
            s.Schedule(cast.Start + SparkRelease, t => { releases.Add(t); return []; }, cancellable: true);
            return [];
        }));
        return (session, releases);
    }

    static byte[] Press(uint skill, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8"));

    static int Starts(IEnumerable<byte[]> sent) => sent.Count(m => m[0] == 0x01 && m[1] == 0xc8
        && System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) == InstanceSessionPoe2.DefaultPlayerId);

    [Fact]
    public void A_cast_release_is_due_at_its_own_time_and_runs_then()
    {
        var (s, releases) = Caster();
        Assert.Null(s.PlayerDueAt(0.01));
        Assert.Equal(1, Starts(s.Handle(Press(Spark, 10, 0), 0.01)));
        s.Handle(LetGo, 0.02);   // a click: no hold, whose next cast would be due at this one's end
        // The use scheduled the release: due at the cast's start + contact, not at the next 33 ms beat.
        Assert.Equal(0.01 + SparkRelease, s.PlayerDueAt(0.02)!.Value, 9);
        Assert.Empty(s.DueTick(0.2));
        Assert.Empty(releases);
        s.DueTick(0.01 + SparkRelease);
        Assert.Equal([0.01 + SparkRelease], releases);
        Assert.Null(s.PlayerDueAt(0.4));
    }

    [Fact]
    public void Work_scheduled_outside_the_players_own_is_left_to_the_beat()
    {
        var (s, _) = Caster();
        bool ran = false;
        // Scheduled from no use or player tick (a monster's or a boss's timer): not the player's.
        s.Schedule(0.1, _ => { ran = true; return []; });
        Assert.Null(s.PlayerDueAt(0.05));
        s.DueTick(0.2);
        Assert.False(ran);
        s.Tick(0.2);
        Assert.True(ran);
    }

    [Fact]
    public void What_a_players_entry_schedules_is_the_players_too()
    {
        var (s, _) = Caster();
        double? inner = null;
        s.OverrideSkill("SparkPlayer", new SkillBehaviourPoe2((session, cast) =>
        {
            // A release that schedules its projectile's hit 0.25 s later, as Spells.cs does.
            session.Schedule(cast.Start + 0.1, t => { session.Schedule(t + 0.25, u => { inner = u; return []; }); return []; });
            return [];
        }));
        s.Handle(Press(Spark, 10, 0), 0);
        s.DueTick(0.1);
        Assert.Equal(0.35, s.PlayerDueAt(0.11)!.Value, 9);
        s.DueTick(0.35);
        Assert.Equal(0.35, inner!.Value, 9);
    }

    [Fact]
    public void A_waiting_use_is_due_when_the_clients_queue_would_start_it()
    {
        var (s, _) = Caster();
        s.Handle(Press(Spark, 10, 0), 0);
        s.Handle(LetGo, 0.02);
        Assert.Empty(s.Handle(Press(Spark, 10, 0), 0.5));   // the same skill during its cast waits (0x141e4ed3b)
        Assert.Equal(Spark, s.QueuedSkillId);
        s.Handle(LetGo, 0.52);
        // The release at ~0.36 has run on the beat. The queue's answer can change at the lock window's end (700 ms of the
        // 750 ms clip asked for 0.7 s: 0.653) and at the cast's end (0.7): the same skill still waits at the first, starts
        // at the second.
        s.Tick(0.5);
        Assert.Equal(0.7 * 0.7 / 0.75, s.PlayerDueAt(0.53)!.Value, 5);
        Assert.Equal(0, Starts(s.DueTick(0.7 * 0.7 / 0.75 + 1e-5)));
        Assert.Equal(0.7, s.PlayerDueAt(0.66)!.Value, 6);
        Assert.Equal(1, Starts(s.DueTick(0.7)));
        Assert.Null(s.QueuedSkillId);
    }
}
