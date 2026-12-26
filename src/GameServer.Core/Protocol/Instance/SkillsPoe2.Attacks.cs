using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>How a player attack skill lands, picked from its gem's ActiveSkillTypes and hits (<see cref="AttacksPoe2.ShapeOf"/>).</summary>
public enum AttackShapePoe2
{
    /// <summary>A melee strike (MeleeSingleTarget: Boneshatter, Ice Strike, a weapon's Mace Strike): the target, or the first
    /// monster in reach towards the aim, plus the hit's area round it.</summary>
    Strike,
    /// <summary>A slam or another melee area (Slam: Earthquake, Sunder, Rolling Slam; Wind Blast): areas in front.</summary>
    Slam,
    /// <summary>Projectiles from the player (a hit with the projectile flag: Lightning Arrow, Spear Throw, Bow Shot ...).</summary>
    Projectile,
    /// <summary>Arrows falling on the aimed area (Rain: Rain of Arrows, Lightning Rod, Toxic Growth).</summary>
    Rain,
    /// <summary>A jump to the aimed cell, then a slam where the player lands (Jumping or Travel: Leap Slam, Molten Crash,
    /// Thunderous Leap, Vaulting Impact).</summary>
    Leap,
    /// <summary>A rush towards the aim, hitting where it ends (Travel and Channel: Shield Charge, Rampage).</summary>
    Charge,
    /// <summary>A hit where the player stands, then a jump back from the aim (Escape Shot; Disengage, whose reach is negative).</summary>
    Escape,
    /// <summary>A crossbow ammo gem (CrossbowAmmoSkill with a shot): loads bolts, then each use fires one (Fragmentation
    /// Rounds, Armour Piercing Rounds, Galvanic Shards, Explosive Shot).</summary>
    Ammo,
}

/// <summary>
/// Player attack skills (K2): the server's model of each attack gem from its data (gems.json: the hits' multipliers,
/// areas, projectiles, pierce, chains, stun, the attack speed multiplier, the weapon requirement, the skill types).
/// Damage is the main hand's (the skill's final stats, <see cref="AttackPoe2.Of"/>) times the hit's multiplier; the attack
/// time is the weapon's divided by the gem's attack speed. The shapes' geometry (jump, charge and escape distances,
/// projectile spread) is ours: the data has none of it.
/// </summary>
public static class AttacksPoe2
{
    /// <summary>The farthest a jump goes (cells, ours: Leap Slam has no distance in the data).</summary>
    public const double LeapCells = 30;

    /// <summary>How far a charge rushes at most (cells, ours) and how fast (cells per second: three times the walk).</summary>
    public const double ChargeCells = 30, ChargeCellsPerSecond = 3 * DirectionWalk.DefaultSpeed;

    /// <summary>How far an escape jumps back (cells, ours).</summary>
    public const double EscapeCells = 12;

    /// <summary>The angle (degrees) between two projectiles of a volley, and the widest a volley spreads (ours).</summary>
    public const double SpreadDegrees = 8, MaxSpreadDegrees = 60;

    /// <summary>How far a projectile looks for the next monster when it chains (cells, ours).</summary>
    public const double ChainCells = 30;

    /// <summary>The shape of a gem's attack at a level's combat values, or null for a gem that is not an attack (a spell,
    /// a buff, a minion) or has no hit the server can model (a herald, a persistent buff).</summary>
    public static AttackShapePoe2? ShapeOf(Poe2Gems.Gem gem, Poe2Gems.Combat? combat)
    {
        // A buff that is not a melee hit (Toxic Domain) or a persistent one (the heralds) is K3's; Staggering Palm (a
        // strike with a buff) is an attack.
        if (!gem.Is("Attack") || (gem.Kind != Poe2Gems.SkillKind && gem.Effect.Id != "WolfPouncePlayer") || gem.Is("Persistent") || gem.Is("Buff") && !gem.Is("Melee")) return null;
        if (gem.Is("CrossbowAmmoSkill")) return combat?.Shot is not null ? AttackShapePoe2.Ammo : null;
        var hit = combat?.Hits is { Count: > 0 } hits ? hits[0] : null;
        if (gem.Is("Rain")) return AttackShapePoe2.Rain;
        bool moves = gem.Is("Jumping") || gem.Is("Travel") || gem.Is("Movement");
        if (moves && (gem.Is("RangedAttack") && !gem.Is("Melee") || (combat?.AddedReach ?? 0) < 0)) return AttackShapePoe2.Escape;
        if (moves && gem.Is("Channel")) return AttackShapePoe2.Charge;
        if (moves && (gem.Is("Jumping") || gem.Is("Travel"))) return AttackShapePoe2.Leap;
        if (hit is { Flags: var f } && (f & Poe2Gems.HitFlags.Projectile) != 0) return AttackShapePoe2.Projectile;
        if (gem.Is("MeleeSingleTarget") || gem.Is("Strike")) return AttackShapePoe2.Strike;
        return AttackShapePoe2.Slam;
    }

    /// <summary>Whether the main hand (its WieldableClasses row, 0 unarmed) meets the gem's weapon requirement (gems.json
    /// "weapons"; any hand without one). The client greys such a skill itself (the record's source byte and the hand
    /// records, wave 26 follow-up); the server refuses its use too.</summary>
    public static bool WeaponAllows(Poe2Gems.Gem gem, int wieldable) =>
        gem.Weapons is not { Count: > 0 } weapons || weapons.Contains(wieldable);

