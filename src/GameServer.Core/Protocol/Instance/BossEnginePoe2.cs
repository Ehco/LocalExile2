using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>Where a boss move is aimed: at its target's cell (the player), at the boss's own cell, or ahead of the boss
/// towards the target (<see cref="BossMovePoe2.RadiusCells"/> in front).</summary>
public enum BossAim { Target, Self, Ahead }

/// <summary>How a boss move's hit is resolved: a melee swing on the target in reach, an area round a point, a cone or a
/// line from the boss, a projectile, a summon, a behaviour of its own (<see cref="BossMovePoe2.Use"/>), or nothing (an
/// animation whose triggered parts the script handles).</summary>
public enum BossShape { Melee, Circle, Cone, Line, Projectile, Summon, Custom, Nothing }

/// <summary>
/// One move of a boss (PORTING-POE2.md, wave 75; <c>bosses/B0-framework.md</c>): the skill its action names (a
/// GrantedEffects Id of the boss, data/poe2/bosses.json), how likely it is picked, its cooldown and range, and how its hit
/// is resolved. The client plays the action from the skill (animation, telegraph decals, voice lines its .ot ties to
/// <c>on_effect_start_&lt;effect&gt;</c>); the server times and resolves the hit.
/// </summary>
public sealed record BossMovePoe2(string Name)
{
    /// <summary>The GrantedEffects Id the action (0x1c8) names; null: the boss's first skill.</summary>
    public string? Effect { get; init; }
    public int Weight { get; init; } = 1;
    public double CooldownSeconds { get; init; }
    /// <summary>The range to the target (cells) for the move to be picked; <see cref="MaxCells"/> infinity: any.</summary>
    public double MinCells { get; init; }
    public double MaxCells { get; init; } = double.PositiveInfinity;
    public BossShape Shape { get; init; } = BossShape.Melee;
    public BossAim Aim { get; init; } = BossAim.Target;
    public double RadiusCells { get; init; } = 10;
    public double WidthCells { get; init; } = 4;
    /// <summary>A cone's half angle in degrees.</summary>
    public double AngleDegrees { get; init; } = 45;
    /// <summary>From the action's start to the (first) hit: the telegraph's time. Null: a melee's contact, else 60 % of
    /// the action.</summary>
    public double? DelaySeconds { get; init; }
    /// <summary>How long the boss is busy. Null: the skill's CastTime, else the boss's attack time.</summary>
    public double? ActionSeconds { get; init; }
    /// <summary>A multiplier on the boss's hit; null: 1 + the skill's BaseMultiplier / 10000.</summary>
    public double? DamageMore { get; init; }
    /// <summary>Repeated hits (a barrage) <see cref="RepeatSeconds"/> apart.</summary>
    public int Hits { get; init; } = 1;
    public double RepeatSeconds { get; init; } = 0.3;
    /// <summary>One hit at each "contact" event of the clip the client plays for the move's skill (a barrage whose clip
    /// releases several times: Beira's HagBossIceSpearBarrage, ice_spear_combo_01's five contacts), instead of
    /// <see cref="Hits"/> × <see cref="RepeatSeconds"/>; without a timed clip, <see cref="Hits"/> as before.</summary>
    public bool HitPerContact { get; init; }
    /// <summary>A projectile's speed in cells per second.</summary>
    public double SpeedCells { get; init; } = 80;
    /// <summary>Summon: the variety woken (pre-placed dormant by the Gateway from <see cref="BossScriptPoe2.Adds"/>) and how many.</summary>
    public string? Variety { get; init; }
    public int Count { get; init; } = 1;
    /// <summary>
    /// A summon move whose skill triggers its summon once per "contact" of its clip (with <see cref="HitPerContact"/>:
    /// Beira's GTCarrionCroneWolfSummon, raise_freeze_01's five contacts, each summoning one wolf) hands each woken
    /// monster (its index) to this at its contact time, instead of the woken monster's Emerge (the framework's default).
    /// </summary>
    public Func<BossContextPoe2, BossMoveCastPoe2, int, double, IEnumerable<byte[]>>? OnSummoned { get; init; }
    /// <summary>Custom (or extra) behaviour after the action is sent; its messages go out at once.</summary>
    public Func<BossContextPoe2, BossMoveCastPoe2, IEnumerable<byte[]>>? Use { get; init; }
    /// <summary>The move's skill moves the boss as the client's action for it does (<see cref="BossBodyMovesPoe2"/>: a
    /// DashToTarget leap, a Teleport): the server's estimate follows, and a circle or line hit lands where the boss lands
    /// (a leap's at its <c>hit_ground</c>). Ignored for a skill of no such class or with Game_POE2_BOSS_BODY_MOVES=0.</summary>
    public bool BodyMove { get; init; }
    /// <summary>A charge simulated by a line hit. It needs an uninterrupted wind-up and a clear route to the player.</summary>
    public bool ChargeLine { get; init; }
    /// <summary>A body move's target cell (the 0x1c8's; a Teleport ends on it) as the server's AI picks it, from the boss's
    /// and the player's cells; null: the player's cell.</summary>
    public Func<BossContextPoe2, (int X, int Y), (int X, int Y), (int X, int Y)>? Destination { get; init; }

