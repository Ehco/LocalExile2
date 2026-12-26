using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{

    private double _barrageLocked, _barrageUntil;
    private int _repeats, _repeatPenalty, _barrageFactor, _barrageMaxMs;
    private IEnumerable<byte[]> ReadyBarrage(SkillCastPoe2 cast)
    {
        int charges = ConsumedCharges(ChargeTypePoe2.Frenzy);
        IEnumerable<byte[]> sent = [];
        if (charges == 0) sent = ConsumeCharges(ChargeTypePoe2.Frenzy, int.MaxValue, cast.Now, out charges);
        _repeats = cast.Stat("empower_barrage_base_number_of_barrage_repeats")
            + charges * cast.Stat("empower_barrage_number_of_barrage_repeats_per_frenzy_charge");
        _repeatPenalty = cast.Stat("empower_barrage_damage_-%_final_with_repeated_projectiles");
        _barrageFactor = cast.Stat("empower_barrage_cooldown_%_of_attack_time");
        _barrageMaxMs = cast.Stat("empowered_barrage_maximum_cooldown_ms");
        _barrageUntil = cast.Now + cast.Stat("base_osm_duration") / 1000d;
        return sent;
    }

    private (int Repeats, double Damage) TakeBarrage(Poe2Gems.Gem gem, double now, double seconds)
    {
        if (_repeats <= 0 || _barrageUntil <= now || gem.Weapons?.Any(w => w is 17 or 6) != true) return default;
        int repeats = _repeats;
        _repeats = 0;
        _barrageLocked = now + Math.Min(_barrageMaxMs / 1000d, seconds * _barrageFactor / 100d);
        return (repeats, Math.Max(0, 1 - _repeatPenalty / 100d));
    }

    private (int Target, double Until) _wolfMark;
    private IEnumerable<byte[]> PounceMark((int X, int Y) cell, double now)
    {
        int victim = MonstersInRadius(cell, AreaCells(20) + AreaSlack, now)
            .Where(i => MonsterAlive(i) && ShotLineClear(cell, MonsterCell(i, now)))
            .OrderByDescending(i => _monsters[i].Object.Rarity)
            .ThenBy(i => Distance(cell, MonsterCell(i, now))).FirstOrDefault(-1);
        if (victim >= 0) _wolfMark = (victim, now + 8);
        return [];
    }

    private readonly Dictionary<int, double> _intimidate = [];
    private int _cryUses, _waveLimit, _waveLevel, _chaosUses, _chaosGain;
    private HashSet<int> _linked = [];
    private double _linkedUntil, _share;
    private bool _sharing;
    private IEnumerable<byte[]> NewCry(uint skill, string effect, Poe2Gems.Combat combat, List<int> targets, int uses, double now)
    {
        int Stat(string key, int fallback = 0) => combat.Sets?.FirstOrDefault()?.Stats.GetValueOrDefault(key, combat.Stat(key, fallback)) ?? combat.Stat(key, fallback);
        if (effect == "IntimidatePlayer")
        {
            foreach (int k in targets) _intimidate[k] = now + Stat("warcry_intimidate_for_ms", 8000) / 1000d;
            _cryUses = uses;
            _waveLimit = Stat("insulting_cry_max_triggered_shockwaves_per_action", 5);
            _waveLevel = GemOf(skill)?.Level ?? 1;
        }
        else if (effect == "WhispersOfTheDamnedPlayer")
        {
            _linked = [.. targets];
            _linkedUntil = now + Stat("base_skill_effect_duration") / 1000d;
            _chaosGain = Stat("dark_whispers_cry_gain_all_damage_%_as_chaos");
            _chaosUses = uses;
            _share = Stat("dark_whispers_cry_share_%_damage", 25) / 100d * (1 + Math.Max(
                Stat("dark_whispers_cry_damage_shared_per_affected_target_+%_final_min", -50),
                targets.Count * Stat("dark_whispers_cry_damage_shared_per_affected_target_+%_final", -10)) / 100d);
        }
        else
        {
            foreach (int k in targets)
            {
                int damage = _random.Next(combat.BaseMinimum, Math.Max(combat.BaseMinimum, combat.BaseMaximum) + 1);
                foreach (var msg in Secondary(k, damage, DamageType.Cold, now)) yield return msg;
                if (!MonsterAlive(k) || IsMonsterFrozen(k, now) || !_freezeBars.TryGetValue(k, out var bar)) continue;
                double threshold = MonsterBarThreshold(k);
                bar.Decay(threshold, now);
                if (bar.Value < threshold * (.4 + .1 * Math.Min(3, (int)_monsters[k].Object.Rarity))) continue;
                bar.Value = 0;
                SpellFreeze(k, now + Poe2AilmentConstants.FreezeSeconds);
                foreach (var msg in ApplyBuff(MonsterId(k), "frozen", Poe2AilmentConstants.FreezeSeconds, now, skill)) yield return msg;
            }
        }
    }

    private void PrepareCryAttack(Poe2Gems.Gem gem, SkillModifiers m)
    {
        if (_chaosUses > 0)
        {
            _chaosUses--;
            GainElement(m, DamageType.Chaos, _chaosGain);
        }
        if (_cryUses <= 0 || !gem.Is("Melee")) return;
        _cryUses--;
        (m.WavesLeft, m.WaveLevel) = (_waveLimit, _waveLevel);
    }

    private void IntimidatingWave(int i, AttackUse use, double now)
    {
        if (!_gemTable.Triggers.TryGetValue(("TriggeredIntimidateShockwavePlayer", use.Modifiers.WaveLevel), out var wave)) return;
        use.Modifiers.WavesLeft--;
        int damage = WeaponBurst(use.Weapon, wave.Scale);
        var centre = MonsterCell(i, now);
        foreach (int other in MonstersInRadius(centre, AreaCells(14), now).ToArray())
        {
            if (!ShotLineClear(centre, MonsterCell(other, now))) continue;
            Schedule(now, t => MonsterAlive(other) ? DamageMonster(other, damage, t, stunScale: 2) : []);
        }
    }

    private void QueueSharedDamage(int i, int lost, double now)
    {
        int amount = (int)Math.Floor(lost * _share);
        if (amount <= 0) return;
        int[] others = _linked.Where(k => k != i && MonsterAlive(k)).ToArray();
        Schedule(now, t =>
        {
            _sharing = true;
            try { return others.SelectMany(k => Secondary(k, amount, DamageType.Chaos, t)).ToArray(); }
            finally { _sharing = false; }
        });
    }
}
