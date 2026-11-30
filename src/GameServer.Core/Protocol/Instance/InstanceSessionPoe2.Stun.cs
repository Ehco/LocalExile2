using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Light stun, heavy stun and primed for stun on both sides (PORTING-POE2.md, wave 82; the rules are
/// <see cref="StunPoe2"/>'s).
/// <list type="bullet">
/// <item>Monsters hit by the player (or its minions): every hit builds up stun on the monster; a stunned monster drops its
/// swing in progress, stops walking and decides nothing until the stun ends (always on, as since wave 63).</item>
/// <item>With <see cref="StunMessages"/> (env Game_POE2_STUN=1) the client is told: S→C 0x1fc with the TakeHit or
/// HeavyStun animation for the stun's duration, and for a heavy stun the stat is_heavy_stunned 1 (0 at its end). And the
/// player is stunned by monster hits the same way: a stunned player's skill uses are dropped, a heavy stun stops its
/// attack in progress and its walk. Off by default: 0x1fc is decoded from the client, not seen live.</item>
/// </list>
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether stuns are sent to the client and the player can be stunned (env Game_POE2_STUN=1); the default
    /// of each session's <see cref="StunMessages"/>.</summary>
    public static bool StunMessagesDefault { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_STUN") == "1";

    /// <summary>This session's switch (<see cref="StunMessagesDefault"/>).</summary>
    public bool StunMessages { get; set; } = StunMessagesDefault;

    /// <summary>The light stun chance's rolls (its own stream, so that the damage rolls do not move).</summary>
    public Random StunRandom { get; set; } = new(82);

    private StunPoe2.Poise[] _monsterPoise = [];
    private readonly StunPoe2.Poise _playerPoise = new();
    // Objects shown heavy-stunned (is_heavy_stunned 1) and when to take it off.
    private readonly Dictionary<uint, double> _heavyStunShown = [];
    // The hit in progress is a melee hit (set by HitMonster around its damage).
    private bool _stunHitMelee;

    private StunPoe2.Poise PoiseOf(int i)
    {
        if (_monsterPoise.Length != _monsters.Count)
        {
            var old = _monsterPoise;
            _monsterPoise = new StunPoe2.Poise[_monsters.Count];
            for (int k = 0; k < _monsterPoise.Length; k++) _monsterPoise[k] = k < old.Length ? old[k] : new();
        }
        return _monsterPoise[i];
    }

    // Maximum life (wave 82), or with the stun bar the client's poise threshold (wave 92, InstanceSessionPoe2.StunBar.cs),
    // times the monster's mods' stun threshold (wave 98).
    private double MonsterStunThreshold(int i) =>
        (StunBar ? MonsterBarThreshold(i) : Math.Max(1, (int)_monsters[i].Object.Life)) * MonsterStunThresholdFactor(i);

    /// <summary>Whether the i-th monster is stunned at <paramref name="now"/> (light or heavy).</summary>
    public bool MonsterStunned(int i, double now) { lock (_lock) return i < _monsterPoise.Length && _monsterPoise[i].Stunned(now); }

    /// <summary>Whether the i-th monster is heavy-stunned at <paramref name="now"/>.</summary>
    public bool MonsterHeavyStunned(int i, double now) { lock (_lock) return i < _monsterPoise.Length && _monsterPoise[i].HeavyStunned(now); }

    /// <summary>The i-th monster's heavy stun build-up as a share of its threshold (its maximum life).</summary>
    public double MonsterStunShare(int i) { lock (_lock) return i < _monsterPoise.Length ? _monsterPoise[i].Buildup / MonsterStunThreshold(i) : 0; }

    /// <summary>Whether the i-th monster is primed for stun (its build-up past its rarity's share).</summary>
    public bool MonsterPrimedForStun(int i)
    {
        lock (_lock) return i < _monsterPoise.Length && _monsterPoise[i].Primed(MonsterStunThreshold(i), _monsters[i].Object.Rarity);
    }

    /// <summary>Whether the player is stunned at <paramref name="now"/> (only with <see cref="StunMessages"/>).</summary>
    public bool PlayerStunned(double now) { lock (_lock) return _playerPoise.Stunned(now); }

    /// <summary>Whether the player is heavy-stunned at <paramref name="now"/>.</summary>
    public bool PlayerHeavyStunned(double now) { lock (_lock) return _playerPoise.HeavyStunned(now); }

    /// <summary>The player's heavy stun build-up as a share of its threshold (its maximum life).</summary>
    public double PlayerStunShare { get { lock (_lock) return _playerPoise.Buildup / Math.Max(1, _maximumLife); } }

    // A stun, or (wave 92) a freeze from a monster's cold hit, holds the player.
    private bool PlayerStunBlocks(double now) => StunMessages && _playerPoise.Stunned(now) || PlayerFrozen(now);

    // A hit's stun on the i-th monster: a light stun interrupts it, a heavy one holds it; both stop its walk and drop the
    // swing in progress until the stun ends.
    private IEnumerable<byte[]> StunMonster(int i, int damage, int stunPercent, double now)
    {
        if (i >= _monsters.Count || _monsterLife[i] <= 0) yield break;
        var elements = _hitSourceSet ? _hitElements : _playerHitElements;
        double stunDamage = StunPoe2.StunDamage(damage, stunPercent, elements.HasFlag(Poe2SkillKinds.Element.Physical), _stunHitMelee, byPlayer: true);
        var poise = PoiseOf(i);
        double threshold = MonsterStunThreshold(i);
        // The hit's heavy stun byte (wave 92): its stun damage as a share of the client's base threshold (the client
        // applies the threshold modifiers itself, so not the mods' factor here).
        if (!poise.HeavyStunned(now)) StampBuildup(i, HitBuildupPoe2.HeavyStun, stunDamage / MonsterBarThreshold(i), now);
        var outcome = poise.Hit(stunDamage, threshold, _monsters[i].Object.Rarity, stunPercent, StunRandom.NextDouble, now,
            canLightStun: !_bosses.ContainsKey(i) && _monsters[i].Object.Rarity != MonsterRarity.Unique,
            buildupScale: StunBar ? Poe2AilmentConstants.HeavyStunDamageScale : 1);
        if (outcome == StunPoe2.Outcome.None) yield break;
        double until = poise.StunnedUntil;
        if (i < _monsterStates.Length)
        {
            var s = _monsterStates[i];
            s.Hit = null;
            s.FreeAt = Math.Max(s.FreeAt, until);
            s.NextDecision = Math.Max(s.NextDecision, until);
            if (s.Walk.Stop(now) is { } stop) yield return SendWalk(MonsterId(i), s.Walk, stop, now);
        }
        if (!StunMessages) yield break;
        foreach (var m in ShowStun(MonsterId(i), outcome, until - now, now)) yield return m;
    }

    // A monster's hit of `damage` on the player (alive after it): physical, melee unless it is a projectile.
    private IEnumerable<byte[]> StunPlayer(int damage, Poe2Monsters.Attack attack, double now)
    {
        if (!StunMessages || _playerLife <= 0) yield break;
        if (PlayerAilmentImmune(PlayerAilmentPoe2.Stun, now)) yield break;   // a Stone Charm's effect (wave 95)
        double stunDamage = StunPoe2.StunDamage(damage, 0, physical: true, melee: attack.Projectile is null, byPlayer: false);
        var outcome = _playerPoise.Hit(stunDamage, Math.Max(1, _maximumLife), MonsterRarity.Normal, 0, StunRandom.NextDouble, now);
        if (outcome == StunPoe2.Outcome.None) yield break;
        if (outcome == StunPoe2.Outcome.Heavy)
        {
            // The attack in progress is lost and the player stands where it is. A held skill's button is still held (the
            // client goes on re-aiming it, live 2026-11-30, and sends no new press after the stun), so the hold stays and
            // goes on when the stun ends (HeldTick); ended here, a held cast stopped for good.
            _attack = null;
            var at = Walk.Cell(now);
            Walk.Place(at.X, at.Y, now);
        }
        foreach (var m in ShowStun(PlayerId, outcome, _playerPoise.StunnedUntil - now, now)) yield return m;
    }

    // The client's side of a stun: the animation for its time, and is_heavy_stunned for a heavy one.
    private IEnumerable<byte[]> ShowStun(uint id, StunPoe2.Outcome outcome, double seconds, double now)
    {
        bool heavy = outcome == StunPoe2.Outcome.Heavy;
        yield return StunPoe2.ActorAnimation(id, (float)seconds, heavy ? StunPoe2.HeavyStunAnimation : StunPoe2.TakeHitAnimation);
        if (!heavy) yield break;
        if (!_heavyStunShown.ContainsKey(id)) yield return InstanceCombatPoe2.StatsUpdate(id, [(StunPoe2.IsHeavyStunnedKey, 1)]);
        _heavyStunShown[id] = now + seconds;
    }

    // The heavy stuns that ended: is_heavy_stunned back to 0 (a dead monster keeps it; its bar is hidden).
    private IEnumerable<byte[]> StunTick(double now)
    {
        if (_pausedAt is not null) yield break;
        // The electrocutions (wave 92) and the player's ailments (InstanceSessionPoe2.PlayerAilments.cs).
        foreach (var m in StunBarTick(now).Concat(PlayerAilmentTick(now))) yield return m;
        if (_heavyStunShown.Count == 0) yield break;
        foreach (var (id, until) in _heavyStunShown.ToList())
        {
            if (now < until) continue;
            _heavyStunShown.Remove(id);
            yield return InstanceCombatPoe2.StatsUpdate(id, [(StunPoe2.IsHeavyStunnedKey, 0)]);
        }
    }
}
