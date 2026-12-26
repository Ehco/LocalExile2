using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The minion skills beyond Unearth (PORTING-POE2.md, wave 64; <see cref="Poe2SkillKinds"/>): Raise Zombie raises a
/// zombie from a corpse; the Skeletal gems and Summon Infernal Hound are persistent (InstanceSessionPoe2.Buffs.cs holds
/// the Spirit they reserve): their minions stay, come back after minion_base_resummon_time_ms when they die, and a use of
/// the skill commands them at the monster nearest the aim; Raging Spirits summons short-lived spirits when the player
/// casts a fire spell; the offerings impale a skeleton for a buff; Detonate Dead explodes a corpse. A minion's level is
/// its gem's (MinionGemLevelScaling), its life, damage and attack its variety's, as Unearth's, with its own skill's
/// supports. The minion fights with the monster combat of InstanceSessionPoe2.Minions.cs (a ranged one from its
/// MaximumAttackDistance).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Makes a minion variety's monster at a level (the Gateway: Poe2Monsters.InArea over
    /// data/poe2/monster-varieties.json); without it the wave 64 minion skills summon nothing.</summary>
    public Func<string, byte, Poe2Monster?>? MinionOf { get; init; }

    /// <summary>How far from the aimed cell a corpse is taken by Raise Zombie and Detonate Dead, an offering's skeleton,
    /// and a command's monster (cells; ours).</summary>
    public const double CorpsePickCells = 15, CommandPickCells = 25;

    /// <summary>When a raise, offering or command takes effect after the use (seconds; ours, about the casts' contact).</summary>
    public const double SkillCastDelay = 0.4;

    /// <summary>How long a commanded minion keeps to its monster (seconds; ours).</summary>
    public const double CommandSeconds = 4;

    /// <summary>A minion skill's limit when its gem gives none (the Skeletal gems: one minion per gem unless
    /// skill_desired_initial_amount says more).</summary>
    public const int PersistentMinionLimit = 1;

    private readonly Dictionary<(string Variety, int Level), (ushort Row, Poe2Monster? Type)> _skillTypes = [];

    // A gem skill's gem, level, combat values (supports applied) and kind; null for any other skill.
    private (Poe2Gems.Gem Gem, int Level, Poe2Gems.Combat Combat, Poe2SkillKinds.Info Info)? SkillKind(uint skillId)
    {
        uint slot = skillId - InstanceGemsPoe2.FirstGemSkillId;
        if (skillId < InstanceGemsPoe2.FirstGemSkillId || slot >= InstanceGemsPoe2.SkillSlotCount
            || !_gems.TryGetValue((byte)slot, out var g) || Poe2SkillKinds.Of(g.Gem.Effect.Id) is not { } info) return null;
        return (g.Gem, g.Level, GemCombat(skillId) ?? new Poe2Gems.Combat(0, 0, []), info);
    }

    // The minion level of a gem's level (gems.json "minionLevel"), the player's without one.
    private int MinionLevelOf(Poe2Gems.Combat combat) => combat.MinionLevel is > 0 and <= 100 ? combat.MinionLevel : Math.Clamp(_level, 1, 100);

    private static string? SummonedVariety(Poe2Gems.Gem gem) => Poe2SkillKinds.Of(gem.Effect.Id) is { } info
        ? info.TotemTemplate ?? info.Variety : gem.Effect.Minion ? Poe2Monsters.UnearthMinion : null;

    private Poe2Monster? MakeSkillMinion(string variety, byte level) =>
        variety != Poe2Monsters.UnearthMinion ? MinionOf?.Invoke(variety, level)
        : _minionType?.Level == level ? _minionType : _minionAt?.Invoke(level);

    // Register levels a cut or upgrade can reach too: late registration is not known to work (wave 51).
    private IEnumerable<(string Variety, int Level)> SkillMinionLevels()
    {
        foreach (var (gem, level) in _gems.Values)
            if (SummonedVariety(gem) is { } variety)
                yield return (variety, MinionLevelOf(gem.At(level)?.Combat ?? new Poe2Gems.Combat(0, 0, [])));

        if (_gemTable.UncutGems.Count == 0) yield break;
        foreach (var gem in _gemTable.Gems)
        {
            if (gem.Kind is not (Poe2Gems.SkillKind or Poe2Gems.SpiritKind)
                || SummonedVariety(gem) is not { } variety) continue;
            foreach (var uncut in _gemTable.UncutGems)
                if ((uncut.Kind == gem.Kind || uncut.Kind == Poe2Gems.SkillKind)
                    && gem.At(Math.Max(1, uncut.Tier))?.Combat is { } combat)
                    yield return (variety, MinionLevelOf(combat));
        }
    }

    // One sample gives the variety's row. Build the other levels only if a gem actually needs them.
    private IEnumerable<(ushort Row, byte Level)> SkillMinionTypes()
    {
        if (MinionOf is null && _minionAt is null && _minionType is null) yield break;
        var rows = new Dictionary<string, ushort>();
        foreach (var (variety, level) in SkillMinionLevels().Distinct())
        {
            Poe2Monster? sample = null;
            if (!rows.TryGetValue(variety, out var row))
            {
                sample = MakeSkillMinion(variety, (byte)level);
                if (sample is null || sample.VarietyId != variety || sample.Level != level) continue;
                rows[variety] = row = sample.Row;
            }
            _skillTypes[(variety, level)] = (row, sample);
            yield return (row, (byte)level);
        }
    }

    private Poe2Monster? SkillMinionType(string variety, Poe2Gems.Combat combat)
    {
        int level = MinionLevelOf(combat);
        if (!_skillTypes.TryGetValue((variety, level), out var entry)) return null;
        if (entry.Type is not null) return entry.Type;
        var type = MakeSkillMinion(variety, (byte)level);
        if (type is null || type.Row != entry.Row || type.VarietyId != variety || type.Level != level)
        {
            _skillTypes.Remove((variety, level));  // unavailable this area; never substitute another level
            return null;
        }
        _skillTypes[(variety, level)] = (entry.Row, type);
        return type;
    }

    /// <summary>The player's live minions of a skill (its id).</summary>
    public IReadOnlyList<uint> MinionsOf(uint skillId) { lock (_lock) return [.. _minions.Where(m => m.SkillId == skillId).Select(m => m.Id)]; }

    /// <summary>A live minion's variety, or null.</summary>
    public string? MinionVariety(uint id) { lock (_lock) return FindMinion(id)?.Monster.VarietyId; }

    // A use of a wave 64 skill (C→S 0x1a5): handled here, or null for the other skills (which also note the use: its
    // elements for the curses, Raging Spirits' trigger, a warcry's empowered attacks).
    private IReadOnlyList<byte[]>? HandleSkillKinds(ReadOnlySpan<byte> message, double now)
    {
        if (InstanceSkillsPoe2.ReadUseSkill(message, out _) is not { } use || _playerLife <= 0) return null;
        if (_player.Skills?.Any(s => s.Id == use.SkillId) != true) return null;
        if (SkillKind(use.SkillId) is not { } kind)
        {
            var noted = NoteSkillUse(use.SkillId, now).ToList();
            return noted.Count == 0 ? null : MergeAnswer(noted, message, now);
        }
        var (x, y) = Walk.Cell(now);
        (int X, int Y) aim = use.TargetId is uint target && TargetCell(target, now) is { } cell ? (cell.X - x, cell.Y - y) : (use.X, use.Y);
        var echo = InstanceSkillsPoe2.ActionStarted(PlayerId, x, y, x + aim.X, y + aim.Y, use.SkillId, use.Flags, use.TargetId);
        var at = (x + aim.X, y + aim.Y);
        switch (kind.Info.Kind)
        {
            case Poe2SkillKinds.Kind.Totem:
                return PlaceTotem(use.SkillId, kind.Gem, kind.Level, kind.Combat, kind.Info, at, echo, now);
            case Poe2SkillKinds.Kind.Reload:
                return EmergencyReload(use.SkillId, kind.Gem, kind.Level, echo, now);
            case Poe2SkillKinds.Kind.PersistentMinion:
                // Persistent: no cost; a use commands the skill's minions (PoE2's "on Command").
                CancelAttack(now);
                Command(use.SkillId, at, now);
                return [echo];
            case Poe2SkillKinds.Kind.Persistent or Poe2SkillKinds.Kind.RagingSpirits:
                CancelAttack(now);
                return [echo, .. TogglePersistent((byte)(use.SkillId - InstanceGemsPoe2.FirstGemSkillId), now)];
        }
        // The cast skills: a corpse or a skeleton first, then the mana (none spent when there is nothing to use).
        CancelAttack(now);
        IReadOnlyList<byte[]> effect;
        switch (kind.Info.Kind)
        {
            case Poe2SkillKinds.Kind.CorpseMinion:
                if (PickCorpse(use.TargetId, at, now) is not { } corpse) return [echo];
                if (!PayNativeUse(use.SkillId, now, out var spentRaise)) return [];
                _skillRaises.Add(new(now + SkillCastDelay, corpse, use.SkillId));
                effect = spentRaise;
                break;
            case Poe2SkillKinds.Kind.DetonateDead:
                if (PickCorpse(use.TargetId, at, now) is not { } dead) return [echo];
                if (!PayNativeUse(use.SkillId, now, out var spentDetonate)) return [];
                _detonations.Add(new(now + Math.Max(SkillCastDelay, kind.Combat.Stat("explosion_delay_ms", 400) / 1000.0), dead, use.SkillId));
                effect = spentDetonate;
                break;
            case Poe2SkillKinds.Kind.Offering:
                if (PickSkeleton(at, now) is not { } skeleton) return [echo];
                if (!PayNativeUse(use.SkillId, now, out var spentOffering)) return [];
                effect = [.. spentOffering, .. Offer(use.SkillId, kind.Gem.Effect.Id, kind.Info, kind.Combat, skeleton, now)];
                break;
            case Poe2SkillKinds.Kind.Curse or Poe2SkillKinds.Kind.Mark:
                if (!PayNativeUse(use.SkillId, now, out var spentCurse)) return [];
                effect = [.. spentCurse, .. Curse(kind.Gem.Effect.Id, kind.Info, kind.Combat, at, use.TargetId, now, _supports.Count > 0 ? GemModifiers(use.SkillId) : null)];
                break;
            case Poe2SkillKinds.Kind.Warcry:
                if (!PayNativeUse(use.SkillId, now, out var spentCry)) return [];
                effect = [.. spentCry, .. Warcry(use.SkillId, kind.Gem.Effect.Id, kind.Info, kind.Combat, now, _supports.Count > 0 ? GemModifiers(use.SkillId) : null)];
                break;
            default: return null;
        }
        return [echo, .. effect];
    }

    // The rest of a noted use's answer: the session's own handling of the message, after the noted messages.
    private IReadOnlyList<byte[]> MergeAnswer(List<byte[]> noted, ReadOnlySpan<byte> message, double now)
    {
        _noteDone = true;
        try { noted.AddRange(HandleLocked(message, now)); }
        finally { _noteDone = false; }
        return noted;
    }

    // Set while the session handles a use already noted (MergeAnswer), so that it is not noted twice.
    private bool _noteDone;

    // A target object's cell: a monster (dead or alive) or a minion's corpse; null for anything else.
    private (int X, int Y)? TargetCell(uint id, double now)
    {
        long i = (long)id - MonsterId(0);
        if (i >= 0 && i < _monsters.Count) return MonsterCell((int)i, now);
        foreach (var c in _minionCorpses) if (c.Id == id) return c.Cell;
        return FindMinion(id) is { } m ? MinionCell(m, now) : null;
    }

    // A corpse to use: the one clicked, else the nearest to the aimed cell within CorpsePickCells. Index ≥ 0 a monster's,
    // −1 a minion's (Id its object).
    private sealed record Corpse(int Index, uint Id, (int X, int Y) Cell, int Life);

    // KeywordPopups Corpse: a unique body cannot be destroyed or consumed.
    private bool UsableMonsterCorpse(int i) => _monsterLife[i] <= 0 && !_usedCorpses.Contains(i)
        && _monsters[i].Object.Rarity != MonsterRarity.Unique && _monsters[i].Rolled?.Rarity != MonsterRarity.Unique;

    private IEnumerable<Corpse> AvailableCorpses(double now) =>
        Enumerable.Range(0, _monsters.Count).Where(UsableMonsterCorpse)
            .Select(i => new Corpse(i, MonsterId(i), MonsterCell(i, now), (int)_monsters[i].Object.Life))
            .Concat(_minionCorpses.Select(c => new Corpse(-1, c.Id, c.Cell, 0)));

    private Corpse? PickCorpse(uint? target, (int X, int Y) at, double now)
    {
        var all = AvailableCorpses(now).ToList();
        if (target is uint id && all.Find(c => c.Id == id) is { } clicked) return clicked;
        return all.Where(c => Distance(c.Cell, at) <= CorpsePickCells).OrderBy(c => Distance(c.Cell, at)).FirstOrDefault();
    }

    // Takes a corpse away (used by a raise or an explosion): the object goes.
    private byte[] UseCorpse(Corpse c)
    {
        if (c.Index >= 0) { _usedCorpses.Add(c.Index); _removedCorpses.Add(c.Index); }
        else _minionCorpses.RemoveAll(m => m.Id == c.Id);
        return RemoveWorldObject(c.Id);
    }

    private sealed record SkillRaise(double At, Corpse Corpse, uint SkillId);
    private sealed record Detonation(double At, Corpse Corpse, uint SkillId);
    private readonly List<SkillRaise> _skillRaises = [];
    private readonly List<Detonation> _detonations = [];

    // The raises and explosions due by now.
    private IEnumerable<byte[]> CorpseSkillsTick(double now)
    {
        for (int r = 0; r < _skillRaises.Count; r++)
        {
            var raise = _skillRaises[r];
            if (now < raise.At) continue;
            _skillRaises.RemoveAt(r--);
            if (SkillKind(raise.SkillId) is not { Info.Variety: { } variety } kind || SkillMinionType(variety, kind.Combat) is not { } type) continue;
            if (raise.Corpse.Index >= 0 ? _usedCorpses.Contains(raise.Corpse.Index) : !_minionCorpses.Any(c => c.Id == raise.Corpse.Id)) continue;
            yield return UseCorpse(raise.Corpse);
            double seconds = kind.Combat.DurationMs > 0 ? kind.Combat.DurationMs / 1000.0 : MinionSeconds;
            foreach (var m in SpawnMinion(type, raise.Corpse.Cell, seconds, raise.SkillId,
                         kind.Combat.MinionLimit > 0 ? kind.Combat.MinionLimit : MinionLimit, now, z => z.Elements = kind.Info.Elements)) yield return m;
        }
        for (int d = 0; d < _detonations.Count; d++)
        {
            var det = _detonations[d];
            if (now < det.At) continue;
            _detonations.RemoveAt(d--);
            if (SkillKind(det.SkillId) is not { } kind) continue;
            if (det.Corpse.Index >= 0 ? _usedCorpses.Contains(det.Corpse.Index) : !_minionCorpses.Any(c => c.Id == det.Corpse.Id)) continue;
            yield return UseCorpse(det.Corpse);
            // Detonate Dead: the level's fire damage plus corpse_explosion_monster_life_permillage_physical of the corpse's
            // maximum life (5 %), on the monsters in its radius.
            int extra = det.Corpse.Life * kind.Combat.Stat("corpse_explosion_monster_life_permillage_physical") / 1000;
            double radius = AreaCells(kind.Combat.Stat("active_skill_base_area_of_effect_radius", 26)) + AreaSlack;
            var elements = kind.Info.Elements | (extra > 0 ? Poe2SkillKinds.Element.Physical : 0);
            for (int i = 0; i < _monsters.Count; i++)
            {
                if (_monsterLife[i] <= 0 || Distance(MonsterCell(i, now), det.Corpse.Cell) > radius) continue;
                Provoke(i);
                int damage = _random.Next(kind.Combat.BaseMinimum, Math.Max(kind.Combat.BaseMinimum, kind.Combat.BaseMaximum) + 1) + extra;
                foreach (var m in HitWith(elements, null, () => DamageMonster(i, Math.Max(1, damage), now))) yield return m;
            }
        }
    }

    // A command: the skill's minions go for the monster nearest the aimed cell (the nearest within CommandPickCells) for
    // CommandSeconds, deciding at once.
    private void Command(uint skillId, (int X, int Y) at, double now)
    {
        int best = -1;
        double bestD = CommandPickCells;
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (_monsterLife[i] <= 0) continue;
            double d = Distance(MonsterCell(i, now), at);
            if (d <= bestD) (best, bestD) = (i, d);
        }
        if (best < 0) return;
        foreach (var m in _minions.Where(m => m.SkillId == skillId))
            (m.Focus, m.FocusUntil, m.NextDecision) = (best, now + CommandSeconds, now);
    }

    // The persistent minions to summon (again): one entry per minion, due at At.
    private readonly List<(uint SkillId, double At)> _resummons = [];

    // A minion died (its time, the monsters, an offering): a persistent one of a skill still active comes back after the
    // skill's minion_base_resummon_time_ms (12 s for the skeletons).
    private void MinionDied(Minion m, double now)
    {
        if (!m.Persistent || !_activePersistent.Values.Any(a => a.SkillId == m.SkillId)) return;
        if (m.Life <= 0 && _playerLife > 0 && GemModifiers(m.SkillId).DeathRecoup is > 0 and var recover)
            StartRecoup(0, _maximumMana * (recover / 100d), now);
        double delay = SkillKind(m.SkillId)?.Combat.Stat("minion_base_resummon_time_ms", (int)(DefaultResummonSeconds * 1000)) / 1000.0
            ?? DefaultResummonSeconds;
        _resummons.Add((m.SkillId, now + delay));
    }

    /// <summary>A persistent minion's resummon time when its gem gives none (seconds; the skeletons' 12).</summary>
    public const double DefaultResummonSeconds = 12;

    /// <summary>How many minions a persistent minion skill keeps out: skill_desired_amount_override, else
    /// skill_desired_initial_amount (Skeletal Warrior 2), else 1.</summary>
    public static int MinionCount(Poe2Gems.Combat combat) =>
        Math.Max(1, combat.Stat("skill_desired_amount_override", combat.Stat("skill_desired_initial_amount", PersistentMinionLimit)));

    // The resummons due by now (the player alive): each minion beside the player.
    private IEnumerable<byte[]> ResummonTick(double now)
    {
        if (_playerLife <= 0) yield break;
        for (int r = 0; r < _resummons.Count; r++)
        {
            var (skillId, at) = _resummons[r];
            if (now < at) continue;
            _resummons.RemoveAt(r--);
            if (SkillKind(skillId) is not { Info.Variety: { } variety } kind || SkillMinionType(variety, kind.Combat) is not { } type) continue;
            if (!_activePersistent.Values.Any(a => a.SkillId == skillId)) continue;
            int count = MinionCount(kind.Combat);
            if (_minions.Count(m => m.SkillId == skillId) >= count) continue;
            int before = _minions.Count;
            foreach (var m in SpawnMinion(type, BesidePlayer(now), double.PositiveInfinity, skillId, count, now,
                         p => (p.Persistent, p.Elements) = (true, kind.Info.Elements))) yield return m;
            if (_minions.Count > before) RevivedMinion(now);
        }
    }

    // A free cell 2 to 3 cells from the player (walkable when the walk map is known), the player's own without one.
    private (int X, int Y) BesidePlayer(double now)
    {
        var p = Walk.Cell(now);
        for (int k = 0; k < 8; k++)
        {
            double a = _random.NextDouble() * Math.PI * 2, r = 2 + _random.NextDouble();
            var c = ((int)Math.Round(p.X + Math.Cos(a) * r), (int)Math.Round(p.Y + Math.Sin(a) * r));
            if (_walkable is not { } walkable || walkable(c.Item1, c.Item2)) return c;
        }
        return p;
    }

    // A minion's hit on a monster: its elements, its supports' and offering's damage and the monster's curses
    // (InstanceSessionPoe2.Curses.cs).
    private IEnumerable<byte[]> MinionDamagesMonster(Minion m, int i, int damage, double now) =>
        HitWith(m.Elements, m, () => DamageMonster(i, Math.Max(1, (int)Math.Round(damage * MinionDamageMore(m, now), MidpointRounding.AwayFromZero)), now));

    // Runs a hit with its source (a minion, or the player when null) and elements known to DamageMonster's adjustment,
    // eagerly (DamageMonster is an iterator).
    private List<byte[]> HitWith(Poe2SkillKinds.Element elements, Minion? by, Func<IEnumerable<byte[]>> hit)
    {
        var (oldElements, oldBy, oldSet) = (_hitElements, _hitBy, _hitSourceSet);
        (_hitElements, _hitBy, _hitSourceSet) = (elements, by, true);
        try { return hit().ToList(); }
        finally { (_hitElements, _hitBy, _hitSourceSet) = (oldElements, oldBy, oldSet); }
    }

    private Poe2SkillKinds.Element _hitElements = Poe2SkillKinds.Element.Physical;
    private Minion? _hitBy;
    private bool _hitSourceSet;

    // A Skeletal Cleric: it heals the most hurt minion (its "attack", add_buff_to_target, as a heal of its damage roll ×
    // ClericHealFactor; ours) within reach, else follows the player.
    private IEnumerable<byte[]> DecideHealer(Minion m, Poe2Monsters.Attack attack, (int X, int Y) at, (int X, int Y) player, double now)
    {
        var hurt = _minions.Where(o => o != m && o.Device is null && o.Life < o.MaximumLife && !o.Untargetable).OrderBy(o => (double)o.Life / o.MaximumLife).FirstOrDefault();
        if (hurt is not null)
        {
            var c = MinionCell(hurt, now);
            if (Distance(at, c) <= Math.Min(attack.Reach, MinionRangedReach))
            {
                if (m.Walk.Stop(now) is { } stop) yield return SendWalk(m.Id, m.Walk, stop, now);
                // The animation clock: the heal's clip (its variety's attack key, chosen by the action's own sequence) lands
                // at its contact, else half-way as before.
                ushort sequence = NextActionSequence(m.Id);
                double contact = attack.AttackMs / 1000.0 * ContactPoint, seconds = attack.AttackMs / 1000.0;
                if (m.Monster.Variety is { } mv && ClockedAction(m.Monster, AnimationKeyOf(m.Monster, mv.AttackEffect), at, c,
                        attack.AttackMs, melee: false, sequence) is { } clocked)
                    (contact, seconds) = (clocked.Contact, clocked.Duration);
                (m.Hit, m.HitTarget, m.Target, m.FreeAt) = (now + contact, -1, -1, now + seconds);
                m.Focus = -1;
                _healTargets[m.Id] = hurt.Id;
                yield return InstanceSkillsPoe2.ActionStarted(m.Id, at.X, at.Y, c.X, c.Y, ActorSkillsPoe2.FirstSkillId, MonsterActionFlags,
                    hurt.Id, sequence);
                yield break;
            }
            foreach (var msg in WalkMinion(m, at, c, MinionRangedReach / 2.0, now)) yield return msg;
            yield break;
        }
        double fromPlayer = Distance(at, player);
        if (fromPlayer > MinionLeash) m.Following = true;
        if (!m.Following || fromPlayer <= MinionFollow)
        {
            m.Following = false;
            if (m.Walk.Walking && m.Walk.Stop(now) is { } stop) yield return SendWalk(m.Id, m.Walk, stop, now);
            yield break;
        }
        foreach (var msg in WalkMinion(m, at, player, MinionFollow - 1, now)) yield return msg;
    }

    /// <summary>A Skeletal Cleric's heal per cast: this many times its damage roll (ours: HealSkeletonClericMinion's
    /// stats are not read).</summary>
    public const int ClericHealFactor = 2;

    private readonly Dictionary<uint, uint> _healTargets = [];

    private IEnumerable<byte[]> MinionHeal(Minion m, Poe2Monsters.Attack attack)
    {
        if (!_healTargets.Remove(m.Id, out uint id) || FindMinion(id) is not { } hurt) yield break;
        hurt.Life = Math.Min(hurt.MaximumLife, hurt.Life + ClericHealFactor * _random.Next(attack.MinimumDamage, attack.MaximumDamage + 1));
        yield return InstanceCombatPoe2.LifeUpdate(hurt.Id, hurt.Life);
    }

    // The Infernal Hound burns the monsters near it: infernal_familiar_minion_burns_for_%_max_life (20) of its maximum
    // life per second, within infernal_familiar_minion_burn_radius (25 units), in HoundBurnSeconds ticks; its supports'
    // damage counts for the burn too ("Minions from Supported Skills deal X% more Damage", of any kind).
    private IEnumerable<byte[]> HoundTick(double now)
    {
        if (now < _nextHoundBurn) yield break;
        _nextHoundBurn = now + HoundBurnSeconds;
        foreach (var hound in _minions.ToList())
        {
            if (SkillKind(hound.SkillId) is not { Gem.Effect.Id: "SummonInfernalHoundPlayer" } kind) continue;
            double radius = AreaCells(kind.Combat.Stat("infernal_familiar_minion_burn_radius", 25)) + AreaSlack;
            int damage = (int)Math.Max(1, Math.Round(hound.MaximumLife * kind.Combat.Stat("infernal_familiar_minion_burns_for_%_max_life", 20) / 100.0
                * HoundBurnSeconds * hound.DamageMore));
            var at = MinionCell(hound, now);
            for (int i = 0; i < _monsters.Count; i++)
            {
                if (_monsterLife[i] <= 0 || Distance(MonsterCell(i, now), at) > radius) continue;
                foreach (var m in HitWith(Poe2SkillKinds.Element.Fire, hound, () => DamageMonster(i, damage, now))) yield return m;
            }
        }
    }

    public const double HoundBurnSeconds = 0.5;
    private double _nextHoundBurn;

    // Raging Spirits (persistent): a fire spell the player uses summons up to skill_raging_spirits_max_per_action (2)
    // spirits beside the player, for base_skill_effect_duration (5 s), at most base_number_of_raging_spirits_allowed (10);
    // the monsters do not engage them.
    private IEnumerable<byte[]> SummonRagingSpirits(double now)
    {
        var active = _activePersistent.Values.FirstOrDefault(a => a.Info.Kind == Poe2SkillKinds.Kind.RagingSpirits);
        if (active is null || SkillKind(active.SkillId) is not { } kind || SkillMinionType(Poe2SkillKinds.RagingSpirit, kind.Combat) is not { } type) yield break;
        int count = Math.Max(1, kind.Combat.Stat("skill_raging_spirits_max_per_action", 2));
        double seconds = kind.Combat.DurationMs > 0 ? kind.Combat.DurationMs / 1000.0 : 5;
        int limit = kind.Combat.MinionLimit > 0 ? kind.Combat.MinionLimit : 10;
        for (int k = 0; k < count; k++)
        {
            foreach (var m in SpawnMinion(type, BesidePlayer(now), seconds, active.SkillId, limit, now,
                         s => (s.Untargetable, s.Elements, s.FreeAt) = (true, Poe2SkillKinds.Element.Fire, now))) yield return m;
        }
    }

    // An offering: the skeleton nearest the aim (within CorpsePickCells) is impaled (it dies and, persistent, comes back
    // later); its buff lasts base_skill_effect_duration. Bone Offering: the minions take bone_offering_damage_taken_+%_final
    // (−15 %); Pain Offering: the minions within its radius deal pain_offering_damage_+% (+20 %) more and act
    // pain_offering_attack_and_cast_speed_+% (+20 %) faster; Soul Offering: the player's spells deal
    // power_offering_buff_spell_damage_+% (+20 %) more (PlayerSpellDamageMore, for the spells' code). A new offering of a
    // kind replaces the last (base_number_of_*_offerings_allowed 1). The bone spike itself is not created.
    private sealed record Offering(string EffectId, string? Buff, (int X, int Y) Centre, double Radius, double Until,
        double TakenMore, double DamageMore, double SpeedMore, double SpellMore);

    private readonly List<Offering> _offerings = [];

    private Minion? PickSkeleton((int X, int Y) at, double now) =>
        _minions.Where(m => Poe2SkillKinds.IsSkeleton(m.Monster.VarietyId) && Distance(MinionCell(m, now), at) <= CorpsePickCells)
            .OrderBy(m => Distance(MinionCell(m, now), at)).FirstOrDefault()
        ?? _minions.Where(m => Poe2SkillKinds.IsSkeleton(m.Monster.VarietyId)).OrderBy(m => Distance(MinionCell(m, now), at)).FirstOrDefault();

    private IEnumerable<byte[]> Offer(uint skillId, string effectId, Poe2SkillKinds.Info info, Poe2Gems.Combat c, Minion skeleton, double now)
    {
        var centre = MinionCell(skeleton, now);
        int k = _minions.IndexOf(skeleton);
        foreach (var m in Unsummon(k, now)) yield return m;
        double seconds = c.Stat("base_skill_effect_duration", 6000) / 1000.0;
        _offerings.RemoveAll(o => o.EffectId == effectId);
        var offering = new Offering(effectId, info.Buff, centre,
            c.Stats.ContainsKey("active_skill_base_area_of_effect_radius") ? AreaCells(c.Stat("active_skill_base_area_of_effect_radius")) + AreaSlack : double.PositiveInfinity,
            now + seconds, 1 + c.Stat("bone_offering_damage_taken_+%_final") / 100.0, 1 + c.Stat("pain_offering_damage_+%") / 100.0,
            1 + c.Stat("pain_offering_attack_and_cast_speed_+%") / 100.0, 1 + c.Stat("power_offering_buff_spell_damage_+%") / 100.0);
        _offerings.Add(offering);
        // The buff shown: on the player for Soul Offering, on each minion in its area for the others.
        if (offering.SpellMore != 1) foreach (var m in ShowBuff(PlayerId, info.Buff, seconds, now)) yield return m;
        else
            foreach (var minion in _minions.Where(m => m.Device is null && Distance(MinionCell(m, now), centre) <= offering.Radius).ToList())
                foreach (var m in ShowBuff(minion.Id, info.Buff, seconds, now)) yield return m;
    }

    private IEnumerable<Offering> OfferingsOn(Minion m, double now) =>
        _offerings.Where(o => now < o.Until && (double.IsPositiveInfinity(o.Radius) || Distance(MinionCell(m, now), o.Centre) <= o.Radius));

    // Its skill's supports and the offerings on it, each once.
    private double MinionDamageMore(Minion m, double now) => OfferingsOn(m, now).Aggregate(m.DamageMore, (a, o) => a * o.DamageMore)
        * (_playerMana < _maximumMana ? 1 + _persistentBonuses.MinionWhileMissing / 100d : 1)
        * (m.Focus >= 0 && now < m.FocusUntil ? 1 + .1 * PuppetStacks(now) : 1);
    private double MinionSpeedMore(Minion m, double now) => OfferingsOn(m, now).Aggregate(1.0, (a, o) => a * o.SpeedMore)
        * (1 + .03 * PuppetStacks(now));
    private double MinionTakenMore(Minion m, double now) => OfferingsOn(m, now).Aggregate(m.DamageTakenMore, (a, o) => a * o.TakenMore);

    /// <summary>Soul Offering's more spell damage for the player's spells while it lasts (1 without it).</summary>
    public double PlayerSpellDamageMore(double now) { lock (_lock) return _offerings.Where(o => now < o.Until).Aggregate(1.0, (a, o) => a * o.SpellMore); }
}
