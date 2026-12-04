using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The bosses' body moves on the framework (<see cref="BossBodyMovesPoe2"/>; Agents/docs/poe2-act1-bosses.md, "Body
/// moves"): a move marked <see cref="BossMovePoe2.BodyMove"/> whose skill is a DashToTarget or Teleport action moves the
/// server's estimate of the boss as the client's action moves the boss, with no walk message (the client moves it
/// itself from the 0x1c8), and its circle or line hit lands where the boss lands.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>A body move's plan before its action starts: the class, its window in the clip (seconds from the start,
    /// already at the action's speed), and the target cell the 0x1c8 names.</summary>
    private sealed record BossBodyPlan(BossBodyMoveKind Kind, double Leave, double Land, (int X, int Y) Aim);

    // The plan of a body move (null: none, or the clip lacks the events its class times on).
    private BossBodyPlan? PlanBodyMove(int i, BossState b, BossMovePoe2 move, Poe2Bosses.Skill? skill, (int X, int Y) at,
        (int X, int Y) player, double slow)
    {
        if (!move.BodyMove || !BossBodyMovesPoe2.Enabled || skill is null) return null;
        var kind = BossBodyMovesPoe2.KindOf(skill.Active);
        var ctx = Context(i);
        switch (kind)
        {
            case BossBodyMoveKind.DashToTarget:
            {
                var effect = move.Effect ?? move.Name;
                if (BossBodyMovesPoe2.DashWindow(ctx.SkillEventSeconds(effect, BossBodyMovesPoe2.LeaveGround),
                        ctx.SkillEventSeconds(effect, BossBodyMovesPoe2.HitGround)) is not { } window) return null;
                return new BossBodyPlan(kind, window.Leave / slow, window.Land / slow, player);
            }
            case BossBodyMoveKind.Teleport:
            {
                // The first contact of its clip puts the boss on the 0x1c8's target cell (0x141517420).
                if (ctx.SkillEventSeconds(move.Effect ?? move.Name, BossBodyMovesPoe2.Contact) is not [var contact, ..]) return null;
                var aim = move.Destination is { } pick ? pick(ctx, at, player) : player;
                return new BossBodyPlan(kind, contact / slow, contact / slow, aim);
            }
            default:
                return null;
        }
    }

    // After the 0x1c8: the estimate follows the client's action. A leap's end is worked out when it leaves the ground, from
    // the player's cell then (the 0x1c8 names the player as its target object) and the skill's stats, as the client's.
    private void StartBodyMove(int i, BossState b, BossMoveCastPoe2 cast, BossBodyPlan plan, Poe2Bosses.Skill skill, double now)
    {
        var body = cast.Body!;
        var ctx = Context(i);
        body.LandAt = now + plan.Land;
        switch (plan.Kind)
        {
            case BossBodyMoveKind.DashToTarget:
                ctx.Schedule(now + plan.Leave, t =>
                {
                    if (!MonsterAlive(i) || b.Current != cast) return [];
                    var from = MonsterCell(i, t);
                    var target = cast.Move.Aim == BossAim.Target ? Walk.Cell(t) : cast.At;
                    var end = BossBodyMovesPoe2.DashDestination(from, target, skill.Stat("leap_slam_minimum_distance"),
                        skill.Stat("skill_maximum_travel_distance"), skill.Stat("walk_emerge_extra_distance"), _walkable);
                    (body.From, body.Landing, body.Target) = (from, end, target);
                    _monsterStates[i].Walk.Glide(end, t, now + plan.Land);
                    return [];
                });
                break;
            case BossBodyMoveKind.Teleport:
                body.Landing = plan.Aim;
                ctx.Schedule(now + plan.Land, t =>
                {
                    if (!MonsterAlive(i) || b.Current != cast) return [];
                    _monsterStates[i].Walk.Place(plan.Aim, t);
                    _monsterStates[i].Walk.Synced(t);
                    return [];
                });
                break;
        }
    }
}
