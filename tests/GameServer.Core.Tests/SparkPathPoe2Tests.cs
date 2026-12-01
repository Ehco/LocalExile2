using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>
/// Spark's wandering sparks (<see cref="Poe2SparkPath"/>) and the client's random generator (<see cref="Poe2TinyMt"/>).
/// The vectors below come from the client's own machine code (Steam build 26744644) run under an emulator: the seed
/// 0x1415deb00, the 32-bit draw 0x1404eeb30, the float distribution 0x1404fd600 + 0x1404fe230, the integer one
/// 0x1404ff0d0, the point-to-segment distance 0x1421a6830, the vector scale 0x14016cb70 and normalise 0x14016cc10, and
/// the CRT's cosf / sinf / atan2f (0x142c54f00, 0x142c55400, 0x142c54b08).
/// </summary>
public class SparkPathPoe2Tests
{
    static float F(uint bits) => BitConverter.UInt32BitsToSingle(bits);
    static uint B(float f) => BitConverter.SingleToUInt32Bits(f);

    [Fact]
    public void The_seeds_first_step_is_the_constants_the_client_folded_for_its_four_word_keys()
    {
        Assert.Equal([0x40336052u, 0xcfa3723cu, 0x3cac5f71u, 0x3793fdffu], Poe2TinyMt.SeedPrefix(4));
    }

    [Theory]
    [InlineData(new uint[] { 0xffff, 2, 0, 0x1000 }, new uint[] { 81154044, 259722765, 3569637974, 1157158325 },
        new uint[] { 1913194897, 3339497444, 2857877435, 2428780734, 4239267609, 415170231, 4197035181, 3055013412 })]
    [InlineData(new uint[] { 0xffff, 3, 0, 0x1000 }, new uint[] { 4059229981, 1414332620, 3986802270, 2565858709 },
        new uint[] { 1739385297, 3462271811, 3529341419, 405649699, 547525407, 4165750988, 4008771974, 2225847349 })]
    [InlineData(new uint[] { 0x8001, 7, 2, 0x1234 }, new uint[] { 940021098, 2957468889, 3095857741, 274611023 },
        new uint[] { 2822208054, 1612094555, 2778749392, 4120477171, 3571020818, 81331970, 2458679306, 2554056548 })]
    public void The_generator_seeds_and_draws_as_the_clients(uint[] key, uint[] state, uint[] draws)
    {
        var rng = new Poe2TinyMt(key);
        Assert.Equal(state, rng.State);
        Assert.Equal(draws, Enumerable.Range(0, draws.Length).Select(_ => rng.Next()).ToArray());
    }

    [Fact]
    public void The_float_and_integer_distributions_draw_as_the_clients()
    {
        var rng = new Poe2TinyMt(0xffff, 2, 0, 0x1000);
        (uint Lo, uint Hi, uint Out)[] draws =
        [
            (1073741824, 1073741824, 1073741824), (1092616192, 1097859072, 1093449810), (1061997773, 1067030938, 1064769369),
            (0, 1086918619, 1060849243), (3209236443, 1061752795, 1021390944), (0, 1067869798, 1056545177),
            (1056964608, 1063675494, 1059239598),
        ];
        foreach (var (lo, hi, expected) in draws) Assert.Equal(expected, B(rng.Uniform(F(lo), F(hi))));
        Assert.Equal([12, 99, 94, 32, 36], Enumerable.Range(0, 5).Select(_ => rng.Range(0, 99)).ToArray());
    }

    [Theory]
    [InlineData(5, 7, -100, 3, 100, -4, 2356225L, 40049L)]
    [InlineData(0, 0, 3, -50, 3, 50, 9L, 1L)]
    [InlineData(12, 30, -40, -40, 60, 60, 3240000L, 20000L)]
    [InlineData(200, 1, -100, 0, 100, 0, 10001L, 1L)]
    [InlineData(-7, 19, -500, 2, 500, -1, 341473441L, 1000009L)]
    public void The_distance_to_the_corridors_axis_is_the_clients(int px, int py, int ax, int ay, int bx, int by, long num, long den)
    {
        Assert.Equal(B(MathF.Sqrt((float)num / (float)den)), B(Poe2SparkPath.SegmentDistance((px, py), (ax, ay), (bx, by))));
    }

    [Theory]
    [InlineData(7, -3, 1071225242u, 12, -5)]
    [InlineData(-13, 5, 1056964608u, -6, 3)]
    [InlineData(3, 4, 1076258406u, 8, 10)]
    [InlineData(-1, -1, 1056964608u, 0, 0)]
    public void A_vector_is_scaled_and_rounded_as_the_clients(int x, int y, uint f, int ox, int oy)
    {
        Assert.Equal((ox, oy), Poe2SparkPath.Scale(x, y, F(f)));
    }

