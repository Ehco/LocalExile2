using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>Which of the session's paths answers a use of a gem's skill, in the order the session tries them.</summary>
public enum SkillRoutePoe2
{
    /// <summary>No Actor skill: the gem has no rows for its record, so the client has nothing to use.</summary>
    NoSkill,
    /// <summary>A minion, curse, mark, offering, warcry or persistent skill (<see cref="Poe2SkillKinds"/>).</summary>
    Kind,
    /// <summary>A behaviour registered for this skill (<see cref="SkillRegistryPoe2"/>).</summary>
    Behaviour,
    /// <summary>A fallback: a spell no behaviour names, played from its data (<see cref="Poe2Spells.Resolve(Poe2Gems.Gem, int)"/>).</summary>
    GeneralSpell,
    /// <summary>The same fallback for a channelled spell.</summary>
    GeneralChannel,
    /// <summary>The first minion path, made for Unearth: every other skill with a minion type (a totem, a command) ends up
    /// here too and raises Unearth's minion from the corpses it finds.</summary>
    Minion,
    /// <summary>An attack of a shape (<see cref="AttacksPoe2.ShapeOf"/>).</summary>
    Attack,
    /// <summary>None of these. The record carries the main hand's damage, so a use is still a swing of the weapon and nothing
    /// of the skill's own.</summary>
    WeaponSwing,
}

/// <summary>
/// The dispatch of a skill gem, without a session: <see cref="Of"/> puts the checks the session makes
/// (InstanceSessionPoe2: HandleSkillKinds, BehaviourOf, the minion path, BeginSkillAttack) in its order, and <see
/// cref="Inventory"/> lists a gem table by them (scripts/dev/skill-routes prints it). It says which code a use reaches, not
/// that the skill then does all it should.
/// </summary>
/// <param name="EffectId">GrantedEffects Id.</param>
/// <param name="Name">The (first) gem's name.</param>
/// <param name="Detail">The kind, the key of the behaviour, the spell's model or the attack's shape.</param>
/// <param name="NotCastBy">The skill type by which the player does not cast it (a triggered, persistent or totem's skill), or
/// null for a skill that is used.</param>
/// <param name="MinLevel">The lowest level requirement of its gems (1 also for what an ascendancy or a unique grants).</param>
/// <param name="Gems">How many gems grant it.</param>
public sealed record SkillDispatchPoe2(string EffectId, string Name, SkillRoutePoe2 Route, string? Detail, string? NotCastBy,
    int MinLevel = 1, int Gems = 1)
{
    // The one skill the minion path is made for.
    const string Unearth = "UnearthPlayer";

    // The skill types of a skill that is on, or set off by something else, instead of being used.
    static readonly string[] NotUsedTypes = ["Triggered", "InbuiltTrigger", "UsedByTotem", "Persistent", "Aura", "HasReservation"];

    // The skill types the general spell leaves alone: those, and what a totem or a minion does.
    static readonly string[] NotGeneralTypes = [.. NotUsedTypes, "Minion", "SummonsTotem", "SummonsAttackTotem"];

    /// <summary>Whether no code names the skill or its shape: it is played from its data alone, or by a path made for another
    /// skill.</summary>
    public bool Fallback => Route is SkillRoutePoe2.GeneralSpell or SkillRoutePoe2.GeneralChannel or SkillRoutePoe2.WeaponSwing
        || Route == SkillRoutePoe2.Minion && EffectId != Unearth;

    /// <summary>A gem named "[DNT..." (do not translate): the game's own placeholder, not a released gem.</summary>
    public bool Placeholder => Name.Contains("DNT", StringComparison.Ordinal);

    /// <summary>A skill the player uses that gets another skill's effect: a swing of the weapon, or Unearth's minion.</summary>
    public bool Unsupported => Fallback && Route is (SkillRoutePoe2.WeaponSwing or SkillRoutePoe2.Minion) && NotCastBy is null && !Placeholder;

    /// <summary>The keys a gem's behaviour is looked up by: its ActiveSkills Id first, then its GrantedEffects Id.</summary>
    public static IEnumerable<string> KeysOf(Poe2Gems.Gem gem)
    {
        if (gem.Effect.ActiveSkill is { } active) yield return active;
        yield return gem.Effect.Id;
    }

    /// <summary>The fallback of a gem without a behaviour of its own: any other spell gem whose damage the spells' model can
    /// place, unless another system plays its kind; else null.</summary>
    public static SkillRoutePoe2? GeneralOf(Poe2Gems.Gem gem, int level) =>
        gem.Kind == Poe2Gems.SkillKind && gem.Is("Spell") && !gem.Is("Attack") && !NotGeneralTypes.Any(gem.Is)
            && Poe2SkillKinds.Of(gem.Effect.Id) is null && Poe2Spells.Resolve(gem, level) is { Kind: not SpellKind.None }
            ? gem.Is("Channel") ? SkillRoutePoe2.GeneralChannel : SkillRoutePoe2.GeneralSpell : null;

    /// <summary>Where the session takes a use of the gem's skill at a level, with a weapon it allows in hand.</summary>
    public static SkillDispatchPoe2 Of(Poe2Gems.Gem gem, int level = 1)
    {
        var (route, detail) = RouteOf(gem, level);
        return new(gem.Effect.Id, gem.Name, route, detail, NotUsedTypes.FirstOrDefault(gem.Is), gem.MinLevel);
    }

    static (SkillRoutePoe2 Route, string? Detail) RouteOf(Poe2Gems.Gem gem, int level)
    {
        if (InstanceGemsPoe2.Skill(gem, level, 0) is null) return (SkillRoutePoe2.NoSkill, null);
        if (Poe2SkillKinds.Of(gem.Effect.Id) is { } kind) return (SkillRoutePoe2.Kind, kind.Kind.ToString());
        if (KeysOf(gem).FirstOrDefault(k => InstanceSessionPoe2.Skills.Find(k) is not null) is { } key) return (SkillRoutePoe2.Behaviour, key);
        if (GeneralOf(gem, level) is { } general) return (general, Poe2Spells.Resolve(gem, level)!.Kind.ToString());
        if (gem.Effect.Minion) return (SkillRoutePoe2.Minion, null);
        if (AttacksPoe2.ShapeOf(gem, gem.At(level)?.Combat) is { } shape) return (SkillRoutePoe2.Attack, shape.ToString());
        return (SkillRoutePoe2.WeaponSwing, null);
    }

    /// <summary>Every skill of the gems once, by its GrantedEffects Id in that order (the support gems left out).</summary>
    public static IReadOnlyList<SkillDispatchPoe2> Inventory(IEnumerable<Poe2Gems.Gem> gems, int level = 1) =>
        [.. gems.Where(g => g.Kind != Poe2Gems.SupportKind).GroupBy(g => g.Effect.Id, StringComparer.Ordinal)
            .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => Of(g.First(), level) with { MinLevel = g.Min(x => x.MinLevel), Gems = g.Count() })];
}
