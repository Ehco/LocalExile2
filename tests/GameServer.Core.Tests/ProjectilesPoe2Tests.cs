using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>
/// The client's projectile geometry (<see cref="Poe2Projectiles"/>): the contact spawn, the fan, the cell stepper and the
/// touch test. The fan steps, facings and stepped cells below come from the client's own machine code (Steam build
/// 26744644) run under an emulator (scripts/re/poe2/spark_vectors.py: 0x141b15b40, atan2f 0x142c54b08 + fmodf
/// 0x1409d3650, 0x141ed6ca0 / 0x141ed72b0).
/// </summary>
public class ProjectilesPoe2Tests
{
    static float F(uint bits) => BitConverter.UInt32BitsToSingle(bits);
    static uint B(float f) => BitConverter.SingleToUInt32Bits(f);

    [Theory]
    [InlineData(1114636288u, 1065353216u, 1125515264u, 4, 0, 0u, 1052955068u)]
    [InlineData(1114636288u, 1065353216u, 1143144448u, 5, 0, 0u, 1035726811u)]
    [InlineData(1114636288u, 1069547520u, 1109393408u, 3, 0, 0u, 1066633083u)]
    [InlineData(1114636288u, 1065353216u, 1148846080u, 2, 0, 1057360530u, 1057360530u)]
    [InlineData(1117782016u, 1065353216u, 1125515264u, 7, 0, 0u, 1051900099u)]
    [InlineData(1114636288u, 1065353216u, 1125515264u, 5, 30, 0u, 1040583314u)]
    [InlineData(1114636288u, 1065353216u, 1125515264u, 5, -1, 0u, 0u)]
    [InlineData(1114636288u, 1077936128u, 1092616192u, 12, 0, 0u, 1058159124u)]
    public void The_fans_step_is_the_clients(uint a, uint m, uint d, int n, int fixedDegrees, uint minimum, uint step)
    {
        Assert.Equal(step, B(Poe2Projectiles.FanStep(F(a), F(m), F(d), n, fixedDegrees, F(minimum))));
    }

    [Theory]
    [InlineData(30, 0, 1070141403u)]
    [InlineData(-7, 5, 1082323663u)]
    [InlineData(-3, -12, 3195722672u)]
    [InlineData(1, 40, 1078425175u)]
    [InlineData(25, -1, 1069806037u)]
    [InlineData(-9, 0, 1083624420u)]
    public void The_facing_before_its_negative_fix_is_the_clients(int dx, int dy, uint fmod)
    {
        // Facing adds 2π to a negative remainder (0x141de9a79); the emulated value is the remainder itself.
        float expected = F(fmod);
        if (0f > expected) expected += 6.28318548f;
        Assert.Equal(B(expected), B(Poe2Projectiles.Facing((100, 100), (100 + dx, 100 + dy))!.Value));
    }

    public static TheoryData<int, int, int, int, int[]> Lines => new()
    {
        { 100, 100, 114, 103, [101, 100, 102, 100, 103, 101, 104, 101, 105, 101, 106, 101, 107, 101, 108, 102, 109, 102, 110, 102, 111, 102, 112, 103, 113, 103, 114, 103] },
        { 100, 100, 97, 112, [100, 101, 100, 102, 99, 103, 99, 104, 99, 105, 99, 106, 98, 107, 98, 108, 98, 109, 98, 110, 97, 111, 97, 112] },
        { 50, 60, 40, 55, [49, 60, 48, 59, 47, 59, 46, 58, 45, 58, 44, 57, 43, 57, 42, 56, 41, 56, 40, 55] },
        { 7, 7, 7, 20, [7, 8, 7, 9, 7, 10, 7, 11, 7, 12, 7, 13, 7, 14, 7, 15, 7, 16, 7, 17, 7, 18, 7, 19, 7, 20] },
        { 200, 200, 189, 211, [199, 201, 198, 202, 197, 203, 196, 204, 195, 205, 194, 206, 193, 207, 192, 208, 191, 209, 190, 210, 189, 211] },
        { 30, 30, 45, 38, [31, 31, 32, 31, 33, 32, 34, 32, 35, 33, 36, 33, 37, 34, 38, 34, 39, 35, 40, 35, 41, 36, 42, 36, 43, 37, 44, 37, 45, 38] },
        { 300, 120, 286, 106, [299, 119, 298, 118, 297, 117, 296, 116, 295, 115, 294, 114, 293, 113, 292, 112, 291, 111, 290, 110, 289, 109, 288, 108, 287, 107, 286, 106] },
    };

