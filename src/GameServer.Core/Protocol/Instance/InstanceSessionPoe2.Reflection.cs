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
        // Finish even if the last target died, mana ran out or the copy is about to walk.
        if (copy.Spinning)
        {
            copy.Spinning = false;
            yield return InstanceSkillsPoe2.FinishChannel(copy.Id);
        }
        copy.DecideAt = now + MinionDecisionSeconds;
        var at = walk.Cell(now);
        var player = Walk.Cell(now);
        var skills = ReflectionSkills(now);
        if (!skills.SequenceEqual(copy.Skills))
        {
            var removed = copy.Skills.Select(s => s.Id).Except(skills.Select(s => s.Id)).ToList();
            copy.Skills = skills;
            yield return InstanceGemsPoe2.ActorSkills(copy.Id, skills, removed);
        }
        int best = -1;
        double nearest = MinionAggro;
        if (skills.Count != 0)
            for (int i = 0; i < _monsters.Count; i++)
            {
                if (_monsterLife[i] <= 0) continue;
                var cell = MonsterCell(i, now);
                double distance = Distance(at, cell);
                if (distance <= nearest && Distance(player, cell) <= MinionChase) (best, nearest) = (i, distance);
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
                if (!SpendMana(skill.Id, out var spent)) yield break;
                var cast = CastOf(skill, GemOf(skill.Id)!.Value.Gem.Effect.Id, 0x400, MonsterId(best),
                    (goal.X - at.X, goal.Y - at.Y), now, false, null, at);
                copy.Spinning = cast.Effect?.Id == "CyclonePlayer";
                copy.DecideAt = now + Math.Max(0.1, cast.Seconds);
                yield return InstanceSkillsPoe2.ActionStarted(copy.Id, at.X, at.Y, goal.X, goal.Y, skill.Id, 0x400, MonsterId(best));
                foreach (var msg in spent) yield return msg;
                var contacts = ReflectionContacts(cast, now);
                for (int k = 0; k < contacts.Length; k++)
                {
                    int hit = k;
                    Schedule(contacts[k], t => ReflectionHit(copy, best, cast, hit, t));
                }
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
        if (_reflection != copy || !CanReflect(copy.Source) || _monsterLife[monster] <= 0) yield break;
        var at = copy.Walk.Cell(now);
        var cell = MonsterCell(monster, now);
        if (Distance(at, cell) > cast.Weapon!.Range + MinionHitLeeway
            || _walkable is not null && !GridPath.Clear(_walkable, at, cell)) yield break;
        yield return TrackHit(InstanceSkillsPoe2.ActionHit(copy.Id, MonsterId(monster), InstanceSkillsPoe2.MeleeHitFlags,
            InstanceSkillsPoe2.HitAngle(cell.X - at.X, cell.Y - at.Y)), monster, now);
        foreach (var msg in DamageMonster(monster, Math.Max(1, Roll(cast.AttackHit(hit))), now)) yield return msg;
    }
}
