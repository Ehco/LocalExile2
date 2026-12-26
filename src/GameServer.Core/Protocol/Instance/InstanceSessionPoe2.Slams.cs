using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Attacks at the ground (PORTING-POE2.md, wave 30 follow-up): a skill used without a target object (C→S 0x1a5 with
/// a cell relative to the player) hits every monster in its area. A gem's skill takes its level's
/// <see cref="Poe2Gems.Combat"/> values: Rolling Slam adds 1000 ms to the attack, slams once at 75 % of the damage in
/// front of the player, rolls and slams again at 150 % further on. The client plays the action from the 0x1c8 echo and
/// only the server's 0x1cf hits count; without them the slam was animated but harmless (live 2026-11-05).
/// The geometry and timing are ours: hit k of n lands at (k + 1) / (n + 1) of the attack time; the first hit's centre
/// is the weapon's reach towards the aim, the later ones' the reach plus the skill's added action distance plus
/// <see cref="RollCells"/>; radii get <see cref="AreaSlack"/> for the estimates' error.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>PoE's world units per grid cell (a tile is 23 cells and 250 units).</summary>
    public const double UnitsPerCell = 250.0 / 23;

    /// <summary>Cells added to an area's radius for the error of the walk and monster estimates (ours).</summary>
    public const double AreaSlack = ReachSlack;

    /// <summary>How far a skill with several hits carries the player before its last one (Rolling Slam's roll), in
    /// cells: our guess, the data has no roll distance.</summary>
    public const double RollCells = 3;

    // A hit of an attack at the ground: it lands at At on the monsters within Radius cells of Centre, rolling damage
    // in [Minimum, Maximum].
    private sealed record PendingAreaHit(double At, (int X, int Y) Centre, double Radius, int Minimum, int Maximum, uint SkillId = 0, int Increase = 0);

    private readonly List<PendingAreaHit> _areaHits = [];

    // A slam moves on its last contact. Wait for recovery before sending the stationary
    // direction so the client can finish the animation. New input owns movement from then on.
    private sealed record SlamTravel((int X, int Y) From, (int X, int Y) To, double Contact, double End, bool Landed = false,
        SlamMotion? Motion = null);

    // The slam's way as its clip carries the player: Cells(t) along Aim from the start, at most Limit (a monster in the way).
    private sealed record SlamMotion((int X, int Y) Aim, double Start, double End, Func<double, double> Cells, double Limit,
        AttackUse Use, double ContactReach, double Consumed = 0)
    {
        public double ClipDistance(double now) => Cells((now - Start) / (End - Start));
    }

    private (int X, int Y) SlamCell(SlamTravel travel, SlamMotion motion, double now) => AttacksPoe2.MoveEnd(travel.From, UnitOf(motion.Aim),
        Math.Min(motion.Limit, motion.ClipDistance(now) - motion.Consumed), _playerWalkable);

    private (int X, int Y) SlamCentre(SlamTravel travel, SlamMotion motion, double at)
    {
        var direction = UnitOf(motion.Aim);
        return Toward(SlamCell(travel, motion, at), ((int)Math.Round(direction.X), (int)Math.Round(direction.Y)), motion.ContactReach);
    }

    // A direction long enough for MoveEnd, which takes its length as the wanted distance.
    private static (double X, double Y) UnitOf((int X, int Y) aim)
    {
        double length = Math.Sqrt((double)aim.X * aim.X + (double)aim.Y * aim.Y) / 1000;
        return (aim.X / length, aim.Y / length);
    }

    // How far the player gets along aim before touching a live monster (the client's body test, whole cells).
    private double FreeWay((int X, int Y) from, (int X, int Y) aim, double now)
    {
        double length = Math.Sqrt((double)aim.X * aim.X + (double)aim.Y * aim.Y), free = double.PositiveInfinity;
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (_monsterLife[i] <= 0) continue;
            var (x, y) = MonsterCell(i, now);
            double along = ((x - from.X) * aim.X + (y - from.Y) * aim.Y) / length, side = ((x - from.X) * aim.Y - (y - from.Y) * aim.X) / length;
            double touch = MonsterBody(i).Size + Poe2ClientReach.Player.Size + 1;
            if (along > 0 && Math.Abs(side) < touch) free = Math.Min(free, Math.Max(0, along - Math.Sqrt(touch * touch - side * side)));
        }
        return free;
    }

    // The client says where it is during a slam it keeps playing: the rest of its way, and the hits to come, start there.
    private void AnchorSlam((int X, int Y) cell, double now)
    {
        if (_slamTravel is not { Motion: { } motion } travel) return;
        if (cell == SlamCell(travel, motion, now)) return;
        // Keep the original clock, but only apply the part of the clip after this correction.
        motion = motion with { Consumed = motion.ClipDistance(now), Limit = FreeWay(cell, motion.Aim, now) };
        _slamTravel = travel with { From = cell, Motion = motion };
        for (int i = 0; i < _skillHits.Count; i++)
            if (_skillHits[i] is var hit && hit.At > now && ReferenceEquals(hit.Use, motion.Use))
                _skillHits[i] = hit with { Centre = SlamCentre(_slamTravel, motion, hit.At) };
    }
    private SlamTravel? _slamTravel;

    private byte[]? SlamTravelTick(double now)
    {
        if (_slamTravel is not { } travel) return null;
        if (travel.Motion is { } motion && now >= motion.Start && _playerLife > 0 && _clickPath is null)
        {
            var on = SlamCell(travel, motion, now);
            Walk.SetCell(on.X, on.Y, now);
        }
        if (now < travel.Contact) return null;
        if (_playerLife <= 0 || _clickPath is not null) { _slamTravel = null; return null; }
        if (travel.Motion is not null) _slamTravel = travel with { Landed = true };
        else if (!travel.Landed)
        {
            var delta = (travel.To.X - travel.From.X, travel.To.Y - travel.From.Y);
            var cell = AttacksPoe2.MoveEnd(travel.From, delta, Distance(travel.From, travel.To), _playerWalkable);
            Walk.Place(cell.X, cell.Y, now);
            _slamTravel = travel with { Landed = true };
        }
        if (now < travel.End) return null;
        _slamTravel = null;
        if (travel.Motion is not null && Walk.Walking) return null;   // the client walks on in the direction it keeps
        var at = Walk.Cell(now);
        return InstanceMovementPoe2.DirectionMoveEcho(PlayerId, 0, 0, at.X, at.Y);
    }

    // The level's combat values of the gem behind a skill id (FirstGemSkillId + slot), with its supports' cost, damage
    // and area (InstanceGemsPoe2.Supported, wave 46); null for the other skills.
    private Poe2Gems.Combat? GemCombat(uint skillId)
    {
        uint slot = skillId - InstanceGemsPoe2.FirstGemSkillId;
        return skillId >= InstanceGemsPoe2.FirstGemSkillId && slot < InstanceGemsPoe2.SkillSlotCount && _gems.TryGetValue((byte)slot, out var g)
            ? InstanceGemsPoe2.SupportedCombat(g.Gem, EquippedLevel(g.Gem, g.Level), SupportsOf((byte)slot))
            : null;
    }

    // Queues the hits of an attack used at the ground from the player's cell towards aim (relative to it), swinging
    // from `now` (the arrival of the walk into reach). The action starts once the previous one has ended. Later re-aims
    // (C→S 0x1a8) move the approach but not the hits already queued. swept: a swing in place strikes the whole way from the
    // player to that distance (cells, the client's unit for it).
    private void BeginAreaAttack(uint skillId, AttackPoe2 attack, (int X, int Y) from, (int X, int Y) aim, double now, double? swept = null)
    {
        var combat = GemCombat(skillId);
        IReadOnlyList<Poe2Gems.Hit> hits = combat?.Hits is { Count: > 0 } h ? h : [new Poe2Gems.Hit(0, 0)];
        // The time the client asks the swing's animation for (InstanceSessionPoe2.PlayerAttackTime.cs).
        var clock = PlayerAttackClock(skillId, attack, combat);
        double seconds = clock.Seconds;
        var effect = PlayerEffectId(skillId);
        var contacts = PlayerContacts(effect, skillId, seconds, clock.ByHand);
        double start = Math.Max(now, _attackFreeAt);
        double weapon = attack.Range / UnitsPerCell;
        double far = (attack.Range + (combat?.AddedReach ?? 0)) / UnitsPerCell + (hits.Count > 1 ? RollCells : 0);
        for (int k = 0; k < hits.Count; k++)
        {
            double scale = (10_000 + hits[k].Multiplier) / 10_000.0, reach = k == 0 ? weapon : far;
            bool last = k == hits.Count - 1 && hits.Count > 1;
            double at = HitTime(contacts, k, hits.Count, start, seconds, effect);
            if (last) _slamTravel = new(from, Toward(from, aim, Math.Max(0, far - weapon)), at, start + seconds);
            _areaHits.Add(new(at, Toward(from, aim, swept / 2 ?? reach),
                (swept / 2 ?? AreaCells(hits[k].Radius)) + AreaSlack,
                (int)Math.Round(attack.MinimumDamage * scale, MidpointRounding.AwayFromZero),
                (int)Math.Round(attack.MaximumDamage * scale, MidpointRounding.AwayFromZero),
                skillId, AttackPassiveIncrease(skillId, attack)));
        }
        _attackFreeAt = start + seconds;
        NoteActionTiming(skillId, start, seconds);
    }

    // The cell at most `reach` cells from `from` towards `aim` (relative), `from` itself without an aim.
    private static (int X, int Y) Toward((int X, int Y) from, (int X, int Y) aim, double reach)
    {
        double length = Math.Sqrt((double)aim.X * aim.X + (double)aim.Y * aim.Y);
        if (length == 0) return from;
        double t = Math.Min(length, reach) / length;
        return ((int)Math.Round(from.X + aim.X * t), (int)Math.Round(from.Y + aim.Y * t));
    }

    // The area hits that have landed by now: each monster alive within the radius takes a damage roll (0x1cf, and at
    // 0 its death, experience and drop) and turns on the player.
    private IEnumerable<byte[]> AreaHitTick(double now)
    {
        var landed = _areaHits.Where(a => a.At <= now).ToList();
        if (landed.Count == 0) yield break;
        _areaHits.RemoveAll(a => a.At <= now);
        foreach (var hit in landed)
        {
            foreach (var m in BreakChestsIn(hit.Centre, hit.Radius)) yield return m;
            for (int i = 0; i < _monsters.Count; i++)
            {
                if (_monsterLife[i] <= 0 || Distance(MonsterCell(i, now), hit.Centre) > hit.Radius) continue;
                Provoke(i);
                var from = Walk.Cell(now);
                var target = MonsterCell(i, now);
                yield return TrackHit(InstanceSkillsPoe2.ActionHit(PlayerId, MonsterId(i), InstanceSkillsPoe2.MeleeHitFlags,
                    InstanceSkillsPoe2.HitAngle(target.X - from.X, target.Y - from.Y)), i, now);
                if (GemOf(hit.SkillId) is null && hit.Maximum > 0) UpdateCombo(hit.SkillId, consume: false);
                foreach (var m in DamageMonsterWith(hit.SkillId, i,
                    Increased(_random.Next(hit.Minimum, Math.Max(hit.Minimum, hit.Maximum) + 1), hit.Increase), now)) yield return m;
            }
        }
    }
}
