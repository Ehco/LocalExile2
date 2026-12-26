using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{

    private sealed class SupportClock
    {
        public readonly Queue<double> Cadence = new();
        public double LockedUntil, VampiricReady, LastCritical, AncestralReady, SpiritReady;
        public int AncestralLeft;
        public int RuthlessUses;
        public double? LastSeal, WalkedAtUse;
    }

    private readonly Dictionary<(uint Slot, int Row), SupportClock> _supportClocks = [];
    private SupportClock ClockFor(uint slot, int row)
    {
        if (!_supportClocks.TryGetValue((slot, row), out var state))
            _supportClocks[(slot, row)] = state = new();
        return state;
    }

    private double _lastTravel, _channelSince;
    private (int Power, int Frenzy)? _channelCharges;

    private void BeginSupportChannel(double now)
    {
        _channelSince = Math.Max(now, _attackFreeAt);
        _channelCharges = null;
    }

    private SkillModifiers? ChannelSupport(double now)
    {
        if (_held is not { } held || now < _channelSince) return null;
        if (_heldCast is { } c && c.SkillId == held.SkillId && c.Is("Channel")) return c.ResolvedSupports;
        return GemOf(held.SkillId) is { } g && g.Gem.Is("Channel") ? GemModifiers(held.SkillId) : null;
    }

    private static int ChannelBonus(SkillModifiers? m, double elapsed) => m is { ChannelDamage: > 0, ChannelCap: > 0 }
        ? (int)Math.Min(m.ChannelCap, Math.Floor(Math.Max(0, elapsed)) * m.ChannelDamage) : 0;

    private static double ChannelFactor(SkillModifiers? m, double elapsed) => 1 + ChannelBonus(m, elapsed) / 100d;

    private int _blazingFire;
    private double _blazingUntil;
    private readonly Dictionary<string, double> _recentSpells = new(StringComparer.Ordinal);

    // Only paid casts enter the window. Two copies of a spell share their effect id.
    private int RecentSpellCount(double now)
    {
        int count = 0;
        foreach (double last in _recentSpells.Values)
            if (last > now - 8) count++;
        return count;
    }

    private bool ReadyForAttack(uint id, SkillModifiers m, double now)
    {
        if (m.BifurcateRequired > 0 && (!_strikeBonuses.TryGetValue(id, out var bonus)
            || now >= bonus.Expires || bonus.Count < m.BifurcateRequired)) return false;
        if (m.RequiredBlocks > 0 && _blockedHits.Count(t => t > now - 4) < m.RequiredBlocks) return false;
        if (m.StillMs > 0 && Walk.StationarySeconds(now) * 1000 < m.StillMs) return false;
        if ((m.CadenceCap <= 0 && m.MoveBeforeReuse <= 0) || GemOf(id) is not { } g) return true;
        var state = ClockFor(id, g.Gem.Row);
        if (m.CadenceCap > 0 && now < state.LockedUntil) return false;
        return m.MoveBeforeReuse <= 0 || state.WalkedAtUse is not double start
            || (Walk.DistanceAt(now) - start) * UnitsPerCell >= m.MoveBeforeReuse;
    }

    private double AttackCycle(uint id, Poe2Gems.Gem gem, SkillModifiers m, double now)
    {
        if (gem.Is("Travel")) _lastTravel = now;
        if (m.NoFear && m.SteadyDamage > 0)
            m.More.Add(new((int)Math.Min(30, Math.Floor(Math.Max(0, now - _lastTravel)) * m.SteadyDamage)));
        if (m.RuthlessCount > 0)
        {
            var clock = ClockFor(id, gem.Row);
            if (++clock.RuthlessUses >= m.RuthlessCount)
            {
                m.HitStunMore *= 1 + m.RuthlessStun / 100d;
                clock.RuthlessUses = 0;
            }
        }
        int damage = _weaponSet == 0 ? m.FirstDamage : m.SecondDamage;
        if (damage != 0) m.More.Add(new(damage));
        int speed = _weaponSet == 0 ? m.FirstSpeed : m.SecondSpeed;
        double basis = Math.Max(1, 100 + m.AttackSpeedIncrease);
        return Math.Max(1, basis + speed) / basis;
    }

    private double PrepareStrike(uint id, Poe2Gems.Gem gem, SkillModifiers m, double now)
    {
        if (m.MoveBeforeReuse > 0) ClockFor(id, gem.Row).WalkedAtUse = Walk.DistanceAt(now);
        StartMovementBonus(m, now);
        if (_forged > 0 && gem.Is("Slam"))
        {
            _forged--;
            GainElement(m, DamageType.Fire, 25);
        }
        if (m.CadenceCap <= 0 && m.VampiricMs <= 0) return 1;
        var clock = ClockFor(id, gem.Row);
        if (m.VampiricMs > 0 && now >= clock.VampiricReady)
        {
            clock.VampiricReady = now + m.VampiricMs / 1000d;
            m.More.Add(new(30, DamageTypeSet.Physical));
            m.LifeLeechPermyriad += 3000;
        }
        if (m.CadenceCap <= 0) return 1;
        var uses = clock.Cadence;
        while (uses.Count > 0 && uses.Peek() <= now - 4) uses.Dequeue();
        double speed = 1 + uses.Count * m.CadenceSpeed / 100d;
        uses.Enqueue(now);
        if (uses.Count >= m.CadenceCap)
        {
            uses.Clear();
            clock.LockedUntil = now + m.CadenceLock / 1000d;
        }
        return speed;
    }

    private void Unleash(SpellCast c, double release)
    {
        var cast = c.Cast;
        if (cast.ResolvedSupports is not { SealedSkill: > 0, SealCap: > 0, SealInterval: > 0 } m ||
            cast.Is("Channel") || GemOf(cast.SkillId) is not { } g) return;
        var clock = ClockFor(cast.SkillId, g.Gem.Row);
        double interval = Math.Max(.01, cast.Seconds * m.SealInterval / 100d);
        double elapsed = cast.Now - (clock.LastSeal ?? cast.Now);
        int seals = Math.Clamp((int)(elapsed / interval), 0, m.SealCap);
        clock.LastSeal = cast.Now - (seals == m.SealCap ? 0 : elapsed % interval);
        if (seals == 0) return;
        var echo = c with { More = c.More * Math.Max(0, 1 + m.SealDamage / 100d) };
        for (int n = 1; n <= seals * m.SealRepeats; n++)
            Schedule(release + .1 * n, t => SpellReleaseAt(echo, t), cancellable: true);
    }

    private readonly Dictionary<int, (double Stored, double Cap)> _plague = [];
    private double _nextBurst;
    private void StorePlague(SpellDot d, double elapsed)
    {
        double cap = SpellMaximumLife(d.Monster) * d.PlagueCap / 100d;
        double stored = _plague.GetValueOrDefault(d.Monster).Stored + elapsed * d.PerSecond * d.PlaguePct / 100d;
        _plague[d.Monster] = (Math.Min(stored, cap), cap);
    }

    private void BurstPlague(int i, double now)
    {
        foreach (var d in _spellDots)
            if (d.Monster == i && d.PlaguePct > 0 && d.Since < Math.Min(now, d.Until))
                StorePlague(d, Math.Min(now, d.Until) - d.Since);
        if (!_plague.Remove(i, out var p) || now < _nextBurst || p.Stored <= 0) return;
        _nextBurst = now + .1;
        var at = MonsterCell(i, now);
        Schedule(now, t => SecondaryArea(at, p.Stored >= p.Cap ? 25 : 18, WholeHit(p.Stored), DamageType.Physical, t));
    }

    private double WoundFactor(int i, double now)
    {
        foreach (var d in _spellDots)
            if (d.Monster == i && d.OpenWound > 0 && d.Until >= now && d.PerSecond > 0)
                return 1 + d.OpenWound / 100d;
        return 1;
    }

    internal static IReadOnlyList<(double X, double Y)> RadialShots((int X, int Y) aim, int count)
    {
        double start = Math.Atan2(aim.Y, aim.X);
        return Enumerable.Range(0, count).Select(n =>
        {
            double a = start + n * Math.Tau / count;
            return (Math.Cos(a), Math.Sin(a));
        }).ToArray();
    }

    private double _voltSpentAt;
    private void StartMovementBonus(SkillModifiers m, double now)
    {
        if (m.MomentumUnits <= 0 && m.VoltRate <= 0 && m.StillDamage <= 0) return;
        if (m.StillDamage > 0 && m.StillMax > 0)
            m.More.Add(new((int)Math.Min(m.StillMax, Math.Floor(Walk.StationarySeconds(now) * 4) * m.StillDamage)));
        m.DistanceAtUse = Walk.DistanceAt(now) * UnitsPerCell;
        if (m.MomentumUnits > 0) m.More.Add(new(m.MomentumMore, Condition: "momentum"));
        if (m.VoltRate <= 0) return;
        int charge = Math.Min(m.VoltCap, (int)(Math.Max(0, m.DistanceAtUse - _voltSpentAt) * m.VoltRate / 10));
        _voltSpentAt = m.DistanceAtUse;
        m.Chains += charge / 40 * m.VoltChain;
        GainElement(m, DamageType.Lightning, charge / 10 * m.VoltGain);
    }

    private static void GainElement(SkillModifiers m, DamageType type, int percent)
    {
        if (percent <= 0) return;
        var key = ((DamageType?)null, type);
        m.Gain[key] = m.Gain.GetValueOrDefault(key) + percent;
    }

    private int _forged;
    private readonly Dictionary<int, double> _anvils = [];
    private void Forge(int i, SkillModifiers m, double now, bool alreadyStunned)
    {
        if (alreadyStunned && (!_anvils.TryGetValue(i, out double next) || now < next)) return;
        _anvils[i] = now + m.ForgeDelay / 1000d;
        int count = _monsters[i].Object.Rarity switch
        {
            MonsterRarity.Unique => m.ForgeUnique,
            MonsterRarity.Rare => m.ForgeRare,
            _ => m.ForgeNormal
        };
        _forged = Math.Min(10, _forged + count);
    }

    private double _mysticUntil, _surgeUntil;
    private int _surgePaid;
    private bool Mystic(double now)
    {
        if (_persistentBonuses.Mystic <= 0 || _maximumEnergyShield <= 0) return false;
        if (_playerEnergyShield < _maximumEnergyShield) return now < _mysticUntil;
        _mysticUntil = now + _persistentBonuses.Linger / 1000d;
        return true;
    }

    internal bool Surging(double now) => now < _surgeUntil;

    private readonly Queue<double> _puppeteer = new();
    private void RevivedMinion(double now)
    {
        if (_persistentBonuses.Puppeteer <= 0 || !Rolled(_persistentBonuses.Puppeteer / 100d)) return;
        if (PuppetStacks(now) == 5) _puppeteer.Dequeue();
        _puppeteer.Enqueue(now + 8);
    }

    private int PuppetStacks(double now)
    {
        while (_puppeteer.TryPeek(out double expires) && expires <= now) _puppeteer.Dequeue();
        return _puppeteer.Count;
    }

    private void RicochetSpell(SpellCast c, SpellPayload part, (int X, int Y) at, HashSet<int> struck, double when, double speed)
    {
        if (c.Cast.ResolvedSupports is not { TerrainChain: > 0 } m || !Rolled(m.TerrainChain / 100d)) return;
        Schedule(when, t =>
        {
            if (SpellNearest(at, AttacksPoe2.ChainCells, struck, t, visibleOnly: true) is int next)
            {
                double travel = Distance(at, MonsterCell(next, t)) / Math.Max(1, speed);
                Schedule(t + travel, hit => MonsterAlive(next) ? SpellHit(c, part, next, at, hit, projectile: true) : []);
            }
            return [];
        });
    }

    private readonly Queue<double> _blockedHits = new();

    private void NoteBlock(double now)
    {
        while (_blockedHits.Count > 0 && _blockedHits.Peek() <= now - 4) _blockedHits.Dequeue();
        _blockedHits.Enqueue(now);
    }

    // One pair of echoes for the paid Strike. Their impacts reuse the hit data, never its payment.
    private bool AncestralStrike(uint skill, Poe2Gems.Gem gem, SkillModifiers m, double now)
    {
        if (m.RequiredBlocks > 0) _blockedHits.Clear();
        if (m.AlwaysSpirit) return true;
        if (!m.CallSpirit || m.SpiritMs <= 0) return false;
        var state = ClockFor(skill, gem.Row);
        if (now < state.SpiritReady) return false;
        state.SpiritReady = now + m.SpiritMs / 1000d;
        return true;
    }
}
