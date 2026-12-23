using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The player's action queue (InstanceSessionPoe2.ActionQueue.cs, PORTING-POE2.md "The action queue"): a use
/// during the player's action starts now (cutting it) or waits for it as the client's own queue test 0x141e4e340
/// decides, and the server's 0x1c8 goes out when the action starts, so the client and the server play and release the
/// same casts. The clips are an excerpt of player-clips.json (Steam build 26744644): Spark's 750 ms clip with its contact
/// at 386 ms and its lock_cancelling window 300-700 ms (spark.atl GP_spark_base_02).</summary>
public sealed class ActionQueuePoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Release = Convert.FromHexString("01AC00");
    static readonly IReadOnlyList<GrantedSkillPoe2> WitchSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
    const string Witch = "Metadata/Characters/Int/IntFour";
    const uint Spark = InstanceGemsPoe2.FirstGemSkillId, Bolt = InstanceGemsPoe2.FirstGemSkillId + 1, Dear = InstanceGemsPoe2.FirstGemSkillId + 2;

    static string ClipsJson(bool locks)
    {
        string sparkLock = locks ? ", \"lock\": [[300, 700]]" : "", boltLock = locks ? ", \"lock\": [[600, 900]]" : "";
        string rollLock = locks ? ", \"lock\": [[17, 800]]" : "";
        return $$"""
        {
          "animations": {"Spark": [299, true], "TestBolt": [300, true], "DodgeRoll": [6, false]},
          "effects": {"SparkPlayer": "Spark", "TestBoltPlayer": "TestBolt", "TestDearPlayer": "TestBolt", "DodgeRollPlayer": "DodgeRoll"},
          "stances": [],
          "classes": {"{{Witch}}": "IntFour.act"},
          "characters": {"IntFour.act": {"Unarmed": {"Spark": 0, "TestBolt": 1, "DodgeRoll": 2} } },
          "chains": [[[{"clip": "spark|02"}]], [[{"clip": "bolt|01"}]], [[{"clip": "roll|01"}]]],
          "clips": {
            "spark|02": {"length": 750, "contact": [386]{{sparkLock}}},
            "bolt|01": {"length": 1000, "contact": [500]{{boltLock}}},
            "roll|01": {"length": 1000{{rollLock}}}
          }
        }
        """;
    }

    // Spark's release as the spell engine schedules it (cast start + contact, cancellable): 386 ms of the 750 ms clip
    // asked to last 0.7 s.
    const double SparkRelease = 0.386 * 0.7 / 0.75;

    static Poe2Gems.Gem Gem(string effect, int row, int castMs, int mana) =>
        SpellsPoe2Tests.SpellGem(effect, ["Spell", "Projectile"], castMs, [new(effect, [], [], [])], mana: mana) with { Row = row };

    // A Witch with Spark (0x112), a 1 s bolt (0x113) and a bolt she cannot pay for (0x114); every use's release is
    // recorded as (skill, time).
    static (InstanceSessionPoe2 Session, List<(uint Skill, double At)> Releases) Caster(bool locks = true)
    {
        var gems = new[] { Gem("SparkPlayer", 900, 700, 5), Gem("TestBoltPlayer", 901, 1000, 5), Gem("TestDearPlayer", 902, 1000, 1000) };
        var table = new Poe2Gems(gems, []);
        int[] slots = [Poe2Gems.Encode(900, 1, 0), Poe2Gems.Encode(901, 1, 1), Poe2Gems.Encode(902, 1, 2)];
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50, Mana: 100, ClassRow: 1,
            Skills: [.. WitchSkills, .. InstanceGemsPoe2.Skills(table, slots, InstanceGemsPoe2.HandOf(WitchSkills))]);
        var session = new InstanceSessionPoe2(player, random: new Random(1), gems: slots, gemTable: table)
        {
            PlayerClips = Poe2PlayerClips.Parse(ClipsJson(locks)),
            QueuePlayerActions = true,
        };
        session.Handle(AreaGenerated, 0);
        var releases = new List<(uint, double)>();
        foreach (var (key, contact) in new[] { ("SparkPlayer", SparkRelease), ("TestBoltPlayer", 0.5), ("TestDearPlayer", 0.5) })
            session.OverrideSkill(key, new SkillBehaviourPoe2((s, cast) =>
            {
                s.Schedule(cast.Start + contact, t => { releases.Add((cast.SkillId, t)); return []; }, cancellable: true);
                return [];
            }));
        return (session, releases);
    }

    static byte[] Press(uint skill, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8"));

    static IEnumerable<byte[]> Starts(IEnumerable<byte[]> sent) => sent.Where(m => m[0] == 0x01 && m[1] == 0xc8
        && System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) == InstanceSessionPoe2.DefaultPlayerId);

    // Ticks every frame from `from` to `to`; the player's 0x1c8 with their times.
    static List<double> Run(InstanceSessionPoe2 s, double from, double to)
    {
        var starts = new List<double>();
        for (double t = from; t <= to + 1e-9; t += InstanceSessionPoe2.FrameMs / 1000.0)
            starts.AddRange(Starts(s.Tick(t)).Select(_ => t));
        return starts;
    }

    [Fact]
    public void The_clips_carry_the_lock_windows_scaled_as_the_contacts()
    {
        var clips = Poe2PlayerClips.Parse(ClipsJson(locks: true));
        var (spark, gap) = clips.LockWindows(Witch, "SparkPlayer", null, null, 0.7);
        Assert.Null(gap);
        var window = Assert.Single(spark!);
        Assert.Equal(0.3 * 0.7 / 0.75, window.From, 6);
        Assert.Equal(0.7 * 0.7 / 0.75, window.To, 6);
        // The roll's clip has no contact, only its window (base_dodge_roll.atl: 17-800 ms of 1000).
        Assert.Equal([(0.017, 0.8)], clips.LockWindows(Witch, InstanceSessionPoe2.DodgeRollEffectId, null, null, 1.0).Locks!
            .Select(w => (Math.Round(w.From, 6), Math.Round(w.To, 6))));
        // A file written before the windows: not known, not "none".
        var (old, why) = Poe2PlayerClips.Parse(ClipsJson(locks: false)).LockWindows(Witch, "SparkPlayer", null, null, 0.7);
        Assert.Null(old);
        Assert.Contains("written before", why);
    }

    [Fact]
    public void A_click_released_while_queued_walks_once_without_following_the_cursor()
    {
        var (s, _) = Caster();
        s.Handle(Press(Spark, 10, 0), 0);
        s.Handle(Release, .005);
        s.Handle(Press(InstanceSessionPoe2.ClickMoveSkill, 0, 10), .01);
        Assert.Equal(InstanceSessionPoe2.ClickMoveSkill, s.QueuedSkillId);
        s.Handle(Convert.FromHexString("01AD002000290900"), .02);
        s.Tick(.1);
        Assert.Null(s.QueuedSkillId);
        s.Handle(Convert.FromHexString("01A800000000140000000020002909"), .11);
        s.Tick(2);
        Assert.Equal((200, 210), s.Walk.Cell(2));
    }

    [Fact]
    public void A_direction_press_supersedes_a_click_waiting_for_the_action_lock()
    {
        var (s, _) = Caster();
        s.Handle(Press(Spark, 10, 0), 0);
        s.Handle(Release, .005);
        s.Handle(Press(InstanceSessionPoe2.ClickMoveSkill, 0, 10), .01);
        Assert.Equal(InstanceSessionPoe2.ClickMoveSkill, s.QueuedSkillId);
        s.Handle(Convert.FromHexString("00630080B400000000"), .02); // walk east
        Assert.Null(s.QueuedSkillId);
        s.Tick(.1);
        var at = s.Walk.Cell(2);
        Assert.True(at.X > 200);
        Assert.Equal(200, at.Y);
    }

    [Fact]
    public void The_same_skill_pressed_during_its_cast_waits_and_both_casts_release()
    {
        // Live 2026-12-01 a press during a cast was answered at once and dated to the cast's end: the client cut its cast
        // there, the server dropped that cast's release and landed the new one up to a whole cast late.
        var (s, releases) = Caster();
        Assert.Single(Starts(s.Handle(Press(Spark, 10, 0), 0)));
        s.Handle(Release, 0.02);                                            // clicks: let go at once
        Assert.Empty(s.Handle(Press(Spark, 10, 0), 0.5));                // 0.2 s left: it waits (0x141e4ed3b)
        Assert.Equal(Spark, s.QueuedSkillId);
        s.Handle(Release, 0.52);

        var starts = Run(s, 0.533, 1.6);
        Assert.InRange(Assert.Single(starts), 0.7, 0.7 + InstanceSessionPoe2.FrameMs / 1000.0);   // at the cast's end
        Assert.Equal(2, releases.Count);
        Assert.Equal(SparkRelease, releases[0].At, 6);                     // the first cast was not cut
        Assert.Equal(starts[0] + SparkRelease, releases[1].At, 6);        // the second from its own 0x1c8
    }

    [Fact]
    public void A_press_that_would_wait_longer_than_the_queue_time_is_dropped()
    {
        // 0.5 s left of the cast: more than the 400 ms a use may wait (0x141e4efc5-0x141e4f02a).
        var (s, releases) = Caster();
        s.Handle(Press(Spark, 10, 0), 0);
        s.Handle(Release, 0.02);
        Assert.Empty(s.Handle(Press(Spark, 10, 0), 0.2));
        s.Handle(Release, 0.22);
        Assert.Empty(Run(s, 0.233, 1.5));
        Assert.Null(s.QueuedSkillId);
        Assert.Single(releases);
    }

    [Fact]
    public void Another_skill_before_the_lock_cuts_the_cast_and_starts_at_once()
    {
        var (s, releases) = Caster();
        s.Handle(Press(Spark, 10, 0), 0);
        Assert.Single(Starts(s.Handle(Press(Bolt, 10, 0), 0.1)));        // the lock starts at 0.28 s
        Run(s, 0.133, 1.5);
        Assert.Equal([(Bolt, 0.1 + 0.5)], releases);                       // Spark's release went with its cast
    }

    [Fact]
    public void Another_skill_after_the_lock_start_waits_for_the_end()
    {
        var (s, releases) = Caster();
        s.Handle(Press(Spark, 10, 0), 0);
        Assert.Empty(s.Handle(Press(Bolt, 10, 0), 0.4));                  // past the lock's start (0x141e4ed77)
        var starts = Run(s, 0.433, 1.5);
        Assert.InRange(Assert.Single(starts), 0.7, 0.7 + InstanceSessionPoe2.FrameMs / 1000.0);
        Assert.Equal([Spark, Bolt], releases.Select(r => r.Skill));
    }

    [Fact]
    public void A_use_refused_for_its_cost_cuts_nothing()
    {
        // The gate lets the press through (before the lock); the engine refuses it (1000 mana): nothing is sent, and the
        // client's cast plays on, so its release must too.
        var (s, releases) = Caster();
        s.Handle(Press(Spark, 10, 0), 0);
        Assert.Empty(Starts(s.Handle(Press(Dear, 10, 0), 0.1)));
        Run(s, 0.133, 1.0);
        Assert.Equal([Spark], releases.Select(r => r.Skill));
    }

    [Fact]
    public void A_click_let_go_while_it_waited_is_one_action()
    {
        var (s, releases) = Caster();
        s.Handle(Press(Spark, 10, 0), 0);
        s.Handle(Release, 0.02);
        s.Handle(Press(Spark, 10, 0), 0.5);
        s.Handle(Release, 0.52);
        Assert.Single(Run(s, 0.533, 3));                                   // no hold: one more cast, not a repeat
        Assert.Null(s.HeldSkillId);
        Assert.Equal(2, releases.Count);
    }

    [Fact]
    public void A_move_against_the_facing_within_the_lock_keeps_the_cast()
    {
        // 0x141e5e000 cancels only an action whose vtable +0x290 allows it: not inside a lock_cancelling window.
        var (s, releases) = Caster();
        s.Handle(Press(Spark, 10, 0), 0);
        s.Handle(Move(-180, 0), 0.3);                                      // west, against the east aim, in the lock
        Run(s, 0.333, 1.0);
        Assert.Equal([Spark], releases.Select(r => r.Skill));
        Assert.Equal((200, 200), s.Walk.Cell(0.6));                        // the walk waits for the cast's end
    }

    [Fact]
    public void A_move_against_the_facing_before_the_lock_cancels_the_cast_and_its_release()
    {
        var (s, releases) = Caster();
        s.Handle(Press(Spark, 10, 0), 0);
        s.Handle(Move(-180, 0), 0.1);
        Run(s, 0.133, 1.0);
        Assert.Empty(releases);
        Assert.True(s.Walk.Cell(0.6).X < 195);
    }

    [Fact]
    public void A_dodge_roll_cuts_a_cast_at_once_and_a_cast_during_a_roll_waits_for_its_window()
    {
        // A roll cancels the cast at once (C's +0x3c0, 0x141982cc0); a skill pressed during the roll waits until the
        // roll's lock window ends (17-800 ms of its 1 s clip, then 0x141e4eb3b), and its 0x1c8 goes out then.
        var (s, releases) = Caster();
        s.Handle(Press(Spark, 10, 0), 0);
        s.Handle(Release, 0.02);
        Assert.Single(Starts(s.Handle(Press(Poe2StartingSkills.DodgeRollId, 10, 0), 0.1)));
        Assert.Empty(s.Handle(Press(Spark, 10, 0), 0.6));                // 0.5 s into the roll
        s.Handle(Release, 0.62);
        var starts = Run(s, 0.633, 1.5);
        Assert.InRange(Assert.Single(starts), 0.9, 0.9 + InstanceSessionPoe2.FrameMs / 1000.0 + 1e-6);   // 0.8 s into it
        Assert.Equal(s.Walk.Cell(starts[0]), s.Walk.Cell(1.2));             // the roll's movement ended with it
        Assert.Equal([Spark], releases.Select(r => r.Skill));             // the first cast's release went with the roll
    }

    [Fact]
    public void Without_lock_data_the_same_skill_still_waits_and_another_cuts()
    {
        var (s, releases) = Caster(locks: false);
        s.Handle(Press(Spark, 10, 0), 0);
        Assert.Empty(s.Handle(Press(Spark, 10, 0), 0.5));                 // every path of 0x141e4e340 waits for it
        Assert.Single(Starts(s.Handle(Press(Bolt, 10, 0), 0.55)));       // a gap: as before, at once
        Assert.Null(s.QueuedSkillId);                                      // the newer use replaced the waiting one
    }

    [Fact]
    public void The_switch_off_answers_at_once_as_before()
    {
        var (s, releases) = Caster();
        s.QueuePlayerActions = false;
        s.Handle(Press(Spark, 10, 0), 0);
        Assert.Single(Starts(s.Handle(Press(Spark, 10, 0), 0.5)));
    }

    [Fact]
    public void A_logged_spam_of_spark_releases_every_cast_the_client_plays()
    {
        // logs/combat-20261201-141935, stream ffc1, 146.934-148.499 (the recorder's inputs, Spark 0x115 put on this test's
        // Spark): a pickup (interaction 0x2000c266 on an item), then Spark after the kill (flags 0, options 0x10), three
        // times. Live, the server dated each Spark to the end of the last and the next pickup dropped its release: two
        // of these casts were drawn by the client (contact 392 and 399 ms in) and never landed. The client starts every
        // 0x1c8 at once and cuts its cast there (0x8000), so a cast is drawn when the next 0x1c8 comes after its
        // contact; the server must release exactly those, from the 0x1c8's own time. (No item lies here, so the
        // pickups start nothing; they wait in the lock, and the next Spark replaces them as in the client's slot.)
        var (s, releases) = Caster();
        (double T, string Hex)[] inputs =
        [
            (0.000, "01A800000000060000000300000115"),
            (0.068, "01A5002000C2660400FF08000010EB000004760000040D"), (0.068, "01AC00"),
            (0.137, "01A500000001150000FF100000000700000004"), (0.162, "01AC00"),
            (0.619, "01A5002000C2660400FF08000010EC000004760000040D"), (0.619, "01AC00"),
            (0.689, "01A500000001150000FF100000000400000005"), (0.695, "01AC00"),
            (1.139, "01A5002000C2660400FF08000010EF000004760000040D"), (1.139, "01AC00"),
            (1.210, "01A500000001150000FF100000001300000012"), (1.230, "01AC00"),
            (1.351, "01A800000000140000001300000115"), (1.424, "01A800000000160000001400000115"),
            (1.492, "01A800000000170000001500000115"), (1.565, "01A800000000180000001500000115"),
        ];
        var sparkStarts = new List<double>();
        double tick = 0;
        foreach (var (t, hex) in inputs)
        {
            for (; tick + 0.033 <= t; tick += 0.033) sparkStarts.AddRange(Starts(s.Tick(tick + 0.033)).Select(_ => tick + 0.033));
            var bytes = Convert.FromHexString(hex.Replace("00000115", Spark.ToString("X8")));
            sparkStarts.AddRange(Starts(s.Handle(bytes, t)).Select(_ => t));
        }
        for (; tick < 4; tick += 0.033) sparkStarts.AddRange(Starts(s.Tick(tick + 0.033)).Select(_ => tick + 0.033));

        var drawn = sparkStarts.Where((t, i) => i + 1 == sparkStarts.Count || sparkStarts[i + 1] > t + SparkRelease).ToList();
        Assert.Equal(drawn.Count, releases.Count);
        Assert.All(drawn.Zip(releases), p => Assert.Equal(p.First + SparkRelease, p.Second.At, 6));
        Assert.Equal(sparkStarts.Count, drawn.Count);                     // and none is cut: each waits its turn
    }

    // A lockstep 0x63 (no cell): direction dx, dy.
    static byte[] Move(int dx, int dy)
    {
        var w = new GameServer.Core.Protocol.Login.LoginWriter().U16(0x63).U8(0);
        InstanceProtocol.CompactInt(w, dx);
        InstanceProtocol.CompactInt(w, dy);
        InstanceProtocol.CompactInt(w, 0);
        InstanceProtocol.CompactInt(w, 0);
        return w.U8(0).ToArray();
    }
}
