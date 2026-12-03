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