    [Theory]
    [MemberData(nameof(Lines))]
    public void A_projectile_steps_through_the_clients_cells(int sx, int sy, int ex, int ey, int[] flat)
    {
        var expected = Enumerable.Range(0, flat.Length / 2).Select(i => (flat[2 * i], flat[2 * i + 1])).ToList();
        Assert.Equal(expected, Poe2Projectiles.LineCells((sx, sy), (ex, ey)));
    }

    [Theory]
    // d² < (size + CollisionRadius)²: Spark (radius 1) touches a size-3 monster up to 3 cells away, not 4.
    [InlineData(1, 3, 3, 0, true)]
    [InlineData(1, 3, 4, 0, false)]
    [InlineData(1, 3, 2, 2, true)]
    [InlineData(1, 3, 3, 3, false)]
    [InlineData(2, 0, 1, 1, true)]
    [InlineData(1, 0, 1, 0, false)]
    [InlineData(1, 0, 0, 0, true)]
    public void A_projectile_touches_as_the_clients_grid_test(int radius, int size, int dx, int dy, bool touches)
    {
        Assert.Equal(touches, Poe2Projectiles.Touches((50, 50), radius, (50 + dx, 50 + dy), size));
    }

    static readonly Poe2Projectiles.ReleaseStats SparkRelease = new(ContactPosition: true, ContactDirection: true, MaintainDirection: false);

    [Fact]
    public void Sparks_start_at_the_hand_65_units_ahead_of_the_players_cell_centre()
    {
        var facing = Poe2Projectiles.Facing((200, 200), (230, 200))!.Value;
        var r = Poe2Projectiles.Fire((200, 200), (230, 200), (0f, -65f), facing, SparkRelease)!.Value;
        var centre = Poe2Projectiles.CentreOf((200, 200));
        Assert.Equal(centre, r.Origin);
        Assert.Equal(65f, r.Spawn.X - centre.X, 3);
        Assert.Equal(0f, r.Spawn.Y - centre.Y, 3);
        // The cell: floor(world × 0.092): 200.5 cells + 65 units (5.98 cells) is cell 206.
        Assert.Equal((206, 200), r.SpawnCell);
        // The target along the contact's direction, as far as the aim is (30 cells, 326 units).
        Assert.Equal(30 * Poe2Projectiles.UnitsPerCell, (r.Target - r.Spawn).Length, 1);
    }

    [Fact]
    public void Without_a_contact_position_a_projectile_starts_30_units_ahead()
    {
        var facing = Poe2Projectiles.Facing((10, 10), (10, 40))!.Value;
        var r = Poe2Projectiles.Fire((10, 10), (10, 40), null, facing, new(false, false, false))!.Value;
        Assert.Equal(0f, r.Spawn.X - r.Origin.X, 3);
        Assert.Equal(30f, r.Spawn.Y - r.Origin.Y, 3);
        Assert.Equal(Poe2Projectiles.CentreOf((10, 40)), r.Target);
    }

    [Fact]
    public void A_near_aim_is_pushed_out_to_60_units()
    {
        var facing = Poe2Projectiles.Facing((10, 10), (12, 10))!.Value;
        var r = Poe2Projectiles.Fire((10, 10), (12, 10), null, facing, new(false, false, false))!.Value;
        Assert.Equal(60f, (r.Target - r.Origin).Length, 3);
        Assert.Null(Poe2Projectiles.Fire((10, 10), (10, 10), null, 0f, new(false, false, false)));
    }