    public static BossMovePoe2 Melee(string? effect, int weight = 1, double cooldown = 0, double? damageMore = null) =>
        new(effect ?? "melee") { Effect = effect, Weight = weight, CooldownSeconds = cooldown, Shape = BossShape.Melee, DamageMore = damageMore };

    public static BossMovePoe2 Circle(string effect, double radiusCells, double delaySeconds, int weight = 1, double cooldown = 0,
        BossAim at = BossAim.Target, double maxCells = 40, double? damageMore = null) =>
        new(effect) { Effect = effect, RadiusCells = radiusCells, DelaySeconds = delaySeconds, Weight = weight, CooldownSeconds = cooldown,
            Aim = at, MaxCells = maxCells, Shape = BossShape.Circle, DamageMore = damageMore };

    public static BossMovePoe2 Cone(string effect, double rangeCells, double halfAngle, double delaySeconds, int weight = 1, double cooldown = 0,
        double? damageMore = null) =>
        new(effect) { Effect = effect, RadiusCells = rangeCells, AngleDegrees = halfAngle, DelaySeconds = delaySeconds, Weight = weight,
            CooldownSeconds = cooldown, MaxCells = rangeCells, Shape = BossShape.Cone, DamageMore = damageMore };

    public static BossMovePoe2 Line(string effect, double lengthCells, double widthCells, double delaySeconds, int weight = 1, double cooldown = 0,
        double? damageMore = null) =>
        new(effect) { Effect = effect, RadiusCells = lengthCells, WidthCells = widthCells, DelaySeconds = delaySeconds, Weight = weight,
            CooldownSeconds = cooldown, MaxCells = lengthCells, Shape = BossShape.Line, DamageMore = damageMore };

    public static BossMovePoe2 Projectile(string effect, double rangeCells = 50, double speedCells = 80, double widthCells = 2.5, int weight = 1,
        double cooldown = 0, double? delaySeconds = null, double? damageMore = null) =>
        new(effect) { Effect = effect, RadiusCells = rangeCells, MaxCells = rangeCells, SpeedCells = speedCells, WidthCells = widthCells,
            Weight = weight, CooldownSeconds = cooldown, DelaySeconds = delaySeconds, Shape = BossShape.Projectile, DamageMore = damageMore };

    public static BossMovePoe2 Summon(string effect, string variety, int count, double cooldown = 15, int weight = 1) =>
        new(effect) { Effect = effect, Variety = variety, Count = count, CooldownSeconds = cooldown, Weight = weight, Shape = BossShape.Summon };

    public static BossMovePoe2 Custom(string effect, Func<BossContextPoe2, BossMoveCastPoe2, IEnumerable<byte[]>> use, int weight = 1,
        double cooldown = 0, double maxCells = double.PositiveInfinity) =>
        new(effect) { Effect = effect, Use = use, Weight = weight, CooldownSeconds = cooldown, MaxCells = maxCells, Shape = BossShape.Custom };
}

/// <summary>One use of a move: the move, the skill id the action named, where it came from and was aimed, its times and
/// the damage range of one hit.</summary>
public sealed record BossMoveCastPoe2(BossMovePoe2 Move, uint SkillId, (int X, int Y) From, (int X, int Y) At, double Start,
    double HitAt, double Seconds, (int Min, int Max) Damage)
{
    /// <summary>When each of its hits lands: <see cref="HitAt"/> + k × the move's RepeatSeconds for its Hits, or the
    /// clip's contact events for a <see cref="BossMovePoe2.HitPerContact"/> move.</summary>
    public IReadOnlyList<double> HitTimes { get; init; } = [HitAt];

    /// <summary>The action sequence the move's 0x1c8 carried (the hits of a projectile skill name its detached clone).</summary>
    public ushort Sequence { get; init; } = InstanceSkillsPoe2.ServerActionSequence;

    /// <summary>Whether the move's skill fires projectiles (its stat set's <c>base_is_projectile</c>: Beira's
    /// HagBossIceShard): its hits name the action's first detached clone, as every monster projectile's
    /// (<c>MonsterProjectileHit</c>), so the client plays them with the action that fired the shards.</summary>
    public bool Shot { get; init; }

    /// <summary>A body move's course (<see cref="BossMovePoe2.BodyMove"/>), or null.</summary>
    public BossBodyMoveState? Body { get; init; }
}

