using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

public sealed partial class InstanceSessionPoe2
{
    // A placed object borrows the allied object lifecycle only. No follow, corpse, skeleton
    // command, revival, or generic minion damage. The child effect supplies its own hit.
    private sealed record TotemState(double Born, double Period, double Range, double Radius, int Bolts,
        int Minimum, int Maximum, string Child, SkillModifiers Modifiers);

    private IReadOnlyList<byte[]> PlaceTotem(uint id, Poe2Gems.Gem gem, int level, Poe2Gems.Combat combat,
        Poe2SkillKinds.Info info, (int X, int Y) cell, byte[] echo, double now)
    {
        string? child = gem.Effect.Id switch
        {
            "ShockwaveTotemPlayer" => "ShockwaveTotemQuakePlayer",
            "SiegeBallistaPlayer" => "SiegeBallistaProjectilePlayer",
            "ArtilleryBallistaPlayer" => "ArtilleryBallistaProjectilePlayer",
            "DarkEffigyPlayer" => "DarkEffigyProjectilePlayer",
            _ => null,
        };
        if (child is null || combat.Totem is not { } shot || shot.Id != child
            || shot.Combat.Hits is not [var hit, ..] || combat.MinionLevel <= 0
            || info.TotemTemplate is not { } variety || SkillMinionType(variety, combat) is not { } type
            || _player.Skills?.FirstOrDefault(s => s.Id == id) is not { } skill
            || !AttacksPoe2.WeaponAllows(gem, AttackPoe2.WieldableOf(skill))) return [];
        var stats = SkillCooldownPoe2.SkillStats(gem, level);
        if (!stats.TryGetValue("base_totem_duration", out int ms) || ms <= 0
            || !stats.TryGetValue("base_totem_range", out int units) || units <= 0) return [];
        var from = Walk.Cell(now);
        if (Distance(from, cell) > AttackPoe2.RangedAttackRange || _walkable?.Invoke(cell.X, cell.Y) == false
            || !ShotLineClear(from, cell)) return [];

        var mods = GemModifiers(id);
        double seconds = ms * mods.DurationMultiplier / 1000;
        int limit = combat.MinionLimit + mods.LimitAdded;
        if (seconds <= 0 || limit <= 0) return [];
        int min, max;
        double period;
        if (info.Elements == Poe2SkillKinds.Element.Chaos)
        {
            if (shot.Combat.Sets is not [var set, ..] || !set.Damage.TryGetValue("chaos", out var d)
                || shot.LoadMs <= 0) return [];
            (min, max) = d;
            period = shot.LoadMs / 1000.0;
        }
        else
        {
            if (AttackPoe2.Of(skill) is not { } hand) return [];
            if (skill.UnmodifiedHand is { } raw)
                hand = hand with { MinimumDamage = (int)raw.Minimum.Total, MaximumDamage = (int)raw.Maximum.Total };
            (min, max) = AttacksPoe2.Damage(hand, hit);
            period = AttacksPoe2.AttackSeconds(hand.AttackMs, shot.Combat) * mods.ActionTimeMultiplier(true);
        }
        if (period <= 0 || max < min || !PayNativeUse(id, now, out var paid)) return [];
        CancelAttack(now);
        double cast = gem.Effect.CastMs * mods.ActionTimeMultiplier(false) / 1000;
        _attackFreeAt = Math.Max(now, _attackFreeAt) + cast;
        NoteActionTiming(id, _attackFreeAt - cast, cast);
        NoteClientAction(id, _attackFreeAt);
        Schedule(_attackFreeAt, t =>
        {
            if (_playerLife <= 0 || SkillKind(id)?.Gem.Row != gem.Row) return [];
            var sent = new List<byte[]>();
            while (_minions.Count(m => m.Device is not null) >= limit)
                sent.AddRange(Unsummon(_minions.FindIndex(m => m.Device is not null), t));
            var state = new TotemState(t, period, AreaCells(units), AreaCells(hit.Radius) * mods.RadiusMultiplier,
                Math.Max(1, hit.Projectiles + mods.AdditionalProjectiles), min, max, shot.Id, mods);
            sent.AddRange(SpawnMinion(type, cell, seconds, id, 0, t, m =>
            {
                m.Device = state;
                m.FreeAt = t + period;
                m.Elements = info.Elements;
            }, new SkillModifiers { MinionLifeMore = mods.TotemLife }));
            return sent;
        }, cancellable: true);
        return [echo, .. paid];
    }