    [Fact]
    public void Sparks_fan_symmetrically_at_the_targets_distance_left_to_right()
    {
        var facing = Poe2Projectiles.Facing((200, 200), (230, 200))!.Value;
        var r = Poe2Projectiles.Fire((200, 200), (230, 200), (0f, -65f), facing, SparkRelease)!.Value;
        var points = Poe2Projectiles.Fan(r, 4, new(UseTargetLocation: true));
        Assert.Equal(4, points.Length);
        float distance = (r.Target - r.Spawn).Length;
        Assert.All(points, p => Assert.Equal(distance, (p - r.Spawn).Length, 2));
        // Step atan(60 / 326): about 10.4° between neighbours; k = 0 turns the most one way (negative y here).
        double step = Math.Atan(60.0 / distance);
        Assert.Equal(-1.5 * step, Math.Atan2(points[0].Y - r.Spawn.Y, points[0].X - r.Spawn.X), 3);
        Assert.Equal(1.5 * step, Math.Atan2(points[3].Y - r.Spawn.Y, points[3].X - r.Spawn.X), 3);
        // Without UseTargetLocation each aims 150 units out.
        Assert.All(Poe2Projectiles.Fan(r, 3, new()), p => Assert.Equal(150f, (p - r.Spawn).Length, 2));
    }

    [Fact]
    public void A_clip_with_a_contact_position_gives_it_to_the_timing()
    {
        const string json = """
        {"animations": {"Spark": [1, false]}, "effects": {"SparkPlayer": "Spark"},
         "stances": [["Unarmed", false, null]], "classes": {"Int": "Metadata/Characters/Int/IntFour.act"},
         "characters": {"Metadata/Characters/Int/IntFour.act": {"Unarmed": {"Spark": 0}}},
         "chains": [[[{"clip": "t|a", "max_duration": 2.0}, {"clip": "t|b", "min_duration": 2.0}]]],
         "clips": {"t|a": {"length": 1000, "contact": [425], "contactAt": [0.0, -65.0, 0.0]},
                   "t|b": {"length": 3000, "contact": [900], "contactAt": [5.0, -60.0, 0.0]}}}
        """;
        var clips = Poe2PlayerClips.Parse(json);
        var (t, gap) = clips.Contact("Int", "SparkPlayer", null, null, 0.7);
        Assert.Null(gap);
        Assert.Equal((0f, -65f, 0f), t!.ContactAt);
        var old = Poe2PlayerClips.Parse(json.Replace("\"contactAt\": [0.0, -65.0, 0.0]", "\"x\": 0"));
        Assert.Null(old.Contact("Int", "SparkPlayer", null, null, 0.7).Timing!.ContactAt);
    }

    // ---- an aim at the caster's own cell, the spawn walk, a target between (0x141b19bd0) ----

    // The emulated client (spark_vectors.py "owncell"): the 5-word init 0x140bf0170's state, the float 0x1404fe230 draws
    // in [0, 6.28318], and the cell offset −trunc(sinf θ × −60), −trunc(cosf θ × −60).
    [Theory]
    [InlineData(0xffffu, 0u, 0u, 0u, 0x1000u, 859204778u, 1389611860u, 259721835u, 886331296u, 1084012186u, -58, 11)]
    [InlineData(0xffffu, 0u, 0u, 0u, 0x2au, 20311664u, 2357164684u, 535780636u, 3683558449u, 1084000892u, -59, 10)]
    [InlineData(0xffffu, 0u, 0u, 0u, 0x12345u, 3454635124u, 1932964049u, 2098153777u, 1438236184u, 1084053599u, -58, 12)]
    [InlineData(0x8001u, 0u, 0u, 2u, 0x77u, 3161454765u, 3287823056u, 3244088289u, 2104266447u, 1060201688u, 38, 46)]
    [InlineData(0xffffu, 3u, 1u, 0u, 0x1000u, 2410015383u, 3998726444u, 1901999617u, 114510959u, 1083547233u, -59, -2)]
    public void An_aim_at_the_own_cell_moves_as_the_clients_seeded_draw(uint seq, uint index, uint hits, uint repeats, uint id,
        uint s0, uint s1, uint s2, uint s3, uint angle, int dx, int dy)
    {
        var mt = new Poe2TinyMt(seq, index, hits, repeats, id);
        Assert.Equal([s0, s1, s2, s3], mt.State);
        Assert.Equal(angle, B(mt.Uniform(0f, Poe2Projectiles.OwnCellTurn)));
        var seed = new Poe2Projectiles.FireSeed((ushort)seq, (byte)index, hits, repeats, id);
        Assert.Equal((500 + dx, 400 + dy), Poe2Projectiles.OwnCellAim((500, 400), seed));
    }

