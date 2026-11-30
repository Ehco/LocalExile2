using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The player's hits timed by the client's animation (PORTING-POE2.md, "Hit timing from animation data", "The player";
/// <see cref="Poe2PlayerClips"/>): an attack or spell lands when the clip the client plays for it reaches its contact.
/// What the data cannot time keeps the earlier share of the action time (<see cref="ContactPoint"/>,
/// <see cref="SpellReleasePoint"/>) and is logged once as a gap (Game_POE2_ANIMATION_CLOCK=0 turns the clock off).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The clips the session times the player's actions with.</summary>
    public Poe2PlayerClips PlayerClips { get; set; } = Poe2PlayerClips.Shared;

    /// <summary>
    /// The seconds after an action's start at which the client's animation of <paramref name="effectId"/> (a
    /// GrantedEffects Id) reaches its contacts, the action lasting <paramref name="seconds"/> (its requested duration);
    /// null when the clock is off or the data has a gap (noted once per class, effect and stance).
    /// </summary>
    private double[]? PlayerContacts(string? effectId, uint skillId, double seconds)
    {
        if (!Poe2AnimationClips.Enabled || effectId is null) return null;
        string what = $"player {ClassRow.ObjectType} {effectId}";
        // A skill the weapon grants by itself: its requested duration is not the cast time the server knows. Live
        // (logs/hit-timing-session1, Withered Wand's Chaos Bolt, CastTime 750 ms): the contact at clip 0.5 s of the
        // 1000 ms clip fired 489-503 ms in, so the client asked about 1 s; where that comes from (0x141a48000's base
        // time vt+0x6f0 / added time vt+0x730 for this skill) is not decoded.
        if (skillId == Poe2StartingSkills.WeaponGrantedSkillId)
        {
            Poe2AnimationClips.NoteGap(what, "a weapon-granted skill's requested duration is not decoded (measured: not its cast time)");
            return null;
        }
        var (t, gap) = PlayerClips.Contact(ClassRow.ObjectType, effectId, MainHand?.Stance, OffHand?.Stance, seconds);
        if (t is null)
        {
            Poe2AnimationClips.NoteGap(what, gap!);
            return null;
        }
        return t.Contacts;
    }

    // The first contact, or the share of the action time the earlier rule used.
    private double PlayerContact(string? effectId, uint skillId, double seconds, double share) =>
        PlayerContacts(effectId, skillId, seconds) is [var first, ..] ? first : seconds * share;

    // The GrantedEffects Id of a player skill: a gem's effect, else the basic attack's (Punch: MeleeUnarmedPlayer; with a
    // weapon Default Attack: MeleePlayer, Poe2StartingSkills).
    private string? PlayerEffectId(uint skillId) =>
        GemAttackOf(skillId) is { } g ? g.Gem.Effect.Id
        : skillId == Poe2StartingSkills.PunchId ? (MainHand?.Weapon is null ? "MeleeUnarmedPlayer" : "MeleePlayer")
        : skillId == Poe2StartingSkills.WeaponGrantedSkillId ? MainHand?.Grants?.Id
        : null;

    // The times of an attack's hits: the clip's contacts when there is one per hit, else the earlier rule's even shares
    // of the action (a count that differs is a gap).
    private double HitTime(double[]? contacts, int k, int count, double swing, double seconds, string? effectId)
    {
        if (contacts is { } c && c.Length == count) return swing + c[k];
        if (contacts is { Length: > 0 } && effectId is not null)
            Poe2AnimationClips.NoteGap($"player {ClassRow.ObjectType} {effectId} hits",
                $"{count} hits against {contacts.Length} contact events (which contact each hit is is not known)");
        return swing + seconds * (k + 1) / (count + 1);
    }
}