    private IEnumerable<byte[]> TotemPulse(Minion owner, TotemState state, double now)
    {
        var at = MinionCell(owner, now);
        bool effigy = state.Child == "DarkEffigyProjectilePlayer";
        bool slam = state.Child == "ShockwaveTotemQuakePlayer";
        var targets = new List<(int Index, double Distance, int Dots)>();
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (!MonsterAliveInWorld(i) || BossUntargetable(i, now)) continue;
            var cell = MonsterCell(i, now);
            double distance = Distance(at, cell);
            if (distance > (slam ? state.Radius : state.Range) || !ShotLineClear(at, cell)) continue;
            int dots = effigy ? _spellDots.Count(d => d.Monster == i && d.Type == Poe2DamageType.Chaos
                && d.PerSecond > 0 && d.Since <= now && d.Until > now) : 0;
            if (!effigy || dots > 0) targets.Add((i, distance, dots));
        }
        if (targets.Count == 0) { owner.FreeAt = now + MinionDecisionSeconds; yield break; }
        double speed = Math.Min(state.Modifiers.TotemSpeedCap, Math.Floor(now - state.Born) * state.Modifiers.TotemSpeedPerSecond);
        owner.FreeAt = now + state.Period / Math.Max(0.01, 1 + speed / 100);
        if (slam || effigy)
        {
            foreach (var target in targets)
                for (int n = 0; n < (slam ? 1 : target.Dots); n++)
                    foreach (var msg in TotemHit(owner, state, target.Index, now)) yield return msg;
            yield break;
        }

        // Approximation: aim successive bolts at live targets in range. Impact is a delayed area
        // at the original cell. No invented client projectile, pin, maim or secondary explosion.
        targets.Sort((a, b) => a.Distance.CompareTo(b.Distance));
        for (int n = 0; n < state.Bolts; n++)
        {
            var target = targets[n % targets.Count];
            var centre = MonsterCell(target.Index, now);
            Schedule(now + target.Distance / MinionShotCellsPerSecond, t => TotemImpact(owner, state, centre, t));
        }
    }

    private IEnumerable<byte[]> TotemImpact(Minion owner, TotemState state, (int X, int Y) centre, double now)
    {
        for (int i = 0; i < _monsters.Count; i++)
            if (_monsterLife[i] > 0 && Distance(centre, MonsterCell(i, now)) <= state.Radius && ShotLineClear(centre, MonsterCell(i, now)))
                foreach (var msg in TotemHit(owner, state, i, now)) yield return msg;
    }

    private IEnumerable<byte[]> TotemHit(Minion owner, TotemState state, int i, double now)
    {
        if (!MonsterAliveInWorld(i) || BossUntargetable(i, now)) return [];
        var type = owner.Elements == Poe2SkillKinds.Element.Chaos ? DamageType.Chaos : DamageType.Physical;
        int basis = Math.Max(1, _random.Next(state.Minimum, state.Maximum + 1));
        var hit = state.Modifiers.Apply(DamagePoe2.Of(type, basis), conditions: HitConditions(state.Modifiers, i, now));
        int damage = TypedHitDamage(i, WholeHit(hit.Total), hit, now, state.Modifiers, out _);
        return damage > 0 ? HitWith(owner.Elements, owner, () => DamageMonster(i, damage, now, mitigated: true)) : [];
    }
}
