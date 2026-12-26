using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    private const int ReflectionLevel = Poe2Uniques.ReflectionLevel;

    private bool HasReflection => MainHandInventory.Items.FirstOrDefault()?.Item is { Identified: true } item &&
        Poe2Uniques.IsReflectionWeapon(item);

    private Item WithInherentSkill(Item item) => Poe2Uniques.WithReflection(item, _itemTypes, _gemTable);

    private Poe2Gems.Gem? ReflectionGem => HasReflection &&
        _gemTable.FindHash(Poe2Uniques.ReflectionGemHash) is { Effect.Id: "ReflectionPlayer" } gem ? gem : null;

    private GrantedSkillPoe2? ReflectionGrant(InstanceGemsPoe2.Hand hand) =>
        ReflectionGem is { } gem && gem.At(ReflectionLevel)?.GemLevel == ReflectionLevel &&
        InstanceGemsPoe2.Skill(gem, ReflectionLevel, 0, hand, SupportsOf(byte.MaxValue)) is { } skill
            ? skill with { Id = Poe2StartingSkills.WeaponGrantedSkillId } : null;

    // A remote actor with the owner's class and visible gear. It is never registered as a local
    // player, a damage target, a corpse or a persistent character. The session owns its lifetime.
    private sealed class Reflection(uint id, MonsterWalk walk, double now, uint source)
    {
        public readonly uint Id = id, Source = source;
        public readonly MonsterWalk Walk = walk;
        public double DecideAt = now + MinionRiseSeconds;
        public int NextSkill;
        public bool Spinning, HasMirrorClips;
        // The Cyclone it channels: the skill, when the channel may end, and the mana under a point it still owes.
        public uint SpinSkill;
        public double SpinUntil, SpinOwed;
        public IReadOnlyList<GrantedSkillPoe2> Skills = [];
    }

    // 1.0 Character.act, TwoHandSword. Both clips on companions/reflection.atl
    // drive the original glass_clone_pass effect with a 750 ms release curve.
    private const ushort MirroredBladeEmerge = 468, MirroredBladeMinionSurplusDeath = 470;
    private const double ReflectionTransition = .75;

    private Reflection? _reflection;
    internal uint? ReflectionId => _reflection?.Id;

    private IEnumerable<byte[]> CastReflection(SkillCastPoe2 cast)
    {
        Schedule(cast.Start + cast.Seconds, now => SummonReflection(cast, now), cancellable: true);
        return [];
    }

    private IEnumerable<byte[]> DismissReflection()
    {
        if (_reflection is not { } copy) yield break;
        _reflection = null;
        if (copy.Spinning) yield return InstanceSkillsPoe2.FinishChannel(copy.Id);
        if (copy.HasMirrorClips)
        {
            // Retire the AI immediately. Only the outgoing visual survives this interval.
            yield return StunPoe2.ActorAnimation(copy.Id, (float)ReflectionTransition, MirroredBladeMinionSurplusDeath);
            _removals.Add((observationTime + ReflectionTransition, copy.Id));
        }
        else yield return RemoveWorldObject(copy.Id);
    }

    private bool CanReflect(uint source) => _playerLife > 0 && WornType(Poe2Equipment.MainRow(_weaponSet))?.Wieldable is 3 or 8 &&
        _player.Skills?.Any(skill => skill.Id == source) == true && GemOf(source)?.Gem.Effect.Id == "ReflectionPlayer";

    private IEnumerable<byte[]> SummonReflection(SkillCastPoe2 cast, double now)
    {
        if (!CanReflect(cast.SkillId)) yield break;
        foreach (var msg in DismissReflection()) yield return msg;
        var from = Walk.Cell(now);
        var direction = cast.Direction;
        var goal = (from.X + (int)Math.Round(direction.X * 9), from.Y + (int)Math.Round(direction.Y * 9));
        var at = _walkable is null ? goal : GridPath.Next(_walkable, from, goal, 0, lookAhead: 9, maxNodes: 120);
        if (at == from) at = BesidePlayer(now);
        var copy = _reflection = new Reflection(_nextItemId++, new MonsterWalk(at.Item1, at.Item2, _walkSpeed), now, cast.SkillId);
        copy.Skills = ReflectionSkills(now);
        var actor = _player with
        {
            Name = "Reflection", GridX = at.Item1, GridY = at.Item2, Skills = copy.Skills,
            QuestFlags = null, LeagueQuestFlags = null, Life = Math.Max(1u, _player.Life),
        };
        yield return InstanceProtocolPoe2.CreateObject(copy.Id, InstanceEntities.ObjectTypeHash(_objectType), actor.Blob());
        yield return InstanceSkillsPoe2.WeaponRecords(copy.Id, HandTypes(_weaponSet), HandTypes(0), HandTypes(1));
        copy.HasMirrorClips = InstanceSkillsPoe2.UsesSwordStance(HandTypes(_weaponSet));
        if (!copy.HasMirrorClips) yield break;
        // The actor needs its own hand records before the client can resolve the
        // stance-specific entrance. Let the stance land first, then play the clip.
        const double settle = .06;
        copy.DecideAt = now + settle + ReflectionTransition;
        Schedule(now + settle, _ => _reflection == copy && CanReflect(copy.Source)
            ? [StunPoe2.ActorAnimation(copy.Id, (float)ReflectionTransition, MirroredBladeEmerge)] : []);
    }

    // Only socketed sword attacks. Use each skill's supported damage, speed, cost and hits.
    // Multi-stage and channelled skills do not yet reproduce every stage.
    private IReadOnlyList<GrantedSkillPoe2> ReflectionSkills(double now) =>
        [.. (_player.Skills ?? []).Where(s => s.Id >= InstanceGemsPoe2.FirstGemSkillId &&
            GemOf(s.Id)?.Gem is { Weapons: { Count: > 0 } weapons } gem &&
            weapons.All(w => w is 3 or 8) && weapons.Contains(AttackPoe2.WieldableOf(s)) &&
            gem.Effect.Is("Attack") && gem.Effect.Is("Melee") && AttackPoe2.Of(s) is not null && !GemUnusable(s.Id, now))];

    private IEnumerable<byte[]> ReflectionTick(double now)
    {
        if (_reflection is not { } copy) yield break;
        if (!CanReflect(copy.Source))
        {
            foreach (var msg in DismissReflection()) yield return msg;
            yield break;
        }
        var walk = copy.Walk;
        if (walk.Tick(now) is { } arrived) yield return SendWalk(copy.Id, walk, arrived, now);
        if (now < copy.DecideAt) yield break;
        // A stroke of a channel follows the last one, not the frame that finds it over, as a held repeat of the owner's does.
        double stroke = now - copy.DecideAt <= HeldCatchUp ? copy.DecideAt : now;
        copy.DecideAt = now + MinionDecisionSeconds;
        var at = walk.Cell(now);
        var player = Walk.Cell(now);
        var skills = ReflectionSkills(now);
        if (!skills.SequenceEqual(copy.Skills))
        {
            // The records it channels with are replaced: the channel ends first.
            if (copy.Spinning) yield return FinishSpin(copy);
            var removed = copy.Skills.Select(s => s.Id).Except(skills.Select(s => s.Id)).ToList();
            copy.Skills = skills;
            yield return InstanceGemsPoe2.ActorSkills(copy.Id, skills, removed);
        }
        int best = -1;
        double nearest = MinionAggro;
        if (skills.Count != 0)
            for (int i = 0; i < _monsters.Count; i++)
            {
                if (!MonsterAliveInWorld(i) || BossUntargetable(i, now)) continue;
                var cell = MonsterCell(i, now);
                double distance = Distance(at, cell);
                if (distance <= nearest && Distance(player, cell) <= MinionChase) (best, nearest) = (i, distance);
            }
        if (copy.Spinning)
        {
            if (NextStroke(copy, best, nearest, at, stroke, now) is { } paid)
            {
                foreach (var msg in paid) yield return msg;
                yield break;
            }
            // Finish even if the last target died, mana ran out or the copy is about to walk.
            yield return FinishSpin(copy);
        }
        var goal = best < 0 ? player : MonsterCell(best, now);
        double stop = MinionFollow;
        if (best >= 0)
        {
            var skill = skills[copy.NextSkill % skills.Count];
            var weapon = AttackPoe2.Of(skill)!;
            stop = Math.Max(2, weapon.Range - 3);
            if (_walkable is not null && !GridPath.Clear(_walkable, at, goal)) stop = 1;
            else if (nearest <= weapon.Range)
            {
                if (walk.Walking && walk.Stop(now) is { } hold) yield return SendWalk(copy.Id, walk, hold, now);
                copy.NextSkill = (copy.NextSkill + 1) % skills.Count;
                var cast = CastOf(skill, GemOf(skill.Id)!.Value.Gem.Effect.Id, 0x400, MonsterId(best),
                    (goal.X - at.X, goal.Y - at.Y), now, false, null, at);
                bool spins = cast.Effect?.Id == "CyclonePlayer";
                copy.SpinOwed = 0;
                if (!(spins ? SpendStroke(cast, ref copy.SpinOwed, out var spent) : SpendMana(skill.Id, out spent))) yield break;
                (copy.Spinning, copy.SpinSkill, copy.SpinUntil) = (spins, skill.Id, now + MinimumChannelSeconds(cast));
                copy.DecideAt = now + Math.Max(0.1, cast.Seconds);
                yield return InstanceSkillsPoe2.ActionStarted(copy.Id, at.X, at.Y, goal.X, goal.Y, InstanceGemsPoe2.ClientSkillId(skill.Id), 0x400, MonsterId(best));
                foreach (var msg in spent) yield return msg;
                ScheduleReflectionHits(copy, best, cast, now);
                yield break;
            }
        }
        else if (Distance(at, player) <= (walk.Walking ? MinionFollow + 1 : MinionLeash))
        {
            if (walk.Walking && walk.Stop(now) is { } stopOrder) yield return SendWalk(copy.Id, walk, stopOrder, now);
            yield break;
        }
        var next = _walkable is null ? goal : GridPath.Next(_walkable, at, goal, stop, body: 1);
        if (walk.Go(next, now, MonsterCorrectionSeconds) is { } order) yield return SendWalk(copy.Id, walk, order, now);
    }

    // minimum_channel_time_ms (the client's 0x1427f8fc0 on build 27491293): this share of the weapon's attack time over the
    // attack speed, the gem's own included, so of one stroke (Cyclone 230: 2.3 strokes).
    private static double MinimumChannelSeconds(SkillCastPoe2 cast) =>
        cast.Stat("channel_start_lock_cancelling_of_attack_time_%") / 100.0 * cast.Seconds;

    private static byte[] FinishSpin(Reflection copy)
    {
        copy.Spinning = false;
        return InstanceSkillsPoe2.FinishChannel(copy.Id);
    }

    // The copy's channel goes on, without a new start, for another stroke: its mana, and the hit on the monster it reaches.
    // Null when the channel ends. It lasts at least the client's minimum, target or not. How long the game's own Reflection
    // channels is not known; ours goes on while a target is in reach, and once the minimum is over gives way to its other
    // attacks. A whole stroke always plays: it is paid for.
    private IReadOnlyList<byte[]>? NextStroke(Reflection copy, int best, double nearest, (int X, int Y) at, double start, double now)
    {
        var skill = copy.Skills.First(s => s.Id == copy.SpinSkill);
        var goal = best < 0 ? at : MonsterCell(best, now);
        bool reached = best >= 0 && nearest <= AttackPoe2.Of(skill)!.Range && (_walkable is null || GridPath.Clear(_walkable, at, goal));
        if (start >= copy.SpinUntil && !(reached && copy.Skills.Count == 1)) return null;
        var cast = CastOf(skill, "CyclonePlayer", 0x400, reached ? MonsterId(best) : null, (goal.X - at.X, goal.Y - at.Y), now, true, null, at);
        if (!SpendStroke(cast, ref copy.SpinOwed, out var spent)) return null;
        copy.DecideAt = start + Math.Max(0.1, cast.Seconds);
        if (reached) ScheduleReflectionHits(copy, best, cast, start);
        return spent;
    }

    private void ScheduleReflectionHits(Reflection copy, int monster, SkillCastPoe2 cast, double start)
    {
        var contacts = ReflectionContacts(cast, start);
        for (int k = 0; k < contacts.Length; k++)
        {
            int hit = k;
            Schedule(contacts[k], t => ReflectionHit(copy, monster, cast, hit, t));
        }
    }

    // When each hit of the copied attack lands: as the owner's own strike or slam (BeginSkillAttack), at the
    // contacts of the clip the client plays, else at even shares of the swing. A channelled charge (the Cyclones)
    // has none of its own: its stroke lands at its middle, as the owner's Cyclone does (Spin).
    private double[] ReflectionContacts(SkillCastPoe2 cast, double start)
    {
        string? effect = cast.Effect?.Id;
        var contacts = cast.Gem is { } gem && AttacksPoe2.ShapeOf(gem, cast.Combat) == AttackShapePoe2.Charge ? null
            : PlayerContacts(effect, cast.SkillId, cast.Seconds, PlayerAttackClock(cast.SkillId, cast.Weapon!, cast.Combat).ByHand);
        int hits = Math.Max(1, cast.Combat?.Hits.Count ?? 0);
        return [.. Enumerable.Range(0, hits).Select(k => HitTime(contacts, k, hits, start, cast.Seconds, effect))];
    }

    // One contact. The copy, its target, the range and the line between them are checked at each.
    private IEnumerable<byte[]> ReflectionHit(Reflection copy, int monster, SkillCastPoe2 cast, int hit, double now)
    {
        if (_reflection != copy || !CanReflect(copy.Source) || !MonsterAliveInWorld(monster) || BossUntargetable(monster, now)) yield break;
        var at = copy.Walk.Cell(now);
        var cell = MonsterCell(monster, now);
        if (Distance(at, cell) > cast.Weapon!.Range + MinionHitLeeway
            || _walkable is not null && !GridPath.Clear(_walkable, at, cell)) yield break;
        yield return TrackHit(InstanceSkillsPoe2.ActionHit(copy.Id, MonsterId(monster), InstanceSkillsPoe2.MeleeHitFlags,
            InstanceSkillsPoe2.HitAngle(cell.X - at.X, cell.Y - at.Y)), monster, now);
        foreach (var msg in DamageMonster(monster, Math.Max(1, Roll(cast.AttackHit(hit))), now)) yield return msg;
    }
}