    [Fact]
    public void A_cast_at_the_own_cell_flies_along_the_facing_as_far_as_the_moved_aim()
    {
        var seed = new Poe2Projectiles.FireSeed(0xffff, 0, 0, 0, 0x1000);
        float facing = Poe2Projectiles.Facing((200, 200), (200, 230))!.Value;   // facing +y
        Assert.Null(Poe2Projectiles.Fire((200, 200), (200, 200), (0f, -65f), facing, SparkRelease));
        var r = Poe2Projectiles.Fire((200, 200), (200, 200), (0f, -65f), facing, SparkRelease, seed)!.Value;
        Assert.Equal((142, 211), r.AimCell);                                // (−58, 11) from the emulated draw
        // Spark's contact direction: the spawn and the target are along the facing, not towards the moved aim.
        Assert.Equal(0f, r.Spawn.X - r.Origin.X, 3);
        Assert.Equal(65f, r.Spawn.Y - r.Origin.Y, 3);
        var aimed = Poe2Projectiles.CentreOf((142, 211)) - r.Origin;
        Assert.Equal(aimed.Length, (r.Target - r.Spawn).Length, 2);
        Assert.Equal(0f, r.Target.X - r.Spawn.X, 2);
        // Without a contact direction it goes at the moved aim.
        var plain = Poe2Projectiles.Fire((200, 200), (200, 200), null, facing, new(false, false, false), seed)!.Value;
        Assert.Equal(Poe2Projectiles.CentreOf((142, 211)), plain.Target);
    }

    [Fact]
    public void The_spawn_is_walked_to_its_cells_centre_and_stops_before_a_wall()
    {
        float facing = Poe2Projectiles.Facing((200, 200), (230, 200))!.Value;
        var open = Poe2Projectiles.Fire((200, 200), (230, 200), (0f, -65f), facing, SparkRelease, passable: (_, _) => true)!.Value;
        Assert.Equal(Poe2Projectiles.CentreOf((206, 200)), open.Spawn);
        // A wall at x = 204: the spawn is the centre of the last open cell, 203.
        var walled = Poe2Projectiles.Fire((200, 200), (230, 200), (0f, -65f), facing, SparkRelease, passable: (x, _) => x != 204)!.Value;
        Assert.Equal(Poe2Projectiles.CentreOf((203, 200)), walled.Spawn);
        // The aim's own centre ends the walk before it: aimed 5 cells ahead (54 units, pushed out to 60, so the cell
        // centre at x = 205 is not the pushed aim) the walk reaches 206; aimed at the cell the walk crosses without a push
        // (A' is a cell centre only beyond 60 units) it stops one short.
        var line = Poe2Projectiles.SpawnWalk((200, 200), (206, 200), Poe2Projectiles.CentreOf((204, 200)), default, (_, _) => true);
        Assert.Equal(Poe2Projectiles.CentreOf((203, 200)), line);
    }

    static readonly Poe2Projectiles.ReleaseStats SparkBetween = SparkRelease with { CheckTargetsBetween = true, CandidateRadius = 2 };

    [Fact]
    public void A_monster_between_the_caster_and_the_hand_pulls_the_spawn_back_onto_it()
    {
        float facing = Poe2Projectiles.Facing((200, 200), (230, 200))!.Value;
        // A size-2 monster two cells in front: the spawn (6 cells ahead) moves back to its projection, x = 202.5 cells.
        var r = Poe2Projectiles.Fire((200, 200), (230, 200), (0f, -65f), facing, SparkBetween, passable: (_, _) => true,
            candidates: [new(7, (202, 200), 2)])!.Value;
        Assert.Equal(7, r.Between);
        Assert.Equal((202, 200), r.SpawnCell);
        // The nearest of two wins; one off the corridor is ignored.
        var two = Poe2Projectiles.Fire((200, 200), (230, 200), (0f, -65f), facing, SparkBetween, passable: (_, _) => true,
            candidates: [new(1, (204, 200), 2), new(2, (202, 201), 2), new(3, (203, 210), 2)])!.Value;
        Assert.Equal(2, two.Between);
        Assert.Null(Poe2Projectiles.Fire((200, 200), (230, 200), (0f, -65f), facing, SparkBetween, passable: (_, _) => true,
            candidates: [new(3, (203, 210), 2)])!.Value.Between);
        // Without the flag (Fireball has none) the spawn stays at the hand.
        var none = Poe2Projectiles.Fire((200, 200), (230, 200), (0f, -65f), facing, SparkRelease, passable: (_, _) => true,
            candidates: [new(7, (202, 200), 2)])!.Value;
        Assert.Null(none.Between);
        Assert.Equal((206, 200), none.SpawnCell);
    }

