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
    private byte[][] StartCooldown(SkillCastPoe2 cast) =>
        SpendCooldown(cast.SkillId, CooldownOf(cast), cast.Start, cast.ResolvedSupports);

    private byte[][] SpendCooldown(uint skillId, SkillCooldownPoe2 cooldown, double now, SkillModifiers? mods)
    {
        if (!cooldown.HasCooldown || !_skillCooldowns.TrySpend(skillId, cooldown, now)
            || mods is not { RestoreLifePerCooldownSecond: > 0 }) return [];
        // Use the cooldown's base seconds. A change to recovery speed does not change its base.
        double percent = mods.RestoreLifePerCooldownSecond * (cooldown.BaseMs / 1000);
        return RecoverPlayer(InstanceCombatPoe2.LifePool, _maximumLife * percent / 100);
    }

    // Attack gems, warcries and other dedicated handlers run outside UseRegistered. Their
    // action still spends the same cooldown the client has in its skill record. Crossbow
    // ammunition has a separate loading clock. Keep unsupported weapon fallbacks untouched.
    private SkillCooldownPoe2 NativeCooldown(uint skillId, out SkillModifiers? mods)
    {
        mods = null;
        if (skillId < InstanceGemsPoe2.FirstGemSkillId) return default;
        if (_player.Skills is { } records)
            for (int n = 0; n < records.Count; n++)
                if (records[n].Id == skillId && records[n].HasResolvedCooldown == false) return default;
        if (GemOf(skillId) is not { } g) return default;
        var gem = g.Gem;
        mods = _supports.Count > 0 ? GemModifiers(skillId) : null;
        int level = mods is null ? g.Level : InstanceGemsPoe2.SupportedLevel(gem, g.Level, mods);
        var combat = gem.At(level)?.Combat;
        if (combat?.Shot is not null) return default;
        if (Poe2SkillKinds.Of(gem.Effect.Id) is null && !gem.Effect.Minion && AttacksPoe2.ShapeOf(gem, combat) is null)
            return default;
        return SkillCooldownPoe2.Of(combat, mods, PlayerCooldownRecovery(), SkillCooldownPoe2.SkillStats(gem, level));
    }

    private bool PayNativeUse(uint skillId, double now, out byte[][] sent, bool heldPulse = false)
    {
        // A pulse of an already-started channelling attack still pays its pulse cost. It
        // is not a second press. Only a new action can spend a use or trigger cooldown healing.
        if (heldPulse && GemOf(skillId) is { } g && g.Gem.Effect.Is("Channel"))
            return SpendMana(skillId, out sent);
        sent = [];
        var cooldown = NativeCooldown(skillId, out var mods);
        if (_supports.Count > 0 && !ReadyForAttack(skillId, mods ??= GemModifiers(skillId), now)) return false;
        if (cooldown.HasCooldown && !_skillCooldowns.Ready(skillId, cooldown, now)) return false;
        if (!SpendMana(skillId, out sent)) return false;
        if (!heldPulse && GemOf(skillId) is { } started && started.Gem.Is("Channel"))
            BeginSupportChannel(now);
        if (_supports.Count > 0 && (mods ?? GemModifiers(skillId)).Reprieve) sent = [.. sent, .. Reprieve(skillId, now)];
        if (cooldown.HasCooldown)
        {
            var recovery = SpendCooldown(skillId, cooldown, now, mods);
            if (recovery.Length > 0) sent = [.. sent, .. recovery];
        }
        return true;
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
            if (_player.Skills?.FirstOrDefault(s => s.Id == skillId) is not { } skill) return null;
            if (BehaviourOf(skillId) is not { } found)
            {
                var native = NativeCooldown(skillId, out _);
                return native.HasCooldown ? _skillCooldowns.UsesLeft(skillId, native, now) : null;
            }
            var cast = CastOf(skill, found.Key, 0, null, (0, 0), now, false, found.Behaviour);
            return _skillCooldowns.UsesLeft(skillId, CooldownOf(cast), now);
        }
    }
}
