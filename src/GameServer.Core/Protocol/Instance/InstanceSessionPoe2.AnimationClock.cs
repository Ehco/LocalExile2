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

    /// <summary>The action sequence the server's monster 0x1c8 carries (<see cref="InstanceSkillsPoe2.ActionStarted"/>),
    /// which seeds the client's clip choice (selector 0x141e64460 reads it from the request's +8).</summary>
    public const ushort MonsterActionSequence = 0xffff;

    /// <summary>The sequence a monster's melee action hit (0x1cd) carries: with the clock, the monster's own action
    /// sequence (kind 0x11, apply now and matched to that action: PoE1's 0x1af kind 3 "process now"), sent at the clip's
    /// contact; without it, none (kind 0x01), as before.</summary>
    private static ushort? MeleeHitSequence => Poe2AnimationClips.Enabled ? MonsterActionSequence : null;

    /// <summary>
    /// When an action of <paramref name="monster"/> that plays ACT key <paramref name="key"/> lands and how long it lasts
    /// (seconds from its start at action speed 1), its swing aimed from <paramref name="at"/> at <paramref name="target"/>;
    /// null when the clock is off or the data has a gap (noted once per variety and key).
    /// </summary>
    private (double Contact, double Duration)? ClockedAction(Poe2Monster monster, string? key, (int X, int Y) at,
        (int X, int Y) target, int attackMs, bool melee)
    {
        if (!Poe2AnimationClips.Enabled || monster.Variety is not { } v) return null;
        if (key is null)
        {
            Poe2AnimationClips.NoteGap($"{v.Id}", "the skill names no Animation key in the clips file");
            return null;
        }
        var d = ((double)target.X - at.X, (double)target.Y - at.Y);
        var (t, gap) = AnimationClips.Swing(v.Id, key, MonsterActionSequence, monster.Object.Model, d, d, attackMs / 1000.0, melee);
        if (t is null)
        {
            Poe2AnimationClips.NoteGap($"{v.Id} {key}", gap!);
            return null;
        }
        return (t.ContactSeconds, t.DurationSeconds);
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
