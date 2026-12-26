using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Held skills on PoE2 (wave 84, <see cref="InstanceHeldPoe2"/>, InstanceSessionPoe2.HeldSkills.cs): the client's
/// held continuations, object and absolute re-aims, the key release, and the repeat's rate. Static work and unit tests,
/// the messages from live logs (2026-11-29).</summary>
public class HeldSkillsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly IReadOnlyList<GrantedSkillPoe2> WitchSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
    static readonly byte[] Release = Convert.FromHexString("01AC00");
    const uint Punch = 0x102, Zombie = 0x1001;

    // A Warrior at (200, 200), one zombie at (210, 200) with the given life (id 0x1001).
    static InstanceSessionPoe2 Warrior(int monsterLife = 1000)
    {
        var zombie = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(210, 200, (uint)monsterLife, MonsterObjectPoe2.BaseComponents));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: WarriorSkills),
            monsters: [zombie], random: new Random(1));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    // A press at the ground (flags 0x0400), relative to the player.
    static byte[] PressAt(uint skill, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8"));

    // The client's re-send while the button stays held: flags 0, options 0x1B with a monster (absolute cell), 0x13 at
    // the ground (relative), as in the live logs.
    static byte[] HeldOn(uint skill, uint target, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0000FF1B" + target.ToString("X8") + x.ToString("X8") + y.ToString("X8"));

    static byte[] HeldAt(uint skill, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0000FF13" + x.ToString("X8") + y.ToString("X8"));

    // The player's 0x1c8 (a monster's swing starts with its own id).
    static IEnumerable<byte[]> Starts(IEnumerable<byte[]> sent) => sent.Where(m => m[0] == 0x01 && m[1] == 0xc8
        && System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) == InstanceSessionPoe2.DefaultPlayerId);

    // ---- the messages ----

    [Fact]
    public void A_held_continuation_is_options_bit_4_without_the_press_flag()
    {
        // Live (gateway-equip.log 15:53:19.951, 15:53:21.460): a held Chaos Bolt (0x105) moved onto monster 0x101a, then
        // off it.
        var onMonster = InstanceSkillsPoe2.ReadUseSkill(Convert.FromHexString("01A500000001050000FF1B0000101A0000045D00000268"), out int n1)!;
        var atGround = InstanceSkillsPoe2.ReadUseSkill(Convert.FromHexString("01A500000001050000FF130000000600000009"), out int n2)!;
        var press = InstanceSkillsPoe2.ReadUseSkill(Convert.FromHexString("01A500000001050400FF080000101B0000045C0000026B"), out _)!;

        Assert.True(InstanceHeldPoe2.IsContinuation(onMonster));
        Assert.Equal(((uint?)0x101a, 23), (onMonster.TargetId, n1));
        Assert.True(InstanceHeldPoe2.IsContinuation(atGround));
        Assert.Equal(((uint?)null, 19, 6, 9), (atGround.TargetId, n2, atGround.X, atGround.Y));
        Assert.False(InstanceHeldPoe2.IsContinuation(press));
        Assert.Equal(InstanceHeldPoe2.PressFlag, press.Flags);
        Assert.Equal((ushort)0, onMonster.Flags);
    }

    [Fact]
    public void The_object_and_absolute_re_aims_are_read_and_framed()
    {
        // Live (gateway-bigmerge.log 16:50:29.051): skill 0x112 re-aimed onto object 0x100c.
        Assert.Equal((0x112u, 0x100cu), InstanceHeldPoe2.ReadAimObject(Convert.FromHexString("01AA000000100C00000112")));
        Assert.Equal((0x105u, 310, -4), InstanceHeldPoe2.ReadAimAbsolute(Convert.FromHexString("01A900" + "00000136" + "FFFFFFFC" + "00000105")));
        Assert.Equal((0x105u, 0x1001u), InstanceHeldPoe2.ReadAimObject(Convert.FromHexString("01A700" + "00001001" + "00000105")));
        Assert.Null(InstanceHeldPoe2.ReadAimObject(Convert.FromHexString("01A800000000060000000800000105")));

        // Glued to the release, as the client sends them in one chunk: both are split.
        var split = InstanceSessionPoe2.Split(Convert.FromHexString("01AA000000100C00000112" + "01AC00"), out int rest);
        Assert.Equal(["01AA000000100C00000112", "01AC00"], split.Select(Convert.ToHexString));
        Assert.Equal(14, rest);
    }

    // ---- the hold ----

    [Fact]
    public void A_continuation_during_a_swing_retargets_the_next_swing_without_cutting_this_one()
    {
        var session = Warrior();
        Assert.Single(Starts(session.Handle(PressAt(Punch, 2, 0), 0)));   // a punch at the ground, in reach

        // 0.2 s into the 606 ms swing the cursor moves onto the zombie: no new action yet, the hold now names it.
        Assert.Empty(session.Handle(HeldOn(Punch, Zombie, 210, 200), 0.2));
        Assert.Equal(Zombie, session.HeldTarget);
        Assert.Empty(Starts(session.Tick(0.5)));

        // The next swing, when the first ends, is on the zombie (0x1c8 with its id: flags bit 0x80).
        var next = Starts(session.Tick(0.62)).Single();
        Assert.Equal("0480", Convert.ToHexString(next, 13, 2));            // 0x0400 | 0x80
        Assert.Equal("00001001", Convert.ToHexString(next, 15, 4));
    }

    [Fact]
    public void A_continuation_at_the_ground_after_the_target_aims_the_hold_there()
    {
        var session = Warrior();
        session.Handle(Convert.FromHexString("01A500" + "00000102" + "0400FF08" + "00001001" + "000000D2" + "000000C8"), 0);
        Assert.Equal(Zombie, session.HeldTarget);

        Assert.Empty(session.Handle(HeldAt(Punch, 0, 5), 0.1));
        Assert.Null(session.HeldTarget);
        Assert.Equal((0, 5), session.HeldAim);
    }

    [Fact]
    public void A_continuation_on_an_object_that_is_not_a_monster_or_of_another_skill_is_left_to_the_usual_paths()
    {
        var session = Warrior();
        session.Handle(PressAt(Punch, 2, 0), 0);

        session.Handle(HeldOn(Punch, 0x7777, 1, 1), 0.1);                   // not a monster: not the hold's
        Assert.Equal((2, 0), session.HeldAim);
        Assert.Null(session.HeldTarget);
    }

    [Fact]
    public void A_re_aim_onto_a_monster_makes_it_the_holds_target()
    {
        var session = Warrior();
        session.Handle(PressAt(Punch, 2, 0), 0);

        Assert.Empty(session.Handle(Convert.FromHexString("01AA00" + "00001001" + "00000102"), 0.1));

        Assert.Equal(Zombie, session.HeldTarget);
        Assert.Equal((10, 0), session.HeldAim);
    }

    [Fact]
    public void A_held_spark_replayed_from_the_live_log_aims_each_repeat_at_the_monster_the_client_names()
    {
        // gateway-session-1201-afternoon.log 14:25:53.070-54.476, on test ids: a press at the ground, the cursor onto
        // monster A (0x1B continuation, then 0x1aa while it moves), A's repeat; A dies, the cursor onto B, B's repeat.
        // No 0x1cb with the switch off: the next 0x1c8 is what moves the aim (SetTargetEntity from the 0x1c8 case).
        uint spark = InstanceGemsPoe2.FirstGemSkillId;
        var s = SpellsPoe2Tests.InWorld(SpellsPoe2Tests.Spark, 1, (230, 200), (200, 230));
        s.RetargetHeld = false;
        uint a = s.MonsterId(0), b = s.MonsterId(1);
        var sent = new List<byte[]>(s.Handle(PressAt(spark, -32, 6), 0));
        sent.AddRange(s.Handle(HeldOn(spark, a, 230, 200), 0.075));
        for (double t = 0.146; t < 0.4; t += 0.07) sent.AddRange(s.Handle(AimObject(spark, a), t));
        Assert.Empty(Retargets(sent));
        Assert.Equal(a, s.HeldTarget);

        var repeats = new List<byte[]>();
        double now = 0.4;
        for (; now < 0.8; now += 0.033) repeats.AddRange(Starts(s.Tick(now)));
        Assert.Equal(a.ToString("X8"), Convert.ToHexString(repeats.Single(), 15, 4));

        // A dies to that repeat's sparks; the client then names B.
        for (; s.MonsterLife(0) > 0 && now < 2; now += 0.033) s.Tick(now);
        Assert.Equal(0, s.MonsterLife(0));
        s.Handle(HeldOn(spark, b, 200, 230), now);
        Assert.Equal(b, s.HeldTarget);
        repeats.Clear();
        for (double end = now + 0.8; now < end && repeats.Count == 0; now += 0.033) repeats.AddRange(Starts(s.Tick(now)));
        Assert.Equal(b.ToString("X8"), Convert.ToHexString(repeats.Single(), 15, 4));
    }

    // ---- held retarget: S→C 0x1cb (Game_POE2_HELD_RETARGET) ----

    static IEnumerable<byte[]> Retargets(IEnumerable<byte[]> sent) => sent.Where(m => m[0] == 0x01 && m[1] == 0xcb);

    static byte[] AimObject(uint skill, uint target) => Convert.FromHexString("01AA00" + target.ToString("X8") + skill.ToString("X8"));

    // A Warrior session with Game_POE2_HELD_RETARGET on for it alone.
    static InstanceSessionPoe2 Retargeting(InstanceSessionPoe2 session)
    {
        session.RetargetHeld = true;
        return session;
    }

    [Fact]
    public void The_action_target_message_is_the_reader_s_layout()
    {
        // Reader 0x141f789d0: the object header (u32, u32, u8, u16), u16 sequence, i32 x, i32 y, big-endian.
        Assert.Equal("01CB" + "00001000" + "00000000" + "00" + "0000" + "FFFF" + "000000D2" + "000000C8",
            Convert.ToHexString(InstanceHeldPoe2.ActionTarget(0x1000, 210, 200)));
        // The sequence it names is the one every server 0x1c8 gives the action (+0x122).
        Assert.Equal(new byte[] { 0xff, 0xff }, InstanceSkillsPoe2.ActionStarted(0x1000, 0, 0, 0, 0, Punch, 0)[^3..^1]);
    }

    [Fact]
    public void Without_the_switch_a_re_aim_onto_a_monster_sends_nothing()
    {
        var session = Warrior();
        Assert.Equal(InstanceSessionPoe2.RetargetHeldActions, session.RetargetHeld);
        session.RetargetHeld = false;
        session.Handle(PressAt(Punch, 2, 0), 0);
        Assert.Empty(session.Handle(AimObject(Punch, Zombie), 0.1));
    }

    [Fact]
    public void With_the_switch_a_re_aim_onto_another_monster_during_the_action_sends_its_cell_once()
    {
        var session = Retargeting(Warrior());
        session.Handle(PressAt(Punch, 2, 0), 0);                          // a swing at the ground, until 0.606

        var sent = Retargets(session.Handle(AimObject(Punch, Zombie), 0.1)).Single();
        Assert.Equal(InstanceHeldPoe2.ActionTarget(InstanceSessionPoe2.DefaultPlayerId, 210, 200), sent);
        Assert.Equal(Zombie, session.HeldTarget);
        Assert.Empty(Retargets(session.Handle(AimObject(Punch, Zombie), 0.2)));   // the same monster: no second message
    }

    [Fact]
    public void With_the_switch_a_re_aim_from_one_monster_onto_another_sends_the_new_cell()
    {
        var zombie = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(203, 200, 1000, MonsterObjectPoe2.BaseComponents));
        var other = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(200, 203, 1000, MonsterObjectPoe2.BaseComponents));
        var session = Retargeting(new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: WarriorSkills),
            monsters: [zombie, other], random: new Random(1)));
        session.Handle(AreaGenerated, 0);
        session.Handle(Convert.FromHexString("01A500" + "00000102" + "0400FF08" + "00001001" + "000000CB" + "000000C8"), 0);
        Assert.Equal(Zombie, session.HeldTarget);
        double t = 0;                                                     // the swing on the first zombie (after any approach)
        while (!Starts(session.Tick(t += 0.033)).Any()) Assert.True(t < 1, "no swing");

        var sent = session.Handle(AimObject(Punch, 0x1002), t + 0.1);

        Assert.Equal(InstanceHeldPoe2.ActionTarget(InstanceSessionPoe2.DefaultPlayerId, 200, 203), Retargets(sent).Single());
        Assert.Equal(0x1002u, session.HeldTarget);
    }

    [Fact]
    public void With_the_switch_nothing_is_sent_between_actions_or_for_another_skill()
    {
        var session = Retargeting(Warrior());
        session.Handle(PressAt(Punch, 2, 0), 0);

        Assert.Empty(Retargets(session.Handle(AimObject(0x105, Zombie), 0.1)));    // not the held skill
        session.Handle(Release, 0.15);
        Assert.Empty(Retargets(session.Handle(AimObject(Punch, Zombie), 1.0)));    // the swing ended at 0.606
    }

    [Fact]
    public void An_absolute_re_aim_is_made_relative_to_the_player()
    {
        var session = Warrior();
        session.Handle(PressAt(Punch, 2, 0), 0);

        session.Handle(Convert.FromHexString("01A900" + "000000C9" + "000000C5" + "00000102"), 0.1);   // (201, 197)

        Assert.Equal((1, -3), session.HeldAim);
    }

    [Fact]
    public void The_held_skills_key_let_go_ends_the_hold()
    {
        var session = Warrior();
        session.Handle(PressAt(Punch, 2, 0), 0);
        Assert.Equal(Punch, session.HeldSkillId);

        session.Handle(Convert.FromHexString("01AD00" + "00000102" + "00"), 0.3);

        Assert.Null(session.HeldSkillId);
        Assert.Empty(Starts(Enumerable.Range(1, 60).SelectMany(i => session.Tick(0.3 + i * 0.05))));
    }

    [Fact]
    public void Another_skills_key_let_go_keeps_the_hold()
    {
        var session = Warrior();
        session.Handle(PressAt(Punch, 2, 0), 0);

        session.Handle(Convert.FromHexString("01AD00" + "20002909" + "00"), 0.3);   // Move's key (live)

        Assert.Equal(Punch, session.HeldSkillId);
    }

    [Fact]
    public void A_held_attack_keeps_its_rate_across_frames()
    {
        // 606 ms punches with 33 ms frames: started each 0.606 s, not each 0.627 s (the next frame after the end).
        var session = Warrior();
        session.Handle(PressAt(Punch, 2, 0), 0);
        var starts = new List<double>();
        for (int frame = 1; frame * 0.033 < 6.1; frame++)
            if (Starts(session.Tick(frame * 0.033)).Any()) starts.Add(frame * 0.033);

        Assert.Equal(10, starts.Count);                                    // 0.606 × 10 = 6.06
        Assert.InRange(starts[^1], 6.06, 6.06 + 0.034);
    }

    [Fact]
    public void A_held_attack_on_a_monster_keeps_attacking_it_at_the_attack_rate()
    {
        var session = Warrior();
        session.Handle(Convert.FromHexString("01A500" + "00000102" + "0400FF08" + "00001001" + "000000D2" + "000000C8"), 0);
        var sent = new List<byte[]>();
        for (int frame = 1; frame * 0.033 < 5; frame++) sent.AddRange(session.Tick(frame * 0.033));

        // The first swing starts after the 0.2 s approach, then one every 0.606 s, each on the zombie and each hitting it.
        var starts = Starts(sent).ToList();
        Assert.InRange(starts.Count, 7, 8);
        Assert.All(starts, s => Assert.Equal("00001001", Convert.ToHexString(s, 15, 4)));
        Assert.True(sent.Count(m => m[0] == 0x01 && m[1] == 0xcd) >= starts.Count, "a swing without its hit");
    }

    // ---- a stun during the hold ----

    // A Warrior (life 150) at (200, 200) and a zombie at (205, 200) swinging every 2 s, hitting at 1 s for 60: 160 stun
    // damage against 150, a heavy stun of the player from 1 s to 3 s (Game_POE2_STUN on for this session).
    static InstanceSessionPoe2 StunnedWarrior()
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(205, 200, 1000, MonsterObjectPoe2.BaseComponents),
            variety, null, new Poe2Monsters.Attack(60, 60, 2000, 7, 21391, 26777));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 150, Skills: WarriorSkills),
            monsters: [zombie], random: new Random(1)) { StunMessages = true, PlayerHeavyStunnableOverride = true };   // 3 s (Character.ot)
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    [Fact]
    public void A_heavy_stun_pauses_the_hold_and_it_goes_on_when_the_stun_ends()
    {
        // Live (gateway-retarget-session.log 17:47:04.902, gateway-stun-session.log 17:09:50.650, gateway-hitfix-session.log
        // 17:26:16.734): a monster's hit heavy-stunned the player during a held Chaos Bolt; the client went on re-aiming
        // (0x1a8 until the release, 2.3 s later) and sent no new press, and no bolt followed: the stun had ended the hold.
        var session = StunnedWarrior();
        session.Tick(0);
        session.Handle(PressAt(Punch, -3, 0), 0);                          // held punches at the ground, away from it
        var starts = new List<double>();
        for (int frame = 1; frame * 0.033 < 4.6; frame++)
        {
            double t = frame * 0.033;
            if (Starts(session.Tick(t)).Any()) starts.Add(t);
            if (t is > 1.2 and < 1.25) Assert.True(session.PlayerHeavyStunned(t), "no heavy stun");
        }

        Assert.Equal(Punch, session.HeldSkillId);                          // the button is still held
        Assert.DoesNotContain(starts, t => t > 1.05 && t < 4.0);           // nothing while stunned
        Assert.Contains(starts, t => t >= 4.0 && t < 4.1);                 // the next punch as the stun ends
    }

    [Fact]
    public void A_continuation_during_a_stun_names_the_holds_next_target()
    {
        // The client's re-send while stunned (the cursor onto a monster) is not a use to drop: the hold takes it up after.
        var session = StunnedWarrior();
        session.Tick(0);
        session.Handle(PressAt(Punch, -3, 0), 0);
        for (int frame = 1; frame * 0.033 < 1.5; frame++) session.Tick(frame * 0.033);
        Assert.True(session.PlayerHeavyStunned(1.5));

        Assert.Empty(session.Handle(HeldOn(Punch, Zombie, 205, 200), 1.5));

        Assert.Equal(Zombie, session.HeldTarget);
        var next = Enumerable.Range(61, 10).SelectMany(f => Starts(session.Tick(f * 0.066))).First();   // from 4.0 s
        Assert.Equal("00001001", Convert.ToHexString(next, 15, 4));
    }

    [Fact]
    public void A_fresh_press_during_a_stun_becomes_the_hold_and_starts_when_the_stun_ends()
    {
        // Live (gateway.log 18:32:15.252-18.464): heavy-stunned at 15.252, the button let go at 16.192, a fresh press
        // on another monster at 16.453 during the stun, held until 18.464; the stun ended at 17.264 and no 0x1c8 ever
        // answered the press.
        var session = StunnedWarrior();
        session.Tick(0);
        session.Handle(PressAt(Punch, -3, 0), 0);
        for (int frame = 1; frame * 0.033 < 1.4; frame++) session.Tick(frame * 0.033);
        Assert.True(session.PlayerHeavyStunned(1.4));
        session.Handle(Release, 1.4);
        Assert.Null(session.HeldSkillId);

        Assert.Empty(session.Handle(Convert.FromHexString("01A500" + "00000102" + "0400FF08" + "00001001" + "000000CD" + "000000C8"), 1.5));
        Assert.Equal((Punch, Zombie), (session.HeldSkillId, session.HeldTarget));

        var starts = new List<(double T, byte[] M)>();
        // The heavy stun lasts Character.ot's base_heavy_stun_duration_ms, 3000 ms, from about 1 s.
        for (int frame = 46; frame * 0.033 < 4.3; frame++)   // before the zombie's third swing (150 life, 60 a hit)
            starts.AddRange(Starts(session.Tick(frame * 0.033)).Select(m => (frame * 0.033, m)));
        Assert.DoesNotContain(starts, s => s.T < 4.0);                     // nothing while stunned
        Assert.InRange(starts[0].T, 4.0, 4.1);                             // the press's action as the stun ends
        Assert.Equal("00001001", Convert.ToHexString(starts[0].M, 15, 4));
        Assert.Equal(Punch, session.HeldSkillId);                          // the hold goes on while the button is held
    }

    [Fact]
    public void A_fresh_press_during_a_stun_let_go_before_its_end_starts_nothing()
    {
        var session = StunnedWarrior();
        session.Tick(0);
        session.Handle(PressAt(Punch, -3, 0), 0);
        for (int frame = 1; frame * 0.033 < 1.4; frame++) session.Tick(frame * 0.033);
        session.Handle(Release, 1.4);
        session.Handle(PressAt(Punch, 3, 0), 1.5);
        session.Handle(Release, 1.6);

        Assert.Empty(Enumerable.Range(46, 60).SelectMany(f => Starts(session.Tick(f * 0.033))));
    }

    // ---- a direction move during the hold (live 2026-11-30) ----

    // A lockstep 0x63 (no cell): direction dx, dy.
    static byte[] Move(int dx, int dy)
    {
        var w = new GameServer.Core.Protocol.Login.LoginWriter().U16(0x63).U8(0);
        GameServer.Core.Protocol.Instance.InstanceProtocol.CompactInt(w, dx);
        GameServer.Core.Protocol.Instance.InstanceProtocol.CompactInt(w, dy);
        GameServer.Core.Protocol.Instance.InstanceProtocol.CompactInt(w, 0);
        GameServer.Core.Protocol.Instance.InstanceProtocol.CompactInt(w, 0);
        return w.U8(0).ToArray();
    }

    // The from-cell of a player's 0x1c8 at the ground (no target): two compact ints after the u16 flags.
    static (int X, int Y) FromCell(byte[] start)
    {
        int at = 15;
        InstanceMovementPoe2.TryReadCompactInt(start, ref at, out int x);
        InstanceMovementPoe2.TryReadCompactInt(start, ref at, out int y);
        return (x, y);
    }

    [Fact]
    public void A_move_towards_the_aim_during_a_held_swing_neither_cuts_it_nor_moves_the_next_ones_start()
    {
        // Live (gateway.log 18:16:03.597-03.768, gateway-stun-session.log 17:08:41.368): each 0x63 during a hold was
        // answered by a new 0x1c8 1-32 ms later (the action cut and started again), and the walk estimate walked on while
        // the client stood casting, so the next repeat's from-cell put the player forward, the next 0x63 back.
        var session = Warrior();
        session.Handle(PressAt(Punch, -2, 0), 0);                          // west of the player
        var moved = session.Handle(Move(-127, 127), 0.1);                  // south-west: within 90° of the facing
        Assert.Empty(Starts(moved));

        var starts = new List<(double T, byte[] M)>();
        for (int frame = 4; frame * 0.033 < 2.0; frame++)
            starts.AddRange(Starts(session.Tick(frame * 0.033)).Select(m => (frame * 0.033, m)));
        Assert.InRange(starts[0].T, 0.606, 0.64);                          // the swing played to its end
        Assert.All(starts, s => Assert.Equal((200, 200), FromCell(s.M)));  // and the player stood through the hold
        Assert.Equal(Punch, session.HeldSkillId);

        // Let go: the last swing ends, then the stored direction walks (the client's per-frame retry).
        session.Handle(Release, 2.0);
        double end = starts[^1].T - 0.034 + 0.606;                        // its start was dated back up to a frame
        Assert.Equal((200, 200), session.Walk.Cell(end));
        var after = session.Walk.Cell(end + 0.5);
        Assert.True(after.X < 195 && after.Y > 205, $"no walk after the swing: {after}");
    }

    [Fact]
    public void A_move_away_from_the_aim_cancels_the_action_and_walks_at_once()
    {
        // Against the facing (dot product below 0) the client cancels the action and walks (0x141e5e33c-0x141e5e40d).
        var session = Warrior();
        session.Handle(PressAt(Punch, -2, 0), 0);
        session.Handle(Move(180, 0), 0.1);                                 // east, away from the west aim
        Assert.True(session.Walk.Cell(0.4).X > 205);
    }

    [Fact]
    public void A_stop_during_a_held_swing_keeps_it()
    {
        var session = Warrior();
        session.Handle(PressAt(Punch, -2, 0), 0);
        session.Handle(Move(-180, 0), 0.1);
        Assert.Empty(Starts(session.Handle(Move(0, 0), 0.3)));
        Assert.Empty(Enumerable.Range(10, 8).SelectMany(f => Starts(session.Tick(f * 0.033))));   // to 0.56 s
        Assert.Equal((200, 200), session.Walk.Cell(0.6));
    }

    // ---- a skill of the engine ----

    // A Spark-like gem of 700 ms cast and 5 mana, its behaviour counting its uses.
    static (InstanceSessionPoe2 Session, Func<int> Uses) Caster()
    {
        var spell = new Poe2Gems.Gem("Metadata/Items/Gems/SkillGemSpark", 600, "Spark", 0x11112222, 36, 36, 3,
            Poe2Gems.SkillKind, 1, 0, 0, 100,
            new Poe2Gems.Effect(36, "SparkPlayer", 0x33334444, "spark", "Spark", CastMs: 700, Types: ["Spell", "Projectile"],
                Sets: [new Poe2Gems.StatSet("SparkPlayer", ["base_is_projectile"], new Dictionary<string, int>())]),
            [new Poe2Gems.Level(1, 100, [200], new Poe2Gems.Combat(0, 0, [new(0, 0)], 5,
                Sets: [new Poe2Gems.LevelSet(0, new Dictionary<string, int>(), new Dictionary<string, (int, int)> { ["lightning"] = (1, 1) },
                    new Dictionary<string, int>())]))]);
        var table = new Poe2Gems([spell], []);
        int[] gems = [Poe2Gems.Encode(600, 1, 0)];
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50, Mana: 100, ClassRow: 1,
            Skills: [.. WitchSkills, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(WitchSkills))]);
        var session = new InstanceSessionPoe2(player, random: new Random(1), gems: gems, gemTable: table);
        session.Handle(AreaGenerated, 0);
        int uses = 0;
        session.OverrideSkill("spark", new SkillBehaviourPoe2((_, _) => { uses++; return []; }));
        return (session, () => uses);
    }

    [Fact]
    public void A_continuation_during_a_cast_costs_nothing_and_the_next_cast_goes_at_its_aim()
    {
        var (session, uses) = Caster();
        uint spark = InstanceGemsPoe2.FirstGemSkillId;
        session.Handle(PressAt(spark, 10, 0), 0);
        int mana = session.PlayerMana;

        Assert.Empty(session.Handle(HeldAt(spark, 0, 10), 0.3));
        Assert.Equal((1, mana), (uses(), session.PlayerMana));

        var next = Starts(session.Tick(0.7)).Single();                     // the next cast, south (0, +10)
        Assert.Equal(2, uses());
        Assert.InRange(session.PlayerMana, mana - 5, mana - 2);           // 5 paid, a little regenerated
        // Compact cells: the player (200, 200) twice, then the aim (200, 210).
        Assert.EndsWith("80C880C880C880D2" + (GameServer.Core.Protocol.Poe2Build.Is100 ? "86000000" : spark.ToString("X8")) + "FFFF00",
            Convert.ToHexString(next));
        session.Handle(Release, 0.8);
        Assert.Empty(Starts(session.Tick(2)));
    }
}
