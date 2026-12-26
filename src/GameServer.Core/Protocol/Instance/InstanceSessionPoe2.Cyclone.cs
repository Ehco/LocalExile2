namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    static partial void RegisterAttackSkills(SkillRegistryPoe2 registry)
    {
        registry.Add("CyclonePlayer", new SkillBehaviourPoe2((s, cast) => s.Spin(cast))
        {
            Echo = false, WhileMoving = true, Release = (s, cast) => s.StopSpin(cast),
        });
    }

    // One continuous animation, with repeated area hits at the weapon's supported
    // attack rate. Replaying the start on every tick restarts the wind-up.
    private SkillCastPoe2? _spin;

    private IEnumerable<byte[]> Spin(SkillCastPoe2 cast)
    {
        if (!cast.Repeat)
        {
            _spin = cast;
            var aim = cast.AimCell;
            yield return InstanceSkillsPoe2.ActionStarted(PlayerId, cast.From.X, cast.From.Y,
                aim.X, aim.Y, InstanceGemsPoe2.ClientSkillId(cast.SkillId), cast.Flags, cast.Monster is null ? null : cast.Target);
        }
        double radius = AreaCells(cast.Combat?.Stats?.GetValueOrDefault("active_skill_base_area_of_effect_radius") is > 0 and var r ? r : 25) * cast.AreaMore;
        Schedule(cast.Start + cast.Seconds * 0.5, t =>
            AreaHitNow(cast, Walk.Cell(t), radius, cast.AttackDamage(), t, null), cancellable: true);
    }

    // The owner's channel: the mana under a point its strokes still owe.
    private double _spinOwed;

    private bool SpendSpin(SkillCastPoe2 cast, out byte[][] sent)
    {
        if (!cast.Repeat) _spinOwed = 0;
        return SpendStroke(cast, ref _spinOwed, out sent);
    }

    // A stroke pays for its own time when it starts, in whole points; what is left over goes to the next one. The client
    // names a rate only (mana_cost_per_minute), so taking it by the stroke is ours. False, and nothing paid, without the mana.
    private bool SpendStroke(SkillCastPoe2 cast, ref double owed, out byte[][] sent)
    {
        double due = owed + StrokeMana(cast);
        int whole = (int)due;
        if (!SpendMana(cast.SkillId, whole, out sent)) return false;
        owed = due - whole;
        return true;
    }

    // mana_cost_per_minute (the client's 0x1427d1ac0 on build 27491293): with attack_speed_modifiers_apply_to_over_time_cost
    // the rate rises with the attack speed that shortens the stroke, so a stroke costs the same at any speed. The gem's own
    // attack speed (+230%) is not such a modifier.
    private static double StrokeMana(SkillCastPoe2 cast)
    {
        if (cast.Combat is not { ManaPerMinute: > 0 } combat) return 0;
        bool scales = cast.Effect?.Sets is [var main, ..] && main.Flags.Contains("attack_speed_modifiers_apply_to_over_time_cost");
        return combat.ManaPerMinute / 60.0 * cast.Seconds / (scales ? combat.ActionTimeMultiplier : 1);
    }

    // A tap can send start and release in the same frame. Let one stroke play.
    // A subsequent skill, including a new spin, owns its own release.
    private IEnumerable<byte[]> StopSpin(SkillCastPoe2 cast)
    {
        if (_spin is not { } first || first.SkillId != cast.SkillId) return [];
        _spin = null;
        double end = first.Start + first.Seconds;
        if (cast.Now >= end) return [InstanceSkillsPoe2.FinishChannel(PlayerId)];
        Schedule(end, _ => _spin is null && _clientActionSkill == first.SkillId
            ? [InstanceSkillsPoe2.FinishChannel(PlayerId)] : [], cancellable: true);
        return [];
    }
}
