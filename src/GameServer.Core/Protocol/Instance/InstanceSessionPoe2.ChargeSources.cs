using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Where the player's endurance, frenzy and power charges come from, and their limits (PORTING-POE2.md, wave 95). The
/// pool is wave 83's (<see cref="SkillChargesPoe2"/>, InstanceSessionPoe2.Charges.cs).
/// <list type="bullet">
/// <item>Limits: Character.ot's 3 of each plus <c>max_{type}_charges</c>; 15 s × the duration increases
/// (<see cref="SkillChargesPoe2.AddedMaximumOf"/>, <see cref="SkillChargesPoe2.SecondsOf"/>). A gain may be one more
/// (<c>chance_to_gain_1_more_{type}_charge_%</c>) or fill the type (<c>gain_maximum_{type}_charges_on_{type}_charge_gained_%_chance</c>).</item>
/// <item>Kills: the killing skill's <c>skill_grant_X_{type}_charges_against_{normal_and_magic,rare,unique}_monsters</c>
/// (Killing Palm's power charges, Cull the Weak's frenzy charges), and the player's
/// <c>add_frenzy_charge_on_kill_%_chance</c>, <c>add_power_charge_on_kill_%_chance</c>, <c>endurance_charge_on_kill_%</c>
/// and <c>power_frenzy_or_endurance_charge_on_kill_%</c>.</item>
/// <item>Heavy stuns: the stunning skill's supports (Enduring Impact: <c>chance_to_gain_endurance_charge_on_heavy_stunning_non_unique_enemy_%</c>,
/// <c>gain_x_endurance_charges_on_heavy_stunning_unique_enemy</c>) and the passive
/// <c>gain_endurance_charge_on_heavy_stunning_rare_or_unique_enemy</c>; a stun by Wing Blast
/// (<c>wing_blast_chance_to_gain_power_charge_on_stun_%</c>).</item>
/// <item>Armour break (Break Endurance, Armour Break II / III: <c>chance_to_gain_endurance_charge_on_armour_break_%</c>):
/// <see cref="OnMonsterArmourBroken"/>, on transition to fully broken armour.</item>
/// <item>A skill with <c>skill_cannot_generate_{type}_charges</c> (its support) gives none of that type.</item>
/// <item>Death takes every charge (the BuffDefinitions rows are CancelOnDeath on PoE1; the client drops the buffs
/// itself, so the server forgets them without a 0x1ec).</item>
/// </list>
/// The player's stats are the passives, the quest rewards and the worn items' mods (<see cref="PlayerStatBag"/>), plus
/// <see cref="BonusPlayerStats"/>.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Stats added to the player's (by Stats Id), for tests and experiments.</summary>
    public Dictionary<string, int> BonusPlayerStats { get; } = new(StringComparer.Ordinal);

    /// <summary>The rolls of the charge and flask chances (its own stream, so the damage rolls do not move).</summary>
    public Random ChargeRandom { get; set; } = new(95);

    // The skill whose hit last struck each monster (its kill or stun gives that skill's charges), by monster index.
    private readonly Dictionary<int, uint> _lastHitSkill = [];
    // The gem attack (K2, InstanceSessionPoe2.Attacks.cs) whose hits and projectiles are on their way: its hits carry no
    // skill id, so the last one started is taken for them.
    private uint _attackSkillInFlight;
    // The monsters seen stunned / heavy-stunned at the last tick, to catch a new stun.
    private readonly HashSet<int> _stunSeen = [], _heavyStunSeen = [];
    private bool _playerDeathSeen, _playerStunSeen;

    /// <summary>The player's stats by Stats Id: the passives (a weapon set node only while its set is in use), the quest
    /// rewards, the worn items' mods (their local stats left out) and <see cref="BonusPlayerStats"/>.</summary>
    internal Dictionary<string, int> PlayerStatBag()
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        void Add(string id, int v) => d[id] = d.GetValueOrDefault(id) + v;
        foreach (var (id, _, v) in PassiveModifiers()) Add(id, v);
        foreach (var (id, _, v) in _quests.RewardStats(_questFlags)) Add(id, v);
        var uniques = Poe2Uniques.Current;
        foreach (var row in ActiveRows)
            if (Equipment[row].Items.FirstOrDefault() is { } worn && _itemTypesByHash.GetValueOrDefault(worn.Item.TypeHash) is { } type)
                foreach (var (id, v) in Poe2ItemProperties.Stats(worn.Item, type, _modTable, uniques, _itemTypesByHash))
                    if (!id.StartsWith("local_", StringComparison.Ordinal)) Add(id, v);
        foreach (var (id, v) in BonusPlayerStats) Add(id, v);
        return d;
    }

    /// <summary>A gem skill's stats by Stats Id: its effect's constant stats and flags, its level's, and its supports'
    /// (added up); empty for 0 or a skill that is not a gem's.</summary>
    internal Dictionary<string, int> SkillStatBag(uint skillId)
    {
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        if (skillId == 0 || GemOf(skillId) is not { } g) return d;
        foreach (var set in g.Gem.Effect.Sets ?? [])
        {
            foreach (var (k, v) in set.Stats) d[k] = v;
            foreach (var f in set.Flags) d.TryAdd(f, 1);
        }
        if (g.Gem.At(g.Level)?.Combat is { } c)
        {
            foreach (var (k, v) in c.Stats) d[k] = v;
            foreach (var set in c.Sets ?? []) foreach (var (k, v) in set.Stats) d[k] = v;
        }
        foreach (var (k, v) in GemModifiers(skillId).Stats) d[k] = d.GetValueOrDefault(k) + v;
        return d;
    }

    // HitMonster / DamageMonsterWith: the player's skill whose hit is landing on the monster.
    private void NoteHitSkill(int monster, uint skillId)
    {
        if (!_hitSourceSet) _lastHitSkill[monster] = skillId;
    }

    // The word of a type in the stats that drop "_charge" (skill_grant_X_power_charges_…, add_power_charge_on_kill_…).
    static string Short(ChargeTypePoe2 type) => type switch
    {
        ChargeTypePoe2.Endurance => "endurance",
        ChargeTypePoe2.Frenzy => "frenzy",
        _ => "power",
    };

    static bool CannotGenerate(IReadOnlyDictionary<string, int> skill, ChargeTypePoe2 type) =>
        skill.GetValueOrDefault($"skill_cannot_generate_{Short(type)}_charges") != 0;

    bool Roll(int percent) => percent >= 100 || (percent > 0 && ChargeRandom.Next(100) < percent);

    /// <summary>A gain of charges with the player's limits and gain modifiers (<paramref name="stats"/>: the player's,
    /// read when null): the charge buff with the new count, or nothing.</summary>
    internal IEnumerable<byte[]> GainChargesWithStats(ChargeTypePoe2 type, int amount, double now, Dictionary<string, int>? stats)
    {
        if (_playerLife <= 0 || amount <= 0) return [];
        stats ??= PlayerStatBag();
        int Stat(string id) => stats.GetValueOrDefault(id);
        if (Stat("cannot_gain_charges") != 0) return [];
        _charges.SetAddedMaximum(type, SkillChargesPoe2.AddedMaximumOf(type, Stat));
        string w = Short(type);
        if (Roll(Stat($"chance_to_gain_1_more_{w}_charge_%"))) amount++;
        if (Roll(Stat($"gain_maximum_{w}_charges_on_{w}_charge_gained_%_chance"))) amount = _charges.Maximum(type);
        int count = _charges.Gain(type, amount, now, SkillChargesPoe2.SecondsOf(type, Stat));
        return count > 0 ? ApplyBuff(PlayerId, SkillChargesPoe2.BuffId(type), _charges.Ends(type) - now, now, stacks: count) : [];
    }

    // Profusion modifies only a gain caused by the supported skill. Do not re-enter
    // this method for the random bonus or for equipment, charm and passive rolls.
    private IEnumerable<byte[]> SkillChargeGain(ChargeTypePoe2 type, int amount, double now,
        Dictionary<string, int> skill, Dictionary<string, int>? stats = null)
    {
        if (amount <= 0 || CannotGenerate(skill, type) || _playerLife <= 0) yield break;
        stats ??= PlayerStatBag();
        if (stats.GetValueOrDefault("cannot_gain_charges") != 0) yield break;
        if (Roll(skill.GetValueOrDefault("chance_to_gain_1_more_charge_%"))) amount++;
        foreach (var m in GainChargesWithStats(type, amount, now, stats)) yield return m;
        if (!Roll(skill.GetValueOrDefault("chance_to_gain_1_more_random_charge_%"))) yield break;
        var extra = (ChargeTypePoe2)ChargeRandom.Next(3);
        if (!CannotGenerate(skill, extra))
            foreach (var m in GainChargesWithStats(extra, 1, now, stats)) yield return m;
    }

    // A monster died (DamageMonster): the flasks' and charms' charges, the charges the kill gives, and the charms that
    // trigger on killing a rare or unique enemy.
    private List<byte[]> KillRewards(int i, double now, bool repeat)
    {
        var stats = PlayerStatBag();
        uint skill = _hitSourceSet ? 0 : _lastHitSkill.GetValueOrDefault(i);
        _lastHitSkill.Remove(i);
        _stunSeen.Remove(i);
        _heavyStunSeen.Remove(i);
        var skillStats = SkillStatBag(skill);
        var rarity = _monsters[i].Object.Rarity;
        var sent = KillEffects(rarity, stats, skillStats, now);
        if (repeat) sent.AddRange(KillEffects(rarity, stats, skillStats, now));
        return sent;
    }

    // Tear repeats recovery, charges and charms. Death, loot, experience and objectives are unique.
    private List<byte[]> KillEffects(MonsterRarity rarity, Dictionary<string, int> stats, Dictionary<string, int> skillStats, double now)
    {
        var sent = new List<byte[]>();
        if (!_hitSourceSet && _persistentBonuses.LifeOnKill > 0)
            sent.AddRange(RecoverPlayer(InstanceCombatPoe2.LifePool, _maximumLife * _persistentBonuses.LifeOnKill / 100.0));
        sent.AddRange(FlaskChargesOnKill(rarity, stats, skillStats));
        if (skillStats.GetValueOrDefault("gain_X_flask_and_charm_charges_on_kill") is > 0 and var extra)
            sent.AddRange(AddFlaskCharges((_, _) => extra));
        if (skillStats.GetValueOrDefault("gain_X_flask_and_charm_charges_after_4_seconds_after_on_kill") is > 0 and var later)
            Schedule(now + 4, _ => _playerLife > 0 ? AddFlaskCharges((_, _) => later) : []);
        sent.AddRange(ChargesOnKill(rarity, stats, skillStats, now));
        if (rarity is MonsterRarity.Rare or MonsterRarity.Unique)
            sent.AddRange(TriggerCharms(Poe2FlaskRules.CharmTrigger.KilledRareOrUnique, now, stats));
        return sent;
    }

    // The charges of a kill: the killing skill's grants by the monster's rarity, then the player's on-kill chances.
    private List<byte[]> ChargesOnKill(MonsterRarity rarity, Dictionary<string, int> stats, Dictionary<string, int> skill, double now)
    {
        var sent = new List<byte[]>();
        string against = rarity switch
        {
            MonsterRarity.Rare => "rare_monsters",
            MonsterRarity.Unique => "unique_monsters",
            _ => "normal_and_magic_monsters",
        };
        foreach (var type in Enum.GetValues<ChargeTypePoe2>())
        {
            if (CannotGenerate(skill, type)) continue;
            int n = skill.GetValueOrDefault($"skill_grant_X_{Short(type)}_charges_against_{against}");
            if (n > 0) sent.AddRange(SkillChargeGain(type, n, now, skill, stats));
        }
        void Chance(string stat, ChargeTypePoe2 type)
        {
            if (!CannotGenerate(skill, type) && Roll(stats.GetValueOrDefault(stat))) sent.AddRange(GainChargesWithStats(type, 1, now, stats));
        }
        Chance("add_frenzy_charge_on_kill_%_chance", ChargeTypePoe2.Frenzy);
        Chance("add_power_charge_on_kill_%_chance", ChargeTypePoe2.Power);
        Chance("endurance_charge_on_kill_%", ChargeTypePoe2.Endurance);
        if (Roll(stats.GetValueOrDefault("power_frenzy_or_endurance_charge_on_kill_%")))
        {
            var type = (ChargeTypePoe2)ChargeRandom.Next(3);
            if (!CannotGenerate(skill, type)) sent.AddRange(GainChargesWithStats(type, 1, now, stats));
        }
        return sent;
    }

    // A monster newly heavy-stunned by the player's skill: Enduring Impact's endurance charges and the passive's.
    private List<byte[]> OnMonsterHeavyStunned(int i, double now)
    {
        var sent = new List<byte[]>();
        var skill = SkillStatBag(_lastHitSkill.GetValueOrDefault(i));
        if (CannotGenerate(skill, ChargeTypePoe2.Endurance)) return sent;
        var stats = PlayerStatBag();
        var rarity = _monsters[i].Object.Rarity;
        int perPower = skill.GetValueOrDefault("surpassing_chance_x%_to_gain_endurance_charge_per_monster_power_on_heavy_stun");
        int chance = Math.Max(0, perPower) * Poe2SkillKinds.Power(rarity);
        // A surpassing chance grants one for each full 100%, plus the remaining roll.
        int gain = chance / 100 + (Roll(chance % 100) ? 1 : 0);
        if (rarity == MonsterRarity.Unique) gain += skill.GetValueOrDefault("gain_x_endurance_charges_on_heavy_stunning_unique_enemy");
        else if (Roll(skill.GetValueOrDefault("chance_to_gain_endurance_charge_on_heavy_stunning_non_unique_enemy_%"))) gain++;
        bool passive = rarity is MonsterRarity.Rare or MonsterRarity.Unique
            && stats.GetValueOrDefault("gain_endurance_charge_on_heavy_stunning_rare_or_unique_enemy") != 0;
        if (gain > 0) sent.AddRange(SkillChargeGain(ChargeTypePoe2.Endurance, gain + (passive ? 1 : 0), now, skill, stats));
        else if (passive) sent.AddRange(GainChargesWithStats(ChargeTypePoe2.Endurance, 1, now, stats));
        return sent;
    }

    // A monster newly stunned (light or heavy) by the player's skill: Wing Blast's power charge.
    private List<byte[]> OnMonsterStunned(int i, double now)
    {
        var skill = SkillStatBag(_lastHitSkill.GetValueOrDefault(i));
        return !CannotGenerate(skill, ChargeTypePoe2.Power) && Roll(skill.GetValueOrDefault("wing_blast_chance_to_gain_power_charge_on_stun_%"))
            ? [.. SkillChargeGain(ChargeTypePoe2.Power, 1, now, skill)] : [];
    }

    /// <summary>The i-th monster's armour was fully broken by the player's last hit on it: the endurance charge of Break
    /// Endurance / Armour Break II and III. Called once on transition to fully broken.</summary>
    internal IEnumerable<byte[]> OnMonsterArmourBroken(int i, double now)
    {
        var skill = SkillStatBag(_lastHitSkill.GetValueOrDefault(i));
        if (CannotGenerate(skill, ChargeTypePoe2.Endurance)) return [];
        int gain = Roll(skill.GetValueOrDefault("chance_to_gain_endurance_charge_on_armour_break_%")) ? 1 : 0;
        int perPower = skill.GetValueOrDefault("surpassing_chance_%_to_gain_endurance_charge_per_monster_power_on_full_armour_break");
        int chance = Math.Max(0, perPower) * Poe2SkillKinds.Power(_monsters[i].Object.Rarity);
        gain += chance / 100 + (Roll(chance % 100) ? 1 : 0);
        return gain > 0 ? SkillChargeGain(ChargeTypePoe2.Endurance, gain, now, skill) : [];
    }

    // Each tick (from FlaskTick): the player's death (every charge lost), a new stun on the player (Stone Charm), and new
    // stuns on the monsters (their charges).
    private IEnumerable<byte[]> ChargeSourcesTick(double now)
    {
        if (_playerLife <= 0)
        {
            bool first = !_playerDeathSeen;
            if (first) OnPlayerDeath();
            _playerDeathSeen = true;
            if (first) foreach (var m in DeathExperiencePenalty()) yield return m;   // wave 107
            yield break;
        }
        _playerDeathSeen = false;
        bool stunned = _playerPoise.Stunned(now);
        if (stunned && !_playerStunSeen)
            foreach (var m in PlayerAilmentNow(_playerPoise.HeavyStunned(now) ? PlayerAilmentPoe2.HeavyStun : PlayerAilmentPoe2.Stun, now))
                yield return m;
        _playerStunSeen = stunned;
        for (int i = 0; i < _monsterPoise.Length && i < _monsters.Count; i++)
        {
            if (_monsterLife[i] <= 0) { _stunSeen.Remove(i); _heavyStunSeen.Remove(i); continue; }
            var poise = _monsterPoise[i];
            if (poise.HeavyStunned(now)) { if (_heavyStunSeen.Add(i)) foreach (var m in OnMonsterHeavyStunned(i, now)) yield return m; }
            else _heavyStunSeen.Remove(i);
            if (poise.Stunned(now)) { if (_stunSeen.Add(i)) foreach (var m in OnMonsterStunned(i, now)) yield return m; }
            else _stunSeen.Remove(i);
        }
    }

    // Death: every charge goes, and the charms' effects. The client ends the buffs itself (CancelOnDeath), so the server
    // forgets them without sending 0x1ec.
    private void OnPlayerDeath()
    {
        _charges.Clear();
        foreach (var type in Enum.GetValues<ChargeTypePoe2>()) _ = RemoveBuff(PlayerId, SkillChargesPoe2.BuffId(type)).ToList();
        EndCharms();
    }
}
