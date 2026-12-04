namespace GameServer.Core.World;

/// <summary>
/// How the PoE2 client fires and flies a monster's projectile skill (Steam build 26744644, static; PORTING-POE2.md,
/// "Projectile count and monster projectile flight"), so the server strikes the player only where and when the drawn
/// projectile reaches it, and a player who walks out of its way is missed.
/// <para><b>The volley</b>: <see cref="Count"/> projectiles (<see cref="Poe2ProjectileCount.Volley"/> over the record's
/// stats, Monster.ot giving no innate minimum), released from the monster's cell centre towards the action's target cell
/// (<see cref="Poe2Projectiles.Fire"/>; a monster clip's contact position is not in the data, so a skill with
/// projectile_uses_contact_position starts 30 units ahead as without one, the gap the player's code logs too) and fanned
/// (<see cref="Poe2Projectiles.Fan"/>); the k-th is the action's detached clone 2 + k (0x141b35bd0 → 0x141b2ba50).</para>
/// <para><b>The flight</b> (0x141b20070): with the Projectiles row's UseTargetLocation (vtable +0xa88, 0x141b22010) the
/// projectile flies to its fan point; else the vector to it is scaled (when at least 0.1 long, 0x141b205c2) to the range
/// (0x141b1ba30) × 250/23 units: <c>projectile_maximum_range_override</c>, else
/// <c>projectile_maximum_duration_override_ms</c> × the speed (vtable +0x970, cells per second) / 1000, else
/// max(0, 1 + <c>projectile_attack_range_+%</c> / 100 for an attack) × 150 cells. The speed (vtable +0x970, 0x141b2d400)
/// is the row's ProjectileSpeed (+0x38, 0x141b2d3b0) × 0.092 × (1 + the virtual <c>projectile_speed_+%</c> / 100), and
/// the record carries no virtual speed, so the row's. It steps cell by cell (<see cref="Poe2Projectiles.LineCells"/>, the
/// k-th cell at k / steps of its time) and touches the player when <see cref="Poe2Projectiles.Touches"/> holds with the
/// row's CollisionRadius and the player's body (Character.ot: max(object_size 0, secondary_object_size 4)).</para>
/// <para><b>A mortar</b> (MonsterMortar, its vtable +0x8c8 0x141beb230): the volley from the contact passes 0 down to the
/// start's sixth argument (OnContact 0x141b19767 → the release 0x141b19860's fifth → the volley's eighth → the spawn
/// 0x141b29550 → 0x141b20070's seventh), and the action's +0x6bd is set only around a fork (0x141beb160), so the shell
/// takes the plain branch (0x141beb34e: 0x141b23500 at the projectile's speed): it flies to its fan point (the
/// MonsterMortar rows' projectiles have UseTargetLocation) without the scatter of <c>projectile_spread_radius</c> or the
/// arc timing, which belong to the forks. It lands there and its area strikes.</para>
/// </summary>
public sealed record Poe2MonsterVolley(int Count, Poe2ProjectileCount.ActionKind Kind, Poe2Projectiles.ReleaseStats Release,
    Poe2Projectiles.FanStats Fan, bool UseTargetLocation, int CollisionRadius, float CellsPerSecond, float RangeCells,
    bool NeedsContact)
{
    /// <summary>Whether monster projectiles fly as the client's do (env <c>Game_POE2_MONSTER_PROJECTILE_FLIGHT</c>, on
    /// unless "0"; off: the earlier straight line from the monster's cell with the CollisionRadius + 1.5 cell width, and
    /// a mortar at the player's cell).</summary>
    public static bool Enabled { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MONSTER_PROJECTILE_FLIGHT") != "0";

    /// <summary>The default range (cells, 0x143623888: 150), before projectile_attack_range_+%.</summary>
    public const float DefaultRangeCells = 150f;

    /// <summary>The player's body for the touch (<see cref="Poe2ClientReach.Player"/>: max(0, 4)).</summary>
    public static int PlayerSize => Poe2ClientReach.Player.Size;

    /// <summary>
    /// The volley of a skill (<paramref name="stats"/>, <paramref name="flags"/>, <paramref name="types"/>: its stat set
    /// and ActiveSkillTypes; null for none) whose projectile row has <paramref name="speed"/> units per second,
    /// <paramref name="collisionRadius"/> and <paramref name="useTarget"/>; <paramref name="mortarSingle"/> a MonsterMortar
    /// row's byte +0x38. A skill whose record has no projectile stats fires one. Null when <paramref name="useTarget"/> is
    /// not known (a monster-skills.json / monster-varieties.json written before it): whether the projectile stops at its
    /// target or flies its whole range decides the flight, so the earlier line is kept and a gap logged.
    /// </summary>
    public static Poe2MonsterVolley? Of(IReadOnlyDictionary<string, int>? stats, IReadOnlyCollection<string>? flags,
        IReadOnlyCollection<string>? types, int speed, int collisionRadius, bool? useTarget, bool mortarSingle = false)
    {
        if (useTarget is null)
        {
            Poe2AnimationClips.NoteGap("monster projectile UseTargetLocation",
                "monster-skills.json / monster-varieties.json predate \"useTarget\" (rerun monster_varieties.py and monster_skills.py): monster projectiles fly the earlier straight line");
            return null;
        }
        var raw = Poe2ProjectileCount.Stats(stats, flags, types);
        var stat = Poe2ProjectileCount.RecordView(raw, innateMinimum: false);
        var kind = Poe2ProjectileCount.KindOf(types);
        bool record = Poe2SkillRecordStats.Enabled && Poe2SkillRecordStats.FiresProjectiles(stats, flags);
        int count = record ? Poe2ProjectileCount.Volley(stat, kind, mortarSingle) : 1;
        if (record && !Poe2SkillRecordStats.AdditionalCount)
            count = mortarSingle ? 1 : Math.Max(stat("number_of_projectiles_override"), Poe2SkillRecordStats.VirtualBaseNumberOfProjectiles(stats, flags));
        bool F(string n) => stat(n) != 0;
        var release = new Poe2Projectiles.ReleaseStats(F("projectile_uses_contact_position"), F("projectile_uses_contact_direction"),
            F("maintain_projectile_direction_when_using_contact_position"), F("projectiles_not_offset"),
            stat("projectile_firing_forward_distance_override"), stat("minimum_projectile_target_distance_+"));
        var fan = new Poe2Projectiles.FanStats(stat("total_projectile_spread_angle_override"), stat("multiple_projectiles_projectile_spread_+%"),
            stat("fixed_projectile_spread"), F("projectile_remove_default_spread"), stat("minimum_per_projectile_spread_angle_degrees"),
            useTarget == true, F("reverse_projectile_spread"));
        float cellsPerSecond = (float)speed * Poe2Projectiles.CellsPerUnit;
        return new Poe2MonsterVolley(count, kind, release, fan, useTarget == true, Math.Max(0, collisionRadius), cellsPerSecond,
            RangeCellsOf(stat, kind, cellsPerSecond), release.ContactPosition || release.ContactDirection || F("use_scaled_contact_offset"));
    }

    /// <summary>The range of a projectile that does not fly to its target location (0x141b1ba30, cells).</summary>
    public static float RangeCellsOf(Func<string, int> stat, Poe2ProjectileCount.ActionKind kind, float cellsPerSecond)
    {
        int over = stat("projectile_maximum_range_override");
        if (over != 0) return over;
        int ms = stat("projectile_maximum_duration_override_ms");
        if (ms != 0) return cellsPerSecond * ms / 1000f;
        int percent = kind == Poe2ProjectileCount.ActionKind.Attack ? stat("projectile_attack_range_+%") : 0;
        return MathF.Max((float)percent / 100f + 1f, 0f) * DefaultRangeCells;
    }

    /// <summary>One projectile of a volley: its clone index (2 + k, <paramref name="CloneIndex"/>), the cells it steps into from <paramref name="Start"/>
    /// and the time of the k-th (seconds after the release), and where it ends.</summary>
    public sealed record Flight(byte CloneIndex, (int X, int Y) Start, (int X, int Y) End, IReadOnlyList<(int X, int Y)> Cells,
        IReadOnlyList<double> Times, double Seconds);

    /// <summary>The flights of a volley released from the monster's cell <paramref name="own"/> at <paramref name="aim"/>
    /// (the action's target cell), in the client's firing order; empty when the aim is the monster's own cell (the
    /// client's random direction, not ported).</summary>
    public IReadOnlyList<Flight> Fly((int X, int Y) own, (int X, int Y) aim)
    {
        if (Count <= 0 || Poe2Projectiles.Facing(own, aim) is not float facing
            || Poe2Projectiles.Fire(own, aim, null, facing, Release) is not { } release)
            return [];
        var points = Poe2Projectiles.Fan(release, Count, Fan);
        var start = release.SpawnCell;
        var flights = new List<Flight>(points.Length);
        for (int k = 0; k < points.Length; k++)
        {
            var dest = points[k];
            if (!UseTargetLocation)
            {
                var v = dest - release.Spawn;
                float length = v.Length;
                if (length >= 0.1f) dest = release.Spawn + v.Scale(RangeCells * Poe2Projectiles.UnitsPerCell / length);
            }
            var end = Poe2Projectiles.CellOf(dest);
            var cells = Poe2Projectiles.LineCells(start, end);
            double dx = end.X - start.X, dy = end.Y - start.Y;
            double seconds = CellsPerSecond > 0 ? Math.Sqrt(dx * dx + dy * dy) / CellsPerSecond : 0;
            var times = new double[cells.Count];
            for (int c = 0; c < cells.Count; c++) times[c] = seconds * (c + 1) / cells.Count;
            flights.Add(new Flight((byte)(2 + k), start, end, cells, times, seconds));
        }
        return flights;
    }
}
