using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The fall of a player hit while sprinting (PORTING-POE2.md, "Hit while sprinting"; build 1.0.1). The game's own text
/// (KeywordPopups "Sprint"): "If you are Hit while Sprinting you will be Heavily Stunned, causing you to fall over."
/// <list type="bullet">
/// <item><b>Which hits.</b> Every hit, whatever its damage (the buff sprint_heavy_stunnable grants all_hits_stun_you), one
/// the energy shield takes whole too. Not damage over time, which is no hit, nor an evaded or blocked hit.</item>
/// <item><b>When.</b> Not in the sprint's first moments (minimum_sprint_period grants must_sprint, which takes
/// all_hits_stun_you back; Character.ot dodge_roll_sprint_minimum_time_ms = 100), and still shortly after its end
/// (sprint_end_stun_linger_duration_ms = 200). That these two buffs last just as long is read from the stats' names.</item>
/// <item><b>What the client plays.</b> The player's heavy stun (<see cref="CarryPlayerStun"/>): the monster's 0x1cd with a
/// full heavy stun byte. The client drops it on a player unless all_hits_stun_you is 1 (0x142228ad0), then plays
/// HeavyStunForward, whose clip is the fall itself (Character.act: knockdown_running_*_01 of base_sprint.atl), for the
/// player's base_heavy_stun_duration_ms, 3 s. No action starts until then, the dodge roll neither.</item>
/// <item><b>At once.</b> A melee hit goes out before its swing's contact and waits for it on the client. One that comes after
/// the contact waits for the clip's end, when the player may be immune again, and the client walked on through 13 of the 14
/// falls recorded live on 2026-12-26. So this one is played when it arrives (<see cref="InstanceSkillsPoe2.PlayedNow"/>).</item>
/// </list>
/// It needs no switch: Game_POE2_STUN turns on the stuns by a hit's size only.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>How long a hit does not knock the player down once the sprint has started, and how long it still does after
    /// the sprint's end, in seconds (Character.ot).</summary>
    public const double SprintMinimumSeconds = 0.1, SprintStunLingerSeconds = 0.2;

    /// <summary>Unwavering Stance (KeywordPopups): "Hits taken while Sprinting only cause 35% Heavy Stun buildup".</summary>
    public const double UnwaveringStanceSprintBuildup = 0.35;

    // From when a hit knocks the sprinting player down, and until when after the sprint's end; whether the client has
    // all_hits_stun_you (from the fall's hit until the player stands again).
    private double _sprintFallFrom, _sprintFallUntil;
    private bool _allHitsStunShown;

    // Whether a hit knocks the player down now. A roll started while sprinting has its dodge window and its own sprint_start.
    private bool FallsWhenHit(double now) =>
        (_sprinting ? now >= _sprintFallFrom : now < _sprintFallUntil)
        && now >= _rolledAt + SprintStartDelay + SprintMinimumSeconds;

    // What keeps a sprinting player on its feet. `hitBefore`: the last hit before this one ("if you've been Hit Recently").
    private bool KeepsFeetWhenHit(Dictionary<string, int> stats, double hitBefore, double now) =>
        PlayerHeavyStunnableOverride == false || PlayerAilmentImmune(PlayerAilmentPoe2.Stun, now)
        || S(stats, "cannot_be_heavy_stunned") != 0 || S(stats, "cannot_be_heavy_stunned_while_sprinting") != 0
        || S(stats, "cannot_be_heavy_stunned_while_sprinting_if_hit_recently") != 0 && now - hitBefore < RecentSeconds;

    // A monster's hit that landed on the player at `now` (DamageCarryingStun): the fall, put on the hit's 0x1cd as a heavy
    // stun, with what else the client is told. Empty when the player stays up.
    private List<byte[]> SprintFall(double hitBefore, double now)
    {
        if (_playerLife <= 0 || !FallsWhenHit(now)) return [];
        var stats = CombatStatsLocked(now);
        if (KeepsFeetWhenHit(stats, hitBefore, now)) return [];
        // A full bar whatever the damage (none while the player already lies there).
        double threshold = Math.Max(1, _maximumLife);
        double share = S(stats, "keystone_unwavering_stance") != 0 ? UnwaveringStanceSprintBuildup : 1;
        if (_playerPoise.Hit(threshold * share, threshold, MonsterRarity.Normal, 0, StunRandom.NextDouble, now, canLightStun: false,
            heavySeconds: StunPoe2.PlayerHeavyStunSeconds) != StunPoe2.Outcome.Heavy) return [];
        _playerStunTimes.Add(now);
        (_playerHitStun, _allHitsStunShown) = (StunPoe2.Outcome.Heavy, true);
        var sent = new List<byte[]>(EndSprint(now));
        (_rollHeldSince, _sprintFallUntil) = (null, now);
        // As StunPlayer: the actions go, the player stays where it is, its direction kept.
        EndRollForSprint(now);
        InterruptAttack(now);
        HoldWalk(_playerPoise.StunnedUntil, now);
        sent.AddRange(InstanceCombatPoe2.PlayerStatsUpdate(PlayerId, [(StunPoe2.IsHeavyStunnedKey, 1)]));
        _heavyStunShown[PlayerId] = _playerPoise.StunnedUntil;   // off again in StunTick
        return sent;
    }

    // The player stands again (or its stun was lifted): all_hits_stun_you off.
    private IEnumerable<byte[]> SprintFallTick(double now)
    {
        if (!_allHitsStunShown || _playerPoise.HeavyStunned(now)) return [];
        _allHitsStunShown = false;
        return InstanceCombatPoe2.PlayerStatsUpdate(PlayerId, [(StunPoe2.AllHitsStunYouKey, 0)]);
    }

    // A resurrected player is not stunned any more; its stats go off in the next frame.
    private void LiftPlayerStun(double now)
    {
        if (!_playerPoise.Stunned(now)) return;
        _playerPoise.StunnedUntil = now;
        Walk.PauseUntil(now);
        if (_heavyStunShown.ContainsKey(PlayerId)) _heavyStunShown[PlayerId] = now;
    }
}
