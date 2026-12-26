using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Light stun, heavy stun and primed for stun on both sides (PORTING-POE2.md, wave 82; the rules are
/// <see cref="StunPoe2"/>'s).
/// <list type="bullet">
/// <item>Monsters hit by the player (or its minions): every hit builds up stun on the monster; a stunned monster drops its
/// swing in progress, stops walking and decides nothing until the stun ends (always on, as since wave 63).</item>
/// <item>With <see cref="StunMessages"/> (env Game_POE2_STUN=1) the client is told: for a monster, S→C 0x1fc with the
/// TakeHit or HeavyStun animation for the stun's duration, and for a heavy stun the stat is_heavy_stunned 1 (0 at its
/// end). And monster hits stun the player, by the client's own rules: the stun rides on the monster's action hit (0x1cd),
/// which the client plays itself (<see cref="StunPoe2.WithLightStun"/>: the directional flinch for
/// stun_base_duration_override_ms; <see cref="StunPoe2.WithHeavyStun"/>). A player is inherently immune to heavy stun
/// (<see cref="StunPoe2.PlayerHeavyStunnable"/>), so only light stuns land unless its stats lift the immunity or its
/// action holds a heavy stun window (Raise Shield, Kinetic Bash, Parry, Shield Charge, Resonating Shield, Runic
/// Reprieve: <see cref="StunPoe2.WindowOf"/>), which the client opens by itself when it plays the server's 0x1c8; the
/// server follows the same action. 0x1fc does nothing on the player (live 2026-11-30: the client logs that IntFour has
/// no animation 231 or 5).</item>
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

    /// <summary>Whether the player can be heavy-stunned: null (the default) follows the client's rule from the player's
    /// stats (<see cref="StunPoe2.PlayerHeavyStunnable"/>: immune unless a stat lifts it); true or false overrides it.</summary>
    public bool? PlayerHeavyStunnableOverride { get; set; }

    private StunPoe2.Poise[] _monsterPoise = [];
    private readonly StunPoe2.Poise _playerPoise = new()
    {
        DecayDelay = StunPoe2.PlayerDecayDelaySeconds, DecayShare = StunPoe2.PlayerDecaySharePerSecond,
    };
    // When the player was last stunned (Character.ot: each stun in the past 4 s raises its light stun threshold 50 %).
    private readonly List<double> _playerStunTimes = [];
    // The stun the hit being dealt put on the player, for that hit's action hit (0x1cd) to carry (CarryPlayerStun).
    private StunPoe2.Outcome _playerHitStun;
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

    /// <summary>Whether the player is stunned at <paramref name="now"/> (without <see cref="StunMessages"/> only by a hit while
    /// sprinting).</summary>
    public bool PlayerStunned(double now) { lock (_lock) return _playerPoise.Stunned(now); }

    /// <summary>Whether the player is heavy-stunned at <paramref name="now"/>.</summary>
    public bool PlayerHeavyStunned(double now) { lock (_lock) return _playerPoise.HeavyStunned(now); }

    /// <summary>The player's heavy stun build-up as a share of its threshold (its maximum life).</summary>
    public double PlayerStunShare { get { lock (_lock) return _playerPoise.Buildup / Math.Max(1, _maximumLife); } }

    // A stun, or (wave 92) a freeze from a monster's cold hit, holds the player. Without StunMessages only a hit while
    // sprinting stuns it (InstanceSessionPoe2.SprintFall.cs).
    private bool PlayerStunBlocks(double now) => _playerPoise.Stunned(now) || PlayerFrozen(now);

    // A stun or a freeze holds the player's walk until `until`, its direction kept: InterruptActionsForDuration
    // (0x141e601a0) cancels the actions but leaves the stored direction (Actor +0x400), which the Actor tries again each
    // frame it has no action (0x141e516f8-0x141e5171b → 0x141e5e000), so the client walks on when the hold ends, the key
    // still held, without a new 0x63 (the sender 0x142122ea0 sends only a changed direction, 0x142122f32-0x142122f40).
    // Placing the estimate standing (before) left it behind by the rest of the walk until the next turn.
    private void HoldWalk(double until, double now) => Walk.PauseUntil(Math.Max(until, now));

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
        // Unlike a regular swing, a scripted charge has its contact queued in the boss scheduler.
        if (outcome == StunPoe2.Outcome.Heavy && _bosses.TryGetValue(i, out var boss) && boss.Current?.Move.ChargeLine == true)
            boss.Current = null;
        double until = poise.StunnedUntil;
        if (i < _monsterStates.Length)
        {
            var s = _monsterStates[i];
            (s.Hit, s.Curse) = (null, null);
            s.FreeAt = Math.Max(s.FreeAt, until);
            s.NextDecision = Math.Max(s.NextDecision, until);
            if (s.Walk.Stop(now) is { } stop) yield return SendWalk(MonsterId(i), s.Walk, stop, now);
        }
        if (!StunMessages) yield break;
        foreach (var m in ShowStun(MonsterId(i), outcome, until - now, now)) yield return m;
    }

    /// <summary>Whether the player can be heavy-stunned at <paramref name="now"/> (<see cref="PlayerHeavyStunnableOverride"/>,
    /// else the client's rule, <see cref="StunPoe2.PlayerHeavyStunnable"/>: the player's stats and its action's heavy stun
    /// window; the player never rides a mount here, and a monster's hit is never its own).</summary>
    public bool PlayerHeavyStunnable(double now)
    {
        lock (_lock) return PlayerHeavyStunnableLocked(now);
    }

    private bool PlayerHeavyStunnableLocked(double now) => PlayerHeavyStunnableOverride
        ?? StunPoe2.PlayerHeavyStunnable(_player.Stats ?? [], actionWindow: HeavyStunWindowOpen(now));

    /// <summary>Whether the player's action holds its heavy stun window open at <paramref name="now"/> (Actor +0x2a1 bit
    /// 0x40 on the client, <see cref="StunPoe2.WindowOf"/>).</summary>
    public bool PlayerHeavyStunWindowOpen(double now) { lock (_lock) return HeavyStunWindowOpen(now); }

    // The player's action that sets the client's heavy stun window, from the 0x1c8 that started it: the skill, when the
    // window opens and when its own event closes it (the action's end, _attackFreeAt, closes it too).
    private (uint SkillId, double Open, double Close)? _heavyStunWindow;

    // An action with active_skill_does_not_decay_heavy_stun_during_action: its planned end (or where a later action, a
    // stun or a cancel cut it) and the delay after it (active_skill_heavy_stun_decay_after_action_delay_ms).
    private (double End, double Delay, bool Cut)? _decayHold;

    private bool HeavyStunWindowOpen(double now) =>
        _heavyStunWindow is { } w && now >= w.Open && now < Math.Min(w.Close, _attackFreeAt);

    // Each 0x1c8 the server starts for the player (NotePlayerActions): on the client the new action replaces the one in
    // progress, whose window helper goes with it (its destructor 0x1419eaba0 clears +0x2a1 bit 0x40). An action of a
    // window skill opens its own; one that does not decay the heavy stun bar holds the decay until its end and the delay.
    private void NoteHeavyStunWindow(uint skillId, double now)
    {
        CutPlayerAction(now);
        _playerPoise.NoDecayUntil = DecayHeldUntil();
        var effect = GemOf(skillId)?.Gem.Effect;
        double start = _heldCast is { } cast && cast.SkillId == skillId ? Math.Max(now, cast.Start) : now;
        if (StunPoe2.WindowOf(effect?.ActiveSkill) is { } window)
            _heavyStunWindow = (skillId, start + window.OpenSeconds,
                window.CloseSeconds is double close ? start + close : double.PositiveInfinity);
        if (effect?.Sets is [var main, ..] && main.Flags.Contains(StunPoe2.NoDecayDuringActionFlag))
        {
            _playerPoise.Decay(Math.Max(1, _maximumLife), start);   // the decay up to the action, before the hold
            _decayHold = (Math.Max(start, _attackFreeAt), main.Stats.GetValueOrDefault(StunPoe2.DecayAfterActionDelayStat) / 1000.0, false);
        }
    }

    // The player's action ends at `now` (a new action, a stun's InterruptActionsForDuration): its window closes and a
    // decay hold counts its delay from here.
    private void CutPlayerAction(double now)
    {
        EndPlayerAction(now);   // the action queue's current action (InstanceSessionPoe2.ActionQueue.cs)
        _heavyStunWindow = null;
        if (_decayHold is { Cut: false } hold) _decayHold = (Math.Min(Math.Min(hold.End, _attackFreeAt), now), hold.Delay, true);
    }

    // A stun's or a freeze's InterruptActionsForDuration: the action in progress goes with its hits not landed and its
    // casts and projectiles not released, and so does the use waiting for it. What has left the player already flies on.
    private void InterruptAttack(double now)
    {
        CancelAttack(now);
        _areaHits.RemoveAll(h => h.At > now);
        _approach = null;
        _attackFreeAt = Math.Min(_attackFreeAt, now);
        _clientActionEnds = Math.Min(_clientActionEnds, now);   // the hits of what flies on name the clone
        _queuedUse = null;   // InstanceSessionPoe2.ActionQueue.cs
        CutPlayerAction(now);
    }

    // Until when the player's heavy stun build-up does not decay (the action's end, or a cancel's, plus the delay).
    private double DecayHeldUntil() => _decayHold is { } h ? (h.Cut ? h.End : Math.Min(h.End, _attackFreeAt)) + h.Delay
        : double.NegativeInfinity;

    // A monster's hit of `damage` on the player (alive after it): physical, melee unless it is a projectile. The stun is
    // kept for the hit's action hit (CarryPlayerStun); here only the server's side of it.
    private IEnumerable<byte[]> StunPlayer(int damage, Poe2Monsters.Attack attack, double now)
    {
        if (!StunMessages || _playerLife <= 0) yield break;
        if (PlayerAilmentImmune(PlayerAilmentPoe2.Stun, now)) yield break;   // a Stone Charm's effect (wave 95)
        double stunDamage = StunPoe2.StunDamage(damage, 0, physical: true, melee: attack.Projectile is null, byPlayer: false);
        double threshold = Math.Max(1, _maximumLife);
        _playerStunTimes.RemoveAll(t => t <= now - StunPoe2.PlayerRecentStunSeconds);
        _playerPoise.NoDecayUntil = DecayHeldUntil();
        var outcome = _playerPoise.Hit(stunDamage, threshold, MonsterRarity.Normal, 0, StunRandom.NextDouble, now,
            canHeavyStun: PlayerHeavyStunnableLocked(now), heavySeconds: StunPoe2.PlayerHeavyStunSeconds,
            lightSeconds: StunPoe2.PlayerLightStunSeconds,
            lightThreshold: threshold * (1 + StunPoe2.PlayerLightThresholdMorePerStun * _playerStunTimes.Count));
        if (outcome == StunPoe2.Outcome.None) yield break;
        _playerStunTimes.Add(now);
        _playerHitStun = outcome;
        // Both stuns go through the client's InterruptActionsForDuration (0x141e601a0): the queued actions are dropped and
        // the current one cancelled, and no action starts until the stun ends. So the attack in progress is lost and the
        // player stands where it is until then (HoldWalk). A held skill's button is still held (the client goes on re-aiming it, live
        // 2026-11-30, and sends no new press after the stun), so the hold stays and goes on when the stun ends (HeldTick);
        // ended here, a held cast stopped for good. The action's heavy stun window goes with it.
        InterruptAttack(now);
        HoldWalk(_playerPoise.StunnedUntil, now);
        if (outcome != StunPoe2.Outcome.Heavy) yield break;
        // is_heavy_stunned on the player for the stun (its stun bar and buff); off at its end (StunTick).
        if (!_heavyStunShown.ContainsKey(PlayerId))
            foreach (var m in InstanceCombatPoe2.PlayerStatsUpdate(PlayerId, [(StunPoe2.IsHeavyStunnedKey, 1)])) yield return m;
        _heavyStunShown[PlayerId] = _playerPoise.StunnedUntil;
    }

    // The monster's action hit on the player (S→C 0x1cd) with the stun its damage just put on the player (StunPlayer): a
    // light stun as flag 0x400 and its milliseconds, a heavy one as the full heavy stun byte, after the player's
    // base_heavy_stun_duration_ms so that the client plays it for as long as the server holds it (the client reads the
    // stat from the target when the hit lands, 0x141e5842e, and takes 1000 ms without it).
    private IEnumerable<byte[]> CarryPlayerStun(byte[] hit)
    {
        var stun = _playerHitStun;
        _playerHitStun = StunPoe2.Outcome.None;
        switch (stun)
        {
            case StunPoe2.Outcome.Light:
                yield return StunPoe2.WithLightStun(hit, (ushort)(StunPoe2.PlayerLightStunSeconds * 1000));
                break;
            case StunPoe2.Outcome.Heavy:
                foreach (var m in InstanceCombatPoe2.PlayerStatsUpdate(PlayerId,
                    [(StunPoe2.BaseHeavyStunDurationKey, (int)(StunPoe2.PlayerHeavyStunSeconds * 1000))])) yield return m;
                // Hit while sprinting: what lifts the client's immunity.
                if (_allHitsStunShown)
                    foreach (var m in InstanceCombatPoe2.PlayerStatsUpdate(PlayerId, [(StunPoe2.AllHitsStunYouKey, 1)])) yield return m;
                // Now, not at the swing's contact: one the client's clip has passed already is kept until the clip's end
                // (0x1422279d0), when the player may not be stunnable any more, and it never falls.
                yield return InstanceSkillsPoe2.PlayedNow(StunPoe2.WithHeavyStun(hit));
                break;
            default:
                yield return hit;
                break;
        }
    }

    // A monster's hit on the player: the damage first (it decides the stun), then the action hit carrying the stun, then
    // the damage's messages, the order the client gets them in.
    private List<byte[]> HitOnPlayer(byte[] hit, IEnumerable<byte[]> damage)
    {
        var dealt = DamageCarryingStun(damage);
        return [.. CarryPlayerStun(hit), .. dealt];
    }

    // A monster's damage on the player, dealt now: its stun is kept for the hit's action hit (CarryPlayerStun). A hit that
    // landed (it set _lastHitAt) knocks a sprinting player down.
    private List<byte[]> DamageCarryingStun(IEnumerable<byte[]> damage)
    {
        _playerHitStun = StunPoe2.Outcome.None;
        double hitBefore = _lastHitAt;
        var dealt = damage.ToList();
        if (dealt.Count > 0 && LastDefence == DefenceOutcome.Hit) dealt.AddRange(SprintFall(hitBefore, _lastHitAt));
        return dealt;
    }

    // The client's side of a monster's stun: the animation for its time, and is_heavy_stunned for a heavy one.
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
        // A stun no action hit carried this frame (an evaded or unsent hit) is not shown, and must not ride on a later hit.
        _playerHitStun = StunPoe2.Outcome.None;
        if (_pausedAt is not null) yield break;
        // The electrocutions (wave 92) and the player's ailments (InstanceSessionPoe2.PlayerAilments.cs).
        foreach (var m in StunBarTick(now).Concat(PlayerAilmentTick(now))) yield return m;
        if (_heavyStunShown.Count == 0) yield break;
        foreach (var (id, until) in _heavyStunShown.ToList())
        {
            if (now < until) continue;
            _heavyStunShown.Remove(id);
            if (id == PlayerId)
                foreach (var m in InstanceCombatPoe2.PlayerStatsUpdate(id, [(StunPoe2.IsHeavyStunnedKey, 0)])) yield return m;
            else yield return InstanceCombatPoe2.StatsUpdate(id, [(StunPoe2.IsHeavyStunnedKey, 0)]);
        }
    }
}
