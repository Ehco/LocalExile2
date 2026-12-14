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
    /// Werewolf Prowler's 727 ms where its attack_01 hits at 697 and its attack_02 at 758). The code: an attack action's
    /// row (0x141a4df00, called from the action start 0x141a4a500 through 0x141a48200 / 0x141a4ef50) is the skill's
    /// GrantedEffects Animation when it names one, else the action class's vtable +0x720 (the Melee class 0x14321e7c0:
    /// 0x140108820, 1), else Channel (93) for a channelled skill (+0x300), SpellAreaOfEffect (33) for a spell (+0x10 = 1),
    /// Melee for an attack, Idle otherwise. A row the ACT lacks then falls back through Animation.dat
    /// (<see cref="Poe2AnimationClips.PlayedKey"/>).</summary>
    public const string DefaultMeleeKey = "Melee";

    /// <summary>Whether a monster's melee hit on the player goes to the client queued (0x1cd kind bit 0 clear, the swing's
    /// own sequence: <see cref="InstanceSkillsPoe2.ActionHit"/>) when the swing is timed by its clip's "contact" event or
    /// by its damage pattern's sweep (<see cref="ClientPlaysQueued"/>), two server frames before that moment, so that the
    /// client plays it at the frame its own animation reaches the contact or its own sweep reaches the player, however
    /// late the client started the swing (live 2026-12-01: 280 of 870 monster actions started only after the client
    /// walked the monster into range first, median 230 ms, up to 2 s, and their hits played that much before the visible
    /// strike). The damage's messages (the life update first) follow at the server's strike (<see cref="MeleeHitOnPlayer"/>).
    /// Env Game_POE2_MONSTER_HIT_SYNC=0 turns it off (the hit then applies at once at the server's contact, as before).</summary>
    public static bool MonsterHitSync { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MONSTER_HIT_SYNC") != "0";

    /// <summary>How long before its contact a queued melee hit is decided and sent (seconds): two server frames. The client
    /// handles a frame's messages before it advances its animations (Agents/docs/protocol/07 §6), and the clip of an action
    /// read in a frame already advances in that frame, so it runs one frame ahead of the server's count from the 0x1c8:
    /// live 2026-12-01 the contact events fired 0–8 ms before their clip time after the 0x1c8 was read (a Werewolf
    /// Prowler's 697 ms contact at 689 ms, the read of the server's next frame 693 ms in). A hit in the server frame two
    /// before the contact's is therefore read before the frame whose advance fires the contact.</summary>
    public const double QueuedHitLeadSeconds = 2 * FrameMs / 1000.0;

    // A swing's timing on the clock and whether the client plays a queued hit at that moment of its own (ClientPlaysQueued).
    private (double Contact, double Duration, bool Queueable)? ClockedHit(Poe2Monster monster, string? key, (int X, int Y) at,
        (int X, int Y) target, int attackMs, bool melee, ushort sequence, bool meleeAction = true) =>
        ClockedSwing(monster, key, at, target, attackMs, melee, sequence) is { } t
            ? (t.ContactSeconds, t.DurationSeconds, ClientPlaysQueued(t.Source, meleeAction)) : null;

    /// <summary>
    /// Whether the client plays a monster's queued hit (0x1cd kind 0x10) at the moment the server timed the swing by
    /// (<paramref name="source"/>, <see cref="Poe2AnimationClips.SwingTiming.Source"/>):
    /// <list type="bullet">
    /// <item>"contact": the clip's contact event runs the attack action's hit (0x141a487a0, the vtable +0x7b0 of the Melee
    /// class 0x14321e7c0 and of the other attack actions) → 0x14197d780, which plays the queued entries of the action's
    /// sequence and index whose count is the action's hit counter (+0x141, then incremented; the queue compares
    /// sequence, index and count, 0x141993040);</item>
    /// <item>"sweep", for the Melee class (<paramref name="meleeAction"/>): its swing driver (0x141a1ade0) pushes the
    /// pattern's shape for the frame's progress range, each entity the shape takes is recorded once per pattern
    /// (0x141a166c0, 0x141a17b60) and handed to vtable +0x838 (0x141a16550), which calls +0x840 (0x141a162a0) →
    /// 0x141a4d810 → 0x14197d6b0 (twice for a two-handed swing, 0x141a4ecb0 = 3): that plays the queued entry of the
    /// action's sequence, index and count for that very target (0x14198d720 finds it by target +0x94 too) without moving
    /// the counter. So a sweep plays the player's queued hit in the frame its own sweep reaches the player.</item>
    /// </list>
    /// A queued hit the action never reaches waits for the action's end (0x141e53890) or its clone's removal
    /// (0x141e5a7c0). (The damage-pattern step named 0x141a20110 before is not this: it is one skill's area check,
    /// called only from 0x14159f810, that plays a square round a cell.)
    /// </summary>
    internal static bool ClientPlaysQueued(string source, bool meleeAction) =>
        source == "contact" || source == "sweep" && meleeAction;

    // Whether the i-th monster's melee hit on the player, timed as `clocked`, goes queued (MonsterHitSync).
    private bool QueuesHit(int i, bool queueable, uint? target) =>
        MonsterHitSync && MonsterHitEvent && queueable && target is null && MeleeHitSequence(i) is { } q && q != NoActionSequence;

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
        // The sweep turns from the client's own facing (Poe2AnimationClock.SwingFacing: the 0x1c8's target cell less the
        // monster's, scaled to its attack distance and rounded) and reaches by its melee range (MeleeRange: the actor's
        // scale, its size and the player's body).
        var toTarget = (target.X - at.X, target.Y - at.Y);
        var facing = Poe2AnimationClock.SwingFacing(toTarget, v.MaximumAttackDistance);
        var reach = new Poe2AnimationClock.Reach(v.ModelSizeMultiplier / 100.0, v.ObjectSize, Poe2ClientReach.Player);
        var (t, gap) = AnimationClips.Swing(v.Id, key, sequence, monster.Object.Model, facing, toTarget, attackMs / 1000.0, melee, reach);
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
