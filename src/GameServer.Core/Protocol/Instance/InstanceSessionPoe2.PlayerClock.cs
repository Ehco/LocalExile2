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
    private double[]? PlayerContacts(string? effectId, uint skillId, double seconds,
        Func<Poe2AttackTime.HandTag, double>? durationOfHand = null)
    {
        if (!Poe2AnimationClips.Enabled || effectId is null) return null;
        string what = $"player {ClassRow.ObjectType} {effectId}";
        // The client asks for the duration its skill's stats give (0x141a48000; InstanceGemsPoe2.CastTimeStats): the
        // records now carry the cast time and speed the server's `seconds` is made of. Before, a record without
        // virtual_base_spell_cast_time_ms made every spell (and the weapon-granted Chaos Bolt) ask for 1.0 s.
        var (t, gap) = PlayerClips.Contact(ClassRow.ObjectType, effectId, MainHand?.Stance, OffHand?.Stance, seconds, durationOfHand);
        if (t is null)
        {
            Poe2AnimationClips.NoteGap(what, gap!);
            return null;
        }
        return t.Contacts;
    }

    /// <summary>
    /// Where the contact of the clip the client plays for <paramref name="effectId"/> is (the event's model-space x, y:
    /// player-clips.json "contactAt"), or null when the data has none (a file written before it, or clips that may play
    /// put it in different places). The projectiles of a skill with projectile_uses_contact_position start there
    /// (<see cref="Poe2Projectiles.Fire"/>).
    /// </summary>
    private (float X, float Y)? PlayerContactAt(string? effectId, double seconds)
    {
        if (effectId is null) return null;
        var (t, _) = PlayerClips.Contact(ClassRow.ObjectType, effectId, MainHand?.Stance, OffHand?.Stance, seconds);
        return t?.ContactAt is { } p ? (p.X, p.Y) : null;
    }

    /// <summary>How the clip of a slam carries the player and how far in front of it the contact is (cells), or null when
    /// the data has no such clip.</summary>
    private (Poe2PlayerClips.Travel Travel, double Contact)? PlayerTravel(string effectId, double seconds)
    {
        if (!Poe2AnimationClips.Enabled) return null;
        var (t, _) = PlayerClips.Contact(ClassRow.ObjectType, effectId, MainHand?.Stance, OffHand?.Stance, seconds);
        return t is { Travel: { } travel, ContactAt: { } at } ? (travel, Math.Max(0, -at.Y) / UnitsPerCell) : null;
    }

    // The first contact, or the share of the action time the earlier rule used.
    private double PlayerContact(string? effectId, uint skillId, double seconds, double share,
        Func<Poe2AttackTime.HandTag, double>? durationOfHand = null) =>
        PlayerContacts(effectId, skillId, seconds, durationOfHand) is [var first, ..] ? first : seconds * share;

    // The GrantedEffects Id of a player skill: a gem's effect, else the basic attack's (Punch: MeleeUnarmedPlayer; with a
    // weapon Default Attack: MeleePlayer, Poe2StartingSkills).
    private string? PlayerEffectId(uint skillId) =>
        GemAttackOf(skillId) is { } g ? g.Gem.Effect.Id
        : skillId == Poe2StartingSkills.PunchId ? (MainHand?.Weapon is null ? "MeleeUnarmedPlayer" : "MeleePlayer")
        : skillId == Poe2StartingSkills.WeaponGrantedSkillId ? ReflectionGem?.Effect.Id ?? MainHand?.Grants?.Id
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
