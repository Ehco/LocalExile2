using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The skill engine (K0, <c>skills/K0-engine.md</c>): a registry of skill behaviours keyed by ActiveSkills Id, filled by
/// each category in its own file through a partial method, the dispatch of a use to its behaviour (cost, cooldown,
/// action time, the 0x1c8 echo, held repeats, re-aims and releases), and the shared helpers the behaviours build on: a
/// scheduler, hits on monsters, area and line queries, projectiles, buffs and debuffs, damage over time and objects.
/// A skill without a behaviour keeps the older paths (weapon swings, Chaos Bolt, Unearth, Rolling Slam).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    // ---- The registry ------------------------------------------------------------------------------------------------

    /// <summary>Every category's behaviours, built once. Each category implements its partial method in its own file
    /// (an unimplemented one is a no-op): K1 <c>InstanceSessionPoe2.Spells.cs</c>, K2 <c>.Attacks.cs</c>, K3
    /// <c>.Minions.Skills.cs</c> (minions, curses, offerings, buffs, persistent, auras, heralds, warcries, marks), K4
    /// <c>.Supports.cs</c>.</summary>
    public static SkillRegistryPoe2 Skills { get; } = BuildSkills();

    static SkillRegistryPoe2 BuildSkills()
    {
        var registry = new SkillRegistryPoe2();
        RegisterSpellSkills(registry);
        RegisterAttackSkills(registry);
        RegisterSpiritSkills(registry);
        RegisterSupportSkills(registry);
        registry.Add("reflection", new SkillBehaviourPoe2((s, cast) => s.CastReflection(cast)) { Held = false });
        registry.Add("WitherPlayer", new SkillBehaviourPoe2((s, cast) => s.WitherChannel(cast))
            { WhileMoving = true, Release = (s, cast) => s.EndWither(cast) });
        registry.Add("BarragePlayer", new SkillBehaviourPoe2((s, cast) => s.ReadyBarrage(cast)) { Held = false });
        return registry;
    }

    static partial void RegisterSpellSkills(SkillRegistryPoe2 registry);    // K1
    static partial void RegisterAttackSkills(SkillRegistryPoe2 registry);   // K2
    static partial void RegisterSpiritSkills(SkillRegistryPoe2 registry);   // K3
    static partial void RegisterSupportSkills(SkillRegistryPoe2 registry);  // K4

    // Per-session behaviours that win over the registry's (tests, live experiments).
    private readonly Dictionary<string, SkillBehaviourPoe2> _skillOverrides = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SupportBehaviourPoe2> _supportOverrides = new(StringComparer.Ordinal);

    /// <summary>Gives this session a behaviour for a key, in place of the registry's (tests, live experiments).</summary>
    public void OverrideSkill(string key, SkillBehaviourPoe2 behaviour) { lock (_lock) _skillOverrides[key] = behaviour; }

    /// <summary>The same for a support's GrantedEffects Id.</summary>
    public void OverrideSupport(string effectId, SupportBehaviourPoe2 behaviour) { lock (_lock) _supportOverrides[effectId] = behaviour; }

    /// <summary>The buff definitions 0x1eb needs (data/poe2/buffs.json); <see cref="Poe2Buffs.Empty"/> sends no buff
    /// message (the buffs are still kept and timed on the server).</summary>
    public Poe2Buffs Buffs { get; set; } = Poe2Buffs.Empty;

    // The keys a skill id is known by: its ActiveSkills Id first, then its GrantedEffects Id. A socketed gem's come
    // from gems.json; the weapon's own skill from the main hand's ItemInherentSkills (its GrantedEffects Id).
    private IEnumerable<string> SkillKeys(uint skillId)
    {
        if (GemOf(skillId) is { } g)
        {
            foreach (var key in SkillDispatchPoe2.KeysOf(g.Gem)) yield return key;
        }
        else if (skillId == Poe2StartingSkills.WeaponGrantedSkillId && MainHand?.Grants is { } grants)
        {
            yield return grants.Id;
            if (_gemTable.ClientTables.ActiveSkillFor(grants.Id) is { } active) yield return active;
        }
    }

    private (Poe2Gems.Gem Gem, int Level, byte Slot)? GemOf(uint skillId)
    {
        // A grant has the gem's effect and level but no skill-slot supports.
        if (skillId == Poe2StartingSkills.WeaponGrantedSkillId && ReflectionGem is { } gem)
            return (gem, ReflectionLevel, byte.MaxValue);
        uint slot = skillId - InstanceGemsPoe2.FirstGemSkillId;
        return skillId >= InstanceGemsPoe2.FirstGemSkillId && slot < InstanceGemsPoe2.SkillSlotCount && _gems.TryGetValue((byte)slot, out var g)
            ? (g.Gem, EquippedLevel(g.Gem, g.Level), (byte)slot) : null;
    }

    // The behaviour of a skill id and the key it was found under, or null (the older paths handle it).
    private (string Key, SkillBehaviourPoe2 Behaviour)? BehaviourOf(uint skillId)
    {
        foreach (var key in SkillKeys(skillId))
        {
            if (_skillOverrides.TryGetValue(key, out var own)) return (key, own);
            if (Skills.Find(key) is { } found) return (key, found);
        }
        // Any other spell gem whose damage the spells' model can place, so a gem not named in Poe2SpellKeys plays too.
        return GemOf(skillId) is { } g && GeneralRoute(g.Gem, g.Level) is { } general
            ? (g.Gem.Effect.Id, general == SkillRoutePoe2.GeneralChannel ? GeneralChannel : GeneralSpell) : null;
    }

    private static readonly SkillBehaviourPoe2 GeneralSpell = new((s, cast) => s.SpellUse(cast));
    private static readonly SkillBehaviourPoe2 GeneralChannel =
        new((s, cast) => s.SpellUse(cast)) { Echo = false, WhileMoving = true, Release = (s, cast) => s.SpellChannelEnd(cast) };

    private readonly Dictionary<(string Effect, int Level), SkillRoutePoe2?> _generalRoutes = [];

    // SkillDispatchPoe2.GeneralOf, once per effect and level.
    private SkillRoutePoe2? GeneralRoute(Poe2Gems.Gem gem, int level) =>
        _generalRoutes.TryGetValue((gem.Effect.Id, level), out var known) ? known
            : _generalRoutes[(gem.Effect.Id, level)] = SkillDispatchPoe2.GeneralOf(gem, level);

    private SupportBehaviourPoe2? SupportBehaviourOf(string effectId) =>
        _supportOverrides.TryGetValue(effectId, out var own) ? own : Skills.FindSupport(effectId);

    // ---- Dispatch ----------------------------------------------------------------------------------------------------

    /// <summary>The time a use's action takes, in seconds: a spell's cast time (base_spell_cast_time_ms of its main set,
    /// else GrantedEffects CastTime), an attack's weapon time over its record's attack speed (the level's
    /// AttackSpeedMultiplier and the supports', <see cref="AttacksPoe2.AttackSeconds"/>) plus total_attack_time_+_ms;
    /// 0.5 s without either (ours).</summary>
    internal static double ActionSeconds(Poe2Gems.Effect? effect, Poe2Gems.Combat? combat, AttackPoe2? weapon)
    {
        int cast = BaseCastMs(effect, combat);
        bool attack = effect?.Is("Attack") == true || (effect?.Is("Spell") != true && weapon is not null);
        // An attack: the main hand's time as the client asks for it (Poe2AttackTime; the off hand's choice is the
        // session's, PlayerAttackClock).
        if (attack && weapon is { } w) return AttacksPoe2.AttackSeconds(w.AttackMs, combat);
        // K4: the supports' attack / cast speed (Poe2Gems.Combat.ActionTimeMultiplier, 1 without supports).
        return (cast > 0 ? cast / 1000.0 : weapon is { } any ? any.AttackMs / 1000.0 : 0.5) * (combat?.ActionTimeMultiplier ?? 1);
    }

    /// <summary>A spell's base cast time in ms before any speed: base_spell_cast_time_ms of its main set when set, else
    /// GrantedEffects CastTime (0 without either). The skill record sends it as virtual_base_spell_cast_time_ms
    /// (<see cref="InstanceGemsPoe2.CastTimeStats"/>), from which the client times the cast's animation.</summary>
    internal static int BaseCastMs(Poe2Gems.Effect? effect, Poe2Gems.Combat? combat) =>
        combat?.Sets?.FirstOrDefault(s => s.Set == 0)?.Stats.GetValueOrDefault("base_spell_cast_time_ms") is > 0 and var c ? c
        : effect?.Sets is [var main, ..] && main.Stats.GetValueOrDefault("base_spell_cast_time_ms") > 0 ? main.Stats["base_spell_cast_time_ms"]
        : effect?.CastMs ?? 0;

    // The cast of a use: the gem's data with the supports applied, where it goes and when its action runs.
    private SkillCastPoe2 CastOf(GrantedSkillPoe2 skill, string key, ushort flags, uint? target, (int X, int Y) aim, double now,
        bool repeat, SkillBehaviourPoe2? behaviour, (int X, int Y)? origin = null)
    {
        var gem = GemOf(skill.Id);
        var supports = gem is { } g ? SupportsOf(g.Slot) : [];
        if (gem is { } sourceGem && supports.Count > 0)
            supports = SupportsPoe2.Compatible(sourceGem.Gem, supports);
        int effectiveLevel = gem?.Level ?? 1;
        var combat = gem is { } h ? InstanceGemsPoe2.SupportedCombat(h.Gem, h.Level, supports, out effectiveLevel,
            Surging(now) ? 15 : 0, supports.Count > 0 && h.Gem.Is("Spell") ? RecentSpellCount(now) : 0) : null;
        var from = origin ?? Walk.Cell(now);
        int? monster = target is uint t ? MonsterIndex(t) : null;
        if (monster is int m) { var c = MonsterCell(m, now); aim = (c.X - from.X, c.Y - from.Y); }
        var weapon = AttackPoe2.Of(skill);
        var cast = new SkillCastPoe2(skill.Id, key, skill, gem?.Gem, effectiveLevel, gem?.Gem.Effect, combat, supports, weapon,
            flags, target, monster, from, aim, now, origin is null ? Math.Max(now, _attackFreeAt) : now, 0, repeat);
        cast = cast with { Seconds = behaviour?.Seconds?.Invoke(cast) ?? ActionSeconds(cast.Effect, cast.Combat, cast.Weapon) };
        foreach (var (support, level) in supports)
            if (SupportBehaviourOf(support.Effect.Id)?.Cast is { } change) cast = change(cast, support, level);
        if (supports.Count > 0 || HasInfusion(now) || Mystic(now) || now < _volatileUntil || now < _bladesUntil) ApplySupportModifiers(ref cast);
        return cast;
    }

    // A use (0x1a5) of a skill with a behaviour: null when it has none (the older paths answer it). Refused (nothing
    // sent, no cost): a cooldown not ready, too little mana. Else the action in progress ends, the cost is paid, the
    // cooldown starts, the action's time is set, a held behaviour keeps the hold, and the echo (0x1c8) and the
    // behaviour's messages go out.
    private IReadOnlyList<byte[]>? UseRegistered(uint skillId, ushort flags, uint? target, (int X, int Y) aim, double now, bool repeat = false)
    {
        if (_player.Skills?.FirstOrDefault(s => s.Id == skillId) is not { } skill || BehaviourOf(skillId) is not { } found) return null;
        var (key, behaviour) = found;
        if (key == "CyclonePlayer" && (AttackPoe2.Of(skill) is null || AttackRefused(skillId)))
        {
            if (!repeat) return [];
            _held = null;
            return ReleaseRegistered(now);
        }
        if (key == "BarragePlayer" && (now < _barrageLocked || GemOf(skillId) is not { } barrage ||
            !AttacksPoe2.WeaponAllows(barrage.Gem, AttackPoe2.WieldableOf(skill)))) return [];
        var cast = CastOf(skill, key, flags, target, aim, now, repeat, behaviour);
        // A channelled spell (Incinerate, Flameblast) checks its cooldown on the first use only and starts it when the
        // button is let go (SpellChannelEnd): checked on every held repeat, Flameblast's 10 s cooldown stopped its stages
        // from building after the first one.
        using var source = measure?.Enter(measure.Emit("cast_attempt", now, PlayerId, target,
            new { key, gem_level = cast.Gem is null ? (int?)null : cast.Level, supports = cast.Supports.Select(s => new { id = s.Gem.Effect.Id, s.Level }).ToArray(),
                cast.DamageMore, cast.Seconds, repeat }, skillId, action: true));
        bool channel = key == "WitherPlayer" || Poe2SpellKeys.Channels.Contains(key) || ReferenceEquals(found.Behaviour, GeneralChannel);
        if (!(channel && repeat) && !CooldownReady(cast, now)) return [];
        if (cast.ResolvedSupports is { } move && !ReadyForAttack(skillId, move, now)) return [];
        if (!(key == "CyclonePlayer" ? SpendSpin(cast, out var spent) : SpendMana(skillId, out spent)))
        {
            if (repeat) _held = null;
            return repeat && key == "CyclonePlayer" ? ReleaseRegistered(now) : [];
        }
        if (cast.ResolvedSupports is { ComboCap: > 0 } bonus && SpendStrikeBonus(skillId, now) is > 0 and var count)
        {
            double radius = bonus.RadiusMultiplier;
            bonus.AreaIncrease += count * bonus.ComboAreaPerStack;
            cast = cast with
            {
                DamageMore = cast.DamageMore * (1 + count * bonus.ComboDamagePerStack / 100d),
                AreaMore = radius > 0 ? cast.AreaMore * bonus.RadiusMultiplier / radius : cast.AreaMore,
            };
        }
        if (cast.ResolvedSupports is { MoveBeforeReuse: > 0 } && cast.Gem is { } moving)
            ClockFor(skillId, moving.Row).WalkedAtUse = Walk.DistanceAt(now);
        if (!(channel && repeat) && cast.Is("Spell") && cast.Effect is { } spell)
            _recentSpells[spell.Id] = now;
        CancelAttack(now);
        _approach = null;
        bool channelling = channel || cast.Is("Channel");
        bool pulse = channelling && repeat;
        if (channelling && !repeat) BeginSupportChannel(now);
        var charges = pulse ? [] : ConsumeSkillCharges(cast, now);
        if (!pulse && cast.Is("Travel")) _lastTravel = now;
        if (!pulse && cast.ResolvedSupports is { } current)
        {
            if (current.ManaBurst) UseManaBurst(skillId, cast.AimCell, now);
            if (cast.Is("Attack")) AttackConditions(current);
        }
        if (cast.ResolvedSupports is { } paid)
        {
            double speed = ChargedSupportSpeed(paid, channelling);
            if (!pulse && cast.Is("Attack") && cast.Gem is { } attack) speed *= AttackCycle(skillId, attack, paid, now);
            if (speed != 1) cast = cast with { Seconds = cast.Seconds / speed };
        }
        cast = cast with { Start = Math.Max(now, _attackFreeAt) };
        if (pulse)
        {
            double channelMore = ChannelFactor(cast.ResolvedSupports, cast.Start - _channelSince);
            if (channelMore != 1)
                cast = cast with { DamageMore = cast.DamageMore * channelMore, DamageBeforeProjection = cast.DamageBeforeProjection * channelMore };
        }
        byte[][] recovery = channel ? [] : StartCooldown(cast);
        _attackFreeAt = cast.Start + cast.Seconds;
        if (!repeat || key != "CyclonePlayer") NoteActionTiming(skillId, cast.Start, cast.Seconds);
        _held = behaviour.Held ? new HeldUse(skillId, flags, cast.Monster is not null ? target : null, cast.Aim) : null;
        _heldCast = cast;
        var sent = new List<byte[]>();
        if (behaviour.Echo)
        {
            var at = cast.AimCell;
            sent.Add(InstanceSkillsPoe2.ActionStarted(PlayerId, cast.From.X, cast.From.Y, at.X, at.Y, skillId,
                cast.Monster is not null ? flags : GroundFlags(flags),
                cast.Monster is not null ? target : null));
            NoteClientAction(skillId, _attackFreeAt);   // before the hits this tick may still send (ScheduledTick)
        }
        if (!(channel && repeat) && cast.ResolvedSupports is { } resolved)
            ResolveRage(resolved, cast.Is("Attack"), now);
        if (!(channel && repeat) && cast.ResolvedSupports is { PaidUseEffect: true } support)
            spent = [.. spent, .. PaidSupportEffects(support, cast.From, now)];
        if (!(channel && repeat) && cast.ResolvedSupports?.Reprieve == true)
            sent.AddRange(Reprieve(skillId, now));
        sent.AddRange(behaviour.Use(this, cast));
        sent.AddRange(spent);
        sent.AddRange(recovery);
        sent.AddRange(charges);
        return sent;
    }

    // The last cast of the held skill (its re-aims and release get it with the new aim).
    private SkillCastPoe2? _heldCast;

    // Whether a held skill with a behaviour goes on while the player walks.
    private bool HeldWhileMoving(uint skillId) =>
        BehaviourOf(skillId) is { } b && (b.Behaviour.WhileMoving ?? GemOf(skillId)?.Gem.Effect.Is("UsableWhileMoving") ?? false);

    // The next action of a held skill with a behaviour, once the last one has ended; null: not such a skill.
    private IReadOnlyList<byte[]>? HeldRegistered(HeldUse held, double now)
    {
        if (BehaviourOf(held.SkillId) is null) return null;
        if (now < _attackFreeAt) return [];
        // A target that died: the hold goes on at the ground where it fell.
        // One away for an intermission is no target either until it is back.
        bool away = held.Target is uint boss && MonsterIndex(boss) is int b && BossUntargetable(b, now);
        uint? target = held.Target is uint t && MonsterIndex(t) is not null && !away ? t : null;
        var aim = held.Aim;
        if (held.Target is uint gone && target is null)
        {
            long i = (long)gone - MonsterId(0);
            var player = Walk.Cell(now);
            if (i >= 0 && i < _monsters.Count) { var fell = MonsterCell((int)i, now); aim = (fell.X - player.X, fell.Y - player.Y); }
        }
        var sent = UseRegistered(held.SkillId, held.Flags, target, aim, now, repeat: true) ?? [];
        if (away && _held is { } goesOn && goesOn.SkillId == held.SkillId) _held = goesOn with { Target = held.Target };
        return sent;
    }

    // A re-aim (0x1a8) of the held skill with a behaviour: the hold's aim, and the behaviour's ReAim. Null: not such a skill.
    private IReadOnlyList<byte[]>? ReAimRegistered(uint skillId, (int X, int Y) aim, double now)
    {
        if (BehaviourOf(skillId) is not { } found) return null;
        if (_held is { } held && held.SkillId == skillId) _held = held with { Target = null, Aim = aim };
        if (found.Behaviour.ReAim is { } reAim && _heldCast is { } cast && cast.SkillId == skillId)
        {
            _heldCast = cast with { Aim = aim, From = Walk.Cell(now), Now = now, Target = null, Monster = null };
            return [.. reAim(this, _heldCast)];
        }
        return [];
    }

    // The button let go (0x1ac): the hold ends, and the held skill's behaviour gets its Release.
    private IReadOnlyList<byte[]> ReleaseRegistered(double now)
    {
        var cast = _heldCast;
        _heldCast = null;
        if (cast is not null && BehaviourOf(cast.SkillId)?.Behaviour.Release is { } release)
            return [.. release(this, cast with { Now = now, From = Walk.Cell(now) })];
        return [];
    }

    // ---- Cooldowns and stored uses: InstanceSessionPoe2.Cooldowns.cs (wave 83) ------------------------------------------

    // ---- The scheduler -----------------------------------------------------------------------------------------------

    // Player: scheduled while the player's own work ran (a use, a cast's release, a projectile's flight: _playerWork,
    // InstanceSessionPoe2.FrameSync.cs), so the frames wake for it at its time (PlayerDueAt).
    private sealed record Scheduled(double At, long Order, Func<double, IEnumerable<byte[]>> Run, bool Cancellable, CombatMeasurementPoe2.Link? Trace,
        bool Player = false);

    private readonly List<Scheduled> _scheduled = [];
    private long _scheduleOrder;

    /// <summary>Runs <paramref name="run"/> at the first tick at or after <paramref name="at"/> (seconds, the session's
    /// clock), in time order then the order scheduled, with <paramref name="at"/> as its time; its messages go out with
    /// that tick. <paramref name="cancellable"/>: dropped by
    /// the next use or by a dodge (a cast not released yet; a released projectile's flight must not be).</summary>
    internal void Schedule(double at, Func<double, IEnumerable<byte[]>> run, bool cancellable = false) =>
        _scheduled.Add(new(at, _scheduleOrder++, run, cancellable, measure?.Current, _playerWork));

    /// <summary>The same for an action without messages.</summary>
    internal void ScheduleAction(double at, Action<double> run, bool cancellable = false) =>
        Schedule(at, t => { run(t); return Array.Empty<byte[]>(); }, cancellable);

    // The cancellable entries not run yet go (CancelAttack with dropCasts).
    private void CancelScheduled(double now) => _scheduled.RemoveAll(s => s.Cancellable && s.At > now);

    // The client was paused (PauseMonsters): what is scheduled, the cooldowns and the buffs move on by the pause.
    private void ShiftSkillEngine(double seconds)
    {
        for (int i = 0; i < _scheduled.Count; i++) _scheduled[i] = _scheduled[i] with { At = _scheduled[i].At + seconds };
        _skillCooldowns.Shift(seconds);
        _charges.Shift(seconds);
        foreach (var b in _buffs.Values) b.Ends += seconds;
    }

    // The entries due by now, in time then schedule order. Each runs with its own time (the event's, not the tick's: a
    // strike 10 ms after a release is worked out where things were then), so what it schedules that is due by now runs
    // in this tick too; its messages go out now.
    // playerOnly: only the player's entries (DueTick); the others wait for the frame's tick, as before.
    private IEnumerable<byte[]> ScheduledTick(double now, bool playerOnly = false)
    {
        for (int guard = 0; guard < 256; guard++)
        {
            var next = _scheduled.Where(s => s.At <= now && (s.Player || !playerOnly)).OrderBy(s => s.At).ThenBy(s => s.Order).FirstOrDefault();
            if (next is null) yield break;
            _scheduled.Remove(next);
            using var source = measure?.Enter(next.Trace);
            // What it schedules belongs to the same side (a release's flights, a flight's hits).
            bool outer = _playerWork;
            _playerWork = next.Player;
            try
            {
                foreach (var m in next.Run(next.At)) yield return m;
            }
            finally { _playerWork = outer; }
        }
    }

    // ---- Hits --------------------------------------------------------------------------------------------------------

    /// <summary>Grid cells per unit of an area radius stat (active_skill_base_area_of_effect_radius and the like, and a
    /// hit's radius in gems.json): 10 units are a metre (the wiki), a cell is 250/23 world units and a world unit about a
    /// centimetre, so 10 / (250/23) = 0.92 (K1's convention, within 8 % of PoE1's live 1 : 1, Righteous Fire). Every
    /// skill radius goes through <see cref="AreaCells"/>; <see cref="UnitsPerCell"/> stays for world units (positions,
    /// projectile speeds, the weapons' attack distance). Before the skills merge, Rolling Slam divided its radius by
    /// UnitsPerCell, about ten times too small.</summary>
    public const double CellsPerAreaUnit = 10 / UnitsPerCell;

    /// <summary>An area radius stat's value in grid cells (<see cref="CellsPerAreaUnit"/>).</summary>
    public static double AreaCells(double units) => units * CellsPerAreaUnit;

    /// <summary>The 0x1cd flags for a cast's hits: a spell's as Chaos Bolt's (0x4090, live), an attack's as a melee
    /// swing's (0x4201). The element bits are a guess (InstanceSkillsPoe2.SpellChaosHitFlags).</summary>
    internal static ushort HitFlags(SkillCastPoe2 cast) =>
        cast.Is("Spell") || (!cast.Is("Attack") && cast.Weapon is null) ? InstanceSkillsPoe2.SpellChaosHitFlags : InstanceSkillsPoe2.MeleeHitFlags;

    /// <summary>A damage roll in [min, max] (the session's random).</summary>
    internal int Roll((int Min, int Max) range) => _random.Next(range.Min, Math.Max(range.Min, range.Max) + 1);

    /// <summary>
    /// A hit of <paramref name="cast"/> on the i-th monster: the supports' damage changes, the action hit (0x1cd: the
    /// client's flinch and hit effects; with the attacker's current action when <paramref name="withAction"/>, as a melee
    /// swing that is still playing), the damage (0x1cf, at 0 the death, experience, drop and flask charges), the supports'
    /// after-hit messages; the monster turns on the player. Nothing when it is already dead.
    /// </summary>
    internal List<byte[]> HitMonster(SkillCastPoe2 cast, int monster, int damage, double now, bool withAction = false,
        ushort? flags = null, bool projectile = false, DamagePoe2? typedHit = null, bool critical = false)
    {
        var sent = new List<byte[]>();
        if (monster < 0 || monster >= _monsters.Count || _monsterLife[monster] <= 0) return sent;
        using var source = measure?.Enter(measure.Emit("hit", now, PlayerId, MonsterId(monster),
            new { input = damage, cast.Key, weapon = MainHand?.Id }, cast.SkillId));
        foreach (var id in cast.SupportIds)
            if (SupportBehaviourOf(id)?.Damage is { } change) damage = change(cast, monster, damage);
        int supported = damage;
        damage = PassiveDamage(cast, damage);   // wave 101, Game_POE2_PASSIVE_DAMAGE
        int afterPassives = damage;
        BeforeSkillHit(cast, monster, ref damage, typedHit.HasValue, now);
        measure?.Emit("modifiers", now, PlayerId, MonsterId(monster), new { afterSupportBehaviours = supported, afterPassives, afterConditional = damage }, cast.SkillId);
        NoteHitSkill(monster, cast.SkillId);   // wave 95: its kill's and stun's charges
        Provoke(monster);
        var from = Walk.Cell(now);
        var to = MonsterCell(monster, now);
        byte angle = InstanceSkillsPoe2.HitAngle(to.X - from.X, to.Y - from.Y);
        sent.Add(TrackHit(projectile && ProjectileHitAction
            ? PlayerProjectileHit(cast.SkillId, MonsterId(monster), flags ?? HitFlags(cast), angle, now)
            : InstanceSkillsPoe2.ActionHit(PlayerId, MonsterId(monster), flags ?? HitFlags(cast), angle, withAction ? (ushort)0xffff : null),
            monster, now));
        var mods = cast.Supports.Count == 0 ? null : ModifiersOf(cast);
        int before = _monsterLife[monster];
        var taken = default(DamagePoe2);
        bool parried = cast.Is("Attack") && Parried(monster, now);
        if (parried)
        {
            damage = WholeHit(damage * 1.5);
            if (typedHit is { } raw) typedHit = DamagePoe2.From(t => raw[t] * 1.5);
        }
        ImpaleHit impale = default;
        if (damage > 0 && cast.Is("Attack") && (mods?.ImpaleCount > 0 || _impales.ContainsKey(monster)))
        {
            var hit = typedHit ?? DamagePoe2.Of(MainType(cast), damage);
            if (hit.Total > 0)
            {
                double factor = damage / hit.Total;
                impale = PlanImpale(monster, mods, hit.Physical * factor, now);
                if (impale.Bonus > 0)
                {
                    typedHit = DamagePoe2.From(t => hit[t] * factor + (t == DamageType.Physical ? impale.Bonus : 0));
                    damage = WholeHit(typedHit.Value.Total);
                }
            }
        }
        if (typedHit is { Total: > 0 } parts)
            damage = TypedHitDamage(monster, damage, parts, now, mods, out taken);
        bool heavyBefore = (mods is { Fury: > 0 } or { StunningMagic: > 0 } or { ImpactRadius: > 0 } or { ForgeNormal: > 0 } or { Devastate: true } or { Pummel: true }) && MonsterHeavyStunned(monster, now);
        sent.AddRange(DamageMonster(monster, Math.Max(0, damage), now,
            mitigated: typedHit.HasValue, stunScale: mods?.HitStunMore ?? 1, buildOnly: mods?.BuildOnly > 0, hitMods: mods));
        if (before > _monsterLife[monster])
        {
            CommitImpale(monster, impale, now);
            if (!projectile && (cast.Is("Strike") || cast.Is("MeleeSingleTarget"))) BuildStrikeBonus(cast.SkillId, now, mods?.ExtraCombo ?? 0);
            if (critical) OnCriticalHit(mods, cast.SkillId, now);
            BurstsOnHit(monster, mods, critical, now);
        }
        if (mods is { LivingLimit: > 0 } && before > _monsterLife[monster] && taken.Lightning > 0)
            TriggerLivingBolt(monster, mods.LivingLimit, cast.Level, cast.Is("Attack") ? cast.Weapon : null, now);
        sent.AddRange(HitDebuffs(monster, before, taken, mods, cast.SkillId, now, critical, heavyBefore));
        if (before > _monsterLife[monster] && (mods is { Push: true } or { PushMore: not 1 } or { EasyTarget: > 0 }))
            sent.AddRange(PushOnHit(monster, mods, cast.Flag("global_knockback"), cast.Stat("base_knockback_distance"),
                cast.Stat("generic_knockback_distance_limit"), cast.Stat("generic_knockback_+%_final_at_min_distance"),
                cast.Stat("generic_knockback_+%_final_at_max_distance"), now));
        if (taken.Total > 0 && _monsterLife[monster] > 0 && _monsters[monster].LevelStats?.Armour > 0)
            sent.AddRange(BreakMonsterArmour(monster, before - _monsterLife[monster], taken, BreakSource.For(cast), mods, now));
        if (parried && before > _monsterLife[monster] && mods?.SpendParry > 0)
            sent.AddRange(SpendParry(monster, mods, now));
        foreach (var id in cast.SupportIds)
            if (SupportBehaviourOf(id)?.Hit is { } after) sent.AddRange(after(this, cast, monster, damage, now));
        AfterSkillHit(cast, monster, before, now, sent, taken);
        return sent;
    }

    /// <summary>Whether a projectile's hit (0x1cd) names the cast's detached clone, the action that owns the client's
    /// projectiles (<see cref="InstanceSkillsPoe2.ProjectileHit"/>); on by default, Game_POE2_PROJECTILE_HIT_ACTION=0
    /// sends it with no action as before.</summary>
    public bool ProjectileHitAction { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_PROJECTILE_HIT_ACTION") != "0";

    /// <summary>Whether a player projectile's hit names the cast itself while it is still the client's current action
    /// (<see cref="PlayerProjectileHit"/>); on by default, Game_POE2_PROJECTILE_HIT_CAST=0 names the detached clone
    /// always, as before.</summary>
    public bool ProjectileHitCast { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_PROJECTILE_HIT_CAST") != "0";

    // The player's action the client was last sent (0x1c8 with sequence 0xffff: the client's current action, Actor
    // +0x238): its skill, and when it ends (its action time; a direction move that drops it ends it at once).
    private uint? _clientActionSkill;
    private double _clientActionEnds;

    // A 0x1c8 of the player's has gone (or is going) out ahead of what follows.
    private void NoteClientAction(uint skillId, double ends) => (_clientActionSkill, _clientActionEnds) = (skillId, ends);

    /// <summary>
    /// The action hit (0x1cd) of a player projectile of <paramref name="skillId"/> due at <paramref name="now"/>: bound to
    /// the cast itself (kind 0x11, sequence 0xffff, no detach index) while a cast of that skill is the client's current
    /// action, else to the cast's first detached clone (kind 0x31, <see cref="InstanceSkillsPoe2.ProjectileHit"/>).
    /// Why: the hit's handler (0x141e56ae0) and ProcessDamagePackageInternal (0x141e59bab) look an indexed hit up in the
    /// detached list +0x270 only, and an unindexed one in the current action +0x238 / +0x240 only, by sequence. The clone
    /// is made in the client's animation pass of the contact frame, after that frame's messages, and is in +0x270 only
    /// until it finishes (Finish 0x141987e30; the Actor's update 0x141e52624 calls vtable +0x110 = 0x141e5a7c0, which
    /// erases it at 0x141e5a8db). Live (logs/combat-client-20261201b.log, Spark) the clone was found
    /// only from the contact to 110-160 ms after it: 141 of 803 hits; the release's own hits came before the clone and
    /// the farther ones after it, with no action, so without the skill's stats (0x141e56c00: a zeroed pair instead of
    /// 0x141980eb0's; Spark's damage_hit_effect_index 1009 among them) and no hit effect. The cast was the current
    /// action at 786 of those 803 hits. The clone and the cast carry the same action id (+0x120), skill (+0xf8) and
    /// sequence (copy constructor 0x14197a7b0), so the skill's stats (0x141980eb0), the action's hit calls (every
    /// projectile action's vtable +0x450 is 0x14010c9b0, a no-op; +0x458 the base 0x141a4c6e0 in 97 of 100) and its hit
    /// events (0x141e5ebd0: the Actor's table +0x450 by action id) are the same either way. A queued hit (kind bit 0
    /// clear, 0x141e56ccb) is no way out: when its action reaches its hit point (0x14197d780) or ends (0x141e5a7c0), the
    /// queue's pass (0x141e56e20 → 0x141e57020) plays only entries with bit 0 set; an unconfirmed one goes to the Actor's
    /// vtable +0x320 (0x14010c9b0, a no-op) or stays, until a confirming message (Actor case 0x14215a7d4 → 0x141e567d0),
    /// which looks the action up as the hit itself would.
    /// </summary>
    internal byte[] PlayerProjectileHit(uint skillId, uint target, ushort flags, byte angle, double now) =>
        ProjectileHitCast && _clientActionSkill == skillId && now < _clientActionEnds
            ? InstanceSkillsPoe2.ActionHit(PlayerId, target, flags, angle, InstanceSkillsPoe2.ServerActionSequence)
            : InstanceSkillsPoe2.ProjectileHit(PlayerId, target, flags, angle);

    // Hooks for one generic pass over a cast's supports (K4's InstanceSessionPoe2.Supports.cs may implement them; an
    // unimplemented one is a no-op): the cast before it runs (more projectiles, damage, radius, action time), a hit's
    // damage before it lands (conditional more, culling), what follows a hit (leech, life on cull), and a use's
    // cooldown (Hourglass's added cooldown, cooldown recovery: SkillCooldownPoe2.Of since wave 83).
    partial void ApplySupportModifiers(ref SkillCastPoe2 cast);
    partial void BeforeSkillHit(SkillCastPoe2 cast, int monster, ref int damage, bool typed, double now);
    partial void AfterSkillHit(SkillCastPoe2 cast, int monster, int before, double now, List<byte[]> sent, DamagePoe2 taken);

    /// <summary>Damage without a hit (damage over time, a degen): 0x1cf only, and the death at 0.</summary>
    internal IEnumerable<byte[]> DamageMonsterQuietly(int monster, int damage, double now) =>
        monster < 0 || monster >= _monsters.Count || _monsterLife[monster] <= 0 ? [] : DamageMonster(monster, Math.Max(0, damage), now);

    /// <summary>Whether the i-th monster is alive.</summary>
    internal bool MonsterAlive(int i) => i >= 0 && i < _monsters.Count && _monsterLife[i] > 0;

    /// <summary>The live monsters whose cell is within <paramref name="radius"/> cells (plus <see cref="AreaSlack"/>) of
    /// <paramref name="centre"/> at <paramref name="now"/>, nearest first.</summary>
    internal List<int> MonstersInRadius((double X, double Y) centre, double radius, double now)
    {
        double r = radius + AreaSlack;
        return [.. Enumerable.Range(0, _monsters.Count).Where(MonsterAlive)
            .Select(i => (i, d: Dist(MonsterPosition(i, now), centre))).Where(x => x.d <= r).OrderBy(x => x.d).Select(x => x.i)];
    }

    /// <summary>The live monsters within <paramref name="range"/> cells of <paramref name="from"/> and within
    /// <paramref name="halfAngle"/> degrees of <paramref name="direction"/> (a cone; plus <see cref="AreaSlack"/> on the
    /// range), nearest first.</summary>
    internal List<int> MonstersInCone((double X, double Y) from, (double X, double Y) direction, double range, double halfAngle, double now)
    {
        double cos = Math.Cos(halfAngle * Math.PI / 180), length = Math.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
        var result = new List<(int I, double D)>();
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (!MonsterAlive(i)) continue;
            var p = MonsterPosition(i, now);
            double dx = p.X - from.X, dy = p.Y - from.Y, d = Math.Sqrt(dx * dx + dy * dy);
            if (d > range + AreaSlack) continue;
            if (d > AreaSlack && length > 0 && (dx * direction.X + dy * direction.Y) / (d * length) < cos) continue;
            result.Add((i, d));
        }
        return [.. result.OrderBy(x => x.D).Select(x => x.I)];
    }

    /// <summary>The live monsters within <paramref name="width"/> cells of the segment <paramref name="from"/> →
    /// <paramref name="to"/>, in order along it.</summary>
    internal List<int> MonstersOnSegment((double X, double Y) from, (double X, double Y) to, double width, double now)
    {
        double sx = to.X - from.X, sy = to.Y - from.Y, l2 = sx * sx + sy * sy;
        var result = new List<(int I, double T)>();
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (!MonsterAlive(i)) continue;
            var p = MonsterPosition(i, now);
            double t = l2 == 0 ? 0 : Math.Clamp(((p.X - from.X) * sx + (p.Y - from.Y) * sy) / l2, 0, 1);
            double cx = from.X + sx * t - p.X, cy = from.Y + sy * t - p.Y;
            if (cx * cx + cy * cy <= width * width) result.Add((i, t));
        }
        return [.. result.OrderBy(x => x.T).Select(x => x.I)];
    }

    private static double Dist((double X, double Y) a, (double X, double Y) b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    /// <summary>An area hit of <paramref name="cast"/> at <paramref name="at"/>: every live monster within the radius of
    /// the centre then takes a roll of <paramref name="damage"/>. Returns nothing now; the hits go out with the tick.</summary>
    internal void AreaHit(SkillCastPoe2 cast, double at, (double X, double Y) centre, double radius, (int Min, int Max) damage,
        bool cancellable = false, Func<int, double, IEnumerable<byte[]>>? onHit = null) =>
        Schedule(at, t => AreaHitNow(cast, centre, radius, damage, t, onHit), cancellable);

    private IEnumerable<byte[]> AreaHitNow(SkillCastPoe2 cast, (double X, double Y) centre, double radius, (int Min, int Max) damage,
        double now, Func<int, double, IEnumerable<byte[]>>? onHit)
    {
        foreach (int i in MonstersInRadius(centre, radius, now))
        {
            foreach (var m in HitMonster(cast, i, Roll(damage), now)) yield return m;
            if (onHit is not null) foreach (var m in onHit(i, now)) yield return m;
        }
        // An area hit also breaks the breakable containers in it, as a slam's does (wave 68).
        foreach (var m in BreakChestsIn(((int)Math.Round(centre.X), (int)Math.Round(centre.Y)), radius)) yield return m;
    }

    // ---- Projectiles -------------------------------------------------------------------------------------------------

    /// <summary>
    /// A projectile the server flies (the client draws its own from the action): from <see cref="From"/> along
    /// <see cref="Direction"/> (need not be unit) at <see cref="Speed"/> cells/s for <see cref="Range"/> cells, leaving at
    /// <see cref="Release"/>. It strikes the first live monster within <see cref="Width"/> cells of its path where that
    /// monster is when it gets there; <see cref="Pierce"/> more it passes through, then <see cref="Chains"/> times it
    /// jumps to the nearest other live monster within <see cref="ChainRange"/>. Each strike rolls
    /// <see cref="Damage"/> and runs <see cref="OnHit"/> (extra messages, e.g. an explosion's <c>AreaHit</c>);
    /// <see cref="OnEnd"/> runs where it stops (out of range or after its last strike: Frostbolt's burst, Spark's
    /// expiry).
    /// </summary>
    internal sealed record ProjectilePoe2(SkillCastPoe2 Cast, (double X, double Y) From, (double X, double Y) Direction,
        double Release, (int Min, int Max) Damage, double Speed = ProjectileCellsPerSecond, double Range = Poe2StartingSkills.SpellProjectileRange,
        double Width = ProjectileWidth, int Pierce = 0, int Chains = 0, double ChainRange = 30, bool PierceAll = false,
        Func<int, double, IEnumerable<byte[]>>? OnHit = null, Func<(double X, double Y), double, IEnumerable<byte[]>>? OnEnd = null);

    /// <summary>Launches a projectile (<see cref="ProjectilePoe2"/>): its flight is worked out at its release.</summary>
    internal void LaunchProjectile(ProjectilePoe2 p) => ScheduleAction(p.Release, t =>
    {
        using var shot = measure?.Enter(measure.Emit("release", t, PlayerId, p.Cast.Target, new { p.Speed, p.Range, p.Pierce, p.Chains }, p.Cast.SkillId));
        FlyProjectile(p, p.Release, [], p.Pierce, p.Chains);
    });

    /// <summary><paramref name="count"/> projectiles of a cast spread evenly over <paramref name="spreadDegrees"/>
    /// around the aim (one goes straight at it), as Spark's and a bow's volley.</summary>
    internal void LaunchSpread(ProjectilePoe2 template, int count, double spreadDegrees)
    {
        double baseAngle = Math.Atan2(template.Direction.Y, template.Direction.X);
        for (int k = 0; k < count; k++)
        {
            double offset = count <= 1 ? 0 : (k / (double)(count - 1) - 0.5) * spreadDegrees * Math.PI / 180;
            LaunchProjectile(template with { Direction = (Math.Cos(baseAngle + offset), Math.Sin(baseAngle + offset)) });
        }
    }

    // The flight from `from` at `start`: the first monster in its way not already struck; its strike is scheduled for
    // when the projectile gets there, then the pierce or chain goes on from that point.
    private void FlyProjectile(ProjectilePoe2 p, double start, HashSet<int> struck, int pierce, int chains, (double X, double Y)? at = null,
        (double X, double Y)? direction = null, double? range = null)
    {
        var from = at ?? p.From;
        var dir = direction ?? p.Direction;
        double length = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y);
        if (length == 0) return;
        double ux = dir.X / length, uy = dir.Y / length, reach = range ?? p.Range;
        for (double along = 0; along <= reach; along += FlightStep)
        {
            double t = start + along / p.Speed, bx = from.X + ux * along, by = from.Y + uy * along;
            for (int i = 0; i < _monsters.Count; i++)
            {
                if (!MonsterAlive(i) || struck.Contains(i)) continue;
                var m = MonsterPosition(i, t);
                if ((m.X - bx) * (m.X - bx) + (m.Y - by) * (m.Y - by) > p.Width * p.Width) continue;
                struck.Add(i);
                Provoke(i);
                var point = (bx, by);
                double left = reach - along;
                Schedule(t, now =>
                {
                    var sent = new List<byte[]>();
                    sent.AddRange(HitMonster(p.Cast, i, Roll(p.Damage), now));
                    if (p.OnHit is not null) sent.AddRange(p.OnHit(i, now));
                    if (p.PierceAll || pierce > 0) FlyProjectile(p, now, struck, pierce - 1, chains, point, (ux, uy), left);
                    else if (chains > 0 && NearestOther(point, p.ChainRange, struck, now) is int next)
                    {
                        var to = MonsterPosition(next, now);
                        FlyProjectile(p, now, struck, 0, chains - 1, point, (to.X - point.Item1, to.Y - point.Item2), p.ChainRange + p.Width);
                    }
                    else if (p.OnEnd is not null) sent.AddRange(p.OnEnd(point, now));
                    return sent;
                });
                return;
            }
        }
        if (p.OnEnd is { } end)
            Schedule(start + reach / p.Speed, now => end((from.X + ux * reach, from.Y + uy * reach), now));
    }

    private int? NearestOther((double X, double Y) from, double range, HashSet<int> struck, double now)
    {
        int? best = null;
        double bestD = double.MaxValue;
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (!MonsterAlive(i) || struck.Contains(i)) continue;
            double d = Dist(MonsterPosition(i, now), from);
            if (d <= range && d < bestD) (best, bestD) = (i, d);
        }
        return best;
    }

    // ---- Buffs and debuffs -------------------------------------------------------------------------------------------

    // A buff on an object: its instance (what 0x1ec removes), its definition row, when it ends, its stacks, and whether
    // the client was told (0x1eb sent): only then does a removal or a refresh send 0x1ec.
    private sealed class BuffState
    {
        public ushort Instance;
        public int Row;
        public double Ends;
        public int Stacks = 1;
        public bool Sent;
    }

    private readonly Dictionary<(uint Object, int Row), BuffState> _buffs = [];
    private ushort _nextBuffInstance = 1;

    /// <summary>The buff messages that were not sent because the client's implementation object for the row would read
    /// more of 0x1eb's trailing list than the server has for it (tests, logs).</summary>
    public int BuffsWithheld { get; private set; }

    /// <summary>
    /// Puts the buff (BuffDefinitions Id, data/poe2/buffs.json) on an object (the player, a monster: <c>MonsterId(i)</c>,
    /// a minion) for <paramref name="seconds"/> (infinity: until removed), from <paramref name="skillId"/>'s use. A buff
    /// already there is refreshed (its time and stacks; one message removing and adding it again). The server keeps it
    /// (<see cref="HasBuff"/>) and ends it on time (0x1ec). <paramref name="values"/>: the row's u32 values (its
    /// <see cref="Poe2Buffs.Buff.Values"/> many, e.g. chilled's slow); missing ones are sent as 0.
    /// <paramref name="data"/>: the trailing list for the row's implementation object (Contagion's). Nothing is sent
    /// (the buff is still kept) without the row in <see cref="Buffs"/> (the client would misread an unknown row's
    /// fields), or when the row's implementation reads more of the list than <paramref name="data"/> holds
    /// (<see cref="Poe2Buffs.Buff.Sendable"/>: the client dies on it, the Contagion crash).
    /// </summary>
    internal IEnumerable<byte[]> ApplyBuff(uint objectId, string buffId, double seconds, double now, uint skillId = 0,
        int stacks = 1, IReadOnlyList<int>? values = null, uint sourceId = 0, IReadOnlyList<uint>? data = null)
    {
        var def = Buffs.Find(buffId);
        int row = def?.Row ?? -1 - (buffId.GetHashCode() & 0x7fff);
        var sent = new List<byte[]>();
        if (_buffs.TryGetValue((objectId, row), out var old))
        {
            if (old.Sent) sent.Add(InstanceBuffsPoe2.RemoveBuff(objectId, old.Instance));
            _buffs.Remove((objectId, row));
        }
        var state = new BuffState { Instance = _nextBuffInstance++, Row = row, Ends = now + seconds, Stacks = stacks };
        if (_nextBuffInstance == 0) _nextBuffInstance = 1;
        _buffs[(objectId, row)] = state;
        if (def is not null && !def.Sendable(data?.Count ?? 0)) BuffsWithheld++;
        else if (def is not null)
        {
            int[] carried = [.. Enumerable.Range(0, def.Values).Select(k => values is not null && k < values.Count ? values[k] : 0)];
            sent.Add(InstanceBuffsPoe2.AddBuff(objectId, state.Instance, (ushort)def.Row, sourceId == 0 ? PlayerId : sourceId, 0,
                seconds: double.IsFinite(seconds) ? (float)seconds : null, stacks: stacks != 1 ? (ushort)stacks : null,
                skillId: skillId != 0 ? skillId : null, values: carried, extra: def.Extra ? (ushort)0 : null, data: data));
            state.Sent = true;
        }
        measure?.Emit("buff", now, sourceId == 0 ? null : sourceId, objectId, new { buffId, instance = state.Instance, old_instance = old?.Instance,
            stacks, ends = double.IsFinite(state.Ends) ? (double?)state.Ends : null, values = values?.ToArray() }, skillId == 0 ? null : skillId);
        // The end: at the buff's own time (a pause moves it on, ShiftSkillEngine), unless refreshed or removed since.
        IEnumerable<byte[]> Expire(double t)
        {
            if (!_buffs.TryGetValue((objectId, row), out var s) || !ReferenceEquals(s, state)) return [];
            if (t < s.Ends) { Schedule(s.Ends, Expire); return []; }
            return RemoveBuffNow(objectId, row);
        }
        if (double.IsFinite(seconds)) Schedule(now + seconds, Expire);
        return sent;
    }

    /// <summary>Takes the buff off the object (0x1ec when its 0x1eb was sent); nothing when it is not there.</summary>
    internal IEnumerable<byte[]> RemoveBuff(uint objectId, string buffId)
    {
        int row = Buffs.Find(buffId)?.Row ?? -1 - (buffId.GetHashCode() & 0x7fff);
        return RemoveBuffNow(objectId, row);
    }

    private IEnumerable<byte[]> RemoveBuffNow(uint objectId, int row)
    {
        if (!_buffs.Remove((objectId, row), out var s)) return [];
        measure?.Emit("buff_end", observationTime, null, objectId, new { row, instance = s.Instance });
        return s.Sent ? [InstanceBuffsPoe2.RemoveBuff(objectId, s.Instance)] : [];
    }

    /// <summary>The object leaves the world (0x2fa): its buffs are dropped without a message (the client has dropped
    /// them with the object, and a removal for it would name an object it no longer has).</summary>
    private void ForgetBuffs(uint objectId)
    {
        foreach (var key in _buffs.Keys.Where(k => k.Object == objectId).ToList()) _buffs.Remove(key);
    }

    /// <summary>S→C 0x2fa for an object the session made, its buffs forgotten (<see cref="ForgetBuffs"/>).</summary>
    private byte[] RemoveWorldObject(uint objectId)
    {
        ForgetBuffs(objectId);
        return InstanceProtocolPoe2.RemoveObject(objectId);
    }

    /// <summary>The 0x1eb messages the server sent and has not removed yet, by object (tests: the add / remove
    /// bookkeeping).</summary>
    public IReadOnlyList<(uint Object, ushort Instance)> BuffInstancesShown
    {
        get { lock (_lock) return [.. _buffs.Where(b => b.Value.Sent).Select(b => (b.Key.Object, b.Value.Instance))]; }
    }

    /// <summary>Whether the object has the buff (the server's record) at <paramref name="now"/>.</summary>
    internal bool HasBuff(uint objectId, string buffId, double now)
    {
        int row = Buffs.Find(buffId)?.Row ?? -1 - (buffId.GetHashCode() & 0x7fff);
        return _buffs.TryGetValue((objectId, row), out var s) && s.Ends > now;
    }

    /// <summary>The buffs the server keeps on an object (definition Ids it knows, else the row as a number).</summary>
    public IReadOnlyList<string> BuffsOn(uint objectId)
    {
        lock (_lock)
            return [.. _buffs.Where(b => b.Key.Object == objectId).Select(b => Buffs.FindRow(b.Key.Row)?.Id ?? b.Key.Row.ToString())];
    }

    // ---- Damage over time --------------------------------------------------------------------------------------------

    /// <summary>The tick of damage over time (seconds; ours: PoE shows it continuously).</summary>
    public const double DotTickSeconds = 0.25;

    /// <summary>Damage over time on the i-th monster: <paramref name="perSecond"/> for <paramref name="seconds"/>, a
    /// 0x1cf every <see cref="DotTickSeconds"/> (whole points, the remainder carried), stopping at its death.</summary>
    internal void DamageOverTime(int monster, double perSecond, double seconds, double now)
    {
        using var dot = measure?.Enter(measure.Emit("dot_apply", now, null, MonsterId(monster), new { perSecond, seconds }));
        double carried = 0, end = now + seconds;
        void Next(double from)
        {
            double at = Math.Min(end, from + DotTickSeconds);
            Schedule(at, t =>
            {
                if (!MonsterAlive(monster)) return [];
                carried += perSecond * (at - from);
                int whole = (int)carried;
                carried -= whole;
                if (at < end) Next(at);
                measure?.Emit("dot_tick", t, null, MonsterId(monster), new { whole, carried, end = at == end });
                return whole > 0 ? DamageMonsterQuietly(monster, whole, t) : [];
            });
        }
        if (perSecond > 0 && seconds > 0) Next(now);
    }

    // ---- Objects -----------------------------------------------------------------------------------------------------

    /// <summary>A new entity id for an object the server makes (a ground effect, a totem, a projectile object): from the
    /// same counter as the dropped items and minions.</summary>
    internal uint NewObjectId() => _nextItemId++;

    /// <summary>Creates an object of <paramref name="typePath"/> (its metadata path) with its creation blob, and removes it
    /// (0x2fa) after <paramref name="seconds"/> when that is finite. Returns its id and the create message (0x2f7).</summary>
    internal (uint Id, byte[] Create) SpawnObject(string typePath, byte[] blob, double now, double seconds = double.PositiveInfinity)
    {
        uint id = NewObjectId();
        if (double.IsFinite(seconds)) _removals.Add((now + seconds, id));
        return (id, InstanceProtocolPoe2.CreateObject(id, InstanceEntities.ObjectTypeHash(typePath), blob));
    }
}
