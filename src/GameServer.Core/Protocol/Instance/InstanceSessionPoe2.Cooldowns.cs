using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The skills' cooldowns and stored uses (PORTING-POE2.md, wave 83), as the client keeps them: a use of a skill with a
/// cooldown spends one of its uses, which comes back after its base time at its recovery rate, one at a time
/// (<see cref="SkillCooldownsPoe2"/>). The cooldown of a cast is its gem level's (GEPL Cooldown, StoredUses) with the
/// supports (recovery, Hourglass's own cooldown, added time and uses) and the player's base_cooldown_speed_+%
/// (<see cref="SkillCooldownPoe2.Of"/>). K0's engine (<c>UseRegistered</c>) refuses a use with no use left, without the
/// echo, the cost or the behaviour; the client greys the skill on its own from the record's cooldown and stats.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    private readonly SkillCooldownsPoe2 _skillCooldowns = new();

    /// <summary>The player's own cooldown recovery: base_cooldown_speed_+% of the sheet (passives, items, quest
    /// rewards).</summary>
    private int PlayerCooldownRecovery() =>
        CurrentSheet().Extra?.Where(s => s.Key == SkillCooldownPoe2.BaseCooldownSpeedStat).Sum(s => s.Value) ?? 0;

    /// <summary>The cooldown of a cast: its level's, with its supports and the player's recovery.</summary>
    internal SkillCooldownPoe2 CooldownOf(SkillCastPoe2 cast) =>
        SkillCooldownPoe2.Of(cast.Combat, ModifiersOf(cast), PlayerCooldownRecovery(),
            cast.Gem is { } gem ? SkillCooldownPoe2.SkillStats(gem, cast.Level) : null);

    /// <summary>Whether a cast's skill has a use left at <paramref name="now"/>.</summary>
    internal bool CooldownReady(SkillCastPoe2 cast, double now) => _skillCooldowns.Ready(cast.SkillId, CooldownOf(cast), now);

    // A use spends one, at the start of its action (when the client's own action consumes it, 0x141e98600).
    private void StartCooldown(SkillCastPoe2 cast) => _skillCooldowns.TrySpend(cast.SkillId, CooldownOf(cast), cast.Start);

    // Restore stored uses when the cast finishes. The engine already charged mana and started
    // Time Snap's own cooldown, which must survive the reset.
    private IEnumerable<byte[]> TimeSnap(SkillCastPoe2 cast)
    {
        Schedule(cast.Start + cast.Seconds, _ =>
        {
            foreach (var id in _skillCooldowns.Skills.ToArray())
                if (id != cast.SkillId && GemOf(id)?.Gem.Effect.Id != "TimeSnapPlayer")
                    _skillCooldowns.Clear(id);
            return [];
        }, cancellable: true);
        return [];
    }

    /// <summary>When a skill's next use is free again (null: one is free now).</summary>
    public double? CooldownEnds(uint skillId)
    {
        lock (_lock) return _skillCooldowns.NextReady(skillId, double.NegativeInfinity);
    }

    /// <summary>How many uses a skill has left at <paramref name="now"/> (int.MaxValue without a cooldown; null for a
    /// skill the engine does not play).</summary>
    public int? SkillUsesLeft(uint skillId, double now)
    {
        lock (_lock)
        {
            if (_player.Skills?.FirstOrDefault(s => s.Id == skillId) is not { } skill || BehaviourOf(skillId) is not { } found) return null;
            var cast = CastOf(skill, found.Key, 0, null, (0, 0), now, false, found.Behaviour);
            return _skillCooldowns.UsesLeft(skillId, CooldownOf(cast), now);
        }
    }
}
