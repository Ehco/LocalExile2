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

    /// <summary>The ACT key the client plays for a monster's plain melee whose GrantedEffects row names no Animation
    /// (the ActiveSkills "melee" effects 1195–1199 and the like: 177 of the 250 varieties with a melee in
    /// monster-varieties.json): Animation.datc64 row 1, "Melee". Live 2026-12-01 (logs/combat-client-20261201b.log,
    /// poe2-hit-timing.js on PlayAnimation 0x141e66040): every 0x1c8 of such a skill asked row 1 (307 swings started at
    /// once; the 280 the client first walked into range asked row 4, Run, then row 1), and the contact or trail the clip
    /// fired was that variety's Melee pool entry picked by <see cref="Poe2AnimationClock.Select"/> with the action's
    /// sequence (80 of 80). Before, such a swing had no key, so it was a clock gap timed by the averaged contactMs (a
    /// Werewolf Prowler's 727 ms where its attack_01 hits at 697 and its attack_02 at 758).</summary>
    public const string DefaultMeleeKey = "Melee";

    /// <summary>Whether a monster's melee hit on the player goes to the client queued (0x1cd kind bit 0 clear, the swing's
    /// own sequence: <see cref="InstanceSkillsPoe2.ActionHit"/>) when the swing is timed by its clip's "contact" event,
    /// two server frames before that contact, so that the client plays it at the frame its own animation reaches the
    /// contact (0x141a487a0 → 0x14197d780), however late the client started the swing (live 2026-12-01: 280 of 870
    /// monster actions started only after the client walked the monster into range first, median 230 ms, up to 2 s,
    /// and their hits played that much before the visible strike). Env Game_POE2_MONSTER_HIT_SYNC=0 turns it off (the
    /// hit then applies at once at the server's contact, as before).</summary>
    public static bool MonsterHitSync { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MONSTER_HIT_SYNC") != "0";

    /// <summary>How long before its contact a queued melee hit is decided and sent (seconds): two server frames. The client
    /// handles a frame's messages before it advances its animations (Agents/docs/protocol/07 §6), and the clip of an action
    /// read in a frame already advances in that frame, so it runs one frame ahead of the server's count from the 0x1c8:
    /// live 2026-12-01 the contact events fired 0–8 ms before their clip time after the 0x1c8 was read (a Werewolf
    /// Prowler's 697 ms contact at 689 ms, the read of the server's next frame 693 ms in). A hit in the server frame two
    /// before the contact's is therefore read before the frame whose advance fires the contact.</summary>
    public const double QueuedHitLeadSeconds = 2 * FrameMs / 1000.0;

    // A swing's timing on the clock and whether its hit is the clip's "contact" event (what a queued hit waits for).
    private (double Contact, double Duration, bool ByContactEvent)? ClockedHit(Poe2Monster monster, string? key, (int X, int Y) at,
        (int X, int Y) target, int attackMs, bool melee, ushort sequence) =>
        ClockedSwing(monster, key, at, target, attackMs, melee, sequence) is { } t
            ? (t.ContactSeconds, t.DurationSeconds, t.Source == "contact") : null;

    // Whether the i-th monster's melee hit on the player, timed as `clocked`, goes queued (MonsterHitSync).
    private bool QueuesHit(int i, bool byContactEvent, uint? target) =>
        MonsterHitSync && MonsterHitEvent && byContactEvent && target is null && MeleeHitSequence(i) is { } q && q != NoActionSequence;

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

    // How long the i-th monster's action that plays ACT key `key` lasts on the client (seconds at action speed 1), its clip
    // timed or not (Poe2AnimationClips.ActionSeconds); 0 when the clock is off or the clips do not know it.
    private double ClipSecondsOf(int i, string? key, double seconds, ushort sequence) =>
        Poe2AnimationClips.Enabled && key is not null && _monsters[i].Variety is { } v
            && AnimationClips.ActionSeconds(v.Id, key, sequence, _monsters[i].Object.Model, seconds) is double s ? s : 0;

    // The ACT key of a variety's GrantedEffects row (its melee: Melee; the sling: Snipe).
    private string? AnimationKeyOf(Poe2Monster monster, int effect) =>
        monster.Variety is { } v && effect >= 0
            ? AnimationClips.KeyOf(v.Id, effect) ?? (effect == v.AttackEffect && AnimationClips.HasVariety(v.Id) ? DefaultMeleeKey : null)
            : null;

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
