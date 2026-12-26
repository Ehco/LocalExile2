using System.Buffers.Binary;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit;

namespace GameServer.Core.Tests;

/// <summary>Contagion against its gem's own data and text: one enemy, the spread, its wisps, and the minions raised from its
/// corpses (1.0.1, live 2026-12-25).</summary>
public class ContagionPoe2Tests
{
    const uint First = InstanceGemsPoe2.FirstGemSkillId;

    internal static byte[] CastAt(int dx, int dy, uint skill = First) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + dx.ToString("X8") + dy.ToString("X8"));
    internal static byte[] CastOn(uint target, int x, int y) =>
        Convert.FromHexString("01A500" + First.ToString("X8") + "0400FF08" + target.ToString("X8") + x.ToString("X8") + y.ToString("X8"));
    static ushort Id(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m);

    static List<byte[]> Click(InstanceSessionPoe2 s, byte[] use, double now) => [.. s.Handle(use, now), .. s.Handle(InstanceCombatPoe2Tests.Release, now)];
    static List<byte[]> Run(InstanceSessionPoe2 s, double from, double to)
    {
        var sent = new List<byte[]>();
        for (double t = from; t <= to; t += 0.033) sent.AddRange(s.Tick(t));
        return sent;
    }

    // Contagion as gems.json has it on 1.0.1, with `perMinute` chaos a minute (117 at level 1).
    internal static Poe2Gems.Gem Contagion(int perMinute) => SpellsPoe2Tests.SpellGem("ContagionPlayer", ["Spell", "Area", "Duration", "DamageOverTime", "Chaos"], 1000,
        [new("ContagionPlayer", ["spell_damage_modifiers_apply_to_skill_dot"], new()
        {
            ["base_skill_effect_duration"] = 5000, ["active_skill_base_area_of_effect_radius"] = 17,
            ["contagion_spread_magnitude_+%_final"] = 100, ["contagion_maximum_spread_magnitude_+%_final"] = 300,
        }, new() { ["base_chaos_damage_to_deal_per_minute"] = perMinute })]);

    [Fact]
    public void Contagion_afflicts_one_enemy_the_one_clicked_or_the_nearest_to_the_aim()
    {
        var clicked = SpellsPoe2Tests.InWorld(Contagion(117), 1000, (240, 200), (243, 200), (246, 200));
        Click(clicked, CastOn(clicked.MonsterId(2), 246, 200), 0);
        Run(clicked, 0.033, 1);
        Assert.Equal([0, 0, 1.95], Enumerable.Range(0, 3).Select(clicked.MonsterSpellDot));

        var ground = SpellsPoe2Tests.InWorld(Contagion(117), 1000, (240, 200), (250, 200));
        Click(ground, CastAt(47, 0), 0);
        Run(ground, 0.033, 1);
        Assert.Equal([0, 1.95], Enumerable.Range(0, 2).Select(ground.MonsterSpellDot));
    }

    [Theory]
    [InlineData(212)]       // the enemy aimed at is still within the radius of the cursor at the release, but no longer the nearest
    [InlineData(150)]       // it has left the radius
    public void Contagion_at_the_ground_afflicts_the_enemy_nearest_the_cursor_when_the_cast_starts(int runsTo)
    {
        // A pack runs at and past the player during the cast: 0 is next to the cursor (225, 200) at the press, 1 is there at the release.
        var s = SpellsPoe2Tests.InWorld(Contagion(117), 1000, (227, 200), (245, 200));
        foreach (var (i, x) in new[] { (0, runsTo), (1, 225) })
        {
            var walk = s.MonsterWalkOf(i);
            walk.Speed = 200;
            walk.Go((x, 200), 0);
        }
        Click(s, CastAt(25, 0), 0);
        Run(s, 0.033, 1);
        Assert.Equal([1.95, 0], Enumerable.Range(0, 2).Select(s.MonsterSpellDot));
    }

    [Fact]
    public void Contagion_at_the_ground_afflicts_an_enemy_that_comes_to_the_cursor_during_the_cast()
    {
        var s = SpellsPoe2Tests.InWorld(Contagion(117), 1000, (260, 200));
        var walk = s.MonsterWalkOf(0);
        walk.Speed = 200;
        walk.Go((225, 200), 0);
        Click(s, CastAt(25, 0), 0);
        Run(s, 0.033, 1);
        Assert.Equal(1.95, s.MonsterSpellDot(0));
    }

    [Fact]
    public void Contagion_deals_its_damage_for_five_seconds_and_does_not_stun()
    {
        var s = SpellsPoe2Tests.InWorld(Contagion(117 * 20), 1000, (240, 200));
        Click(s, CastAt(40, 0), 0);
        Run(s, 0.033, 8);
        Assert.InRange(1000 - s.MonsterLife(0), 194, 195);      // 39 a second for 5 s
        Assert.Equal(0, s.MonsterSpellDot(0));
    }

    [Fact]
    public void Contagion_gains_100_percent_more_a_spread_up_to_300()
    {
        // A line 12 cells apart, each in reach of the next only; every one of 30 life.
        var s = SpellsPoe2Tests.InWorld(Contagion(60 * 30), 30, (220, 200), (232, 200), (244, 200), (256, 200), (268, 200), (280, 200));
        Click(s, CastAt(20, 0), 0);
        var seen = new double[6];
        for (double t = 0.033; t < 8; t += 0.033)
        {
            s.Tick(t);
            for (int i = 0; i < 6; i++) seen[i] = Math.Max(seen[i], s.MonsterSpellDot(i));
        }
        Assert.Equal([30, 60, 90, 120, 120, 120], seen.Select(x => Math.Round(x, 6)));
        Assert.All(Enumerable.Range(0, 6), i => Assert.Equal(0, s.MonsterLife(i)));
    }

    [Fact]
    public void The_wisps_messages_are_what_client_1_0_1_reads()
    {
        // The object header; compact length 12, one variable: its hash, 0, one object, the dead monster (little-endian).
        Assert.Equal("02FE" + "00010203" + "00000000" + "00" + "0000" + "0C" + "01" + "F75491C7" + "00" + "01" + "01" + "44332211",
            Convert.ToHexString(InstanceContagionPoe2.Source(0x10203, 0x11223344)));
        // The object header; AddEffectPack, u16 length 5, a pack follows: row 784 + 1 (little-endian).
        Assert.Equal("02FF" + "00010203" + "00000000" + "00" + "0000" + "2D87" + "0005" + "01" + "11030000",
            Convert.ToHexString(InstanceContagionPoe2.Play(0x10203)));
        // The same with row 783 + 1, and the player's stat 0x4bb7 at -1 for its three lists.
        Assert.Equal("02FF" + "00010203" + "00000000" + "00" + "0000" + "2D87" + "0005" + "01" + "10030000",
            Convert.ToHexString(InstanceContagionPoe2.Apply(0x10203)));
        Assert.Equal(InstanceCombatPoe2.PlayerStatsUpdate(0x1000, [(0x4bb7u, -1)]), InstanceContagionPoe2.NoClientPick(0x1000));
        Assert.Equal((0x322, 0x323), (Poe2WireIds.Client101.ToWire(InstanceContagionPoe2.ObjectVariablesId),
            Poe2WireIds.Client101.ToWire(InstanceContagionPoe2.StartTaskId)));
    }

    [Fact]
    public void Wisps_fly_from_the_dead_monster_to_each_one_it_spreads_to()
    {
        // 0 dies; 1 and 2 are in the spread's reach, 3 is not. Nothing is sent to the clients before 1.0.1.
        var s = Both(Contagion(60 * 40), Unearth(), [30, 1000, 1000, 1000], [(220, 200), (232, 200), (220, 210), (290, 200)]);
        Click(s, CastOn(s.MonsterId(0), 220, 200), 0);
        var sent = Run(s, 0.033, 4);
        Assert.Equal(0, s.MonsterLife(0));
        Assert.Equal([80, 80, 0], new[] { 1, 2, 3 }.Select(s.MonsterSpellDot));
        var wisps = sent.Where(m => Id(m) is InstanceContagionPoe2.ObjectVariablesId or InstanceContagionPoe2.StartTaskId).ToList();
        byte[][] expected = !Poe2Build.Is101 ? [] : [InstanceContagionPoe2.Apply(s.MonsterId(0)), .. new[] { 2, 1 }.SelectMany(i => new[]
            { InstanceContagionPoe2.Source(s.MonsterId(i), s.MonsterId(0)), InstanceContagionPoe2.Play(s.MonsterId(i)) })];
        Assert.Equal(expected, wisps);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_burst_of_a_cast_is_drawn_on_the_enemy_it_afflicts(bool clicked)
    {
        // Three enemies in reach of the client's own pick (20 cells): it is turned off before the client's contact event, and the
        // server plays the burst on the one afflicted, with its debuff.
        var s = SpellsPoe2Tests.InWorld(Contagion(117), 1000, (240, 200), (243, 200), (246, 200));
        bool on = Poe2Build.Is101;
        for (int cast = 0; cast < 2; cast++)
        {
            double at = cast * 2;
            var start = Click(s, clicked ? CastOn(s.MonsterId(2), 246, 200) : CastAt(47, 0), at);
            Assert.Equal(on ? 1 : 0, start.Count(m => m.AsSpan().SequenceEqual(InstanceCombatPoe2.StatsUpdate(s.PlayerId, [(0x4bb7u, -1)]))));
            var sent = Run(s, at + 0.033, at + 1.5);
            Assert.Equal(on ? [InstanceContagionPoe2.Apply(s.MonsterId(2))] : [], sent.Where(m => Id(m) == InstanceContagionPoe2.StartTaskId));
            Assert.Equal([0, 0, 1.95], Enumerable.Range(0, 3).Select(s.MonsterSpellDot));
        }
    }

    [Fact]
    public void A_cast_with_no_enemy_in_reach_draws_no_burst_on_one()
    {
        var s = SpellsPoe2Tests.InWorld(Contagion(117), 1000, (300, 200));
        Click(s, CastAt(20, 0), 0);
        Assert.DoesNotContain(Run(s, 0.033, 1.5), m => Id(m) == InstanceContagionPoe2.StartTaskId);
    }

    [Fact]
    public void A_spread_starts_contagions_five_seconds_again()
    {
        // 10 a second: 0 dies of its 40 life after 4 s, 1 takes 20 a second for a whole 5 s from then on.
        var s = Both(Contagion(60 * 10), Unearth(), [40, 1000], [(220, 200), (232, 200)]);
        Click(s, CastAt(20, 0), 0);
        double from = 0, to = 0;
        for (double t = 0.033; t < 14; t += 0.033)
        {
            s.Tick(t);
            if (s.MonsterSpellDot(1) == 0) continue;
            Assert.Equal(20, s.MonsterSpellDot(1), 6);
            if (from == 0) from = t;
            to = t;
        }
        Assert.InRange(from, 4, 5.5);
        Assert.InRange(to - from, 4.7, 5.3);
        Assert.InRange(1000 - s.MonsterLife(1), 98, 100);
    }

    [Fact]
    public void The_spread_factor_is_the_gems()
    {
        var part = new SpellPayload("ContagionPlayer", new HashSet<string>(), new Dictionary<string, int>
            { ["contagion_spread_magnitude_+%_final"] = 100, ["contagion_maximum_spread_magnitude_+%_final"] = 300 }, [], []);
        Assert.Equal([1.0, 2, 3, 4, 4], Enumerable.Range(0, 5).Select(n => InstanceSessionPoe2.ContagionSpreadMore(part, n)));
    }

    // Unearth as gems.json has it on 1.0.1, its damage made visible.
    internal static Poe2Gems.Gem Unearth(int castMs = 950)
    {
        var g = SpellsPoe2Tests.SpellGem("UnearthPlayer", ["Spell", "Physical", "Duration", "Area", "Minion", "Hit"], castMs,
            [new("UnearthPlayer", ["is_area_damage"], new()
            {
                ["unearth_base_cone_speed_multiplier"] = 50, ["active_skill_base_area_of_effect_radius"] = 60, ["bone_cone_angle"] = 40,
            }, new() { ["spell_minimum_base_physical_damage"] = 40, ["spell_maximum_base_physical_damage"] = 60 })]);
        return g with { Effect = g.Effect with { Minion = true } };
    }

    static readonly Poe2Buffs.Buff CarrierRow = new(InstanceSessionPoe2.ContagionCarrierBuff, 2318, true, 533, 0, false, [], "ContagionDebuffAllied", 0);

    static InstanceSessionPoe2 Both(Poe2Gems.Gem a, Poe2Gems.Gem b, int life, params (int X, int Y)[] at) =>
        Both(a, b, [.. at.Select(_ => life)], at);

    internal static InstanceSessionPoe2 Both(Poe2Gems.Gem a, Poe2Gems.Gem b, int[] lives, (int X, int Y)[] at)
    {
        b = b with { Row = 901, Hash = b.Hash + 1 };
        int[] gems = [Poe2Gems.Encode(a.Row, 1, 0), Poe2Gems.Encode(b.Row, 1, 1)];
        var table = new Poe2Gems([a, b], []);
        static Poe2Monster Zombie(int x, int y, int life) => new("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(x, y, (uint)life, MonsterObjectPoe2.BaseComponents),
            new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, [], ObjectSize: 3));
        var crawler = new Poe2Monsters.Variety(Poe2Monsters.UnearthMinion, 1706, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 1000,
            MaximumAttackDistance: 6, MovementSpeed: 30, MaxAgroRange: 40);
        var s = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 200, Skills: [.. InstanceGemsPoe2.Skills(table, gems)]),
            monsters: [.. at.Select((p, i) => Zombie(p.X, p.Y, lives[i]))], random: new Random(1), gems: gems, gemTable: table,
            minion: new Poe2Monster(crawler.Id, 1706, 2, new MonsterObjectPoe2(0, 0, 40, MonsterObjectPoe2.BaseComponents,
                Skills: [new(ActorSkillsPoe2.FirstSkillId, 21391, 26777)]), crawler, null, new Poe2Monsters.Attack(1, 1, 1000, 6, 21391, 26777)));
        s.Buffs = new Poe2Buffs([CarrierRow]);
        s.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return s;
    }

    [Fact]
    public void Contagion_takes_essence_drain_with_it()
    {
        var drain = SpellsPoe2Tests.SpellGem("EssenceDrainPlayer", ["Spell", "Projectile", "ProjectilesFromUser", "Chaos", "DamageOverTime"], 800,
            [new("EssenceDrainPlayer", ["base_is_projectile"], [], new() { ["spell_minimum_base_chaos_damage"] = 1, ["spell_maximum_base_chaos_damage"] = 1 }),
             new("EssenceDrainDotPlayer", [], new() { ["base_skill_effect_duration"] = 4000 }, new() { ["base_chaos_damage_to_deal_per_minute"] = 600 })]);
        // 0 dies about 2 s after the drain (10 a second and Contagion's 2); 1 is 12 cells behind it, off the drain's line.
        var s = Both(Contagion(120), drain, [20, 1000], [(220, 200), (220, 212)]);
        Click(s, CastAt(20, 0), 0);
        Run(s, 0.033, 1);
        Click(s, CastAt(20, 0, First + 1), 1.02);
        double most = 0, from = 0, to = 0;
        for (double t = 1.05; t < 12; t += 0.033)
        {
            s.Tick(t);
            double rate = s.MonsterSpellDot(1);
            most = Math.Max(most, rate);
            if (rate < 10) continue;
            if (from == 0) from = t;
            to = t;
        }
        Assert.Equal(0, s.MonsterLife(0));
        Assert.Equal(10 + 2 * 2, most, 6);       // the drain as it was, the Contagion doubled
        Assert.InRange(to - from, 3.7, 4.3);     // the drain's own four seconds, started again by the spread
    }

    [Fact]
    public void A_minion_raised_from_a_contagious_corpse_infects_what_it_hits()
    {
        var unearth = Unearth() with { Levels = [.. Unearth().Levels.Select(l => l with { Combat = l.Combat! with { Sets = null } })] };   // no spikes: the minion's hits only
        var s = Both(Contagion(60 * 40), unearth, 1000, (215, 200), (235, 200));
        // 25 seconds at 40 a second kill 0; 1 is out of the spread's reach (20 cells).
        double t = 0;
        while (s.MonsterLife(0) > 0 && t < 60)
        {
            Click(s, CastOn(s.MonsterId(0), 215, 200), t);
            for (int k = 0; k < 60; k++) s.Tick(t += 0.033);
        }
        Assert.Equal((0, 1000), (s.MonsterLife(0), s.MonsterLife(1)));
        Click(s, CastAt(15, 0, First + 1), t += 1.1);
        var sent = new List<byte[]>();
        for (int k = 0; k < 150 && s.MonsterSpellDot(1) == 0; k++) sent.AddRange(s.Tick(t += 0.033));
        Assert.Equal(40, s.MonsterSpellDot(1), 6);
        // The minion wears the carrier's look.
        Assert.Single(sent, m => Id(m) == InstanceBuffsPoe2.AddBuffId && BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(15)) == 2318);
    }

    [Fact]
    public void A_contagious_minions_killing_hit_spreads_the_contagion()
    {
        var unearth = Unearth() with { Levels = [.. Unearth().Levels.Select(l => l with { Combat = l.Combat! with { Sets = null } })] };
        // 1 dies of any hit; 2, 12 cells behind it, is what the Contagion goes on to.
        var s = Both(Contagion(60 * 40), unearth, [1000, 1, 1000], [(215, 200), (240, 200), (252, 200)]);
        double t = 0;
        while (s.MonsterLife(0) > 0 && t < 60)
        {
            Click(s, CastOn(s.MonsterId(0), 215, 200), t);
            for (int k = 0; k < 60; k++) s.Tick(t += 0.033);
        }
        Click(s, CastAt(15, 0, First + 1), t += 1.1);
        for (int k = 0; k < 200 && s.MonsterLife(1) > 0; k++) s.Tick(t += 0.033);
        for (int k = 0; k < 5; k++) s.Tick(t += 0.033);
        Assert.Equal(0, s.MonsterLife(1));
        Assert.Equal(80, s.MonsterSpellDot(2), 6);      // spread once more: twice the damage
    }

}