/// <summary>Where a body move takes the boss: its class, the cell it leaves from and the cell it lands on (a leap's is
/// worked out when it leaves the ground, as the client's), and when it lands.</summary>
public sealed class BossBodyMoveState
{
    public BossBodyMoveKind Kind { get; init; }
    public (int X, int Y) From { get; set; }
    public (int X, int Y)? Landing { get; set; }
    /// <summary>The cell the move aimed at when it left (a leap's target object's cell then): a dash ends short of it.</summary>
    public (int X, int Y)? Target { get; set; }
    public double LandAt { get; set; }
}

/// <summary>A phase of a fight: entered when the boss's life falls to <paramref name="EnterBelow"/> of its maximum (the
/// first phase: 1.0).</summary>
public sealed record BossPhasePoe2(string Name, double EnterBelow = 1.0)
{
    public IReadOnlyList<BossMovePoe2> Moves { get; init; } = [];
    /// <summary>Shared states set on entering (the type's StateMachine; ignored when it has no such state).</summary>
    public IReadOnlyList<(string State, int Value)> States { get; init; } = [];
    public Func<BossContextPoe2, double, IEnumerable<byte[]>>? OnEnter { get; init; }
    /// <summary>Seconds after entering in which the boss takes no damage (a transition).</summary>
    public double UntargetableSeconds { get; init; }
    /// <summary>A hit cannot take the boss past this phase's threshold before the phase is entered.</summary>
    public bool HoldAtThreshold { get; init; } = true;
    /// <summary>An action played on entering (a stance change, a roar): its GrantedEffects Id, and how long it keeps the
    /// boss busy.</summary>
    public string? EnterEffect { get; init; }
    public double EnterSeconds { get; init; } = 1;
    /// <summary>A basic action played on entering (wave 89: an ActionTypes Id the variety's .ot declares, e.g.
    /// <c>ChangeToStance2</c>); null: ChangeToStance(n + 1) for the n-th phase when the variety declares it
    /// (<see cref="BossBasicActionsPoe2.ForPhase"/>). Sent only with Game_POE2_BOSS_BASIC_ACTIONS=1.</summary>
    public string? EnterBasicAction { get; init; }

    /// <summary>An <see cref="EnterBasicAction"/> that plays none (not the default ChangeToStance(n + 1): the
    /// Executioner's stance2 is his pre-emerge stance, not a phase form).</summary>
    public const string NoBasicAction = "";
}

/// <summary>How a fight starts: the player within <see cref="TriggerCells"/> (0: the variety's MaxAgroRange), an intro
/// action (<see cref="Effect"/>, e.g. BossBase's <c>CTS1BossFightStart</c>) that keeps the boss busy
/// <see cref="Seconds"/>, and shared states set at its creation (<see cref="StartStates"/>: <c>introsequence</c> 1 makes
/// BossBase types start in stance 2).</summary>
public sealed record BossIntroPoe2
{
    public double TriggerCells { get; init; }
    public string? Effect { get; init; }
    public double Seconds { get; init; } = 1;
    public IReadOnlyList<(string State, int Value)> StartStates { get; init; } = [];
}

/// <summary>The arena: a radius round the boss's spawn. A player out of it (or dead) for <see cref="ResetAfterSeconds"/>
/// resets the fight; <see cref="DoorType"/> is BossBase's <c>door_type</c> shared state set at aggro (1: the force field
/// door, 2: the prisoner door; the door object itself is the level's).</summary>
public sealed record BossArenaPoe2
{
    public double RadiusCells { get; init; } = 80;
    public double ResetAfterSeconds { get; init; } = 10;
    public int DoorType { get; init; }
}

/// <summary>
/// A boss's fight (PORTING-POE2.md, wave 75; <c>bosses/B0-framework.md</c>): phases of moves, the start, the arena, the
/// adds it may summon, what its death does. Registered per MonsterVarieties Id in <see cref="BossRegistryPoe2"/>; a boss
/// of data/poe2/bosses.json without one fights with <see cref="FromData"/>.
/// </summary>
public sealed record BossScriptPoe2
{
    public IReadOnlyList<BossPhasePoe2> Phases { get; init; } = [];
    public BossIntroPoe2? Intro { get; init; }