    [Theory]
    [InlineData(7, -3, 1140457472u, 460, -197)]
    [InlineData(-13, 5, 3287941120u, 467, -179)]
    [InlineData(3, 4, 1060320051u, 0, 1)]
    public void A_vector_is_normalised_as_the_clients(int x, int y, uint length, int ox, int oy)
    {
        float l = Poe2SparkPath.Length(x, y);
        Assert.Equal((ox, oy), Poe2SparkPath.Scale(x, y, F(length) / l));
    }

    [Theory]
    [InlineData(1050253722u, 1064603887u, 1050103405u)]
    [InlineData(1067320345u, 1051260123u, 1064413412u)]
    [InlineData(1077516698u, 3212349623u, 1047854528u)]
    [InlineData(1082969293u, 3197983417u, 3212024882u)]
    [InlineData(1086115021u, 1064136507u, 3200216256u)]
    [InlineData(3206125978u, 1062422834u, 3205532777u)]
    [InlineData(1086744166u, 1065295202u, 3182045920u)]
    public void Cos_and_sin_agree_with_the_clients_crt_within_an_ulp(uint x, uint cos, uint sin)
    {
        Assert.InRange((long)B(MathF.Cos(F(x))) - cos, -1, 1);
        Assert.InRange((long)B(MathF.Sin(F(x))) - sin, -1, 1);
    }

    [Theory]
    [InlineData(1077936128u, 1082130432u, 1059372157u)]
    [InlineData(3231711232u, 1073741824u, 3214433132u)]
    [InlineData(0u, 3212836864u, 1078530011u)]
    [InlineData(3235905536u, 3239051264u, 3223241043u)]
    [InlineData(1053609165u, 1063675494u, 1054220672u)]
    public void Atan2_agrees_with_the_clients_crt_within_an_ulp(uint y, uint x, uint r)
    {
        Assert.InRange((long)B(MathF.Atan2(F(y), F(x))) - r, -1, 1);
    }

    static readonly Poe2SparkPath.Stats SparkStats = new(DurationMs: 2000, PathingWidthBounds: 20);

    static Poe2SparkPath.Flight Fly(byte index, (int X, int Y) aim, uint owner = 0x1000) =>
        Poe2SparkPath.Fly(new(0xffff, index, 0, owner), (200, 200), aim, 1000f, SparkStats);

    [Fact]
    public void The_same_seed_flies_the_same_path_and_another_index_another()
    {
        var a = Fly(2, (214, 200));
        var b = Fly(2, (214, 200));
        var c = Fly(3, (214, 200));
        Assert.Equal(a.Legs, b.Legs);
        Assert.NotEqual(a.Legs.Select(l => l.To), c.Legs.Select(l => l.To));
        Assert.NotEqual(a.Legs.Select(l => l.To), Fly(2, (214, 200), owner: 0x1001).Legs.Select(l => l.To));
    }

    [Fact]
    public void The_first_leg_goes_10_to_15_cells_straight_at_the_aim()
    {
        for (byte i = 2; i < 40; i++)
        {
            var first = Fly(i, (214, 200)).Legs[0];
            Assert.Equal((200, 200), first.From);
            Assert.Equal(200, first.To.Y);
            Assert.InRange(first.To.X - 200, 10, 15);
        }
    }

    [Fact]
    public void A_spark_wanders_but_stays_within_its_corridor_and_ends_after_its_duration()
    {
        for (byte i = 2; i < 60; i++)
        {
            var f = Fly(i, (214, 200));
            Assert.Equal(2f, f.Duration);
            Assert.True(f.Legs.Count > 5);
            // The duration, or earlier once 150 cells from the start (a spark mostly goes forward at ~92 cells/s).
            Assert.InRange(f.End, 1.5, 2.0);
            if (f.End < 2.0)
            {
                var end = Poe2SparkPath.At(f, f.End);
                Assert.InRange(Math.Sqrt(Math.Pow(end.X - 200, 2) + Math.Pow(end.Y - 200, 2)), 149.5, 150.5);
            }
            Assert.Contains(f.Legs, l => l.To.Y != l.From.Y);             // not a straight line
            foreach (var leg in f.Legs)
            {
                // A leg that would end beyond the bounds is cut to at most a cell (0x141bdcf14), so no end is further
                // out than the bounds plus that cell.
                Assert.InRange(Math.Abs(leg.To.Y - 200), 0, 21);
                // Each leg at 0.8-1.2 × 1000 world units/s.
                double cells = Math.Sqrt(Math.Pow(leg.To.X - leg.From.X, 2) + Math.Pow(leg.To.Y - leg.From.Y, 2));
                if (cells > 0)
                    Assert.InRange(cells * Poe2SparkPath.UnitsPerCell / (leg.End - leg.Start), 799.0, 1201.0);
            }
        }
    }