    /// <summary>
    /// The attack's whole speed as the one hand_attack_speed_+% its skill record carries (<see
    /// cref="Poe2AttackTime"/>): the gem level's AttackSpeedMultiplier (−40: 60 % of the speed, Boneshatter) times the
    /// supports' increased and more attack speed (<see cref="Poe2Gems.Combat.ActionTimeMultiplier"/>, 1 / that product),
    /// to the nearest whole percent. 0 without either.
    /// </summary>
    public static int SpeedPercent(Poe2Gems.Combat? combat) =>
        combat is null ? 0 : Poe2AttackTime.SpeedPercent((1 + combat.AttackSpeed / 100.0) / combat.ActionTimeMultiplier);

    /// <summary>
    /// The attack's time (seconds) as the client asks its animation for it (<see cref="Poe2AttackTime.Seconds"/>): the
    /// hand's base attack duration <paramref name="baseMs"/> over the speed the record carries (<see cref="SpeedPercent"/>),
    /// plus the gem's total_attack_time_+_ms (not sped up: vt+0x730 adds it after the speed).
    /// </summary>
    public static double AttackSeconds(int baseMs, Poe2Gems.Combat? combat) =>
        Poe2AttackTime.Seconds(baseMs, SpeedPercent(combat), combat?.AddedAttackMs ?? 0);

    /// <summary>A hit's damage range: the weapon's times the hit's multiplier (1/10000 more or less).</summary>
    public static (int Minimum, int Maximum) Damage(AttackPoe2 attack, Poe2Gems.Hit hit)
    {
        double scale = Math.Max(0, 10_000 + hit.Multiplier) / 10_000.0;
        int min = (int)Math.Round(attack.MinimumDamage * scale, MidpointRounding.AwayFromZero);
        return (min, Math.Max(min, (int)Math.Round(attack.MaximumDamage * scale, MidpointRounding.AwayFromZero)));
    }

    /// <summary>The unit directions of a volley of <paramref name="count"/> projectiles fanned round the aim (relative),
    /// <see cref="SpreadDegrees"/> apart up to <see cref="MaxSpreadDegrees"/> in all; straight down without an aim.</summary>
    public static IReadOnlyList<(double X, double Y)> Volley((int X, int Y) aim, int count) =>
        ClientFan && ClientVolley(aim, count, new Poe2Projectiles.FanStats()) is { } client ? client : OwnVolley(aim, count);

    /// <summary>Whether an attack's volley fans as the client's does (<see cref="ClientVolley"/>); on with
    /// <see cref="Poe2SkillRecordStats.AdditionalCount"/> (env <c>Game_POE2_PROJECTILE_COUNT=0</c> keeps the earlier
    /// <see cref="SpreadDegrees"/> fan).</summary>
    public static bool ClientFan { get; set; } = Poe2SkillRecordStats.AdditionalCount;

    /// <summary>
    /// The unit directions of an attack's volley as the client fans it (<see cref="Poe2Projectiles.Fire"/> without a
    /// contact position, 30 units ahead of the cell centre, then <see cref="Poe2Projectiles.Fan"/>: the default width 60
    /// over |T − S|), from the attacker's cell towards <paramref name="aim"/> (relative). Null for an aim at the own cell
    /// (the client's random direction, not ported).
    /// </summary>
    public static IReadOnlyList<(double X, double Y)>? ClientVolley((int X, int Y) aim, int count, Poe2Projectiles.FanStats fan)
    {
        if (Poe2Projectiles.Facing((0, 0), aim) is not float facing
            || Poe2Projectiles.Fire((0, 0), aim, null, facing, new Poe2Projectiles.ReleaseStats(false, false, false)) is not { } release)
            return null;
        var points = Poe2Projectiles.Fan(release, Math.Max(1, count), fan);
        return [.. points.Select(p => { var u = (p - release.Spawn).Unit(); return ((double)u.X, (double)u.Y); })];
    }

    // The earlier fan (SpreadDegrees apart, at most MaxSpreadDegrees).
    private static IReadOnlyList<(double X, double Y)> OwnVolley((int X, int Y) aim, int count)
    {
        double length = Math.Sqrt((double)aim.X * aim.X + (double)aim.Y * aim.Y);
        double ux = length == 0 ? 0 : aim.X / length, uy = length == 0 ? 1 : aim.Y / length;
        count = Math.Max(1, count);
        double step = count == 1 ? 0 : Math.Min(SpreadDegrees, MaxSpreadDegrees / (count - 1)) * Math.PI / 180;
        var list = new List<(double, double)>(count);
        for (int k = 0; k < count; k++)
        {
            double a = (k - (count - 1) / 2.0) * step, c = Math.Cos(a), s = Math.Sin(a);
            list.Add((ux * c - uy * s, ux * s + uy * c));
        }
        return list;
    }

    /// <summary>Where a move of up to <paramref name="cells"/> from <paramref name="from"/> along <paramref name="direction"/>
    /// (relative; its length is the wanted distance) ends: the last walkable cell on the line (all are without a walk map).</summary>
    public static (int X, int Y) MoveEnd((int X, int Y) from, (double X, double Y) direction, double cells, Func<int, int, bool>? walkable)
    {
        double length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
        if (length == 0) return from;
        double reach = Math.Min(length, cells), ux = direction.X / length, uy = direction.Y / length;
        var end = from;
        for (double along = 0.5; along <= reach + 1e-9; along += 0.5)
        {
            var cell = ((int)Math.Round(from.X + ux * along), (int)Math.Round(from.Y + uy * along));
            if (walkable is not null && !walkable(cell.Item1, cell.Item2)) break;
            end = cell;
        }
        return end;
    }

    /// <summary>A hit's stun build-up before the physical and melee multipliers: its damage at the hit's stun multiplier
    /// (−100: none, Boneshatter's strike). The light and heavy stun rules are <see cref="StunPoe2"/>'s (wave 82).</summary>
    public static double StunBuildup(int damage, int stunPercent) => Math.Max(0, damage * (100 + stunPercent) / 100.0);
}
