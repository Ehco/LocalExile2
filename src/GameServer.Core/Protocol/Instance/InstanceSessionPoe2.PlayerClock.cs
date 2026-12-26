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
        Func<Poe2AttackTime.HandTag, double>? durationOfHand = null, int? chainPart = null)
    {
        if (!Poe2AnimationClips.Enabled || effectId is null) return null;
        string what = $"player {ClassRow.ObjectType} {effectId}";
        // The client asks for the duration its skill's stats give (0x141a48000; InstanceGemsPoe2.CastTimeStats): the
        // records now carry the cast time and speed the server's `seconds` is made of. Before, a record without
        // virtual_base_spell_cast_time_ms made every spell (and the weapon-granted Chaos Bolt) ask for 1.0 s.
        var (t, gap) = PlayerClips.Contact(ClassRow.ObjectType, effectId, MainHand?.Stance, OffHand?.Stance, seconds, durationOfHand, chainPart, scaleSlow: Poe2Build.Is100);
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
        var (t, _) = PlayerClips.Contact(ClassRow.ObjectType, effectId, MainHand?.Stance, OffHand?.Stance, seconds, scaleSlow: Poe2Build.Is100);
        return t?.ContactAt is { } p ? (p.X, p.Y) : null;
    }

    /// <summary>How the clip of a slam carries the player and how far in front of it the contact is (cells), or null when
    /// the data has no such clip.</summary>
    private (Poe2PlayerClips.Travel Travel, double Contact)? PlayerTravel(string effectId, double seconds)
    {
        if (!Poe2AnimationClips.Enabled) return null;
        var (t, _) = PlayerClips.Contact(ClassRow.ObjectType, effectId, MainHand?.Stance, OffHand?.Stance, seconds, scaleSlow: Poe2Build.Is100);
        return t is { Travel: { } travel, ContactAt: { } at } ? (travel, Math.Max(0, -at.Y) / UnitsPerCell) : null;
    }

    // The first contact, or the share of the action time the earlier rule used.
    private double PlayerContact(string? effectId, uint skillId, double seconds, double share,
        Func<Poe2AttackTime.HandTag, double>? durationOfHand = null) =>
        PlayerContacts(effectId, skillId, seconds, durationOfHand) is [var first, ..] ? first : seconds * share;

    // The GrantedEffects Id of a player skill: a gem's effect; the weapon's own basic attack and Punch take the Melee
    // key (MeleeUnarmedPlayer without a weapon, MeleePlayer with one: the stance picks the weapon's clips); the
    // weapon's granted spell (the wand's Chaos Bolt) its gem. Null for the dodge roll or an unknown skill.
    private string? PlayerEffectId(uint skillId) =>
        GemAttackOf(skillId) is { } g ? g.Gem.Effect.Id
        : skillId == Poe2StartingSkills.PunchId || skillId == Poe2StartingSkills.WeaponAttackId
            ? (MainHand?.Weapon is null ? "MeleeUnarmedPlayer" : "MeleePlayer")
        : skillId == Poe2StartingSkills.WeaponGrantedSkillId ? ReflectionGem?.Effect.Id ?? MainHand?.Grants?.Id
        : null;

    // The times of an attack's hits: the clip's contacts at once when it has one per hit; otherwise its first contact
    // for the first hit and its last for the last (Rolling Slam: two hits against the rolling_slam clips' three contact
    // events) with the middle ones spread, instead of even shares of the action time; fewer contacts than hits, or
    // none, keeps the earlier even shares (a gap).
    private double HitTime(double[]? contacts, int k, int count, double swing, double seconds, string? effectId)
    {
        if (HitContact(contacts, k, count) is double at) return swing + at;
        if (contacts is { Length: > 0 } && effectId is not null)
            Poe2AnimationClips.NoteGap($"player {ClassRow.ObjectType} {effectId} hits",
                $"{count} hits against {contacts.Length} contact events (the clip has fewer contacts than the hits)");
        return swing + seconds * (k + 1) / (count + 1);
    }

    /// <summary>
    /// The contact (seconds after the action starts) of hit <paramref name="k"/> of <paramref name="count"/> from a
    /// clip's contacts: the same one when there is one per hit; with more contacts than hits the first on the first
    /// contact and the last on the last, the ones between spread evenly over the contacts; null when there are fewer
    /// contacts than hits or none (the caller keeps the earlier share).
    /// </summary>
    internal static double? HitContact(double[]? contacts, int k, int count)
    {
        if (contacts is not { Length: > 0 } c || c.Length < count || count <= 0) return null;
        if (c.Length == count) return c[k];
        if (count == 1) return c[0];
        int index = (int)Math.Round(k * (c.Length - 1) / (double)(count - 1), MidpointRounding.AwayFromZero);
        return c[Math.Clamp(index, 0, c.Length - 1)];
    }
}