    [Fact]
    public void A_spark_ends_150_cells_from_where_it_started()
    {
        var f = Poe2SparkPath.Fly(new(0xffff, 2, 0, 0x1000), (200, 200), (214, 200), 1000f, SparkStats with { DurationMs = 10_000 });
        Assert.True(f.End < 10);
        var end = Poe2SparkPath.At(f, f.End);
        Assert.InRange(Math.Sqrt(Math.Pow(end.X - 200, 2) + Math.Pow(end.Y - 200, 2)), 149, 151);
    }

    // ---- in the session ----

    // Spark with its real stat set: spark_pathing_width_bounds 20 and the 660 ms hit list (gems.json, SparkPlayer).
    static readonly Poe2Gems.Gem Spark = SpellsPoe2Tests.SpellGem("SparkPlayer", ["Spell", "Projectile", "ProjectilesFromUser", "Lightning", "Duration"], 700,
        [new("SparkPlayer", ["base_is_projectile"], new() { ["base_skill_effect_duration"] = 2000, ["spark_pathing_width_bounds"] = 20,
            ["spark_min_time_between_target_clearing_ms"] = 660 },
            new() { ["spell_minimum_base_lightning_damage"] = 1, ["spell_maximum_base_lightning_damage"] = 10 },
            new() { ["base_number_of_projectiles"] = 4 })]);

    [Fact]
    public void A_cast_flies_each_spark_from_its_own_seed_in_the_clients_firing_order()
    {
        var s = SpellsPoe2Tests.InWorld(Spark, 1000, (300, 300));
        s.Handle(Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF00" + 30.ToString("X8") + 0.ToString("X8")), 0);
        s.Handle(InstanceCombatPoe2Tests.Release, 0);
        for (double t = 0.033; t <= 0.6; t += 0.033) s.Tick(t);
        var sparks = s.LastSparks;
        Assert.Equal(4, sparks.Count);
        Assert.Equal([2, 3, 4, 5], sparks.Select(x => (int)x.Seed.Index));
        Assert.All(sparks, x => Assert.Equal((ushort)0xffff, x.Seed.Sequence));
        Assert.All(sparks, x => Assert.Equal(s.PlayerId, x.Seed.Owner));
        // Left to right over the fan: the first spark's first leg turns one way off the aim, the last the other way.
        Assert.True(sparks[0].Flight.Legs[0].To.Y < 200);
        Assert.True(sparks[3].Flight.Legs[0].To.Y > 200);
    }

    [Fact]
    public void A_monster_on_a_sparks_drawn_path_is_struck_when_the_spark_gets_there()
    {
        // Fly the sparks once to find where the first one is 0.4 s after its release, then stand a monster there.
        var probe = SpellsPoe2Tests.InWorld(Spark, 1000, (400, 400));
        probe.Handle(Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF00" + 30.ToString("X8") + 0.ToString("X8")), 0);
        probe.Handle(InstanceCombatPoe2Tests.Release, 0);
        for (double t = 0.033; t <= 0.6; t += 0.033) probe.Tick(t);
        var flight = probe.LastSparks[0].Flight;
        var at = Poe2SparkPath.At(flight, 0.4);
        var cell = ((int)Math.Round(at.X), (int)Math.Round(at.Y));

        var s = SpellsPoe2Tests.InWorld(Spark, 1000, cell);
        s.Handle(Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF00" + 30.ToString("X8") + 0.ToString("X8")), 0);
        s.Handle(InstanceCombatPoe2Tests.Release, 0);
        for (double t = 0.033; t <= 3; t += 0.033) s.Tick(t);
        Assert.True(s.MonsterLife(0) < 1000);
    }

    [Fact]
    public void Without_the_switch_sparks_fly_straight_as_before()
    {
        var s = SpellsPoe2Tests.InWorld(Spark, 100, (230, 200));
        s.SparkPaths = false;
        s.Handle(Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF00" + 30.ToString("X8") + 0.ToString("X8")), 0);
        s.Handle(InstanceCombatPoe2Tests.Release, 0);
        for (double t = 0.033; t <= 0.9; t += 0.033) s.Tick(t);
        Assert.Empty(s.LastSparks);
        Assert.InRange(s.MonsterLife(0), 90, 99);
    }
}
