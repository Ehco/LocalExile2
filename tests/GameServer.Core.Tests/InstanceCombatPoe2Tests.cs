using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Tests;

/// <summary>PoE2 hits on monsters and their life (PORTING-POE2.md, wave 22).</summary>
public class InstanceCombatPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));

    // The player at (200, 200), one zombie (life 20) at (210, 200); its id is 0x1001 (no exits).
    static InstanceSessionPoe2 InWorld(int seed = 1, int monsterLife = 20)
    {
        var zombie = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(210, 200, (uint)monsterLife, MonsterObjectPoe2.BaseComponents));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: WarriorSkills),
            monsters: [zombie], random: new Random(seed));
        session.Handle(AreaGenerated, 0);
        return session;
    }

    // Punch (0x102) on object 0x1001 at its cell, as the client sends it.
    static readonly byte[] PunchZombie = Convert.FromHexString("01A500000001020400FF08000010010000" + "00D2" + "000000C8");

    [Fact]
    public void Life_update_sends_every_field_of_the_pool()
    {
        Assert.Equal("01CF" + "00001003" + "00000000" + "00" + "0000" + "F0" + "00" + "0F" + "00000000" + "00000000" + "0000",
            Convert.ToHexString(InstanceCombatPoe2.LifeUpdate(0x1003, 15)));
        // Mana is pool 1 on build 26744644 (4 is ward; the 0x1cf handler 0x141d9c120).
        Assert.Equal("F1", Convert.ToHexString(InstanceCombatPoe2.LifeUpdate(1, 0, InstanceCombatPoe2.ManaPool), 13, 1));
    }

    [Fact]
    public void Punch_is_an_attack_and_the_dodge_roll_is_not()
    {
        Assert.Equal(new AttackPoe2(2, 8, 606, 8), AttackPoe2.Of(WarriorSkills[0]));
        Assert.Null(AttackPoe2.Of(WarriorSkills[1]));
    }

    [Fact]
    public void The_hit_lands_after_the_approach_and_half_the_attack_time()
    {
        var session = InWorld();
        int damage = new Random(1).Next(2, 9);

        session.Handle(PunchZombie, 0);
        session.Handle(Release, 0);   // the client lets go at once
        // The client walks until its range test holds (Poe2ClientReach: Punch's maximum distance 8, the zombie's
        // targeting size 0, the player's body 4): within max(8 − 1 + 0, 0 + 1 + 4) = 7 cells, so 3 of the 10 cells at
        // 37 cells/s, then swings for half of 606 ms: the hit at 0.384 s (before: 7.3 cells to 2.7 apart, 0.5 s).
        var early = session.Tick(0.37);
        var hit = session.Tick(0.40);

        Assert.Empty(early);
        // The action hit (0x1cd: the punch's effects on the zombie, east of the player), then its life.
        Assert.Equal([InstanceSkillsPoe2.ActionHit(0x1000, 0x1001, InstanceSkillsPoe2.MeleeHitFlags, 64),
            InstanceCombatPoe2.LifeUpdate(0x1001, 20 - damage)], hit);
        Assert.Equal(20 - damage, session.MonsterLife(0));
        Assert.Equal((203, 200), session.Walk.Cell(0.40));
        Assert.Empty(session.Tick(1));
    }

    [Fact]
    public void Life_stops_at_zero_and_a_dead_monster_takes_no_more_hits()
    {
        var session = InWorld(monsterLife: 1);

        session.Handle(PunchZombie, 0);
        session.Handle(Release, 0);   // the client lets go at once
        var kill = session.Tick(1);
        var echo = session.Handle(PunchZombie, 2);
        session.Handle(Release, 2);   // the client lets go at once

        Assert.Equal([InstanceSkillsPoe2.ActionHit(0x1000, 0x1001, InstanceSkillsPoe2.MeleeHitFlags, 64),
            InstanceCombatPoe2.StatsUpdate(0x1001, [(InstanceCombatPoe2.HideMiniLifeBar, 1)]),
            InstanceCombatPoe2.LifeUpdate(0x1001, 0)], kill);
        Assert.Equal("01D3" + "00001001" + "00000000" + "00" + "0000" + "00" + "01" + (Poe2Build.Is101 ? "A675" : Poe2Build.Is100 ? "A674" : "A733") + "01", Convert.ToHexString(kill[1]));
        Assert.Equal(InstanceSkillsPoe2.ActionStartedId, (ushort)(echo.Single()[0] << 8 | echo.Single()[1]));
        Assert.Empty(session.Tick(5));
    }

    // A punch at a cell out of reach: the client walks there first (live 2026-11-29: 50 cells while the server's cell
    // stayed put, and the next echo put the player back). The estimate follows, and the swing lands there.
    [Fact]
    public void A_melee_use_at_the_ground_out_of_reach_walks_there_first()
    {
        var session = InWorld();                     // the player at (200, 200), the zombie at (210, 200)
        // Punch (0x102) at the ground, 30 cells south-east... no: 10 cells east and 30 south of the player.
        var punch = Convert.FromHexString("01A500" + "00000102" + "0400FF00" + "0000000A" + "0000001E");

        session.Handle(punch, 0);
        session.Handle(Release, 0);   // the client lets go at once
        session.Tick(0.4);
        var halfway = session.Walk.Cell(0.4);
        session.Tick(2);

        Assert.True(halfway.Y > 205 && halfway.Y < 225, $"halfway at {halfway}");
        var end = session.Walk.Cell(2);
        Assert.True(Math.Abs(end.X - 210) <= 1 && Math.Abs(end.Y - 227) <= 1, $"ends at {end}");
        var echo = session.Handle(punch, 2.1);       // the next use starts from there
        Assert.Equal(InstanceSkillsPoe2.ActionStarted(0x1000, end.X, end.Y, end.X + 10, end.Y + 30, 0x102, 0x0400), echo.Single());
    }

    internal static readonly byte[] Release = Convert.FromHexString("01AC00");

    // The action hit's bytes, as decoded from the client's reader (0x1419a3de0): header, flags, kind 0x11, sequence,
    // the target as a compact uint (0x1005: 90 05), u16 0, the angle, four ailment bytes.
    [Fact]
    public void The_action_hit_is_the_flags_kind_sequence_compact_target_and_angle()
    {
        Assert.Equal("01CD" + "00001000" + "00000000" + "00" + "0000" + "4201" + "11" + "FFFF" + "9005" + "0000" + "40" + "00000000",
            Convert.ToHexString(InstanceSkillsPoe2.ActionHit(0x1000, 0x1005, InstanceSkillsPoe2.MeleeHitFlags, 0x40)));
        Assert.Equal("01CD" + "00001000" + "00000000" + "00" + "0000" + "4090" + "01" + "9005" + "0000" + "80" + "00000000",
            Convert.ToHexString(InstanceSkillsPoe2.ActionHit(0x1000, 0x1005, InstanceSkillsPoe2.SpellChaosHitFlags, 0x80, sequence: null)));
        // A projectile's hit: kind 0x31, the sequence, then the detach index (u8, before the target: reader 0x1419a3e66).
        Assert.Equal("01CD" + "00001000" + "00000000" + "00" + "0000" + "4088" + "31" + "FFFF" + "02" + "9005" + "0000" + "80" + "00000000",
            Convert.ToHexString(InstanceSkillsPoe2.ProjectileHit(0x1000, 0x1005, 0x4088, 0x80)));
        Assert.Equal(64, InstanceSkillsPoe2.HitAngle(1, 0));      // east: a quarter turn
        Assert.Equal(128, InstanceSkillsPoe2.HitAngle(0, 1));     // south
    }
    static IEnumerable<byte[]> Starts(IEnumerable<byte[]> sent) => sent.Where(m => m[0] == 0x01 && m[1] == 0xc8);

    // A held button: one use, then the client waits; it sends 0x1ac when the button is let go (live 2026-11-29). The
    // server swings again at each swing's end until then.
    [Fact]
    public void A_held_use_at_the_ground_swings_again_until_the_release()
    {
        var session = InWorld();
        session.Handle(Convert.FromHexString("01A500" + "00000102" + "0400FF00" + "00000002" + "00000000"), 0);
        var starts = new List<double>();

        for (double t = 0.05; t < 1.5; t += 0.05)
            if (Starts(session.Tick(t)).Any()) starts.Add(t);
        session.Handle(Release, 1.5);
        for (double t = 1.55; t < 3; t += 0.05)
            if (Starts(session.Tick(t)).Any()) starts.Add(t);

        // 606 ms swings: again at about 0.61 and 1.21, none after the release.
        Assert.Equal(2, starts.Count);
        Assert.InRange(starts[0], 0.6, 0.66);
        Assert.InRange(starts[1], 1.2, 1.32);
    }

    [Fact]
    public void A_held_attack_on_a_monster_goes_on_until_it_dies_then_at_the_ground_until_the_release()
    {
        var session = InWorld(monsterLife: 12);       // three or so punches of 2-8
        session.Handle(PunchZombie, 0);

        var sent = Enumerable.Range(1, 200).SelectMany(i => session.Tick(i * 0.05)).ToList();

        Assert.Equal(0, session.MonsterLife(0));
        Assert.True(Starts(sent).Count() >= 1, "no swing after the first");
        // The client still holds the button: the swings go on at the ground where the zombie fell (live 2026-11-29, a
        // held Chaos Bolt stopped when its target died).
        Assert.NotEmpty(Starts(Enumerable.Range(201, 40).SelectMany(i => session.Tick(i * 0.05))));
        session.Handle(Release, 12.05);
        Assert.Empty(Starts(Enumerable.Range(242, 40).SelectMany(i => session.Tick(i * 0.05))));
    }

    [Fact]
    public void A_single_click_at_the_ground_swings_once()
    {
        var session = InWorld();
        session.Handle(Convert.FromHexString("01A500" + "00000102" + "0400FF00" + "00000002" + "00000000"), 0);
        session.Handle(Release, 0.12);

        Assert.DoesNotContain(Enumerable.Range(1, 40).SelectMany(i => session.Tick(i * 0.07)), m => m[0] == 0x01 && m[1] == 0xc8);
    }

    [Fact]
    public void Swings_follow_each_other_at_the_attack_time()
    {
        var session = InWorld();

        session.Handle(PunchZombie, 0);
        session.Handle(Release, 0);   // the client lets go at once
        Assert.Equal(2, session.Tick(0.55).Count);                     // the action hit and the life
        // The first swing ends at 0.196 + 0.606; the second press, of the same skill, waits for it (the client's queue,
        // InstanceSessionPoe2.ActionQueue.cs): its 0x1c8 goes out at the first frame after 0.802, and it hits 0.303 s later.
        Assert.Empty(session.Handle(PunchZombie, 0.6));
        Assert.Single(session.Tick(0.81), m => m[0] == 0x01 && m[1] == 0xc8);
        Assert.Empty(session.Tick(1.05));
        Assert.Equal(2, session.Tick(1.15).Count);
    }

    [Fact]
    public void A_move_before_the_hit_cancels_it_where_the_approach_had_got()
    {
        var session = InWorld();

        session.Handle(PunchZombie, 0);
        session.Handle(Release, 0);   // the client lets go at once
        session.Handle(Convert.FromHexString("0063000000000000"), 0.027);    // stop, half way to the reach

        Assert.Empty(session.Tick(1));
        Assert.Equal((201, 200), session.Walk.Cell(1));
    }
}
