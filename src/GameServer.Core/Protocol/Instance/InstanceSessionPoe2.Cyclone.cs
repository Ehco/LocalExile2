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
                aim.X, aim.Y, cast.SkillId, cast.Flags, cast.Monster is null ? null : cast.Target);
        }
        double radius = AreaCells(cast.Combat?.Stats?.GetValueOrDefault("active_skill_base_area_of_effect_radius") is > 0 and var r ? r : 25) * cast.AreaMore;
        Schedule(cast.Start + cast.Seconds * 0.5, t =>
            AreaHitNow(cast, Walk.Cell(t), radius, cast.AttackDamage(), t, null), cancellable: true);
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
