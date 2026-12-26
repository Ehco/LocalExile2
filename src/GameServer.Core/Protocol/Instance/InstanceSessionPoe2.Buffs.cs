using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Persistent skills, Spirit, buffs and warcries (PORTING-POE2.md, wave 64).
/// <list type="bullet">
/// <item>Spirit: the player's pool is its stats' base_spirit (key 0x3edf: the Spirit Draught's 30 from QuestStaticRewards,
/// gear) plus spirit (0x3ee1), plus <see cref="BonusSpirit"/>. A persistent skill (its level's GrantedEffectsPerLevel
/// Reservation: a herald 30, Skeletal Arsonist 90 per minion) is switched on while it fits, in skill slot order, once the
/// player is in the world and whenever a gem is socketed; a use of a persistent buff toggles it (the client's own switch
/// is not mapped). When gear takes Spirit away or a gem's level costs more, the skills are fitted again in slot order:
/// one that no longer fits goes off with its minions and comes on again once it does (the order is ours). The reserved
/// total goes to the client as spirit_reservation (0x3ef3) with the pool as spirit (0x3ee1): not verified live.</item>
/// <item>A persistent minion skill reserves Reservation × (its minions − first_X_minions_have_0_base_spirit_reservation):
/// Skeletal Warrior's two are free.</item>
/// <item>Herald of Ash: a kill whose overkill reaches herald_of_ash_overkill_threshold_% (20) of the monster's life
/// burns the monsters within its on-kill radius (12 units) for half the overkill over 3 s (1000 % of it per minute, the
/// level 1 value; the on-kill set's per-level stat is not in gems.json). The other heralds, Archmage, Blink and Ghost
/// Dance reserve and show their buff only (freeze, shock, the spell mana and the dodge are not on the server).</item>
/// <item>Warcries: the monsters within the cry's radius are taunted (they turn on the player); their power (normal 1,
/// magic 2, rare 5) empowers the next attacks, one per warcry_empowers_per_X_monster_power (10) up to the cap, at least
/// one: Infernal Cry adds infernal_cry_exerted_attack_all_damage_%_to_gain_as_fire_% (30 %) to their hits; Seismic Cry
/// hits the area with its secondary physical damage.</item>
/// <item>Buffs shown: through the skill engine's ApplyBuff / RemoveBuff (S→C 0x1eb / 0x1ec, sent when
/// data/poe2/buffs.json has the row; <see cref="BuffMessage"/> and <see cref="BuffRemovedMessage"/> replace them in
/// tests). The effects apply whether or not the buff is shown.</item>
/// </list>
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Client stat keys (Stats.datc64 row + 1, build 26744644): base_spirit, spirit (virtual) and spirit_reservation
    /// (virtual).</summary>
    public static uint BaseSpiritKey => Poe2Build.Is100 ? Poe2Build.Stat(0x3de9u) : 0x3edfu;
    public static uint SpiritKey => Poe2Build.Is100 ? Poe2Build.Stat(0x3debu) : 0x3ee1u;
    public static uint SpiritReservationKey => Poe2Build.Is100 ? Poe2Build.Stat(0x3dfdu) : 0x3ef3u;

    /// <summary>Spirit added to the player's pool (a test aid: Game_POE2_SPIRIT).</summary>
    public int BonusSpirit { get; set; }

    /// <summary>Replaces the buff message for an object (object id, BuffDefinitions Id, duration in ms, 0 = until
    /// removed), for tests; null (the default) sends K0's S→C 0x1eb through <see cref="ApplyBuff"/>.</summary>
    public Func<uint, string, int, byte[]?>? BuffMessage { get; set; }

    /// <summary>Replaces the message that takes a buff off an object (object id, BuffDefinitions Id); null: K0's 0x1ec.</summary>
    public Func<uint, string, byte[]?>? BuffRemovedMessage { get; set; }

    private IEnumerable<byte[]> ShowBuff(uint objectId, string? buff, double seconds, double now)
    {
        if (buff is null) return [];
        if (BuffMessage is { } make)
            return make(objectId, buff, double.IsPositiveInfinity(seconds) ? 0 : (int)Math.Round(seconds * 1000)) is { } m ? [m] : [];
        return ApplyBuff(objectId, buff, seconds, now);
    }

    private IEnumerable<byte[]> HideBuff(uint objectId, string? buff, double now)
    {
        if (buff is null) return [];
        if (BuffRemovedMessage is { } make) return make(objectId, buff) is { } m ? [m] : [];
        return RemoveBuff(objectId, buff);
    }

    /// <summary>The player's Spirit pool.</summary>
    public int SpiritMaximum
    {
        get
        {
            lock (_lock)
                return SpiritMaximumUnlocked();
        }
    }

    /// <summary>The Spirit the active persistent skills reserve.</summary>
    public int SpiritReserved { get { lock (_lock) return _activePersistent.Values.Sum(a => a.Reservation); } }

    /// <summary>The active persistent skills' ids.</summary>
    public IReadOnlyList<uint> ActivePersistent { get { lock (_lock) return [.. _activePersistent.Values.Select(a => a.SkillId)]; } }

    private sealed record Active(uint SkillId, Poe2SkillKinds.Info Info, int Reservation, Poe2Monster? Summon, int Count,
        SkillModifiers.Persistent Bonuses);

    private SkillModifiers.Persistent _persistentBonuses;

    // Rebuild on slot changes only. A disabled or unfunded slot cannot affect the next tick.
    private void RefreshPersistentBonuses()
    {
        int life = 0, mana = 0, accuracy = 0, flasks = 0, onKill = 0, mystic = 0, linger = 0, dire = 0, puppet = 0;
        int thorns = 0, mysticEffect = 0, minion = 0, freeze = 0, ignite = 0, shock = 0;
        int seraph = 0, declaration = 0, atmosphere = 0;
        foreach (var active in _activePersistent.Values)
        {
            var b = active.Bonuses;
            seraph += b.Seraph;
            declaration = Math.Max(declaration, b.DeclarationMs);
            atmosphere = Math.Max(atmosphere, b.AtmosphereMs);
            thorns += b.Thorns;
            mysticEffect += b.MysticEffect;
            minion += b.MinionWhileMissing;
            freeze += b.FreezeSelf;
            ignite += b.IgniteSelf;
            shock += b.ShockSelf;
            life += b.LifePerMinute;
            mana += b.ManaRate;
            accuracy += b.Accuracy;
            flasks += b.LifeFlasks;
            onKill += b.LifeOnKill;
            mystic = Math.Max(mystic, b.Mystic);
            linger = Math.Max(linger, b.Linger);
            dire += b.Dire;
            puppet += b.Puppeteer;
        }
        _persistentBonuses = new(life, mana, accuracy, flasks, onKill, mystic, linger, dire, puppet,
            thorns, mysticEffect, minion, freeze, ignite, shock, seraph, declaration, atmosphere);
        if (declaration == 0) _presence.Clear();
        if (atmosphere == 0) _atmosphereUntil = 0;
        if (mystic == 0) _mysticUntil = 0;
    }

    // A persistent summon cannot reserve Spirit without the exact monster the gem now calls for.
    private Active? PersistentSkill(uint skillId)
    {
        if (SkillKind(skillId) is not { } k || !IsPersistent(k.Info)) return null;
        var mods = _supports.Count > 0 ? GemModifiers(skillId) : null;
        // A support's own flat reservation is paid once per active gem, outside the minion count.
        int cost = Reservation(k.Info, k.Combat) + (mods?.ReservedSpirit ?? 0);
        var bonuses = mods?.WhileActive ?? default;
        if (k.Info.Kind != Poe2SkillKinds.Kind.PersistentMinion) return new(skillId, k.Info, cost, null, 0, bonuses);
        if (k.Info.Variety is not { } variety || SkillMinionType(variety, k.Combat) is not { } type) return null;
        return new(skillId, k.Info, cost, type, MinionCount(k.Combat), bonuses);
    }

    // By skill slot; the slots the player switched off stay off until the gem leaves.
    private readonly SortedDictionary<byte, Active> _activePersistent = [];
    private readonly HashSet<byte> _switchedOff = [];
    private double _nextPersistentCheck;

    /// <summary>The Spirit a persistent skill reserves at its level (0 for any other).</summary>
    public static int Reservation(Poe2SkillKinds.Info info, Poe2Gems.Combat c) => info.Kind switch
    {
        Poe2SkillKinds.Kind.PersistentMinion =>
            c.Reservation * Math.Max(0, MinionCount(c) - c.Stat("first_X_minions_have_0_base_spirit_reservation")),
        Poe2SkillKinds.Kind.Persistent or Poe2SkillKinds.Kind.RagingSpirits => c.Reservation,
        _ => 0,
    };

    private static bool IsPersistent(Poe2SkillKinds.Info info) =>
        info.Kind is Poe2SkillKinds.Kind.PersistentMinion or Poe2SkillKinds.Kind.Persistent or Poe2SkillKinds.Kind.RagingSpirits;

    // The socketed persistent skills against the active ones: a gem gone is switched off, a new one on if it fits.
    // The pool and the costs move with the gear and the gems' levels, so the active ones are fitted again first, in slot
    // order: each keeps its place at its cost now while that fits in what the lower slots leave, else it goes off (the
    // player did not switch it off: it comes on again once it fits).
    private IEnumerable<byte[]> PersistentTick(double now)
    {
        if (now < _nextPersistentCheck) yield break;
        _nextPersistentCheck = now + 0.5;
        bool changed = false;
        // Ours: a gem whose requirements are short goes off like one that does not fit (InstanceSessionPoe2.GemRequirements.cs).
        foreach (var (slot, active) in _activePersistent.Where(a => GemUnusable(a.Value.SkillId, now)).ToList())
        {
            foreach (var m in Deactivate(slot, now)) yield return m;
            changed = true;
        }

        int left = SpiritMaximumUnlocked();
        foreach (var (slot, active) in _activePersistent.ToList())
        {
            if (PersistentSkill(active.SkillId) is not { } current || current.Reservation > left)
                foreach (var m in Deactivate(slot, now)) yield return m;
            else
            {
                left -= current.Reservation;
                if (current == active) continue;
                if (current.Summon != active.Summon || current.Count != active.Count)
                {
                    // Keep the slot's priority, but discard its old summons and pending resummons.
                    foreach (var m in Deactivate(slot, now)) yield return m;
                    foreach (var m in StartPersistent(slot, current, now)) yield return m;
                }
                else
                {
                    _activePersistent[slot] = current;
                    if (active.Bonuses != current.Bonuses) RefreshPersistentBonuses();
                }
            }
            changed = true;
        }
        _switchedOff.RemoveWhere(s => !_gems.ContainsKey(s));
        foreach (var slot in _gems.Keys.Where(s => !GemUnusable(InstanceGemsPoe2.FirstGemSkillId + s, now)).ToList())
        {
            if (_activePersistent.ContainsKey(slot) || _switchedOff.Contains(slot)) continue;
            var sent = Activate(slot, now);
            if (sent is null) continue;
            changed = true;
            foreach (var m in sent) yield return m;
        }
        if (changed) yield return SpiritMessage();
    }

    private byte[] SpiritMessage() =>
        InstanceCombatPoe2.StatsUpdate(PlayerId, [(SpiritKey, SpiritMaximum), (SpiritReservationKey, SpiritReserved)]);

    // Switches a slot's persistent skill on if available and its Spirit fits.
    private List<byte[]>? Activate(byte slot, double now)
    {
        if (PersistentSkill(InstanceGemsPoe2.FirstGemSkillId + slot) is not { } active
            || SpiritReserved + active.Reservation > SpiritMaximum) return null;
        return StartPersistent(slot, active, now);
    }

    private List<byte[]> StartPersistent(byte slot, Active active, double now)
    {
        _activePersistent[slot] = active;
        RefreshPersistentBonuses();
        for (int n = 0; n < active.Count; n++) _resummons.Add((active.SkillId, now + MinionRiseSeconds * n));
        return [.. ShowBuff(PlayerId, active.Info.Buff, double.PositiveInfinity, now)];
    }

    // Switches it off: its minions go (without coming back) and its buff.
    private IEnumerable<byte[]> Deactivate(byte slot, double now)
    {
        if (!_activePersistent.Remove(slot, out var active)) yield break;
        RefreshPersistentBonuses();
        _resummons.RemoveAll(r => r.SkillId == active.SkillId);
        for (int k = 0; k < _minions.Count; k++)
            if (_minions[k].SkillId == active.SkillId)
            {
                _minions[k].Persistent = false;
                foreach (var m in Unsummon(k--, now)) yield return m;
            }
        foreach (var m in HideBuff(PlayerId, active.Info.Buff, now)) yield return m;
    }

    // A use of a persistent buff (or Raging Spirits) toggles it.
    private IEnumerable<byte[]> TogglePersistent(byte slot, double now)
    {
        if (_activePersistent.ContainsKey(slot))
        {
            _switchedOff.Add(slot);
            foreach (var m in Deactivate(slot, now)) yield return m;
        }
        else
        {
            _switchedOff.Remove(slot);
            if (Activate(slot, now) is not { } sent) yield break;
            foreach (var m in sent) yield return m;
        }
        yield return SpiritMessage();
    }

    private bool PersistentOn(string effectId) =>
        _activePersistent.Values.Any(a => SkillKind(a.SkillId) is { } k && k.Gem.Effect.Id == effectId);

    // A use of any player skill: the elements its hits will have (its gem's tags; Default Attack and Punch physical, the
    // wand's Chaos Bolt chaos), an empowered attack spent, and Raging Spirits' trigger on a fire spell.
    private IEnumerable<byte[]> NoteSkillUse(uint skillId, double now)
    {
        if (_noteDone) yield break;
        var gem = GemOfSkill(skillId);
        var skill = _player.Skills?.FirstOrDefault(s => s.Id == skillId);
        _playerHitElements = gem is not null ? Poe2SkillKinds.ElementsOfTags(_gemTable.Tags(gem))
            : skill is not null && AttackPoe2.Of(skill) is { Projectile: true } ? Poe2SkillKinds.Element.Chaos : Poe2SkillKinds.Element.Physical;
        bool attack = gem is null ? skill is not null && AttackPoe2.Of(skill) is not null : _gemTable.Tags(gem).Contains(Poe2SkillKinds.AttackTag);
        _empoweredUse = attack && _empowered > 0;
        if (_empoweredUse)
        {
            _empowered--;
            GainVolatility(GemModifiers(skillId).EmpoweredVolatility, now);
        }
        if (gem is not null && _gemTable.Tags(gem).Contains(Poe2SkillKinds.FireTag) && _gemTable.Tags(gem).Contains(Poe2SkillKinds.SpellTag)
            && !_gemTable.Tags(gem).Contains(Poe2SkillKinds.MinionTag))
            foreach (var m in SummonRagingSpirits(now)) yield return m;
    }

    private Poe2Gems.Gem? GemOfSkill(uint skillId)
    {
        uint slot = skillId - InstanceGemsPoe2.FirstGemSkillId;
        return skillId >= InstanceGemsPoe2.FirstGemSkillId && slot < InstanceGemsPoe2.SkillSlotCount && _gems.TryGetValue((byte)slot, out var g) ? g.Gem : null;
    }

    private Poe2SkillKinds.Element _playerHitElements = Poe2SkillKinds.Element.Physical;

    // Warcry empowerment: how many attacks are left and how much they gain (Infernal Cry's 30 % as fire).
    private int _empowered;
    private double _empowerMore = 1;
    private bool _empoweredUse;

    /// <summary>The empowered attacks left from the last warcry.</summary>
    public int EmpoweredAttacks { get { lock (_lock) return _empowered; } }

    // DamageMonster's adjustment of a hit: the monster's curses for the hit's elements (unless its parts met them already),
    // and a player's empowered attack.
    private int AdjustHit(int i, int damage, double now, bool mitigated)
    {
        var elements = _hitSourceSet ? _hitElements : _playerHitElements;
        double more = mitigated ? 1 : MonsterTakenMore(i, elements, now);
        if (!_hitSourceSet && _empoweredUse) more *= _empowerMore;
        if (Intimidated(i, now)) more *= 1.1;
        if (_wolfMark.Target == i && _wolfMark.Until > now)
            more *= 1 + .03 * Math.Min(15, MonstersInRadius(MonsterCell(i, now), AreaCells(40), now).Count(other => other != i));
        return more == 1 ? damage : Math.Max(1, (int)Math.Round(damage * more, MidpointRounding.AwayFromZero));
    }

    private IEnumerable<byte[]> Warcry(uint skillId, string effectId, Poe2SkillKinds.Info info, Poe2Gems.Combat c, double now, SkillModifiers? mods)
    {
        var at = Walk.Cell(now);
        double radius = AreaCells(c.Stat("active_skill_base_area_of_effect_radius", 40)) + AreaSlack;
        int power = 0;
        var inRange = new List<int>();
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (_monsterLife[i] <= 0 || Distance(MonsterCell(i, now), at) > radius) continue;
            inRange.Add(i);
            power += Poe2SkillKinds.Power(_monsters[i].Object.Rarity);
            Provoke(i);         // taunted: it turns on the player
        }
        int per = Math.Max(1, c.Stat("warcry_empowers_per_X_monster_power", 10)), cap = c.Stat("warcry_empowers_per_X_monster_power_mp_cap", 50);
        int empowered = power == 0 ? 0 : Math.Max(1, Math.Min(power, cap > 0 ? cap : power) / per);
        if (mods is { DazeCry: true, NoDaze: false })
        {
            var updates = inRange.SelectMany(i => Daze(i, now, mods.DazeCryMs / 1000d, skillId)).ToList();
            if (updates.Count > 0) Schedule(now, _ => updates);
        }
        if (effectId is "WolfArcticHowlPlayer" or "IntimidatePlayer" or "WhispersOfTheDamnedPlayer")
            return NewCry(skillId, effectId, c, inRange, empowered, now);
        if (c.Stat("infernal_cry_exerted_attack_all_damage_%_to_gain_as_fire_%") is int fire and > 0)
            (_empowered, _empowerMore) = (empowered, 1 + fire / 100.0);
        else if (empowered > 0) (_empowered, _empowerMore) = (empowered, 1);
        var sent = new List<byte[]>();
        sent.AddRange(ShowBuff(PlayerId, info.Buff, c.Stat("base_skill_effect_duration", 8000) / 1000.0, now));
        // Seismic Cry: its secondary damage on the area at once.
        if (c.BaseMaximum > 0)
            foreach (int i in inRange)
            {
                int prior = _monsterLife[i];
                sent.AddRange(HitWith(Poe2SkillKinds.Element.Physical, null,
                    () => DamageMonster(i, _random.Next(c.BaseMinimum, Math.Max(c.BaseMinimum, c.BaseMaximum) + 1), now)));
                if (_monsterLife[i] >= prior || mods is not { ExposeAllOnHitMs: > 0 }) continue;
                Expose(i, Poe2DamageType.Fire, mods, mods.ExposeAllOnHitMs, now);
                Expose(i, Poe2DamageType.Cold, mods, mods.ExposeAllOnHitMs, now);
                Expose(i, Poe2DamageType.Lightning, mods, mods.ExposeAllOnHitMs, now);
            }
        return sent;
    }

    // A monster died of a hit that went `overkill` past its life: Herald of Ash's burning round it.
    private void OnMonsterKilled(int i, int overkill, double now)
    {
        _impales.Remove(i);
        _wounds.Remove(i);
        BurstPlague(i, now);
        FieryDeath(i, now);
        MonsterModsOnDeath(i, now);     // its grounds on death, its auras end (wave 98)
        if (overkill <= 0 || !PersistentOn("HeraldOfAshPlayer")) return;
        var slot = _activePersistent.First(a => SkillKind(a.Value.SkillId)?.Gem.Effect.Id == "HeraldOfAshPlayer");
        if (SkillKind(slot.Value.SkillId) is not { } k) return;
        int life = (int)Math.Max(1, _monsters[i].Object.Life);
        if (overkill * 100 < k.Combat.Stat("herald_of_ash_overkill_threshold_%", 20) * life) return;
        double seconds = k.Combat.Stat("base_skill_effect_duration", 3000) / 1000.0;
        double total = overkill * HeraldOfAshPerMinute / 100.0 / 60 * seconds;
        _burns.Add(new(MonsterCell(i, now), AreaCells(k.Combat.Stat("active_skill_base_area_of_effect_radius", 12)) + AreaSlack,
            now + seconds, total * BurnTickSeconds / seconds, now + BurnTickSeconds));
    }

    /// <summary>Herald of Ash's burning: herald_of_ash_burning_%_overkill_damage_per_minute at level 1.</summary>
    public const int HeraldOfAshPerMinute = 1000;

    public const double BurnTickSeconds = 0.5;

    private sealed class Burn((int X, int Y) centre, double radius, double until, double perTick, double next)
    {
        public (int X, int Y) Centre = centre;
        public double Radius = radius, Until = until, PerTick = perTick, Next = next, Carry;
    }

    private readonly List<Burn> _burns = [];

    private IEnumerable<byte[]> BurnTick(double now)
    {
        for (int b = 0; b < _burns.Count; b++)
        {
            var burn = _burns[b];
            while (now >= burn.Next && burn.Next <= burn.Until + 1e-9)
            {
                burn.Next += BurnTickSeconds;
                burn.Carry += burn.PerTick;
                int damage = (int)(burn.Carry + 1e-9);
                if (damage <= 0) continue;
                burn.Carry -= damage;
                for (int i = 0; i < _monsters.Count; i++)
                {
                    if (_monsterLife[i] <= 0 || Distance(MonsterCell(i, now), burn.Centre) > burn.Radius) continue;
                    foreach (var m in HitWith(Poe2SkillKinds.Element.Fire, null, () => DamageMonster(i, damage, now))) yield return m;
                }
            }
            if (burn.Next > burn.Until + 1e-9) _burns.RemoveAt(b--);
        }
    }

    // The client was paused: the wave 64 timers move on by the pause too.
    private void ShiftSkillKinds(double d)
    {
        for (int r = 0; r < _resummons.Count; r++) _resummons[r] = (_resummons[r].SkillId, _resummons[r].At + d);
        for (int r = 0; r < _skillRaises.Count; r++) _skillRaises[r] = _skillRaises[r] with { At = _skillRaises[r].At + d };
        for (int r = 0; r < _detonations.Count; r++) _detonations[r] = _detonations[r] with { At = _detonations[r].At + d };
        for (int r = 0; r < _pendingCurses.Count; r++)
            _pendingCurses[r] = _pendingCurses[r] with { At = _pendingCurses[r].At + d, Debuff = _pendingCurses[r].Debuff with { Until = _pendingCurses[r].Debuff.Until + d } };
        foreach (var list in _debuffs.Values) for (int k = 0; k < list.Count; k++) list[k] = list[k] with { Until = list[k].Until + d };
        for (int o = 0; o < _offerings.Count; o++) _offerings[o] = _offerings[o] with { Until = _offerings[o].Until + d };
        foreach (var b in _burns) (b.Until, b.Next) = (b.Until + d, b.Next + d);
        foreach (var m in _minions) m.FocusUntil += d;
    }
    // The wave 64 work of a frame: persistent skills and Spirit, resummons, raises and explosions, curses, the hound's
    // and Herald of Ash's burning, and the offerings run out.
    private IEnumerable<byte[]> SkillKindsTick(double now)
    {
        if (_pausedAt is not null) yield break;
        foreach (var m in PersistentTick(now)) yield return m;
        if (_persistentBonuses.DeclarationMs > 0) PresenceTick(now);
        foreach (var m in ResummonTick(now)) yield return m;
        foreach (var m in CorpseSkillsTick(now)) yield return m;
        foreach (var m in CurseTick(now)) yield return m;
        foreach (var m in HoundTick(now)) yield return m;
        foreach (var m in BurnTick(now)) yield return m;
        _offerings.RemoveAll(o => now >= o.Until);
    }
}