    /// <summary>Its .ot's Pathfinding immobile: it never walks to the player.</summary>
    public bool Immobile { get; init; }
    public BossArenaPoe2? Arena { get; init; }
    /// <summary>Monsters the boss may summon: the Gateway places this many of each variety dormant with the boss.</summary>
    public IReadOnlyList<(string Variety, int Count)> Adds { get; init; } = [];
    /// <summary>The variety the fight continues with after this one's death (Count Geonor → Geonor, the Putrid Wolf):
    /// placed dormant at the boss's spawn; <see cref="BossContextPoe2.HandOver"/> (by default at the death) wakes it.</summary>
    public string? NextVariety { get; init; }
    /// <summary>Set the <c>boss_life_bar</c> shared state to 1 at aggro (BossBase.ot: "controls when to show the big life
    /// bar (also requires the checkbox in MonsterVarieties to be checked)").</summary>
    public bool ShowBar { get; init; } = true;
    public Func<BossContextPoe2, double, IEnumerable<byte[]>>? OnAggro { get; init; }
    public Func<BossContextPoe2, double, IEnumerable<byte[]>>? OnDeath { get; init; }
    /// <summary>Quest flags its death sets besides the variety's own (MonsterVarieties Questflag).</summary>
    public IReadOnlyList<string> KillFlags { get; init; } = [];

    /// <summary>The cells a boss's default area move covers without a radius stat.</summary>
    public const double DefaultRadiusCells = 10;

    /// <summary>
    /// The generic fight of a boss from its data: one phase; a move per skill the boss starts itself
    /// (<see cref="Poe2Bosses.Skill.IsMove"/>): <c>melee</c> → a melee swing (weight 3), a projectile skill → a shot (40
    /// cells), any other (<c>geometry_*</c>, <c>empty_action_*</c>, mortars, dashes) → an area at the target with the
    /// skill's <c>active_skill_base_area_of_effect_radius</c> (else <see cref="DefaultRadiusCells"/>), within 30 cells;
    /// each with its GEPL cooldown, else 4 s (a melee none). Summons are left out (no adds without a script).
    /// </summary>
    public static BossScriptPoe2 FromData(Poe2Bosses.Boss boss)
    {
        var moves = new List<BossMovePoe2>();
        foreach (var s in boss.Skills.Where(s => s.IsMove))
        {
            double cooldown = s.CooldownMs > 0 ? s.CooldownMs / 1000.0 : 4;
            if (s.Active == "melee") moves.Add(BossMovePoe2.Melee(s.Id, weight: 3, cooldown: s.CooldownMs / 1000.0));
            else if (s.Active.StartsWith("monster_projectile", StringComparison.Ordinal))
                moves.Add(BossMovePoe2.Projectile(s.Id, rangeCells: 40, cooldown: cooldown));
            else if (!s.Active.StartsWith("summon", StringComparison.Ordinal))
            {
                int units = s.Stat("active_skill_base_area_of_effect_radius");
                double radius = units > 0 ? InstanceSessionPoe2.AreaCells(units) : DefaultRadiusCells;
                moves.Add(BossMovePoe2.Circle(s.Id, radius, delaySeconds: 0, cooldown: cooldown, maxCells: 30));
            }
        }
        return new BossScriptPoe2 { Phases = [new BossPhasePoe2("data") { Moves = moves }] };
    }
}

/// <summary>The boss scripts by MonsterVarieties Id. B1, B2 and B3 each fill it in their own partial method
/// (<c>InstanceSessionPoe2.RegisterAct1Bosses</c>, <c>RegisterAct2And3Bosses</c>, <c>RegisterLateBosses</c>).</summary>
public sealed class BossRegistryPoe2
{
    readonly Dictionary<string, BossScriptPoe2> _scripts = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Adds a boss's script; a variety added twice throws (two agents claiming one boss).</summary>
    public BossRegistryPoe2 Add(string varietyId, BossScriptPoe2 script)
    {
        if (!_scripts.TryAdd(varietyId, script)) throw new InvalidOperationException($"boss script '{varietyId}' registered twice");
        return this;
    }

    /// <summary>The same script under several varieties (the campaign, CRUEL and STANDALONE copies).</summary>
    public BossRegistryPoe2 Add(IEnumerable<string> varietyIds, BossScriptPoe2 script)
    {
        foreach (var id in varietyIds) Add(id, script);
        return this;
    }

    public BossScriptPoe2? Find(string? varietyId) => varietyId is not null && _scripts.TryGetValue(varietyId, out var s) ? s : null;
    public IEnumerable<string> Keys => _scripts.Keys;
    public int Count => _scripts.Count;
}