    [Fact]
    public void The_corridor_overlaps_a_square_on_all_four_axes()
    {
        var o = Poe2Projectiles.CentreOf((100, 100));
        var s = o + new Poe2Projectiles.Point(65f, 0f);
        float width = 2f * Poe2Projectiles.UnitsPerCell;   // CollisionCandidateRadius 2: one cell either side
        // The corridor spans y in [99.5, 101.5] cells (centre 100.5): a size-1 square at y = 102 reaches down to 101.
        Assert.NotNull(Poe2Projectiles.Between(o, s, width, [new(0, (103, 102), 1)]));
        Assert.Null(Poe2Projectiles.Between(o, s, width, [new(0, (103, 103), 1)]));
        // Behind the caster (x < 100.5 − size) is outside; beyond the spawn too.
        Assert.Null(Poe2Projectiles.Between(o, s, width, [new(0, (98, 100), 1)]));
        Assert.Null(Poe2Projectiles.Between(o, s, width, [new(0, (109, 100), 1)]));
        Assert.Null(Poe2Projectiles.Between(o, o, width, [new(0, (100, 100), 3)]));
    }

    [Fact]
    public void A_skill_that_cannot_fire_backwards_flies_on_from_a_spawn_past_its_aim()
    {
        // No contact direction, a spawn pushed 65 units forward by a forward distance override, the aim 60 units out.
        float facing = Poe2Projectiles.Facing((100, 100), (103, 100))!.Value;
        var back = new Poe2Projectiles.ReleaseStats(false, false, false, ForwardDistanceOverride: 100);
        var r = Poe2Projectiles.Fire((100, 100), (103, 100), null, facing, back)!.Value;
        Assert.True(r.Target.X < r.Spawn.X);                                // towards the pushed aim: backwards
        var forward = Poe2Projectiles.Fire((100, 100), (103, 100), null, facing, back with { CannotFireBackwards = true })!.Value;
        Assert.True(forward.Target.X > forward.Spawn.X);
        Assert.Equal(60f, (forward.Target - forward.Spawn).Length, 2);
    }

    // ---- in the session ----

    static readonly Poe2Gems.Gem Fireball = SpellsPoe2Tests.SpellGem("FireballPlayer", ["Spell", "Projectile", "ProjectilesFromUser", "Fire"], 1000,
        [new("FireballPlayer", ["base_is_projectile", "projectile_uses_contact_position", "maintain_projectile_direction_when_using_contact_position"],
            new() { ["projectile_maximum_range_override"] = 120 },
            new() { ["spell_minimum_base_fire_damage"] = 5, ["spell_maximum_base_fire_damage"] = 9 },
            new() { ["base_number_of_projectiles"] = 1 })]);

