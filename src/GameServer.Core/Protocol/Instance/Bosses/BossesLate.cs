using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The bosses from Act 4 on (PORTING-POE2.md, wave 78) on wave 75's boss framework: Act 4, the three interludes, the
/// Trial of the Sekhemas and the Trial of Chaos, the map bosses and the pinnacle / league bosses. Data-driven: every
/// boss of data/poe2/bosses-late.json (scripts/re/poe2/bosses_late.py) gets its script from
/// <see cref="Poe2BossesLate.Plan"/>; without the file none is registered and the framework's FromData plays them.
/// Behind <c>Game_POE2_BOSSES=1</c> like the framework; none of these areas is served yet.
/// <list type="bullet">
/// <item>Moves: the variety's GrantedEffects with their own action (<see cref="Poe2BossesLate.Picked"/>), each with its
/// GEPL cooldown, its clip's landing as the delay and the clip's length as the action (the .ao's events).</item>
/// <item>Damage: an attack is the boss's hit × its more; a spell is its own effectiveness formula at the boss's level,
/// scaled like the boss's hit (<see cref="Poe2BossesLate.SpellHit"/>); an action without damage of its own takes
/// that of the hit it triggers (<see cref="Poe2BossesLate.TriggeredBy"/>); a body move (dodge, stance) plays its action
/// only.</item>
/// <item>Phases: the guides' thresholds (<see cref="Poe2BossesLate.Phases"/>); one phase for the others.</item>
/// <item>Adds: the varieties the skills summon (SummonedSpecificMonsters), one per summon move.</item>
/// </list>
/// A variety another agent already registered is left to its script.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    static partial void RegisterLateBosses(BossRegistryPoe2 registry) => RegisterLate(registry, Poe2BossesLate.Load());

    /// <summary>Registers a script for each boss not registered yet; returns how many.</summary>
    public static int RegisterLate(BossRegistryPoe2 r, IReadOnlyDictionary<string, Poe2BossesLate.Boss> bosses)
    {
        int added = 0;
        foreach (var b in bosses.Values)
        {
            if (r.Find(b.Id) is not null) continue;
            var script = LateScript(b);
            // No move to pick (a trap variety, a boss whose every move is triggered): the framework's FromData.
            if (script.Phases.All(p => p.Moves.Count == 0)) continue;
            r.Add(b.Id, script);
            added++;
        }
        return added;
    }

    static readonly Lazy<IReadOnlyList<Poe2Monsters.LevelStats>> LateLevels = new(() => Poe2Monsters.LoadLevels());

    /// <summary>A late boss's script from its plan.</summary>
    public static BossScriptPoe2 LateScript(Poe2BossesLate.Boss b, IReadOnlyList<Poe2Monsters.LevelStats>? levels = null)
    {
        var plan = Poe2BossesLate.Plan(b);
        var all = Poe2BossesLate.Moves(b);
        var table = levels ?? LateLevels.Value;
        var made = new Dictionary<Poe2BossesLate.Move, BossMovePoe2?>();
        BossMovePoe2? MoveOf(Poe2BossesLate.Move m) => made.TryGetValue(m, out var x) ? x : made[m] = LateMove(b, m, all, table);
        return new BossScriptPoe2
        {
            Adds = [.. plan.Adds],
            Phases = [.. plan.Phases.Select(p => new BossPhasePoe2(p.Name, p.EnterBelow)
            {
                Moves = [.. p.Moves.Select(MoveOf).OfType<BossMovePoe2>()],
            })],
        };
    }

    /// <summary>One move on the framework, or null for a move it cannot play.</summary>
    public static BossMovePoe2? LateMove(Poe2BossesLate.Boss b, Poe2BossesLate.Move m, IReadOnlyList<Poe2BossesLate.Move> all,
        IReadOnlyList<Poe2Monsters.LevelStats> levels)
    {
        int weight = Poe2BossesLate.Weight(m);
        double cooldown = m.CooldownMs / 1000.0, delay = m.TelegraphMs / 1000.0, action = m.ActionMs / 1000.0;
        bool knownDelay = m.Skill.HitMs is > 0;
        // An action without damage of its own deals its triggered hit's.
        var source = m.IsSpell || m.Kind is Poe2BossesLate.MoveKind.Melee or Poe2BossesLate.MoveKind.AreaAttack
            or Poe2BossesLate.MoveKind.Projectile ? m : Poe2BossesLate.TriggeredBy(m, all) ?? m;
        switch (m.Kind)
        {
            case Poe2BossesLate.MoveKind.Summon when m.Summons.Count > 0:
                return BossMovePoe2.Summon(m.Effect, m.Summons[0], 1, cooldown > 0 ? cooldown : 15, weight) with
                { DelaySeconds = delay, ActionSeconds = action, MaxCells = m.MaxCells };
            case Poe2BossesLate.MoveKind.Melee when !source.IsSpell:
                return BossMovePoe2.Melee(m.Effect, weight, cooldown, source.AttackMore) with
                { DelaySeconds = knownDelay ? delay : null, ActionSeconds = m.Skill.ClipMs is > 0 ? action : null };
        }
        if (source.IsSpell)
            return SpellMove(b, m, source, levels, weight, cooldown, delay, action);
        if (source.Kind is Poe2BossesLate.MoveKind.AreaAttack or Poe2BossesLate.MoveKind.Melee)
            return BossMovePoe2.Circle(m.Effect, source.RadiusCells, delay, weight, cooldown, BossAim.Target, m.MaxCells, source.AttackMore)
                with { ActionSeconds = action };
        if (source.Kind is Poe2BossesLate.MoveKind.Projectile)
            return BossMovePoe2.Projectile(m.Effect, m.MaxCells, weight: weight, cooldown: cooldown, delaySeconds: delay,
                damageMore: source.AttackMore) with { ActionSeconds = action };
        // A body move or a plain action: the action alone (the client plays it; no hit).
        return m.Kind is Poe2BossesLate.MoveKind.Dodge or Poe2BossesLate.MoveKind.Stance or Poe2BossesLate.MoveKind.Action
            or Poe2BossesLate.MoveKind.Summon or Poe2BossesLate.MoveKind.AreaSpell
            ? BossMovePoe2.Custom(m.Effect, (_, _) => [], weight, cooldown > 0 ? cooldown : 4, m.MaxCells) with { ActionSeconds = action }
            : null;
    }

    // A spell move: its hit at the boss's level as a circle at the target (a projectile spell as a shot), scheduled at the
    // landing; the framework sends the action.
    static BossMovePoe2 SpellMove(Poe2BossesLate.Boss b, Poe2BossesLate.Move m, Poe2BossesLate.Move source,
        IReadOnlyList<Poe2Monsters.LevelStats> levels, int weight, double cooldown, double delay, double action)
    {
        bool shot = source.Kind == Poe2BossesLate.MoveKind.Projectile;
        double radius = source.RadiusCells, range = m.MaxCells;
        return BossMovePoe2.Custom(m.Effect, (ctx, cast) =>
        {
            var level = ctx.Level >= 1 && ctx.Level <= levels.Count ? levels[ctx.Level - 1] : null;
            if (Poe2BossesLate.SpellHit(source, b, level, ctx.Hit) is not { } hit) return [];
            if (shot)
                ctx.Schedule(cast.HitAt, t => { ctx.Shoot(m.Effect, cast.At, 80, 2.5, range, hit, t); return []; });
            // A geometry spell the boss's own action fires hits in the client's shape (Poe2GeometryAttack), from the boss
            // towards the action's target; a GeometryTrigger's or a beam's part goes off elsewhere and keeps the circle.
            else if (m.Skill.ActiveSkill is "geometry_trigger" or "trigger_beam"
                || !ctx.HitGeometry(ctx.SkillData(source.Effect), cast.From, cast.At, hit, cast.HitAt))
                ctx.Schedule(cast.HitAt, t => ctx.HitCircle(cast.At, radius, hit, t));
            return [];
        }, weight, cooldown > 0 ? cooldown : 4, range) with { DelaySeconds = delay, ActionSeconds = action, DamageMore = 1 };
    }
}
