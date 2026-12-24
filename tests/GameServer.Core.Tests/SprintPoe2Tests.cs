using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2 sprinting: the dodge roll's key held (PORTING-POE2.md, wave 43).</summary>
public class SprintPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    // Live 2026-11-04: Space (the dodge roll, a cell relative to the player).
    static readonly byte[] DodgeUse = Convert.FromHexString("01A500000001030400FF0000000007FFFFFFE8");
    static readonly byte[] PunchUse = Convert.FromHexString("01A500000001020400FF0000000007FFFFFFE8");

    // WASD east (dx 180) and the stop, in lockstep (no cell).
    static readonly byte[] East = Convert.FromHexString("00630080B400000000");
    static readonly byte[] Stop = Convert.FromHexString("0063000000000000");

    // C→S 0x1ad: the dodge roll's key let go.
    static readonly byte[] DodgeReleased = Convert.FromHexString("01AD000000010300");

    static InstanceSessionPoe2 InWorld(PlayerObjectPoe2? player = null)
    {
        var skills = Poe2StartingSkills.For(Accounts.Poe2Classes.Of(Accounts.CharacterClass.Warrior));
        var session = new InstanceSessionPoe2(player ?? new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Skills: skills));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    // The sprint's stats to the base list and to the two weapon-set lists (InstanceCombatPoe2.PlayerStatsUpdate).
    static string[] AllSprintStats(bool on) =>
        [.. InstanceCombatPoe2.PlayerStatsUpdate(InstanceSessionPoe2.DefaultPlayerId, SprintList(on)).Select(Convert.ToHexString)];

    static byte[] SprintStats(bool on, int permyriad = 0) => InstanceCombatPoe2.StatsUpdate(InstanceSessionPoe2.DefaultPlayerId,
        SprintList(on, permyriad));

    static (uint Key, int Value)[] SprintList(bool on, int permyriad = 0) =>
    [
        (InstanceSessionPoe2.IsSprintingStat, on ? 1 : 0), (InstanceSessionPoe2.MoveSpeedFromSprintStat, on ? 50 : 0),
        (Poe2CharacterStats.MovementVelocityPermyriad, permyriad + (on ? 5000 : 0)),
    ];

    static IEnumerable<string> Hex(IEnumerable<byte[]> messages) => messages.Select(Convert.ToHexString);

    [Fact]
    public void Holding_the_dodge_roll_while_walking_sprints_from_its_sprint_start_at_half_again_the_speed()
    {
        var session = InWorld();
        session.Handle(East, 0);
        Assert.Equal("01C8", Convert.ToHexString(session.Handle(DodgeUse, 0.1).Single(), 0, 2));   // the roll

        Assert.DoesNotContain("01D3", session.Tick(0.5).Select(m => Convert.ToHexString(m, 0, 2)));
        Assert.Contains(Convert.ToHexString(SprintStats(true)), Hex(session.Tick(0.6)));
        Assert.True(session.Sprinting);
        Assert.Equal(DirectionWalk.DefaultSpeed * 1.5, session.Walk.Speed, 6);
        // 0.1 s at 37 cells/s (to 204), the roll east along the walk for 0.5 s (23 of its 46 cells, to 227; it ends at
        // the sprint's start), then 1 s at 55.5.
        Assert.Equal((227 + (int)(0.5 + 55.5), 200), session.Walk.Cell(1.6));
        Assert.DoesNotContain("01D3", session.Tick(1.7).Select(m => Convert.ToHexString(m, 0, 2)));
    }

    [Fact]
    public void Letting_the_key_go_ends_the_sprint_and_the_speed()
    {
        var session = InWorld();
        session.Handle(East, 0);
        session.Handle(DodgeUse, 0);
        session.Tick(0.5);

        Assert.Equal(AllSprintStats(false), Hex(session.Handle(DodgeReleased, 1)));
        Assert.False(session.Sprinting);
        Assert.Equal(DirectionWalk.DefaultSpeed, session.Walk.Speed);
        Assert.Empty(session.Tick(2));
    }

    [Fact]
    public void A_tap_of_the_dodge_roll_does_not_sprint()
    {
        var session = InWorld();
        session.Handle(East, 0);
        session.Handle(DodgeUse, 0);
        Assert.Empty(session.Handle(DodgeReleased, 0.2));
        session.Tick(0.6);

        Assert.False(session.Sprinting);
    }

    [Fact]
    public void A_tap_let_go_by_the_roll_key_message_does_not_sprint_on_the_next_walk()
    {
        // Live 2026-11-30: a tap sends 0x2e6 1, the roll, 0x1ac and 0x2e6 0, and no 0x1ad; a walk after the sprint's
        // start then sprinted, and the client ran towards the cursor without end.
        var session = InWorld();
        session.Handle(Convert.FromHexString("02E60001"), 0);
        session.Handle(DodgeUse, 0);
        session.Handle(Convert.FromHexString("01AC00"), 0.15);
        session.Handle(Convert.FromHexString("02E60000"), 0.15);
        session.Handle(East, 1);

        Assert.DoesNotContain("01D3", session.Tick(1.5).Select(m => Convert.ToHexString(m, 0, 2)));
        Assert.False(session.Sprinting);
    }

    [Fact]
    public void A_plain_release_ends_a_sprint_but_not_the_hold_before_it()
    {
        var session = InWorld();
        session.Handle(East, 0);
        session.Handle(DodgeUse, 0);
        Assert.Empty(session.Handle(Convert.FromHexString("01AC00"), 0.05));
        session.Tick(0.5);
        Assert.True(session.Sprinting);

        Assert.Equal(AllSprintStats(false), Hex(session.Handle(Convert.FromHexString("01AC00"), 1)));
    }

    [Fact]
    public void Standing_still_does_not_sprint_until_the_player_walks_with_the_key_held()
    {
        var session = InWorld();
        session.Handle(DodgeUse, 0);
        session.Tick(0.6);
        Assert.False(session.Sprinting);

        session.Handle(East, 1);
        session.Tick(1.03);
        Assert.True(session.Sprinting);
    }

    [Fact]
    public void Stopping_or_another_skill_ends_the_sprint()
    {
        var stopped = InWorld();
        stopped.Handle(East, 0);
        stopped.Handle(DodgeUse, 0);
        stopped.Tick(0.5);
        Assert.Equal(Convert.ToHexString(SprintStats(false)), Convert.ToHexString(stopped.Handle(Stop, 1)[0]));
        Assert.False(stopped.Sprinting);
        stopped.Handle(East, 1.1);
        stopped.Tick(2);
        Assert.False(stopped.Sprinting);

        var punched = InWorld();
        punched.Handle(East, 0);
        punched.Handle(DodgeUse, 0);
        punched.Tick(0.5);
        Assert.Equal(Convert.ToHexString(SprintStats(false)), Convert.ToHexString(punched.Handle(PunchUse, 1)[0]));
        Assert.False(punched.Sprinting);
    }

    [Fact]
    public void The_sprint_adds_to_the_players_own_movement_speed_and_keeps_its_other_stats()
    {
        var skills = Poe2StartingSkills.For(Accounts.Poe2Classes.Of(Accounts.CharacterClass.Warrior));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 100, Skills: skills,
            Stats: [(Poe2CharacterStats.MaximumLife, 100), (Poe2CharacterStats.MovementVelocityPermyriad, 1000)]),
            walkSpeed: DirectionWalk.DefaultSpeed * 1.1);
        session.Handle(AreaGenerated, 0);
        session.Handle(East, 0);
        session.Handle(DodgeUse, 0);

        var started = session.Tick(0.5).Single(m => Convert.ToHexString(m, 0, 2) == "01D3" && m[13] == 0);   // the base list
        Assert.Equal(Convert.ToHexString(InstanceCombatPoe2.StatsUpdate(InstanceSessionPoe2.DefaultPlayerId,
            [(Poe2CharacterStats.MaximumLife, 100), (InstanceSessionPoe2.IsSprintingStat, 1), (InstanceSessionPoe2.MoveSpeedFromSprintStat, 50),
             (Poe2CharacterStats.MovementVelocityPermyriad, 6000)])), Convert.ToHexString(started));
        Assert.Equal(DirectionWalk.DefaultSpeed * 1.6, session.Walk.Speed, 6);

        session.Handle(DodgeReleased, 1);
        Assert.Equal(DirectionWalk.DefaultSpeed * 1.1, session.Walk.Speed, 6);
    }

    [Fact]
    public void Release_of_a_skill_key_is_framed_as_8_bytes()
    {
        var messages = InstanceSessionPoe2.Split([.. DodgeReleased, .. Stop], out int rest);

        Assert.Equal(2, messages.Count);
        Assert.Equal(DodgeReleased.Length + Stop.Length, rest);
        Assert.Equal(Poe2StartingSkills.DodgeRollId, InstanceSessionPoe2.ReadReleaseSkill(DodgeReleased));
        Assert.Null(InstanceSessionPoe2.ReadReleaseSkill(Stop));
    }

    [Fact]
    public void Walk_speed_changes_after_the_way_so_far()
    {
        var walk = new DirectionWalk(0, 0, speed: 10);
        walk.Turn(1, 0, 0);
        walk.SetSpeed(20, 1);

        Assert.Equal((30, 0), walk.Cell(2));
        Assert.Throws<ArgumentOutOfRangeException>(() => walk.SetSpeed(0, 2));
    }

    // Live 2026-12-24 on 1.0.1: a gamepad's client with the button still held asks for the roll again, without the press flag.
    [Fact]
    public void Only_a_new_press_rolls_during_a_sprint()
    {
        var session = InWorld();
        session.Handle(East, 0);
        session.Handle(DodgeUse, 0);
        session.Tick(0.5);
        Assert.True(session.Sprinting);

        Assert.Empty(session.Handle(Convert.FromHexString("01A500000001030000FF100000003DFFFFFFFE"), 2.2));
        Assert.Null(session.RollEnd);
        Assert.True(session.Sprinting);
        Assert.Equal("01C8", Convert.ToHexString(session.Handle(DodgeUse, 2.3).Single(), 0, 2));
    }
}
