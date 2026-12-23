using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// What magic and rare monsters' mods do on the server (PORTING-POE2.md, wave 98; <see cref="Poe2MonsterModEffects"/>):
/// <list type="bullet">
/// <item>their resistances (<c>base_*_damage_resistance_%</c>, an aura's <c>base_resist_all_elements_%</c>) on the
/// player's and the minions' hits, through <see cref="MonsterTakenMore"/>;</item>
/// <item>the rarity's <c>curse_effect_on_self_+%_final_from_rarity</c> and <c>hexproof</c> on curses, its
/// <c>slow_potency_+%_final_from_rarity</c> and "of Freedom"'s <c>monster_slow_potency_+%_final</c> on chill and
/// Temporal Chains, <c>stun_threshold_+%</c> and <c>poise_threshold_+%_final_from_rarity</c> on the stun threshold;</item>
/// <item>the allied auras: every <see cref="ModTickSeconds"/> each living bearer's aura covers the monsters within its
/// radius (the bearer too); a monster under the physical damage aura hits harder (<see cref="MonsterDamageMore"/>),
/// under the speed aura acts faster (<see cref="MonsterActionSpeed"/>), under the resistance aura resists more;</item>
/// <item>the grounds: a monster with a ground-on-death mod lays it where it dies, one with a trail leaves patches
/// behind it as it walks (through the ground effects, Game_POE2_GROUND_EFFECTS=1);</item>
/// <item>the Hinder aura on the player (InstanceSessionPoe2.Hinder.cs).</item>
/// </list>
/// With <see cref="MonsterModVisuals"/> (<c>Game_POE2_MONSTER_MODS=1</c>) the client is also sent the rarity's glow,
/// BuffDefinitions row 82 <c>monster_magic_effect_buff</c> (BuffVisuals 60) / 83 <c>monster_rare_effect_buff</c> (61),
/// right after the monster's creation, and each aura's buff on the monsters it covers (S→C 0x1eb / 0x1ec), as PoE1's
/// server does (Agents/docs/protocol/14-monster-packs.md §2: the rarity alone drew no glow there).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether the mods' buffs are sent to the client (the glow, the auras); off by default until seen live.</summary>
    public bool MonsterModVisuals { get; set; } = Poe2MonsterRarity.ModsOn;

    /// <summary>How often the auras and trails are looked at (seconds; ours).</summary>
    public const double ModTickSeconds = 0.5;

    /// <summary>The rarity glow buffs (BuffDefinitions Ids).</summary>
    public const string MagicGlowBuff = "monster_magic_effect_buff", RareGlowBuff = "monster_rare_effect_buff";

    // The auras on each monster: BuffDefinitions Id → the bearer's index.
    private readonly Dictionary<int, Dictionary<string, int>> _auraOn = [];
    // Each trail's last patch: when and where.
    private readonly Dictionary<int, (double At, (double X, double Y) Where)> _trailLast = [];
    private double _modsNextTick;

    /// <summary>The i-th monster's stat from its rarity and affixes (0 for a normal one).</summary>
    public int MonsterModStat(int i, string stat) => i >= 0 && i < _monsters.Count ? _monsters[i].Rolled?[stat] ?? 0 : 0;

    /// <summary>The auras on the i-th monster now (BuffDefinitions Ids).</summary>
    public IReadOnlyList<string> MonsterAuras(int i)
    {
        lock (_lock) return _auraOn.TryGetValue(i, out var on) ? [.. on.Keys.Order(StringComparer.Ordinal)] : [];
    }

    /// <summary>Runs the auras now (tests): which monster is under which, and the buffs that follow.</summary>
    public IReadOnlyList<byte[]> RefreshMonsterAuras(double now) { lock (_lock) return [.. AuraTick(now)]; }

    // A stat from the auras on the i-th monster: per aura its bearer's affix's value (the same aura does not stack).
    private int AuraStat(int i, string stat)
    {
        if (!_auraOn.TryGetValue(i, out var on)) return 0;
        int total = 0;
        foreach (var (buff, bearer) in on)
            foreach (var mod in _monsters[bearer].Rolled?.Affixes ?? [])
                if (Poe2MonsterModEffects.AuraOf(mod)?.Buff == buff)
                    total += mod.Stats.Where(s => s.Stat == stat).Sum(s => s.Min);
        return total;
    }

    // Its own stats plus its auras'.
    private int ModAndAuraStat(int i, string stat) => MonsterModStat(i, stat) + AuraStat(i, stat);

    /// <summary>The share of a curse's effect that lands on the i-th monster (0: hexproof).</summary>
    public double MonsterCurseShare(int i) => Poe2MonsterModEffects.CurseEffect(s => MonsterModStat(i, s));

    /// <summary>The share of a slow (chill, Temporal Chains) that lands on the i-th monster.</summary>
    public double MonsterSlowShare(int i) => Poe2MonsterModEffects.SlowPotency(s => MonsterModStat(i, s));

    /// <summary>The factor on the i-th monster's stun threshold from its mods.</summary>
    public double MonsterStunThresholdFactor(int i) => Poe2MonsterModEffects.StunThresholdFactor(s => MonsterModStat(i, s));

    /// <summary>What a hit of these elements on the i-th monster is multiplied by for its resistances (its mods' and
    /// its auras').</summary>
    public double MonsterResistFactor(int i, Poe2SkillKinds.Element elements) =>
        Poe2MonsterModEffects.TakenFactor(s => ModAndAuraStat(i, s), elements);

    // The more damage and action speed the auras on the i-th monster give (its own increases are already in its attack).
    private double AuraDamageMore(int i) => !_auraOn.ContainsKey(i) ? 1 : Poe2MonsterModEffects.IncreasedMore(
        MonsterModStat(i, "damage_+%") + MonsterModStat(i, "physical_damage_+%"), AuraStat(i, "damage_+%") + AuraStat(i, "physical_damage_+%"));

    private double AuraSpeedMore(int i) => !_auraOn.ContainsKey(i) ? 1 : Poe2MonsterModEffects.IncreasedMore(
        MonsterModStat(i, "attack_and_cast_speed_+%") + MonsterModStat(i, "attack_speed_+%"), AuraStat(i, "attack_and_cast_speed_+%"));

    // 1 + (more − 1) × share: a curse's or slow's deviation from 1, scaled.
    private static double Scaled(double more, double share) => 1 + (more - 1) * share;

    // The glow a magic or rare monster is sent right after its creation (MonsterMessages).
    private IEnumerable<byte[]> MonsterModCreated(int i)
    {
        if (!MonsterModVisuals) return [];
        string? glow = _monsters[i].Object.Rarity switch
        {
            MonsterRarity.Magic => MagicGlowBuff,
            MonsterRarity.Rare => RareGlowBuff,
            _ => null,
        };
        if (glow is null) return [];
        uint id = MonsterId(i);
        // Created again (a second MonsterMessages): the new object has no buffs yet, so the old record goes unsent.
        if (Buffs.Find(glow) is { } def) _buffs.Remove((id, def.Row));
        return ApplyBuff(id, glow, double.PositiveInfinity, 0, sourceId: id);
    }

    // The tick: the Hinder aura on the player every frame (InstanceSessionPoe2.Hinder.cs), the allied auras and the trails.
    private IEnumerable<byte[]> MonsterModsTick(double now)
    {
        var sent = new List<byte[]>(HinderTick(now));
        if (now < _modsNextTick) return sent;
        _modsNextTick = now + ModTickSeconds;
        sent.AddRange(AuraTick(now));
        TrailTick(now);
        return sent;
    }

    private IEnumerable<byte[]> AuraTick(double now)
    {
        var want = new Dictionary<int, Dictionary<string, int>>();
        for (int b = 0; b < _monsters.Count; b++)
        {
            if (!MonsterAlive(b) || _monsters[b].Rolled is not { } rolled) continue;
            foreach (var mod in rolled.Affixes)
            {
                if (Poe2MonsterModEffects.AuraOf(mod) is not { Allies: true } aura) continue;
                var at = MonsterPosition(b, now);
                double radius = AreaCells(aura.RadiusUnits);
                for (int j = 0; j < _monsters.Count; j++)
                {
                    if (!MonsterAlive(j) || _monsters[j].Object.Team != _monsters[b].Object.Team) continue;
                    var p = MonsterPosition(j, now);
                    if ((p.X - at.X) * (p.X - at.X) + (p.Y - at.Y) * (p.Y - at.Y) > radius * radius) continue;
                    if (!want.TryGetValue(j, out var on)) want[j] = on = [];
                    on.TryAdd(aura.Buff, b);
                }
            }
        }
        var sent = new List<byte[]>();
        foreach (var (j, on) in _auraOn.ToList())
            foreach (var buff in on.Keys.ToList())
            {
                if (want.TryGetValue(j, out var w) && w.ContainsKey(buff)) continue;
                on.Remove(buff);
                if (MonsterModVisuals && MonsterAlive(j)) sent.AddRange(RemoveBuff(MonsterId(j), buff));
                else if (Buffs.Find(buff) is { } def) _buffs.Remove((MonsterId(j), def.Row));
            }
        foreach (var (j, on) in want)
        {
            if (!_auraOn.TryGetValue(j, out var have)) _auraOn[j] = have = [];
            foreach (var (buff, bearer) in on)
            {
                if (have.ContainsKey(buff)) { have[buff] = bearer; continue; }
                have[buff] = bearer;
                if (MonsterModVisuals) sent.AddRange(ApplyBuff(MonsterId(j), buff, double.PositiveInfinity, now, sourceId: MonsterId(bearer)));
            }
        }
        foreach (var j in _auraOn.Where(p => p.Value.Count == 0).Select(p => p.Key).ToList()) _auraOn.Remove(j);
        return sent;
    }

    // A walking monster with a trail lays a patch behind it.
    private void TrailTick(double now)
    {
        if (!GroundEffectsEnabled) return;
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (!MonsterAlive(i) || _monsters[i].Rolled is not { } rolled) continue;
            foreach (var id in rolled.ModIds)
            {
                if (!Poe2MonsterModEffects.Grounds.TryGetValue(id, out var g) || g.OnDeath) continue;
                var p = MonsterPosition(i, now);
                if (!_trailLast.TryGetValue(i, out var last)) { _trailLast[i] = (now, p); continue; }
                double moved = Math.Sqrt((p.X - last.Where.X) * (p.X - last.Where.X) + (p.Y - last.Where.Y) * (p.Y - last.Where.Y));
                if (now - last.At < Poe2MonsterModEffects.TrailSeconds || moved < Poe2MonsterModEffects.TrailStepCells) continue;
                _trailLast[i] = (now, p);
                var spec = GroundOf(i, g, last.Where, $"trail:{i}", Poe2MonsterModEffects.TrailLimit);
                Schedule(now, t => AddGround(spec, t));
            }
        }
    }

    // A monster died: its grounds on death, and its auras and trail end.
    private void MonsterModsOnDeath(int i, double now)
    {
        _trailLast.Remove(i);
        if (_auraOn.Remove(i, out var on))
            foreach (var buff in on.Keys)
                if (Buffs.Find(buff) is { } def) _buffs.Remove((MonsterId(i), def.Row));
        if (_monsters[i].Rolled is not { } rolled || !GroundEffectsEnabled) return;
        var at = MonsterPosition(i, now);
        foreach (var id in rolled.ModIds)
            if (Poe2MonsterModEffects.Grounds.TryGetValue(id, out var g) && g.OnDeath)
            {
                var spec = GroundOf(i, g, at, $"death:{i}", 1);
                Schedule(now, t => AddGround(spec, t));
            }
    }

    /// <summary>The ground a monster's mod lays: hostile, its radius in cells, its damage a second the mod's percent of
    /// the monster's maximum hit per minute.</summary>
    private GroundSpecPoe2 GroundOf(int i, Poe2MonsterModEffects.Ground g, (double X, double Y) at, string key, int limit)
    {
        var m = _monsters[i];
        int maxHit = m.Attack?.MaximumDamage ?? m.Ranged?.MaximumDamage ?? 0;
        return MonsterModGround(g, at, maxHit, key, limit);
    }

    /// <summary>The ground of a monster mod at a place for a monster whose maximum hit is <paramref name="maxHit"/>.</summary>
    public static GroundSpecPoe2 MonsterModGround(Poe2MonsterModEffects.Ground g, (double X, double Y) at, int maxHit, string key, int limit) =>
        new(g.Type, 0, at, AreaCells(g.RadiusUnits), g.Ms / 1000.0, Hostile: true,
            PerSecond: g.PercentOfMaxHitPerMinute / 100.0 * maxHit / 60.0, Key: key, Limit: limit);
}
