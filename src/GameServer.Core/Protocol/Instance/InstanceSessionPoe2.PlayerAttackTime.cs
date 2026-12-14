using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The player's attacks timed and walked up to as the client does them (PORTING-POE2.md, "Hit timing from animation
/// data", "The player", *The attack duration* and *The player's melee reach*):
/// <list type="bullet">
/// <item>the time is the duration the client asks the swing's animation for (<see cref="Poe2AttackTime"/>): the base of
/// the hand the client picks (0x141a4ef50) over the speed the skill record carries
/// (<see cref="InstanceGemsPoe2.AttackTimeStats"/>), plus total_attack_time_+_ms;</item>
/// <item>the walk-up to a monster ends where the client's range test first holds (<see cref="Poe2ClientReach.InRange"/>,
/// 0x141dd8ed0 → 0x141dd92e0, with the player's body 0/4/3 and the monster's ObjectSize), its maximum the Melee
/// action's +0x228 (<see cref="Poe2ClientReach.PlayerMeleeMaximumDistance"/>) and its step +0x258. Before, the server
/// stopped at the weapon range / 10.87 + <see cref="ReachSlack"/> (about 3 cells for a punch) where the client stopped at
/// 10 (live 2026-11-29: 9 Punch walk-ins on size-3 Rotting Guards stopped at d² 58–100, none past (8 − 1 + 3)²).</item>
/// </list>
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>The player's melee walk-up and reach follow the client's range test (on; env
    /// Game_POE2_PLAYER_CLIENT_REACH=0 goes back to the weapon range in world units plus <see cref="ReachSlack"/>).</summary>
    public bool PlayerClientReach { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_PLAYER_CLIENT_REACH") != "0";

    /// <summary>The time of a player attack and the duration its clip parts ask for by the hand they name.</summary>
    private sealed record AttackClock(double Seconds, Func<Poe2AttackTime.HandTag, double> ByHand);

    // Whether the off hand can use the skill: it holds a weapon (a shield or a focus has no weapon values) that the gem's
    // weapon requirement takes (the server's AttacksPoe2.WeaponAllows, not the client's 0x141e94880, which is not ported);
    // a basic attack takes a weapon in the off hand (every off-hand weapon is a one-handed melee weapon).
    private bool OffHandUsable(uint skillId) =>
        OffHandWeapon is { Weapon: not null } off && (GemAttackOf(skillId) is not { } g || AttacksPoe2.WeaponAllows(g.Gem, off.Wieldable ?? 0));

    // Whether the main hand's item can use the skill: an empty hand never does (0x141a4ed30: 0x77, no item); a refused
    // gem attack was refused before it got here.
    private bool MainHandUsable => MainHand?.Weapon is not null;

    /// <summary>
    /// The player attack's time as the client asks for it: the main hand's base (<paramref name="weapon"/>'s, from the
    /// record) or the off hand's by <see cref="Poe2AttackTime.UsesMainHand"/> with the player's action sequence (0xffff,
    /// <see cref="InstanceHeldPoe2.ServerSequence"/>), at the gem's and its supports' speed.
    /// </summary>
    private AttackClock PlayerAttackClock(uint skillId, AttackPoe2 weapon, Poe2Gems.Combat? combat)
    {
        bool main = MainHandUsable, off = OffHandUsable(skillId);
        int offMs = OffHandWeapon?.Weapon?.AttackMs ?? 0;   // 0: the client's own 1.0 s ("missing attack duration")
        double Of(Poe2AttackTime.HandTag tag) => AttacksPoe2.AttackSeconds(
            Poe2AttackTime.UsesMainHand(tag, main, off, InstanceHeldPoe2.ServerSequence) ? weapon.AttackMs : offMs, combat);
        return new(Of(Poe2AttackTime.HandTag.None), Of);
    }

    /// <summary>The Melee action's maximum distance for the player (cells): the hands' maximum attack distance plus the
    /// gem's attack_maximum_action_distance_+ (<see cref="Poe2ClientReach.PlayerMeleeMaximumDistance"/>; the area
    /// modifier is 100: the records carry no total_skill_area_of_effect_radius_+%_including_final).</summary>
    private int PlayerMeleeMaximum(uint skillId, AttackPoe2 weapon, Poe2Gems.Combat? combat)
    {
        int hands = Poe2AttackTime.Hands(MainHandUsable, OffHandUsable(skillId));
        int hand = Poe2ClientReach.HandMaximumDistance(hands, weapon.Range, OffHandWeapon?.Weapon?.Range ?? 0);
        return Poe2ClientReach.PlayerMeleeMaximumDistance(hand, combat?.AddedReach ?? 0);
    }

    // The gem's melee_conditional_step_distance (its main stat set's constant, else the level's), 0 without.
    private int PlayerMeleeStep(uint skillId, Poe2Gems.Combat? combat)
    {
        const string stat = "melee_conditional_step_distance";
        if (GemAttackOf(skillId) is not { } g) return 0;
        int raw = combat?.Sets?.FirstOrDefault(s => s.Set == 0)?.Stats.GetValueOrDefault(stat) is > 0 and var c ? c
            : g.Gem.Effect.Sets is [var set, ..] ? set.Stats.GetValueOrDefault(stat) : 0;
        return Poe2ClientReach.MeleeStepDistance(raw, AttacksPoe2.SpeedPercent(combat));
    }

    /// <summary>
    /// The farthest (cells, centre to centre) the player swings at the i-th monster from without walking: the client's
    /// range test (<see cref="Poe2ClientReach.Reach"/>) with the player's body against the monster's, the Melee maximum
    /// and the step. Without <see cref="PlayerClientReach"/>, the weapon range in world units plus
    /// <see cref="ReachSlack"/>, as before.
    /// </summary>
    private double PlayerMeleeReach(uint skillId, AttackPoe2 weapon, Poe2Gems.Combat? combat, int monster)
    {
        if (!PlayerClientReach) return (weapon.Range + Math.Max(0, combat?.AddedReach ?? 0)) / UnitsPerCell + ReachSlack;
        return Poe2ClientReach.Reach(PlayerMeleeMaximum(skillId, weapon, combat), Poe2ClientReach.Player, MonsterBody(monster),
            PlayerMeleeStep(skillId, combat));
    }

    // Where the walk-up to the i-th monster stops and when: the first point on the line from `from` within `reach`
    // (the client walks until its range test holds; its path round walls and bodies is not replayed).
    private ((int X, int Y) Stop, double Arrive, double Distance) WalkUp((int X, int Y) from, (int X, int Y) target, double reach, double now)
    {
        double dx = target.X - from.X, dy = target.Y - from.Y, distance = Math.Sqrt(dx * dx + dy * dy);
        double walk = Math.Max(0, distance - reach);
        var stop = walk <= 0 ? from : ((int)Math.Round(from.X + dx * walk / distance), (int)Math.Round(from.Y + dy * walk / distance));
        return (stop, now + walk / _walkSpeed, distance);
    }
}
