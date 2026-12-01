using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Hits timed by the client's animation clock (PORTING-POE2.md, "Hit timing from animation data"; Poe2AnimationClock,
/// Poe2AnimationClips): a monster's or minion's action lands when the clip the client plays for it reaches its contact
/// (its "contact" event, else its Circle damage pattern's sweep reaching the target), at the client's clip rate, and
/// lasts the clip. A swing the data cannot time keeps the earlier rule and is logged once as a gap (Game_POE2_ANIMATION_CLOCK=0
/// turns the clock off).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The clips the session times its monsters' actions with.</summary>
    public Poe2AnimationClips AnimationClips { get; set; } = Poe2AnimationClips.Shared;

    /// <summary>The action sequence of a server action without one of its own (0xffff, what every monster 0x1c8 carried
    /// before; seed 0xffff picks one fixed entry of each pool).</summary>
    public const ushort NoActionSequence = 0xffff;

    /// <summary>
    /// Whether the monsters' and minions' actions carry their own sequence (env <c>Game_POE2_ACTION_SEQUENCES=0</c>: all
    /// 0xffff, as before). GGG's servers number them (PoE1 live 2026-10-30, ranged-monster-actions-port.md: a Sand
    /// Spitter's spits 0x80bc, 0x80bd, …, its hits carrying the spit's sequence). The client copies the 0x1c8's u16 to the
    /// action's +0x122 (0x142159684) and seeds the clip choice with it (0x141e64460 / 0x141e63e00, the request's +8), so
    /// a monster plays the whole variety of its pool; the server's prediction (<see cref="Poe2AnimationClips.Swing"/>)
    /// draws with the same seed.
    /// </summary>
    public static bool ActionSequences { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_ACTION_SEQUENCES") != "0";

    private readonly Dictionary<uint, ushort> _actionSequences = [];

    /// <summary>
    /// The sequence of the next action of object <paramref name="objectId"/>: its own counter with bit 15 set, as GGG's
    /// (0x80bc, 0x80bd, … on one monster), 0x8001 to 0xfffe and round again (0xffff stays "none"); 0xffff with
    /// <see cref="ActionSequences"/> off. The counter's start on GGG's servers is not known (any value seeds the same way).
    /// </summary>
    private ushort NextActionSequence(uint objectId)
    {
        int n = _actionSequences.GetValueOrDefault(objectId) % 0x7ffe + 1;
        _actionSequences[objectId] = (ushort)n;
        return ActionSequence(n);
    }

    /// <summary>The sequence of an object's <paramref name="n"/>-th action (1-based), as <see cref="NextActionSequence"/>
    /// numbers them.</summary>
    public static ushort ActionSequence(int n) => ActionSequences ? (ushort)(0x8000 | ((n - 1) % 0x7ffe + 1)) : NoActionSequence;

    /// <summary>The sequence a monster's melee action hit (0x1cd) carries: with the clock, the sequence of the swing it
    /// belongs to (kind 0x11, apply now and matched to that action: PoE1's 0x1af kind 3 "process now"), sent at the
    /// clip's contact; without it, none (kind 0x01), as before.</summary>
    private ushort? MeleeHitSequence(int i) => Poe2AnimationClips.Enabled ? _monsterStates[i].SwingSequence : null;

    /// <summary>
    /// When an action of <paramref name="monster"/> that plays ACT key <paramref name="key"/> lands and how long it lasts
    /// (seconds from its start at action speed 1), its swing aimed from <paramref name="at"/> at <paramref name="target"/>
    /// and started with action sequence <paramref name="sequence"/> (the clip choice's seed); null when the clock is off or
    /// the data has a gap (noted once per variety and key).
    /// </summary>
    private (double Contact, double Duration)? ClockedAction(Poe2Monster monster, string? key, (int X, int Y) at,
        (int X, int Y) target, int attackMs, bool melee, ushort sequence) =>
        ClockedSwing(monster, key, at, target, attackMs, melee, sequence) is { } t ? (t.ContactSeconds, t.DurationSeconds) : null;

    // The same with the clip's whole timing (every contact event: a boss barrage's releases).
    private Poe2AnimationClips.SwingTiming? ClockedSwing(Poe2Monster monster, string? key, (int X, int Y) at,
        (int X, int Y) target, int attackMs, bool melee, ushort sequence)
    {
        if (!Poe2AnimationClips.Enabled || monster.Variety is not { } v) return null;
        if (key is null)
        {
            Poe2AnimationClips.NoteGap($"{v.Id}", "the skill names no Animation key in the clips file");
            return null;
        }
        var d = ((double)target.X - at.X, (double)target.Y - at.Y);
        var (t, gap) = AnimationClips.Swing(v.Id, key, sequence, monster.Object.Model, d, d, attackMs / 1000.0, melee);
        if (t is null)
        {
            Poe2AnimationClips.NoteGap($"{v.Id} {key}", gap!);
            return null;
        }
        return t;
    }

    // The ACT key of a variety's GrantedEffects row (its melee: Melee; the sling: Snipe).
    private string? AnimationKeyOf(Poe2Monster monster, int effect) =>
        monster.Variety is { } v && effect >= 0 ? AnimationClips.KeyOf(v.Id, effect) : null;

    // The i-th monster's swing in progress on the clock: settles its rate (its action speed; 0 while frozen) and
    // derives its hit and its end from the clip's contact and length (the Actor body's progress factor applies to the
    // swing under way, as PoE1's 0x141ea3840 does).
    private void RetimeSwing(int i, double now)
    {
        var s = _monsterStates[i];
        if (s.Clock is not { } clock) return;
        clock.SetRate(now, IsMonsterFrozen(i, now) ? 0 : MonsterActionSpeed(i, now));
        if (s.Hit is not null) s.Hit = clock.Deadline(s.ClockContact);
        double end = clock.Deadline(s.ClockDuration);
        s.FreeAt = s.NextDecision = end;
        if (now >= end) s.Clock = null;
    }
}
