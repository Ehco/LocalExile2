using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Regular monsters fighting with their whole skill set (PORTING-POE2.md, wave 96): a monster the Gateway gave a
/// <see cref="MonsterKit"/> (data/poe2/monster-skills.json, <c>Game_POE2_MONSTER_SKILLS=1</c>) picks, at each decision
/// once aggroed, a move of its kit: a ready move with a cooldown first, then an everyday ranged move, then its melee
/// (the generic swing, wave 23). Each is the monster's action (S→C 0x1c8 with the skill's Actor id, as the bosses') and a
/// hit the server times and resolves as the boss framework's do: a projectile flies as wave 45's shots, an area, mortar,
/// detonated corpse or leap lands round its cell, a summon wakes its children (placed dormant by the Gateway), a teleport
/// moves it (0x1dd), a timed curse lands on the player (InstanceSessionPoe2.MonsterCurses.cs), another curse or a howl
/// only plays. Immobile monsters (the .ot's Pathfinding) never walk; ranged and caster
/// monsters stay at range and step back from a player who comes near; an on-death skill (the Fungal Zombie's explosion)
/// goes off round the corpse. Without a kit, or with <see cref="MonsterSkillsEnabled"/> off, nothing changes.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    /// <summary>Whether this session plays the monsters' kits (default: <see cref="Poe2MonsterSkills.Enabled"/>).</summary>
    public bool MonsterSkillsEnabled { get; set; } = Poe2MonsterSkills.Enabled;

    /// <summary>Whether an on-death skill also sends the dead monster's action (0x1c8 with the death skill): off by default
    /// (env <c>Game_POE2_MONSTER_DEATH_ACTIONS=1</c>), as a corpse's action is not seen live; the hit (0x1cd) goes out
    /// either way.</summary>
    public bool MonsterDeathActions { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_MONSTER_DEATH_ACTIONS") == "1";

    /// <summary>Corpses a monster's detonation reaches round its target (cells).</summary>
    public const double DetonateNearTargetCells = 10;

    private sealed class KitState
    {
        public readonly Dictionary<MonsterMove, double> Ready = [];
        public bool Started;
        public double KiteAt = double.NegativeInfinity;
        public bool DeathDone;
    }

    private readonly Dictionary<int, KitState> _kitStates = [];

    /// <summary>The i-th monster's kit while the kits play, else null.</summary>
    private MonsterKit? KitOf(int i) =>
        MonsterSkillsEnabled && i >= 0 && i < _monsters.Count && !_bosses.ContainsKey(i) ? _monsters[i].Kit : null;

    private KitState KitStateOf(int i) => _kitStates.TryGetValue(i, out var k) ? k : _kitStates[i] = new KitState();

    /// <summary>Whether the i-th monster's kit has the move ready (tests).</summary>
    public bool KitMoveReady(int i, string effect, double now)
    {
        lock (_lock)
            return KitOf(i)?.Moves.FirstOrDefault(m => m.Effect == effect) is { } move
                && (!KitStateOf(i).Ready.TryGetValue(move, out double at) || now >= at);
    }

    // Whether the monster stands still for good: Pathfinding immobile, unless its state that frees it has been set.
    private bool KitImmobile(int i, MonsterKit kit) =>
        kit.Immobile && !(kit.MobileState is { } free && CurrentObject(i).State(free.State) is int v && v >= free.Value);

    /// <summary>
    /// The i-th monster's decision with its kit (from MonsterTick, aggroed and free): the messages, and whether it acted
    /// (a move, a stand, a step back or an approach to range); false leaves the generic melee and chase to it.
    /// </summary>
    private (bool Acted, List<byte[]> Sent) KitDecide(int i, MonsterKit kit, (int X, int Y) at, (int X, int Y) foe,
        (int X, int Y) player, double now)
    {
        var sent = new List<byte[]>();
        var k = KitStateOf(i);
        var s = _monsterStates[i];
        if (!k.Started)
        {
            // The packs do not all fire at once: each cooldown move starts somewhere in its cooldown (ours).
            k.Started = true;
            foreach (var m in kit.Moves.Where(m => m.CooldownSeconds > 0))
                k.Ready[m] = now + _random.NextDouble() * m.CooldownSeconds * 0.5;
        }
        double d = DistanceFrom(i, foe, now), toPlayer = Distance(at, player), reach = MonsterReach(i, s.Target);
        bool clear = ShotLineClear(at, player);
        bool immobile = KitImmobile(i, kit);
        bool Usable(MonsterMove m)
        {
            if (m.Generic || k.Ready.TryGetValue(m, out double ready) && now < ready) return false;
            if (m.FromReach) return d <= reach + m.MaxCells;      // a melee or a slam
            switch (m.Kind)
            {
                case MonsterMoveKind.Projectile: return toPlayer <= m.MaxCells && clear;
                case MonsterMoveKind.Area:
                    if (toPlayer < m.MinCells || toPlayer > m.MaxCells) return false;
                    // A cast range is not a blast radius. A caster-centred circle cannot land on
                    // a distant target. Leave target-centred, delayed and non-circular attacks alone.
                    if (m.Released is null && m.Geometry is { Data.Shape: 1, Data.Origin: 2 or 3 or 10 or 12 } geometry
                        && geometry.Place(at, player, m.ActorScale) is { } circle)
                        return Poe2GeometryAttack.Contains(circle, player, Poe2ClientReach.Player.TargetingSize);
                    return true;
                case MonsterMoveKind.Mortar or MonsterMoveKind.Curse: return toPlayer >= m.MinCells && toPlayer <= m.MaxCells;
                case MonsterMoveKind.Dash: return !immobile && toPlayer >= m.MinCells && toPlayer <= m.MaxCells && clear;
                case MonsterMoveKind.Teleport: return !immobile && toPlayer <= m.MaxCells;
                case MonsterMoveKind.Summon: return toPlayer <= m.MaxCells && DormantOf(m.SummonVariety).Count > 0;
                case MonsterMoveKind.DetonateDead: return toPlayer <= m.MaxCells + DetonateNearTargetCells && CorpseNear(player, at, m.MaxCells) is not null;
                case MonsterMoveKind.Action: return toPlayer <= m.MaxCells;
                default: return false;
            }
        }
        // A ready move with a cooldown, else an everyday one that is not the plain melee (with the plain melee in reach,
        // one of the two by an even roll).
        var special = kit.Moves.Where(m => !m.Basic && Usable(m)).ToList();
        MonsterMove? pick = special.Count > 0 ? special[_random.Next(special.Count)] : null;
        if (pick is null)
        {
            var basics = kit.Moves.Where(m => m.Basic && Usable(m)).ToList();
            bool meleeInReach = _monsters[i].Attack is not null && d <= reach;
            var ranged = basics.Where(m => !m.FromReach).ToList();
            var melee = basics.Where(m => m.FromReach).ToList();
            if (!meleeInReach && ranged.Count > 0) pick = ranged[_random.Next(ranged.Count)];
            else if (meleeInReach && melee.Count > 0 && _random.Next(melee.Count + 1) > 0) pick = melee[_random.Next(melee.Count)];
            else if (meleeInReach) return (false, sent);      // the generic swing
            else if (ranged.Count > 0) pick = ranged[_random.Next(ranged.Count)];
        }
        if (pick is not null)
        {
            sent.AddRange(KitUse(i, kit, k, pick, at, foe, player, now));
            return (true, sent);
        }
        if (_monsters[i].Attack is not null && d <= reach) return (false, sent);
        if (immobile)
        {
            if (s.Walk.Stop(now) is { } stop) sent.Add(SendWalk(MonsterId(i), s.Walk, stop, now));
            return (true, sent);
        }
        if (!kit.KeepsDistance) return (false, sent);
        // A ranged monster: back off from a player who came near, walk into range, else hold its ground.
        double keep = Math.Max(reach + 4, kit.RangeCells * Poe2MonsterSkills.KiteShare);
        if (!kit.BarelyMoves && toPlayer < keep && now >= k.KiteAt && KiteCell(i, at, player) is { } away)
        {
            k.KiteAt = now + Poe2MonsterSkills.KiteEverySeconds;
            s.Walk.Speed = Math.Max(1, _monsters[i].Variety?.MovementSpeed ?? 1) * MonsterSpeedScale * (1 - MonsterChillSlow(i, now)) * MonsterActionSpeed(i, now);
            if (s.Walk.Go(away, now, MonsterCorrectionSeconds) is { } order) sent.Add(SendWalk(MonsterId(i), s.Walk, order, now));
            return (true, sent);
        }
        if (toPlayer > kit.RangeCells || !clear)
        {
            double stopAt = toPlayer > kit.RangeCells ? kit.RangeCells * ShotApproach : 1;
            (int X, int Y) target;
            if (_walkable is { } walkable) target = ChaseStep(i, walkable, at, player, stopAt);
            else
            {
                double share = toPlayer <= 0 ? 0 : Math.Max(0, (toPlayer - stopAt) / toPlayer);
                target = ((int)Math.Round(at.X + (player.X - at.X) * share), (int)Math.Round(at.Y + (player.Y - at.Y) * share));
            }
            s.Walk.Speed = Math.Max(1, _monsters[i].Variety?.MovementSpeed ?? 1) * MonsterSpeedScale * (1 - MonsterChillSlow(i, now)) * MonsterActionSpeed(i, now);
            if (s.Walk.Go(target, now, MonsterCorrectionSeconds) is { } order) sent.Add(SendWalk(MonsterId(i), s.Walk, order, now));
            return (true, sent);
        }
        if (s.Walk.Stop(now) is { } hold) sent.Add(SendWalk(MonsterId(i), s.Walk, hold, now));
        return (true, sent);
    }

    // A walkable cell about KiteCells farther from the player, turned up to 60° either way; null when none.
    private (int X, int Y)? KiteCell(int i, (int X, int Y) at, (int X, int Y) player)
    {
        double dx = at.X - player.X, dy = at.Y - player.Y, length = Math.Sqrt(dx * dx + dy * dy);
        if (length == 0) (dx, dy, length) = (1, 0, 1);
        foreach (int degrees in (int[])[0, 30, -30, 60, -60])
        {
            double r = degrees * Math.PI / 180, ux = (dx * Math.Cos(r) - dy * Math.Sin(r)) / length, uy = (dx * Math.Sin(r) + dy * Math.Cos(r)) / length;
            var cell = ((int)Math.Round(at.X + ux * Poe2MonsterSkills.KiteCells), (int)Math.Round(at.Y + uy * Poe2MonsterSkills.KiteCells));
            if (_walkable is not { } walkable || walkable(cell.Item1, cell.Item2) && ShotLineClear(at, cell)) return cell;
        }
        return null;
    }

    // The unused corpse nearest the target, within DetonateNearTargetCells of it and maxCells of the monster.
    private int? CorpseNear((int X, int Y) target, (int X, int Y) from, double maxCells)
    {
        int? best = null;
        double bestD = double.PositiveInfinity;
        for (int j = 0; j < _monsters.Count; j++)
        {
            if (_monsterLife[j] > 0 || _usedCorpses.Contains(j) || _dormant.Length > j && _dormant[j]) continue;
            var c = MonsterCell(j, 0);
            double dt = Distance(c, target);
            if (dt > DetonateNearTargetCells || Distance(c, from) > maxCells || dt >= bestD) continue;
            (best, bestD) = (j, dt);
        }
        return best;
    }

    private IEnumerable<byte[]> KitUse(int i, MonsterKit kit, KitState k, MonsterMove move, (int X, int Y) at, (int X, int Y) foe,
        (int X, int Y) player, double now)
    {
        var s = _monsterStates[i];
        var sent = new List<byte[]>();
        if (s.Walk.Stop(now) is { } stop) sent.Add(SendWalk(MonsterId(i), s.Walk, stop, now));
        sent.AddRange(ResyncIfDrifted(i, now));
        double slow = MonsterActionSpeed(i, now);
        double seconds = move.ActionSeconds / slow, delay = move.DelaySeconds / slow;
        // The animation clock: the move's clip lands at its contact (its sweep for a melee) and lasts its length; the
        // action's own sequence seeds the clip the client picks.
        s.SwingSequence = NextActionSequence(MonsterId(i));
        bool queueable = false;
        var swing = ClockedSwing(_monsters[i], move.Animation, at, move.FromReach ? foe : player, (int)Math.Round(move.ActionSeconds * 1000),
            move.Kind == MonsterMoveKind.Melee, s.SwingSequence);
        // Whether the client plays a queued hit at that moment of its own (ClientPlaysQueued: a contact event, or the
        // Melee class's sweep).
        if (swing is { } clocked)
            (seconds, delay, queueable) = (clocked.DurationSeconds / slow, Math.Min(clocked.ContactSeconds, clocked.DurationSeconds) / slow,
                ClientPlaysQueued(clocked.Source, move.MeleeAction));
        // Every contact event of the clip (a TriggerBeam fires its part on each), else the move's one hit time.
        IReadOnlyList<double> contacts = swing is { } all ? [.. all.ContactsSeconds.Select(c => c / slow)] : [delay];
        if (move.CooldownSeconds > 0) k.Ready[move] = now + move.CooldownSeconds;
        (s.SwingFrom, s.Throw, s.Hit) = (at, false, null);
        // The client's action lasts its clip even when the clip times no hit (Monster.ot's
        // action_attack_or_cast_time_uses_animation_length; a walk before its end is not walked: Bosses.cs StartMove).
        s.FreeAt = s.NextDecision = now + Math.Max(seconds, ClipSecondsOf(i, move.Animation, move.ActionSeconds, s.SwingSequence) / slow);
        var aim = move.FromReach ? foe : player;
        uint? target = move.Kind == MonsterMoveKind.Melee ? s.Target ?? PlayerId : null;
        var damage = (move.Damage.Min, Math.Max(move.Damage.Min, move.Damage.Max));
        switch (move.Kind)
        {
            case MonsterMoveKind.Melee:
            {
                var swingTarget = s.Target;
                double reach = MonsterReach(i, swingTarget) + move.MaxCells;
                // Queued (MonsterHitSync), the hit is decided and sent two frames before the clip's contact (or its sweep
                // reaching the player), its damage at that moment (MeleeHitOnPlayer).
                bool queued = QueuesHit(i, queueable, swingTarget);
                double strike = now + delay;
                Schedule(now + Math.Max(0, delay - (queued ? QueuedHitLeadSeconds : 0)), t =>
                {
                    if (!MonsterAlive(i) || IsMonsterFrozen(i, t) || _playerLife <= 0) return [];
                    if (swingTarget is uint minion) return MonsterHitMinion(i, KitAttack(i, damage), minion, t);
                    var p = Walk.Cell(t);
                    return Distance(at, p) <= reach + DodgeSlack
                        // The monster named: a kit melee is an attack, so the player's evasion and block apply to it
                        // (AvoidHit) and its hit types and ailments are the monster's, as the plain swing's.
                        ? MeleeHitOnPlayer(i, at, p, DamagePlayer(Weakened(i, KitAttack(i, damage), t), t, i), queued, strike) : [];
                });
                break;
            }
            case MonsterMoveKind.Projectile:
                if (move.Shot is { } shot)
                {
                    var aimAt = player;
                    ushort shotSequence = s.SwingSequence;
                    Schedule(now + delay, t =>
                    {
                        if (!MonsterAlive(i)) return [];
                        // The client's volley: its count, fan, range, steps and touch (Poe2MonsterVolley).
                        if (LaunchVolley(i, KitAttack(i, damage, move.MaxCells) with { Projectile = shot }, at, aimAt, t, shotSequence))
                            return [];
                        double dx = aimAt.X - at.X, dy = aimAt.Y - at.Y, length = Math.Sqrt(dx * dx + dy * dy);
                        if (length == 0) (dx, dy, length) = (0, 1, 1);
                        _monsterShots.Add(new MonsterShot
                        {
                            Monster = i, Attack = KitAttack(i, damage, move.MaxCells) with { Projectile = shot },
                            X = at.X, Y = at.Y, Ux = dx / length, Uy = dy / length, Length = move.MaxCells + ShotOvershootCells, Release = t,
                            Sequence = shotSequence,
                        });
                        return [];
                    });
                }
                break;
            case MonsterMoveKind.Area:
                // A slam lands where its target stood in its reach; a ranged area at the player.
                aim = move.FromReach ? foe : player;
                if (move.Released is { } released)
                {
                    // A delayed blast: released at the cast's contact (the effect placed at the target), its hit at the
                    // effect's own contact, whatever the caster's clip does meanwhile.
                    var blastAt = aim;
                    if (ReleasedEffectObjects)
                        Schedule(now + delay, t => MonsterAlive(i) ? [ReleasedEffectObject(released, blastAt, t)] : []);
                    KitCircle(i, aim, move.RadiusCells, damage, now + delay + move.LandsAfterSeconds, needsAlive: true);
                }
                // A geometry skill: the client's shape from the caster towards its target (Poe2GeometryAttack).
                else if (move.Geometry is { } geometry)
                    KitGeometry(i, geometry, move.ActorScale, at, aim, damage, now + delay, needsAlive: true, slow);
                else KitCircle(i, aim, move.RadiusCells, damage, now + delay, needsAlive: true);
                break;
            case MonsterMoveKind.Mortar:
            {
                // The client draws the shell itself from the 0x1c8 (MonsterMortar 0x141beb230, its projectile the
                // MonsterMortar row named by skill_behaviour_variation); its landing hit names the action's detached clone.
                // With the client's flight (Poe2MonsterVolley): each shell of the volley flies from the release to its fan
                // point at the projectile's speed and its area strikes there when it lands, naming its own clone.
                if (Poe2MonsterVolley.Enabled && move.Shot?.Volley is { } volley)
                {
                    var flights = volley.Fly(at, player);
                    LastMonsterVolley = flights;
                    foreach (var f in flights)
                        KitCircle(i, f.End, move.RadiusCells, damage, now + delay + f.Seconds, needsAlive: false,
                            projectileSequence: s.SwingSequence, clone: f.CloneIndex);
                    break;
                }
                double speed = move.Shot?.CellsPerSecond ?? Poe2MonsterSkills.MortarCellsPerSecond;
                KitCircle(i, player, move.RadiusCells, damage, now + delay + Distance(at, player) / Math.Max(1, speed), needsAlive: false,
                    projectileSequence: s.SwingSequence);
                break;
            }
            case MonsterMoveKind.Curse:
                if (move.Curse is { } curse) KitCurse(i, curse, player, now + delay);
                break;
            case MonsterMoveKind.DetonateDead:
                if (CorpseNear(player, at, move.MaxCells) is int corpse)
                {
                    _usedCorpses.Add(corpse);
                    aim = MonsterCell(corpse, 0);
                    KitCircle(i, aim, move.RadiusCells, damage, now + delay, needsAlive: false);
                }
                break;
            case MonsterMoveKind.Dash:
            {
                // A long melee reach can leave a charge outside its own impact circle.
                // Keep the original stand-off for geometric slams and movement-only skills.
                double stopDistance = Math.Max(1, MonsterReach(i) - 1);
                if (damage.Item2 > 0 && move.Geometry is null)
                    stopDistance = Math.Min(stopDistance, Math.Max(2, move.RadiusCells));
                var landing = BossToward(player, at, stopDistance);
                if (_walkable is { } walkable && !walkable(landing.X, landing.Y)) landing = player;
                aim = landing;
                ScheduleAction(now + delay, t => { if (MonsterAlive(i)) _monsterStates[i].Walk.Place(landing, t); });
                // The leap's slam: a geometry part from where it lands (the caster's cell then), facing the player.
                if (damage.Item2 > 0 && move.Geometry is { } slam)
                    KitGeometry(i, slam, move.ActorScale, landing, player, damage, now + delay, needsAlive: true, slow);
                else if (damage.Item2 > 0) KitCircle(i, landing, Math.Max(move.RadiusCells, 2), damage, now + delay, needsAlive: true);
                break;
            }
            case MonsterMoveKind.Teleport:
            {
                double far = Poe2MonsterSkills.TeleportToCells + move.TeleportExtraCells;
                var to = KiteCellAt(player, at, far) ?? at;
                aim = to;
                Schedule(now + delay, t =>
                {
                    if (!MonsterAlive(i)) return [];
                    _monsterStates[i].Walk.Place(to, t);
                    return [InstanceMovementPoe2.Teleport(MonsterId(i), to.X, to.Y)];
                });
                break;
            }
            case MonsterMoveKind.Summon:
            {
                var pool = DormantOf(move.SummonVariety).OrderBy(j => Distance(MonsterCell(j, 0), at)).Take(Math.Max(1, move.SummonCount)).ToList();
                var around = player;
                Schedule(now + delay, t =>
                {
                    if (!MonsterAlive(i)) return [];
                    var woken = new List<byte[]>();
                    for (int n = 0; n < pool.Count; n++)
                    {
                        double angle = n * 2 * Math.PI / pool.Count;
                        var cell = ((int)Math.Round(around.X + Math.Cos(angle) * 4), (int)Math.Round(around.Y + Math.Sin(angle) * 4));
                        if (_walkable is { } w && !w(cell.Item1, cell.Item2)) cell = around;
                        woken.AddRange(WakeDormant(pool[n], cell, t));
                    }
                    return woken;
                });
                break;
            }
        }
        // The objects the server creates for it (FungalCascade's mushrooms, the vine pod).
        if (move.Spawns is { } spawns && KitSpawnedObjects) KitSpawns(i, spawns, at, player, contacts, now);
        // Its ground at the target (wave 81's grounds; only with Game_POE2_GROUND_EFFECTS=1).
        if (move.Ground is { } ground && GroundEffectsEnabled)
        {
            var hit = move.Damage.Max > 0 ? damage : _monsters[i].Attack is { } a ? (a.MinimumDamage, a.MaximumDamage) : (1, 1);
            if (BossGroundSpec(ground.AsBossSkill(), aim, hit, $"kit:{i}:{ground.Id}") is { } spec)
                Schedule(now + delay, t => MonsterAlive(i) ? AddGround(spec, t) : []);
        }
        sent.Add(InstanceSkillsPoe2.ActionStarted(MonsterId(i), at.X, at.Y, aim.X, aim.Y, move.SkillId, MonsterActionFlags, target,
            s.SwingSequence));
        return sent;
    }

    /// <summary>Whether a kit move's SpawnObject part creates its objects (default <see cref="Act1BossScripts.SpawnedObjects"/>,
    /// env <c>Game_POE2_SPAWNED_OBJECTS=0</c> turns it off with the bosses').</summary>
    public bool KitSpawnedObjects { get; set; } = Act1BossScripts.SpawnedObjects;

    /// <summary>
    /// A move's server-spawned objects (PORTING-POE2.md, "Spawned objects of the regular monsters"). A GeometryTrigger:
    /// the waves from the clip's contact events by the row's mode (<see cref="GeometryTriggerData.WaveSeconds"/>), each at
    /// the points <see cref="GeometryTriggerRun"/> places (the caster's facing towards its target, as it turns to cast),
    /// cells the walkable map refuses skipped unless the row skips the reachability test (+0x92). A TriggerBeam: one
    /// object per contact event at the beam's end, the action's target location (the part's placement 4). Each object is
    /// one of the SpawnObject row's types, turned by its orientation, and removed when its default clip ends (ours: the
    /// types' later clips and states are the server AI's). The monster must be alive at the first contact (the action
    /// reaches it); a mode-2 trigger's later waves come from its detached clone and go on.
    /// </summary>
    private void KitSpawns(int i, MonsterSpawns spawns, (int X, int Y) at, (int X, int Y) target, IReadOnlyList<double> contacts, double now)
    {
        if (contacts.Count == 0) return;
        var schedule = new List<(double At, (int X, int Y) Cell)>();
        if (spawns.Trigger is { } trigger)
        {
            var run = new GeometryTriggerRun(trigger, at, target, (target.X - at.X, target.Y - at.Y), _random);
            for (int w = 0; w < trigger.Waves; w++)
            {
                int contact = trigger.WaveContact(w);
                if (contact >= contacts.Count) break;
                double t = contacts[contact] + trigger.WaveSeconds(w) + trigger.DelayMs / 1000.0;
                foreach (var p in run.Wave(w))
                    if (trigger.NoReachCheck || WalkableCell(p.X, p.Y)) schedule.Add((t, p));
            }
        }
        else if (spawns.Beam is not null)
            foreach (double c in contacts) schedule.Add((c, target));
        if (schedule.Count == 0) return;
        double first = contacts[0];
        bool started = false;
        foreach (var (offset, cell) in schedule.OrderBy(x => x.At))
        {
            var point = cell;
            Schedule(now + offset, t =>
            {
                if (offset <= first + 1e-9) started |= MonsterAlive(i);
                return started && KitSpawnedObject(spawns.Spawn, point, t) is { } create ? [create] : [];
            });
        }
    }

    // One of a SpawnObject row's types at a cell (0x2f7), removed (0x2fa) when its default clip ends; null for a type the
    // server cannot write or whose clip length is not known (it would never be removed).
    private byte[]? KitSpawnedObject(SpawnObjectData spawn, (int X, int Y) at, double now)
    {
        var o = spawn.Objects[spawn.Objects.Length == 1 ? 0 : _random.Next(spawn.Objects.Length)];
        if (o.Components is not { } components || !ServerObjectPoe2.CanSerialize(o.Type, components) || o.ClipMs is not int length)
            return null;
        // Orientation 7: a random turn in [0, 2π) (0x141afb1d9); the other orientations are not built (0).
        float rotation = spawn.Orientation == 7 ? (float)(_random.NextDouble() * Math.Tau) : 0;
        var obj = new ServerObjectPoe2(o.Type, at.X, at.Y, components, Rotation: rotation, SharedStates: o.SharedStates)
        {
            SharedTimers = o.SharedTimers,
        };
        return SpawnObject(o.Type, obj.Blob(), now, length / 1000.0).Create;
    }

    /// <summary>Whether a released effect (a delayed blast) is shown as its own object, as the real server places it (env
    /// <c>Game_POE2_RELEASED_EFFECT_OBJECTS=0</c> turns the object off; the hit keeps its timing either way).</summary>
    public bool ReleasedEffectObjects { get; set; } = Environment.GetEnvironmentVariable("Game_POE2_RELEASED_EFFECT_OBJECTS") != "0";

    /// <summary>The type a released effect is created as: PermanentServerEffect.ot (Positioned, BaseEvents, Animated), so
    /// it plays its .ao's default clip until the server removes it. (ServerEffect.ot adds LimitedLifespan, whose data is
    /// not decoded.)</summary>
    public const string ReleasedEffectType = "Metadata/Effects/PermanentServerEffect";

    // The released effect's object at the target, removed when its clip ends (S→C 0x2f7, then 0x2fa).
    private byte[] ReleasedEffectObject(Poe2MonsterSkills.ReleasedData r, (int X, int Y) at, double now)
    {
        var o = new ServerObjectPoe2(ReleasedEffectType, at.X, at.Y, ["Positioned", "BaseEvents", "Animated"], Model: r.Ao);
        return SpawnObject(ReleasedEffectType, o.Blob(), now, r.LengthMs / 1000.0).Create;
    }

    // A walkable cell `cells` from the player, on the monster's side (turned up to 90° to find one).
    private (int X, int Y)? KiteCellAt((int X, int Y) player, (int X, int Y) at, double cells)
    {
        double dx = at.X - player.X, dy = at.Y - player.Y, length = Math.Sqrt(dx * dx + dy * dy);
        if (length == 0) (dx, dy, length) = (1, 0, 1);
        foreach (int degrees in (int[])[0, 30, -30, 60, -60, 90, -90])
        {
            double r = degrees * Math.PI / 180, ux = (dx * Math.Cos(r) - dy * Math.Sin(r)) / length, uy = (dx * Math.Sin(r) + dy * Math.Cos(r)) / length;
            var cell = ((int)Math.Round(player.X + ux * cells), (int)Math.Round(player.Y + uy * cells));
            if (_walkable is not { } walkable || walkable(cell.Item1, cell.Item2)) return cell;
        }
        return null;
    }

    // A move's damage as an attack record (the shots and Weakened take one).
    private Poe2Monsters.Attack KitAttack(int i, (int Min, int Max) damage, double reach = 1) =>
        (_monsters[i].Attack ?? _monsters[i].Ranged ?? new Poe2Monsters.Attack(1, 1, 1000, 1, 0, 0)) with
        {
            MinimumDamage = Math.Max(1, damage.Min), MaximumDamage = Math.Max(Math.Max(1, damage.Min), damage.Max), Reach = (int)Math.Ceiling(reach),
        };

    // An area's hit at time `at`: the player within the radius (and the slack) of the centre takes the damage, with the
    // action hit from the monster (0x1cd); dropped when the monster died first, unless the area is already on its way.
    // A projectile's landing (a mortar shell) names the action that fired it (`projectileSequence`, MonsterProjectileHit).
    private void KitCircle(int i, (int X, int Y) centre, double radius, (int Min, int Max) damage, double at, bool needsAlive,
        ushort? projectileSequence = null, byte clone = InstanceSkillsPoe2.FirstDetachedClone)
    {
        if (damage.Max <= 0) return;
        Schedule(at, t =>
        {
            if (needsAlive && !MonsterAlive(i) || _playerLife <= 0) return [];
            var p = Walk.Cell(t);
            if (Distance(p, centre) > radius + AreaSlack) return [];
            var from = MonsterCell(i, t);
            byte angle = InstanceSkillsPoe2.HitAngle(p.X - from.X, p.Y - from.Y);
            return HitOnPlayer(projectileSequence is ushort sequence
                    ? MonsterProjectileHit(i, sequence, angle, clone)
                    : InstanceSkillsPoe2.ActionHit(MonsterId(i), PlayerId, MonsterShotHitFlags, angle, sequence: null),
                DamagePlayer(Weakened(i, KitAttack(i, damage), t), t));
        });
    }

    /// <summary>
    /// A geometry skill's hit (PORTING-POE2.md, "GeometryAttack and GeometrySpell: the record and the shape"): placed at
    /// its contact as the client's Geometry action places it (<see cref="Poe2GeometryAttack.Place"/>, the caster facing
    /// its target), the player taken once, at the first of the action's collections (<see cref="Poe2GeometryAttack.Steps"/>:
    /// the contact, or each step of the expansion) whose shape holds the player's cell with the player's targeting size
    /// (Character.ot's object_targeting_size 3, <see cref="Poe2ClientReach.Player"/>). With <paramref name="needsAlive"/>
    /// the monster must live at the contact (the action reaches it); its expansion goes on after.
    /// </summary>
    private void KitGeometry(int i, GeometrySkill geometry, double actorScale, (int X, int Y) caster, (int X, int Y) target,
        (int Min, int Max) damage, double contact, bool needsAlive, double actionSpeed)
    {
        if (damage.Max <= 0 || geometry.Place(caster, target, actorScale) is not { } cast) return;
        bool done = false;
        var steps = Poe2GeometryAttack.Steps(cast, actionSpeed);
        for (int k = 0; k < steps.Count; k++)
        {
            var (seconds, band) = steps[k];
            bool first = k == 0;
            Schedule(contact + seconds, t =>
            {
                if (first && needsAlive && !MonsterAlive(i)) done = true;
                if (done || _playerLife <= 0) return [];
                var p = Walk.Cell(t);
                if (!Poe2GeometryAttack.Contains(cast, p, Poe2ClientReach.Player.TargetingSize, band)) return [];
                done = true;
                var from = MonsterCell(i, t);
                byte angle = InstanceSkillsPoe2.HitAngle(p.X - from.X, p.Y - from.Y);
                return HitOnPlayer(InstanceSkillsPoe2.ActionHit(MonsterId(i), PlayerId, MonsterShotHitFlags, angle, sequence: null),
                    DamagePlayer(Weakened(i, KitAttack(i, damage), t), t));
            });
        }
    }

    // After a hit on a monster (from DamageMonster): a kit monster's on-death skills, once.
    private IEnumerable<byte[]> KitAfterDamage(int i, double now)
    {
        if (_monsterLife[i] > 0 || KitOf(i) is not { OnDeath.Count: > 0 } kit) yield break;
        var k = KitStateOf(i);
        if (k.DeathDone) yield break;
        k.DeathDone = true;
        var at = MonsterCell(i, now);
        foreach (var death in kit.OnDeath)
        {
            if (MonsterDeathActions)
                yield return InstanceSkillsPoe2.ActionStarted(MonsterId(i), at.X, at.Y, at.X, at.Y, death.SkillId, MonsterActionFlags);
            if (death.Geometry is { } geometry)   // facing the player (the server's corpse has no other facing)
                KitGeometry(i, geometry, death.ActorScale, at, PlayerCellAt(now), death.Damage, now + Poe2MonsterSkills.DeathDelaySeconds,
                    needsAlive: false, 1);
            else KitCircle(i, at, death.RadiusCells, death.Damage, now + Poe2MonsterSkills.DeathDelaySeconds, needsAlive: false);
            if (death.Ground is { } ground && GroundEffectsEnabled
                && BossGroundSpec(ground.AsBossSkill(), at, death.Damage.Max > 0 ? death.Damage : (_monsters[i].Attack is { } a ? (a.MinimumDamage, a.MaximumDamage) : (1, 1)),
                    $"death:{i}:{ground.Id}") is { } spec)
                Schedule(now + Poe2MonsterSkills.DeathDelaySeconds, t => AddGround(spec, t));
        }
    }

    /// <summary>The kit moves of the i-th monster (tests, logs).</summary>
    public IReadOnlyList<MonsterMove> KitMoves(int i) { lock (_lock) return KitOf(i)?.Moves ?? []; }
}