    [Fact]
    public void A_spell_projectile_strikes_a_monster_its_cells_touch_and_not_one_beside_its_line()
    {
        // The player at (200, 200) casts at (230, 200): the projectile starts 30 units ahead and steps along y = 200.
        var s = SpellsPoe2Tests.InWorld(Fireball, 1000, (215, 201));
        s.Handle(Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF00" + 30.ToString("X8") + 0.ToString("X8")), 0);
        s.Handle(InstanceCombatPoe2Tests.Release, 0);
        for (double t = 0.033; t <= 3; t += 0.033) s.Tick(t);
        Assert.NotNull(s.LastRelease);
        Assert.True(s.MonsterLife(0) < 1000);

        var far = SpellsPoe2Tests.InWorld(Fireball, 1000, (215, 215));
        far.Handle(Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF00" + 30.ToString("X8") + 0.ToString("X8")), 0);
        far.Handle(InstanceCombatPoe2Tests.Release, 0);
        for (double t = 0.033; t <= 3; t += 0.033) far.Tick(t);
        Assert.Equal(1000, far.MonsterLife(0));
    }

    // Spark with its real release flags (gems.json, SparkPlayer).
    static readonly Poe2Gems.Gem Spark = SpellsPoe2Tests.SpellGem("SparkPlayer", ["Spell", "Projectile", "ProjectilesFromUser", "Lightning", "Duration"], 700,
        [new("SparkPlayer", ["base_is_projectile", "projectile_uses_contact_position", "projectile_uses_contact_direction",
            "check_for_targets_between_initiator_and_projectile_source", "can_perform_skill_while_moving"],
            new() { ["base_skill_effect_duration"] = 2000, ["spark_pathing_width_bounds"] = 20, ["spark_min_time_between_target_clearing_ms"] = 660 },
            new() { ["spell_minimum_base_lightning_damage"] = 1, ["spell_maximum_base_lightning_damage"] = 10 },
            new() { ["base_number_of_projectiles"] = 4 })]);

    static byte[] SparkAt(int dx, int dy) =>
        Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF00" + dx.ToString("X8") + dy.ToString("X8"));

    [Fact]
    public void A_spark_cast_at_point_blank_strikes_the_monster_between_the_player_and_its_hand()
    {
        // A monster two cells in front, the aim 30 cells on: the client's corridor finds it and the sparks start on it.
        var s = SpellsPoe2Tests.InWorld(Spark, 1000, (202, 200));
        s.Handle(SparkAt(30, 0), 0);
        s.Handle(InstanceCombatPoe2Tests.Release, 0);
        for (double t = 0.033; t <= 1; t += 0.033) s.Tick(t);
        Assert.Equal(0, s.LastRelease!.Value.Release.Between);
        Assert.Equal((202, 200), s.LastRelease!.Value.Release.SpawnCell);
        Assert.True(s.MonsterLife(0) < 1000);
    }

    [Fact]
    public void A_spark_cast_at_the_players_own_cell_flies_the_way_the_clients_seed_turns_it()
    {
        var s = SpellsPoe2Tests.InWorld(Spark, 1000, (300, 300));
        s.Handle(SparkAt(0, 0), 0);
        s.Handle(InstanceCombatPoe2Tests.Release, 0);
        for (double t = 0.033; t <= 0.6; t += 0.033) s.Tick(t);
        var moved = Poe2Projectiles.OwnCellAim((200, 200), new(InstanceSkillsPoe2.ServerActionSequence, 0, 0, 0, s.PlayerId));
        Assert.NotEqual((200, 200), moved);
        var release = s.LastRelease!.Value.Release;
        Assert.Equal(moved, release.AimCell);
        // The player turned to the moved aim: the sparks leave towards it.
        var way = release.Target - release.Spawn;
        var aimed = Poe2Projectiles.CentreOf(moved) - release.Origin;
        Assert.True(way.X * aimed.X + way.Y * aimed.Y > 0.99f * way.Length * aimed.Length);

        var off = SpellsPoe2Tests.InWorld(Spark, 1000, (300, 300));
        off.OwnCellAim = false;
        off.Handle(SparkAt(0, 0), 0);
        off.Handle(InstanceCombatPoe2Tests.Release, 0);
        for (double t = 0.033; t <= 0.6; t += 0.033) off.Tick(t);
        Assert.Null(off.LastRelease);
    }

    [Fact]
    public void Without_the_switch_the_earlier_lines_are_flown()
    {
        var s = SpellsPoe2Tests.InWorld(Fireball, 1000, (215, 201));
        s.ProjectileGeometry = false;
        s.Handle(Convert.FromHexString("01A500" + InstanceGemsPoe2.FirstGemSkillId.ToString("X8") + "0400FF00" + 30.ToString("X8") + 0.ToString("X8")), 0);
        s.Handle(InstanceCombatPoe2Tests.Release, 0);
        for (double t = 0.033; t <= 3; t += 0.033) s.Tick(t);
        Assert.Null(s.LastRelease);
        Assert.True(s.MonsterLife(0) < 1000);
    }
}
