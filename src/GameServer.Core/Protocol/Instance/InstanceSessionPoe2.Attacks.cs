using GameServer.Core.World;

namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// Player attack skills from their gems' data (K2; <see cref="AttacksPoe2"/>): strikes, slams, projectiles with pierce,
/// fork and chains, falling arrows, jumps, charges and escapes, the crossbow's ammo, and the stun their hits build up on the
/// monsters. A gem without the attack data (an older gems.json: no "skillTypes") keeps the earlier paths (wave 30
/// follow-up: <see cref="BeginAreaAttack"/>, the single hit of <see cref="BeginAttack"/>).
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    // The gem behind a skill id (FirstGemSkillId + slot), its level's combat values with its supports applied and the
    // supports' values; null for the other skills.
    private (Poe2Gems.Gem Gem, Poe2Gems.Combat? Combat, IReadOnlyList<(Poe2Gems.Gem Gem, int Level)> Supports)? GemAttackOf(uint skillId)
    {
        uint slot = skillId - InstanceGemsPoe2.FirstGemSkillId;
        if (skillId < InstanceGemsPoe2.FirstGemSkillId || slot >= InstanceGemsPoe2.SkillSlotCount || !_gems.TryGetValue((byte)slot, out var g))
            return null;
        // The supports that fit, with their speed, as the skill's record has them (InstanceGemsPoe2.Skill): the client swings
        // by the record, and the hits have to land with its swing.
        var supports = SupportsOf((byte)slot);
        return (g.Gem, InstanceGemsPoe2.SupportedCombat(g.Gem, EquippedLevel(g.Gem, g.Level), supports), supports);
    }

    /// <summary>
    /// How many projectiles a gem attack fires: when its record carries the count (<see
    /// cref="Poe2SkillRecordStats.PlayerProjectileStats"/>, the main stat set fires projectiles), the client's volley count
    /// over the same stats (<see cref="Poe2ProjectileCount.Volley"/>, an attack, Character.ot's innate minimum of one) with
    /// the compatible supports' <c>number_of_additional_projectiles</c>; else the hit's own count as before.
    /// </summary>
    private int AttackProjectileCount(uint skillId, int hitProjectiles)
    {
        uint slot = skillId - InstanceGemsPoe2.FirstGemSkillId;
        if (!Poe2SkillRecordStats.AdditionalCount || skillId < InstanceGemsPoe2.FirstGemSkillId || slot >= InstanceGemsPoe2.SkillSlotCount
            || !_gems.TryGetValue((byte)slot, out var g))
            return hitProjectiles;
        var stats = SkillCooldownPoe2.SkillStats(g.Gem, EquippedLevel(g.Gem, g.Level));
        var flags = g.Gem.Effect.Sets is [var set, ..] ? set.Flags : null;
        if (!Poe2SkillRecordStats.FiresProjectiles(stats, flags)) return hitProjectiles;
        int additional = SupportsPoe2.Modifiers(g.Gem, SupportsPoe2.Compatible(g.Gem, SupportsOf((byte)slot))).AdditionalProjectiles;
        var extra = additional != 0 ? new Dictionary<string, int> { ["number_of_additional_projectiles"] = additional } : null;
        var view = Poe2ProjectileCount.RecordView(Poe2ProjectileCount.Stats(stats, flags, g.Gem.Effect.Types, extra), innateMinimum: true);
        return Math.Max(1, Poe2ProjectileCount.Volley(view, Poe2ProjectileCount.KindOf(g.Gem.Effect.Types)));
    }

    /// <summary>Whether the server refuses a use of the skill: a gem attack whose weapon requirement the main hand does not
    /// meet (Lightning Arrow without a bow, Rolling Slam without a mace). The client greys it; a use that still comes gets
    /// no echo and costs nothing.</summary>
    private bool AttackRefused(uint skillId)
    {
        if (GemAttackOf(skillId) is not { } g || AttacksPoe2.ShapeOf(g.Gem, g.Combat) is null) return false;
        var skill = _player.Skills?.FirstOrDefault(s => s.Id == skillId);
        return !AttacksPoe2.WeaponAllows(g.Gem, skill is null ? 0 : AttackPoe2.WieldableOf(skill));
    }

    // A hit of an attack skill on its way: it lands at At, on the live monster Target when it is still within Reach cells
    // of the player (a strike on a target), else on the monsters within Radius cells of Centre (the nearest one only when
    // Single). Carry, when set, is where the action has taken the player by then.
    private sealed record SkillHit(double At, (int X, int Y) Centre, int? Target, double Radius, bool Single, int Minimum,
        int Maximum, int Stun, (int X, int Y)? Carry, double Reach, double? Released = null, AttackUse? Use = null, int Set = 0, bool Aftershock = false);

    private readonly List<SkillHit> _skillHits = [];

    // A projectile of an attack (an arrow, a bolt, a thrown spear): it leaves (X, Y) at Release along (Ux, Uy), flies
    // Length cells, strikes the live monsters it passes (each once), pierces PierceLeft more, may fork, then chains ChainsLeft
    // times to the nearest monster not struck yet; a hit with a Radius also hits the monsters round the one struck.
    private sealed class SkillProjectile
    {
        public double X, Y, Ux, Uy, Release, Flown, Length, Radius;
        public int PierceLeft, ChainsLeft, Minimum, Maximum, Stun;
        public bool Bounced;
        // The use and the stat set it is of; the main shot's impact brings the gem's further sets (AttackFollowUps). Lands:
        // it comes down at the end of its flight.
        public AttackUse? Use;
        public int Set;
        public bool Follows, Lands;
        // The supports' chance (percent) to pierce a monster struck once PierceLeft is used up; what it has done so far.
        public int PierceChance;
        public bool Pierced, Forked, Chained, Burst;
        public bool CanFork;
        public bool FromPlayer = true;
        // The monster the use named, and this arrow's place in its volley: at the release the volley turns to where
        // the monster is then (ReleaseAim, InstanceSessionPoe2.Spells.cs).
        public int? Target;
        public int VolleyIndex, VolleyCount = 1;
        public readonly HashSet<int> Struck = [];
        // The use's aimed cell (absolute, after StartAim) and the player's cell then; the volley's release geometry
        // (shared by its arrows), null for the earlier straight lines from the player's cell.
        public (int X, int Y) AimCell, UseFrom;
        public VolleyGeometry? Geometry;
        // The Projectiles row's CollisionRadius (the touch test), the base Projectile.ot's 1 when the row is not known.
        public int CollisionRadius = Poe2Spells.BaseProjectileCollisionRadius;
        // Its speed (cells a second): the Projectiles row's ProjectileSpeed when the row is known, else ours; with the supports'.
        public double CellsPerSecond = ProjectileCellsPerSecond;

        // Keep the shot's damage, collision, pierce and chain stats. Both paths continue the same shot, so they
        // deliberately share Struck, including hits either child makes after the fork. Neither can fork again.
        public SkillProjectile Branch((int X, int Y) origin, double now, double remaining, double angle)
        {
            var child = (SkillProjectile)MemberwiseClone();
            (child.CanFork, child.Forked) = (false, true);
            (child.X, child.Y, child.Release, child.Flown, child.Length) = (origin.X, origin.Y, now, 0, remaining);
            (child.Ux, child.Uy) = (Math.Cos(angle), Math.Sin(angle));
            return child;
        }
    }

    /// <summary>An attack gem's projectile speed in cells a second: its Projectiles row's ProjectileSpeed (world units a
    /// second, <see cref="Poe2Spells.ProjectileSpeeds"/>) when the row is known by the effect's name, else
    /// <see cref="ProjectileCellsPerSecond"/> (ours, Chaos Bolt's wand row).</summary>
    public static double AttackProjectileSpeed(string effectId) =>
        Poe2Spells.ProjectileSpeeds.TryGetValue(effectId, out int speed) ? speed / UnitsPerCell : ProjectileCellsPerSecond;

    // The speed of a use's projectiles: the gem's, times its supports' (at least a hundredth, so that a shot always ends).
    private double ShotSpeed(AttackUse use) =>
        (ProjectileGeometry ? AttackProjectileSpeed(use.Gem.Effect.Id) : ProjectileCellsPerSecond) * Math.Max(0.01, use.Modifiers.ProjectileSpeedMultiplier);

    // A projectile attack that hits nothing in flight (GroundShot's two kinds), as an area at the ground where it comes
    // down: at the aim, at most RangedAttackRange away. A ProjectileNoCollision + GroundTargetedProjectile shot lands when
    // its flight there ends (its speed, ShotSpeed); a grenade (Grenade + DetonatesAfterTime) bursts
    // base_skill_detonation_time after the release (its bounces, ballistic_projectiles_always_bounce, are not ported: it
    // bursts where it first comes down). Each hit of the level is an area of its radius there. False for other skills.
    private bool GroundShot(AttackUse use, Poe2Gems.Gem gem, IReadOnlyList<Poe2Gems.Hit> hits, AttackPoe2 weapon, (int X, int Y) from,
        (int X, int Y) aim, double contact)
    {
        bool ground = gem.Is("ProjectileNoCollision") && gem.Is("GroundTargetedProjectile") && !gem.Is("Jumping");
        bool grenade = gem.Is("Grenade") && gem.Is("DetonatesAfterTime");
        if (!ground && !grenade) return false;
        var centre = Toward(from, aim, AttackPoe2.RangedAttackRange);
        double at;
        if (grenade)
        {
            at = contact + use.Modifiers.FuseSeconds(use.Value(0, "base_skill_detonation_time"));
        }
        else at = contact + Distance(from, centre) / ShotSpeed(use);
        AddAreaHits(use, hits, weapon, at, centre, null, contact);
        return true;
    }

    // An attack volley's release as the client's (Poe2Projectiles.Fire and Fan), computed once at its release.
    private sealed class VolleyGeometry(Poe2Projectiles.ReleaseStats stats, (float X, float Y)? contact, Poe2Projectiles.FanStats fan)
    {
        public Poe2Projectiles.ReleaseStats Stats { get; } = stats;
        public (float X, float Y)? Contact { get; } = contact;
        public Poe2Projectiles.FanStats Fan { get; } = fan;
        public bool Done;
        public Poe2Projectiles.Release? Release;
        public Poe2Projectiles.Point[]? Points;
    }

    private readonly List<SkillProjectile> _skillProjectiles = [];

    // The crossbow's loaded bolts by ammo skill id (each gem loads its own), and when a load in progress ends.
    private readonly Dictionary<uint, int> _bolts = [];
    private readonly Dictionary<uint, double> _reloadedAt = [];

    // Whether the weapon in hand can use this crossbow ammo skill but its load is not done yet. The load goes on when
    // another action or a weapon swap takes its place as the player's action.
    private bool LoadingAmmo(uint skillId, double now) =>
        _reloadedAt.TryGetValue(skillId, out double ready) && now < ready && !AttackRefused(skillId);

    /// <summary>The bolts loaded for a crossbow ammo skill (0 before its first load).</summary>
    public int LoadedBolts(uint skillId) { lock (_lock) return _bolts.GetValueOrDefault(skillId); }

    /// <summary>A strike's area round its target when the data gives none (cells, ours): the bodies and the estimates' error.</summary>
    public const double StrikeRadius = 1.5;

    /// <summary>
    /// Starts an attack skill of a gem: the use of <paramref name="skillId"/> with the main hand's <paramref
    /// name="weapon"/>, on <paramref name="monster"/> or at <paramref name="aim"/> (relative to the player). False for a
    /// skill this model does not take (not a gem attack, or a gem without the attack data): the caller's older path goes
    /// on. A refused weapon is handled (true) and does nothing.
    /// </summary>
    private bool BeginSkillAttack(uint skillId, AttackPoe2 weapon, int? monster, (int X, int Y) aim, double now, bool inPlace = false)
    {
        if (GemAttackOf(skillId) is not { } g || AttacksPoe2.ShapeOf(g.Gem, g.Combat) is not { } shape) return false;
        if (AttackRefused(skillId)) return true;
        _attackSkillInFlight = skillId;   // wave 95: its hits' kills and stuns give that skill's charges
        var combat = g.Combat;
        var from = Walk.Cell(now);
        if (monster is int m)
        {
            var at = MonsterCell(m, now);
            aim = (at.X - from.X, at.Y - from.Y);
            Provoke(m);
        }
        bool ammo = shape == AttackShapePoe2.Ammo;
        var modifiers = GemModifiers(skillId);
        // A projectile attack aimed at the player's own cell goes where the projectile action's start sends it (StartAim,
        // InstanceSessionPoe2.Spells.cs); a crossbow's ammo shot keeps the earlier rule (its shot effect's flags are not
        // in the gem's sets).
        bool gemProjectile = shape == AttackShapePoe2.Projectile;
        if (gemProjectile && monster is null && aim == (0, 0) && OwnCellAim && ProjectileGeometry && !g.Gem.Effect.Is("Rain"))
        {
            var moved = Poe2Projectiles.OwnCellAim(from, ReleaseSeed);
            aim = (moved.X - from.X, moved.Y - from.Y);
        }
        if (ammo)
        {
            if (combat?.Shot is not { } shot) return true;
            if (_reloadedAt.TryGetValue(skillId, out double ready) && now < ready) return true;    // still loading
            if (_bolts.GetValueOrDefault(skillId) <= 0)
            {
                // Empty: the use loads (the load's time at the gem's speed), the next use fires.
                double start = Math.Max(now, _attackFreeAt);
                double load = Math.Max(1, shot.LoadMs) / (1000.0 * Math.Max(0.01, modifiers.ReloadSpeed));
                _empoweredClips.Remove(skillId);
                _reloadedAt[skillId] = start + load;
                _bolts[skillId] = Math.Max(1, shot.Bolts + modifiers.ExtraBolts);
                _attackFreeAt = start + load;
                return true;
            }
            if (!Roll(modifiers.ConserveAmmo)) _bolts[skillId]--;
            combat = InstanceGemsPoe2.Supported(shot.Combat, modifiers);
            shape = AttackShapePoe2.Projectile;
        }
        var granted = _player.Skills?.FirstOrDefault(s => s.Id == skillId);
        var raw = granted?.UnmodifiedHand;
        // Bladed is an equipment condition, independent of socket compatibility.
        if (granted == null || AttackPoe2.WieldableOf(granted) is not (1 or 3 or 4 or 8 or 9))
            modifiers.WindStacks = modifiers.BladeGain = modifiers.SliceFrenzy = 0;
        modifiers.SpendParry = Math.Max(modifiers.SpendParry,
            combat?.Sets?.FirstOrDefault(s => s.Set == 0)?.Stats.GetValueOrDefault("consume_parry_debuff_on_hit_to_gain_X_frenzy_charges") ?? 0);
        if (raw is not null)
            weapon = weapon with { MinimumDamage = (int)raw.Minimum.Total, MaximumDamage = (int)raw.Maximum.Total };
        ApplyStrikeBonus(skillId, modifiers, ref combat, now);
        if (modifiers.ManaBurst) UseManaBurst(skillId, (from.X + aim.X, from.Y + aim.Y), now);
        AttackConditions(modifiers);
        double boost = AncestralSlam(skillId, g.Gem, modifiers, now);
        if (boost != 1 && combat != null)
            combat = combat with { Hits = [.. combat.Hits.Select(h => h with { Radius = WholeHit(h.Radius * boost) })] };
        if (now < _volatileUntil) GainElement(modifiers, DamageType.Chaos, _volatilePower);
        if (now < _bladesUntil) GainElement(modifiers, DamageType.Physical, _bladeGain);
        if (now < _blazingUntil) GainElement(modifiers, DamageType.Fire, _blazingFire);
        SnapshotInfusions(modifiers, now, false);
        if (g.Gem.Is("Channel") && modifiers.ChannelDamage > 0)
            modifiers.More.Add(new(ChannelBonus(modifiers, now - _channelSince)));
        ResolveRage(modifiers, true, now);
        combat = RageSpeed(combat, modifiers, now);
        double cadence = PrepareStrike(skillId, g.Gem, modifiers, now) * AttackCycle(skillId, g.Gem, modifiers, now)
            * SpendAttackCharges(modifiers, now, g.Gem.Is("Channel"));
        if (combat != null && cadence != 1)
            combat = combat with { ActionTimeMultiplier = combat.ActionTimeMultiplier / cadence };
        PrepareCryAttack(g.Gem, modifiers);
        SnapshotChargeBonus(modifiers, now);
        modifiers.GainFromLifeCost(g.Combat?.Mana ?? 0);
        if (modifiers.PaidUseEffect)
        {
            // Apply each debit now. The single-echo path sends its pool and item updates on the next tick.
            var updates = PaidSupportEffects(modifiers, from, now);
            if (updates.Count > 0) Schedule(now, _ => updates);
        }
        var use = new AttackUse(skillId, g.Gem, combat, weapon, modifiers, ammo)
        {
            WeaponSet = _weaponSet,
            SourceLevel = (_supports.Count > 0)
                && GemOf(skillId) is { } source
                ? InstanceGemsPoe2.SupportedLevel(g.Gem, source.Level, modifiers) : 1,
            Empowered = ammo && _empoweredClips.TryGetValue(skillId, out var clip) && clip.Until > now && clip.Row == g.Gem.Row
                ? clip.Damage : 0,
            PassiveIncrease = AttackPassiveIncrease(skillId, weapon),
            BaseHand = raw,
            Lucky = modifiers.LuckyWhenSurrounded && Surrounded(from, CombatStatsLocked(now), now),
        };
        modifiers.SecondaryLevel = use.SourceLevel;
        modifiers.SecondaryWeapon = weapon;
        IReadOnlyList<Poe2Gems.Hit> hits = combat?.Hits is { Count: > 0 } h ? h : [new Poe2Gems.Hit(0, 0)];
        // The time the client asks the swing's animation for: the hand it picks, at the speed the record carries
        // (InstanceSessionPoe2.PlayerAttackTime.cs).
        var clock = PlayerAttackClock(skillId, weapon, combat);
        double seconds = clock.Seconds;
        double reach = weapon.Projectile ? 0 : (weapon.Range + Math.Max(0, combat?.AddedReach ?? 0)) / UnitsPerCell;
        // On a monster, the reach is where the client's range test holds (PlayerMeleeReach): it walks until then.
        double hitReach = reach + ReachSlack;
        if (g.Gem.Is("Slam") && (modifiers.AftershockChance > 0 || modifiers.AftershockPerQuarter > 0))
        {
            // Reverberate only increases an existing chance. It cannot create an aftershock by itself.
            const string chance = "slam_aftershock_chance_%";
            int basis = modifiers.AftershockChance + use.Value(0, chance) + S(CombatStatsLocked(now), chance);
            if (basis > 0)
                use = use with { AftershockChance = basis + modifiers.AftershockPerQuarter * (int)Math.Floor(seconds * 4) };
        }
        double swing = Math.Max(now, _attackFreeAt);
        // A strike out of reach of its monster or aimed cell, or a slam at a monster: the client walks into reach first,
        // the swing starts on arrival, from there.
        if (!inPlace && !weapon.Projectile && (shape == AttackShapePoe2.Strike || shape == AttackShapePoe2.Slam && monster is not null))
        {
            var target = (from.X + aim.X, from.Y + aim.Y);
            (int X, int Y) stop;
            double arrive;
            if (monster is int target0 && PlayerClientReach)
            {
                hitReach = PlayerMeleeReach(skillId, weapon, combat, target0);
                (stop, arrive, _) = WalkUp(from, target, hitReach, now);
                _approach = stop == from ? null : new(from, stop, now, arrive);
            }
            else (stop, arrive) = Approach(from, target, weapon with { Range = (int)Math.Round(reach * UnitsPerCell) }, now);
            swing = Math.Max(arrive, _attackFreeAt);
            (from, aim) = (stop, (target.Item1 - stop.X, target.Item2 - stop.Y));
        }
        // The contacts of the clip the client plays (InstanceSessionPoe2.PlayerClock.cs), else the earlier shares.
        string effectId = g.Gem.Effect.Id;
        var contacts = PlayerContacts(effectId, skillId, seconds, clock.ByHand);
        double contact = swing + (contacts is [var first, ..] ? first : seconds * ContactPoint);
        switch (shape)
        {
            case AttackShapePoe2.Strike:
                bool echo = AncestralStrike(skillId, g.Gem, modifiers, now);
                for (int k = 0; k < hits.Count; k++)
                {
                    var (min, max) = AttacksPoe2.Damage(weapon, hits[k]);
                    double radius = hits[k].Radius > 0 ? AreaCells(hits[k].Radius) : StrikeRadius;
                    var strike = new SkillHit(HitTime(contacts, k, hits.Count, swing, seconds, effectId), Toward(from, aim, reach), monster, radius + AreaSlack,
                        hits[k].Radius == 0, min, max, hits[k].Stun, null, hitReach + AreaSlack, Use: use, Set: use.SetOfHit(k));
                    _skillHits.Add(strike);
                    if (!echo) continue;
                    for (int n = 1; n <= 2; n++)
                        _skillHits.Add(strike with { At = strike.At + .1 * n, Released = strike.At, Aftershock = true });
                }
                break;
            case AttackShapePoe2.Slam:
            {
                // As wave 30's: the first area at the weapon's reach, the later ones at the reach plus the gem's action
                // distance plus a roll, where the player ends.
                if (monster is null && aim != (0, 0) && contacts?.Length == hits.Count && PlayerTravel(effectId, seconds) is { } way)
                {
                    BeginSlam(use, hits, weapon, way.Travel, way.Contact, from, aim, contacts, swing, seconds);
                    break;
                }
                double weaponReach = weapon.Range / UnitsPerCell;
                double far = (weapon.Range + (combat?.AddedReach ?? 0)) / UnitsPerCell + (hits.Count > 1 ? RollCells : 0);
                for (int k = 0; k < hits.Count; k++)
                {
                    var (min, max) = AttacksPoe2.Damage(weapon, hits[k]);
                    bool last = k == hits.Count - 1 && hits.Count > 1;
                    double radius = (hits[k].Radius > 0 ? AreaCells(hits[k].Radius) : StrikeRadius) + AreaSlack;
                    double at = HitTime(contacts, k, hits.Count, swing, seconds, effectId);
                    if (last) _slamTravel = new(from, Toward(from, aim, Math.Max(0, far - weaponReach)), at, swing + seconds);
                    _skillHits.Add(new(at, Toward(from, aim, k == 0 ? weaponReach : far), null,
                        radius, false, min, max, hits[k].Stun, null, 0,
                        Use: use, Set: use.SetOfHit(k)));
                }
                break;
            }
            case AttackShapePoe2.Projectile:
                // A projectile that never collides (ActiveSkillTypes ProjectileNoCollision with GroundTargetedProjectile:
                // Freezing Salvo) or a grenade that detonates on a timer (Grenade with DetonatesAfterTime) strikes
                // nothing on its way: its area lands round where it comes down (GroundShot).
                if (gemProjectile && ProjectileGeometry && GroundShot(use, g.Gem, hits, weapon, from, aim, contact)) break;
                foreach (var hit in hits.Take(1))
                {
                    var (min, max) = AttacksPoe2.Damage(weapon, hit);
                    // An ammo gem's bolts are its shot effect's, not the record's skill: their own count.
                    var volley = AttacksPoe2.Volley(aim, ammo ? modifiers.AmmoCount(hit.Projectiles) : AttackProjectileCount(skillId, hit.Projectiles));
                    bool nova = modifiers.NovaShots > 0;
                    if (nova) volley = RadialShots(aim, volley.Count);
                    var geometry = !nova && gemProjectile && ProjectileGeometry ? AttackVolleyGeometry(g.Gem.Effect, seconds) : null;
                    var (length, lands) = use.Flight(aim);
                    var barrage = !ammo ? TakeBarrage(g.Gem, now, seconds) : default;
                    for (int pass = 0; pass <= barrage.Repeats; pass++)
                    for (int k = 0; k < volley.Count; k++)
                        _skillProjectiles.Add(new SkillProjectile
                        {
                            Ux = volley[k].X, Uy = volley[k].Y, Release = contact + pass * .1, Length = length, Lands = lands,
                            Use = use, Set = use.SetOfHit(0), Follows = true,
                            Radius = use.RadiusIsFollowUps ? 0 : AreaCells(hit.Radius), PierceLeft = hit.Pierce, ChainsLeft = ChainCount(hit.Chains + use.SupportChains, use.Modifiers),
                            PierceChance = use.SupportPierceChance,
                            CanFork = use.Modifiers.Fork && !lands && !use.Has(use.SetOfHit(0), "projectiles_cannot_fork"),
                            Minimum = pass == 0 ? min : WholeHit(min * barrage.Damage),
                            Maximum = pass == 0 ? max : WholeHit(max * barrage.Damage), Stun = hit.Stun,
                            Target = nova ? null : monster, VolleyIndex = k, VolleyCount = volley.Count,
                            AimCell = (from.X + aim.X, from.Y + aim.Y), UseFrom = from, Geometry = geometry,
                            CollisionRadius = Poe2Spells.ProjectileRows.GetValueOrDefault(g.Gem.Effect.Id)?.CollisionRadius ?? Poe2Spells.BaseProjectileCollisionRadius,
                            CellsPerSecond = ShotSpeed(use),
                        });
                }
                break;
            case AttackShapePoe2.Rain:
            {
                // The arrows go up at the contact and fall on the aimed area a moment later (ours).
                var centre = Toward(from, aim, AttackPoe2.RangedAttackRange);
                for (int k = 0; k < hits.Count; k++)
                {
                    var hit = hits[k];
                    var (min, max) = AttacksPoe2.Damage(weapon, hit);
                    _skillHits.Add(new(contact + RainFallSeconds, centre, null, Math.Max(StrikeRadius, AreaCells(hit.Radius)) + AreaSlack,
                        false, min, max, hit.Stun, null, 0, Use: use, Set: use.SetOfHit(k)));
                }
                break;
            }
            case AttackShapePoe2.Leap:
            {
                // The jump lands at the contact, where the slam hits.
                var land = AttacksPoe2.MoveEnd(from, aim, AttacksPoe2.LeapCells, _walkable);
                AddAreaHits(use, hits, weapon, contact, land, land);
                if (effectId == "WolfPouncePlayer")
                    Schedule(contact + .15, t => PounceMark(land, t), cancellable: true);
                break;
            }
            case AttackShapePoe2.Charge:
            {
                var end = AttacksPoe2.MoveEnd(from, aim, AttacksPoe2.ChargeCells, _walkable);
                double arrive = swing + Distance(from, end) / AttacksPoe2.ChargeCellsPerSecond;
                AddAreaHits(use, hits, weapon, arrive, end, end);
                _attackFreeAt = Math.Max(arrive, contact);
                return true;
            }
            case AttackShapePoe2.Escape:
            {
                // The hit where the player stands (a melee one in front), then the jump back, away from the aim.
                var centre = weapon.Projectile ? from : Toward(from, aim, reach);
                var back = AttacksPoe2.MoveEnd(from, (-aim.X, -aim.Y), AttacksPoe2.EscapeCells, _walkable);
                AddAreaHits(use, hits, weapon, contact, centre, back);
                break;
            }
        }
        _attackFreeAt = swing + seconds;
        NoteActionTiming(skillId, swing, seconds);
        return true;
    }

    // A slam at the ground where its clip takes it: the player goes along the aim as the clip's root motion does, up to a
    // wall or a monster, and each contact is an area in front of the cell it has reached. The aim's distance counts only for
    // the variant. (Without InPlaceFlag the client first walks until the aim is in range, which this does not follow.)
    private void BeginSlam(AttackUse use, IReadOnlyList<Poe2Gems.Hit> hits, AttackPoe2 weapon, Poe2PlayerClips.Travel travel, double contact,
        (int X, int Y) from, (int X, int Y) aim, double[] contacts, double swing, double seconds)
    {
        bool moving = Walk.Walking, step = Math.Sqrt((double)aim.X * aim.X + (double)aim.Y * aim.Y) > weapon.Range;
        var motion = new SlamMotion(aim, swing, swing + seconds, share => travel.At(share, moving, step) / UnitsPerCell,
            FreeWay(from, aim, swing), use, contact);
        _slamTravel = new(from, from, swing + contacts[^1], swing + seconds, Motion: motion);
        for (int k = 0; k < hits.Count; k++)
        {
            var (min, max) = AttacksPoe2.Damage(weapon, hits[k]);
            double at = swing + contacts[k];
            _skillHits.Add(new(at, SlamCentre(_slamTravel, motion, at), null,
                (hits[k].Radius > 0 ? AreaCells(hits[k].Radius) : StrikeRadius) + AreaSlack, false, min, max, hits[k].Stun, null, 0,
                Use: use, Set: use.SetOfHit(k)));
        }
    }

    /// <summary>How long a rain's arrows take to fall after the contact (seconds, ours).</summary>
    public const double RainFallSeconds = 0.3;

    // Each of an attack's hits as an area at `centre` at time `at`, the player taken to `carry` by the first; `released`,
    // when set, is when its projectile left (a later use no longer takes the hit back).
    private void AddAreaHits(AttackUse use, IReadOnlyList<Poe2Gems.Hit> hits, AttackPoe2 weapon, double at, (int X, int Y) centre, (int X, int Y)? carry,
        double? released = null)
    {
        for (int k = 0; k < hits.Count; k++)
        {
            var (min, max) = AttacksPoe2.Damage(weapon, hits[k]);
            _skillHits.Add(new(at, centre, null, Math.Max(StrikeRadius, AreaCells(hits[k].Radius)) + AreaSlack, false, min, max,
                hits[k].Stun, k == 0 ? carry : null, 0, released, use, use.SetOfHit(k)));
        }
    }

    // A new use drops the hits of the last one not landed yet and the projectiles not released (the client drops that
    // action); a move (dropCasts false) drops only the melee hits: projectile attacks are used while moving.
    private void CancelSkillHits(double now, bool dropCasts)
    {
        // A hit whose projectile has left (a grenade on its fuse, a shot on its way down) stays.
        int dropped = _skillHits.RemoveAll(h => h.At > now && !(h.Released is double left && now >= left));
        if (dropCasts) dropped += _skillProjectiles.RemoveAll(p => p.Release > now);
        if (dropped > 0) _attackFreeAt = Math.Min(_attackFreeAt, now);
    }

    // The attack skills' hits and projectiles that land by now.
    private IEnumerable<byte[]> SkillAttackTick(double now)
    {
        var landed = _skillHits.Where(h => h.At <= now).OrderBy(h => h.At).ToList();
        if (landed.Count > 0) _skillHits.RemoveAll(h => h.At <= now);
        foreach (var hit in landed)
        {
            if (hit.Carry is { } carry) Walk.Place(carry.X, carry.Y, now);
            var player = Walk.Cell(now);
            foreach (int i in Struck(hit, player, now))
                foreach (var msg in HitMonster(i, hit.Minimum, hit.Maximum, hit.Stun, player, melee: true, now, hit.Use, hit.Set)) yield return msg;
            // One roll per paid slam, independent of the number of victims.
            // Keep the area where it landed. Never replay travel, native follow-ups or the proc itself.
            if (hit.Aftershock) continue;
            if (hit.Use is { AftershockChance: > 0, AftershockRolled: false } slam)
            {
                slam.AftershockRolled = true;
                if (Roll(slam.AftershockChance))
                    _skillHits.Add(hit with { At = now + 0.3, Released = now, Carry = null, Target = null, Single = false, Aftershock = true });
            }
            if (hit.Use is { } use && hit.Set == use.SetOfHit(0))
                foreach (var msg in AttackFollowUps(use, hit.Centre, null, (hit.Centre.X - player.X, hit.Centre.Y - player.Y), now)) yield return msg;
        }
        foreach (var msg in ProjectilesTick(now)) yield return msg;
    }

    // The monsters a hit lands on.
    private IEnumerable<int> Struck(SkillHit hit, (int X, int Y) player, double now)
    {
        var centre = hit.Centre;
        if (hit.Target is int t)
        {
            if (_monsterLife[t] <= 0 || Distance(player, MonsterCell(t, now)) > hit.Reach) yield break;
            centre = MonsterCell(t, now);
            yield return t;
            if (hit.Single) yield break;
        }
        if (hit.Single)
        {
            int? nearest = null;
            double best = double.MaxValue;
            for (int i = 0; i < _monsters.Count; i++)
            {
                double d = Distance(MonsterCell(i, now), centre);
                if (_monsterLife[i] > 0 && d <= hit.Radius && d < best) (nearest, best) = (i, d);
            }
            if (nearest is int n) yield return n;
            yield break;
        }
        for (int i = 0; i < _monsters.Count; i++)
            if (i != hit.Target && _monsterLife[i] > 0 && Distance(MonsterCell(i, now), centre) <= hit.Radius) yield return i;
    }

    // One hit of an attack skill on the i-th monster: it turns on the player, the action hit (0x1cd; a melee one with the
    // action's sequence, a projectile's applied at once) and the damage with its stun.
    private IEnumerable<byte[]> HitMonster(int i, int minimum, int maximum, int stun, (int X, int Y) from, bool melee, double now,
        AttackUse? use = null, int set = 0, SkillProjectile? shot = null)
    {
        if (_monsterLife[i] <= 0) yield break;
        uint skill = use?.SkillId ?? _attackSkillInFlight;
        Provoke(i);
        var to = MonsterCell(i, now);
        byte angle = InstanceSkillsPoe2.HitAngle(to.X - from.X, to.Y - from.Y);
        int rawDamage = _random.Next(minimum, Math.Max(minimum, maximum) + 1);
        if (use?.Lucky == true && maximum > minimum)
            rawDamage = Math.Max(rawDamage, _random.Next(minimum, maximum + 1));
        int damage = Increased(rawDamage, use?.PassiveIncrease ?? 0);
        if (use is { Empowered: not 0 }) damage = WholeHit(damage * (1 + use.Empowered / 100.0));
        // Wave 104 (Game_POE2_COMBAT_RULES): accuracy against its evasion (a miss lands nothing) and a crit.
        AttackRoll? roll = CombatRules ? PlayerAttackRoll(i, skill, from, now, damage, use?.Modifiers) : null;
        if (CombatRules && roll is null) yield break;
        bool critical = roll is not null && LastAttackCritical;
        NoteHitSkill(i, skill);   // wave 95: only a hit that lands earns the kill's and stun's charges
        damage = roll?.Damage ?? damage;
        yield return TrackHit(melee
            ? InstanceSkillsPoe2.ActionHit(PlayerId, MonsterId(i), InstanceSkillsPoe2.MeleeHitFlags, angle)
            : ProjectileHitAction   // a projectile's: the cast while current, else its detached clone (PlayerProjectileHit)
                ? PlayerProjectileHit(skill, MonsterId(i), InstanceSkillsPoe2.MeleeHitFlags, angle, now)
                : InstanceSkillsPoe2.ActionHit(PlayerId, MonsterId(i), InstanceSkillsPoe2.MeleeHitFlags, angle, sequence: null), i, now);
        var types = use is null ? DamagePoe2.Of(DamageType.Physical, damage)
            : AttackDamageTypes(use, set, damage, rawDamage, minimum, maximum, i, now, shot);
        if (types.Total <= 0) yield break;
        int weakness = !melee ? _easyTargets.GetValueOrDefault(i) : 0;
        bool parried = Parried(i, now);
        double targetFactor = (parried ? 1.5 : 1) * (1 + weakness / 100d);
        if (targetFactor != 1) types = DamagePoe2.From(t => types[t] * targetFactor);
        var impale = PlanImpale(i, use?.Modifiers, types.Physical, now);
        if (impale.Bonus > 0) types = types with { Physical = types.Physical + impale.Bonus };
        double whole = types.Total;
        damage = WholeHit(whole);
        // Under the rules each part then meets its own defence, and what follows the hit gets the parts that are left.
        var beforeDefence = types;
        var taken = types;
        double physicalFactor = BrokenHitFactor(i, DamageType.Physical, now);
        bool supportedResistance = use?.BaseHand is not null || Pinned(i, now) || WoundFactor(i, now) != 1 || FullyBroken(i, now)
            || _breakVulnerability.ContainsKey(i) || use?.Modifiers is { InvertResistance: > 0 } or { ElementalPenetration: > 0 } or { IgnoreFireResistance: true };
        if (roll is { } landed)
        {
            taken = types = MitigateAttack(i, skill, landed, types, now, use?.Modifiers);
            whole = types.Total;
            damage = WholeHit(whole);
        }
        else if (supportedResistance) damage = TypedHitDamage(i, damage, types, now, use?.Modifiers, out taken);
        int before = _monsterLife[i];
        bool heavyBefore = (use?.Modifiers is { Fury: > 0 } or { StunningMagic: > 0 } or { ImpactRadius: > 0 } or { ForgeNormal: > 0 } or { Devastate: true } or { Pummel: true }) && MonsterHeavyStunned(i, now);
        _stunHitMelee = melee;      // melee hits build up more stun (InstanceSessionPoe2.Stun.cs)
        try { foreach (var m in DamageMonster(i, damage, now, stun, mitigated: roll is not null || supportedResistance, stunScale: use?.Modifiers.HitStunMore ?? 1, buildOnly: use?.Modifiers.BuildOnly > 0, hitMods: use?.Modifiers)) yield return m; }
        finally { _stunHitMelee = false; }
        if (before > _monsterLife[i])
        {
            CommitImpale(i, impale, now);
            if (weakness > 0) _easyTargets.Remove(i);
            if (critical) OnCriticalHit(use?.Modifiers, skill, now);
            BurstsOnHit(i, use?.Modifiers, critical, now);
        }
        foreach (var msg in HitDebuffs(i, before, taken, use?.Modifiers, skill, now, critical, heavyBefore))
            yield return msg;
        if (use is null) yield break;
        if (before > _monsterLife[i])
        {
            if (melee && use.WeaponSet == _weaponSet && (use.Gem.Is("Strike") || use.Gem.Is("MeleeSingleTarget")))
                BuildStrikeBonus(use.SkillId, now, use.Modifiers.ExtraCombo);
            if (use.Modifiers is { ImpalingBlade: > 0 } or { Crystals: > 0 } or { Eruption: > 0 }) AfterWeaponHit(i, use, now);
            if (melee && use.Modifiers.WavesLeft > 0) IntimidatingWave(i, use, now);
            if (melee) MeleeRage(use.Modifiers, i, now);
            if (melee && use.Modifiers.QuillHits > 0)
                foreach (var msg in QuillBurst(i, use.Modifiers.QuillHits, now)) yield return msg;
            if (use.Modifiers.LivingLimit > 0 && taken.Lightning > 0)
                TriggerLivingBolt(i, use.Modifiers.LivingLimit, use.SourceLevel, use.Weapon, now);
        }
        if (_monsterLife[i] > 0 && _monsters[i].LevelStats?.Armour > 0)
            foreach (var msg in BreakMonsterArmour(i, before - _monsterLife[i], taken, BreakSource.For(use, set), use.Modifiers, now))
                yield return msg;
        if (before > _monsterLife[i])
        {
            if (use.Modifiers.Push || use.Modifiers.PushMore != 1 || use.Modifiers.EasyTarget > 0)
                foreach (var msg in PushOnHit(i, use.Modifiers, use.Has(set, "global_knockback"),
                    use.Value(set, "base_knockback_distance"), use.Value(set, "generic_knockback_distance_limit"),
                    use.Value(set, "generic_knockback_+%_final_at_min_distance"), use.Value(set, "generic_knockback_+%_final_at_max_distance"), now))
                    yield return msg;
            if (use.Modifiers.Barbs > 0 || use.Modifiers.DoubleBarbs > 0)
                foreach (var msg in Thorns(i, now, use.Modifiers)) yield return msg;
            if (use.Modifiers.WindStacks > 0) WindHit(i, beforeDefence.Physical, use.Modifiers, now);
            if (_monsterLife[i] == 0 && use.Has(set, "killing_blows_will_slice_enemies"))
                foreach (var m in Dismember(i, use.Modifiers, now)) yield return m;
            if (parried && use.Modifiers.SpendParry > 0)
                foreach (var m in SpendParry(i, use.Modifiers, now)) yield return m;
            if (_monsterLife[i] > 0 && !use.Modifiers.NoDaze && Roll(use.Value(set, "base_chance_to_daze_%")))
                foreach (var m in Daze(i, now, 8, skill)) yield return m;
        }
        if (!use.Modifiers.IsEmpty)
        {
            foreach (var m in AfterSupportedHit(use.Modifiers, i, before, now, taken, mitigated: roll is not null)) yield return m;
        }
        if (_monsterLife[i] > 0) foreach (var m in AttackAilments(use, set, i, types, beforeDefence, now, before >= _monsters[i].Object.Life, physicalFactor)) yield return m;
    }

    // The projectiles' flight since the last tick (as the monsters' shots: FlightStep cells at a time, stopped by walls).
    private IEnumerable<byte[]> ProjectilesTick(double now)
    {
        for (int k = 0; k < _skillProjectiles.Count; k++)
        {
            var p = _skillProjectiles[k];
            if (now < p.Release) continue;
            if (p.FromPlayer)
            {
                // It leaves from where the player is at its release.
                var origin = Walk.Cell(p.Release);
                (p.X, p.Y, p.FromPlayer) = (origin.X, origin.Y, false);
                // A volley at a monster leaves towards where the monster is at the release, as the client's action
                // aims at its target object (ReleaseAim).
                bool onMonster = p.Target is int t && t >= 0 && t < _monsters.Count;
                var aimCell = onMonster ? MonsterCell(p.Target!.Value, p.Release) : p.AimCell;
                if (p.Geometry is { } geo && AttackRelease(geo, p, origin, aimCell) is { } leg)
                    (p.X, p.Y, p.Ux, p.Uy) = leg;
                else if (onMonster)
                {
                    var (ux, uy) = AttacksPoe2.Volley((aimCell.X - origin.X, aimCell.Y - origin.Y), p.VolleyCount)[p.VolleyIndex];
                    (p.Ux, p.Uy) = (ux, uy);
                }
            }
            // ChainCells limits this leg, not the sum of all the legs a forked projectile can still fly.
            double limit = p.Chained ? Math.Min(p.Length, AttacksPoe2.ChainCells) : p.Length;
            double reach = Math.Min(limit, (now - p.Release) * p.CellsPerSecond);
            bool done = reach >= limit;
            double? wall = null;
            for (double along = p.Flown; along <= reach; along = along >= reach ? double.PositiveInfinity : Math.Min(reach, along + FlightStep))
            {
                double bx = p.X + p.Ux * along, by = p.Y + p.Uy * along;
                if (along >= 1 && _walkable is { } walkable && !walkable((int)Math.Round(bx), (int)Math.Round(by)))
                {
                    // It bursts at the wall, on the last open ground.
                    (wall, done) = (Math.Max(0, along - FlightStep), true);
                    break;
                }
                int? struck = null;
                for (int i = 0; i < _monsters.Count && struck is null; i++)
                {
                    if (_monsterLife[i] <= 0 || p.Struck.Contains(i) || AvoidProjectile(i, p.UseFrom, p.Use?.Modifiers, now)) continue;
                    // The client's touch (Poe2Projectiles.Touches: the monster's ObjectSize and the projectile's
                    // CollisionRadius, 1 for the arrow and wand rows, DefaultArrow / WandProjectile) at the cell the
                    // point is in; Game_POE2_PROJECTILE_GEOMETRY=0 keeps the earlier width.
                    if (ProjectileGeometry ? ProjectileTouches(i, ((int)Math.Round(bx), (int)Math.Round(by)), p.CollisionRadius, now)
                        : WithinProjectileWidth(MonsterPosition(i, now), bx, by)) struck = i;
                }
                if (struck is not int hit) continue;
                // The impact (its area, the next chain) is at the monster struck.
                var point = MonsterCell(hit, now);
                bool storm = !p.Chained && ShockChain(hit, p.Use?.Modifiers, now) && !p.Use!.OwnFlag(0, "base_projectiles_cannot_chain");
                p.Struck.Add(hit);
                var source = ((int)Math.Round(p.X), (int)Math.Round(p.Y));
                foreach (var msg in HitMonster(hit, p.Minimum, p.Maximum, p.Stun, source, melee: false, now, p.Use, p.Set, p)) yield return msg;
                if (p.Radius > 0)
                    foreach (int i in ProjectileArea(p, point, now).Take(p.Use?.ExtraTargets() ?? int.MaxValue).ToList())
                    {
                        p.Struck.Add(i);
                        foreach (var msg in HitMonster(i, p.Minimum, p.Maximum, p.Stun, point, melee: false, now, p.Use, p.Set, p)) yield return msg;
                    }
                if (p is { Follows: true, Lands: false, Use: { } use })
                {
                    p.Burst = true;
                    foreach (var msg in AttackFollowUps(use, point, hit, (p.Ux, p.Uy), now)) yield return msg;
                }
                if (p.PierceLeft > 0 || Rolled(p.PierceChance / 100.0))
                {
                    if (p.PierceLeft > 0) p.PierceLeft--;
                    p.Pierced = true;
                    continue;
                }
                if (p.CanFork)
                {
                    // Fork once at the first unpierced hit. The angle is the server model in poe2-fork.md.
                    double facing = Math.Atan2(p.Uy, p.Ux), remaining = p.Length - along;
                    if (remaining > 0)
                    {
                        _skillProjectiles.Add(p.Branch(point, now, remaining, facing - Math.PI / 3));
                        _skillProjectiles.Add(p.Branch(point, now, remaining, facing + Math.PI / 3));
                    }
                    done = true;
                    break;
                }
                if ((storm || p.ChainsLeft > 0) && ChainTarget(p, point, now) is int next)
                {
                    var to = MonsterCell(next, now);
                    double dx = to.X - point.Item1, dy = to.Y - point.Item2, d = Math.Max(1e-9, Math.Sqrt(dx * dx + dy * dy));
                    double length = p.Forked ? p.Length - along : AttacksPoe2.ChainCells;
                    (p.X, p.Y, p.Ux, p.Uy, p.Release, p.Flown, p.Length) = (point.Item1, point.Item2, dx / d, dy / d, now, 0, length);
                    if (p.ChainsLeft > 0) p.ChainsLeft--;
                    p.Chained = true;
                    done = length <= 0;
                    reach = -1;
                    break;
                }
                done = true;
                break;
            }
            if (wall is double stop && done && !p.Bounced && !p.Lands && p.Use?.Modifiers.TerrainChain > 0)
            {
                var origin = ((int)Math.Round(p.X + p.Ux * stop), (int)Math.Round(p.Y + p.Uy * stop));
                if (ChainTarget(p, origin, now) is int dest && Rolled(p.Use.Modifiers.TerrainChain / 100d))
                {
                    var to = MonsterCell(dest, now);
                    double d = Distance(origin, to);
                    if (d > 0)
                    {
                        (p.X, p.Y, p.Ux, p.Uy) = (origin.Item1, origin.Item2, (to.X - origin.Item1) / d, (to.Y - origin.Item2) / d);
                        (p.Bounced, p.Chained, p.Flown, p.Length, p.Release) = (true, true, 0, AttacksPoe2.ChainCells, now);
                        continue;
                    }
                }
            }
            if (reach >= 0) p.Flown = reach;
            if (!done) continue;
            // It struck nothing that set its further sets off: they follow at the wall, or where it lands.
            if (p is { Follows: true, Use: { } landed } && !p.Burst && (wall is not null || p.Lands))
            {
                double at = wall ?? p.Flown;
                var cell = ((int)Math.Round(p.X + p.Ux * at), (int)Math.Round(p.Y + p.Uy * at));
                if (p.Radius > 0 && p.Lands)
                    foreach (int i in ProjectileArea(p, cell, now).ToList())
                        foreach (var msg in HitMonster(i, p.Minimum, p.Maximum, p.Stun, cell, melee: false, now, p.Use, p.Set, p)) yield return msg;
                foreach (var msg in AttackFollowUps(landed, cell, null, (p.Ux, p.Uy), now)) yield return msg;
            }
            _skillProjectiles.RemoveAt(k--);
        }
    }

    // The release geometry of a gem attack's volley (an arrow, a thrown spear, a grenade): the effect's main stat set's
    // release flags (Poe2Projectiles.ReleaseStats), the contact position of the clip the client plays, the fan's stats
    // and the Projectiles row's UseTargetLocation and CollisionCandidateRadius when the row is known by name.
    private VolleyGeometry AttackVolleyGeometry(Poe2Gems.Effect effect, double seconds)
    {
        var set = effect.Sets is { Count: > 0 } sets ? sets[0] : null;
        bool Has(string flag) => set?.Flags.Contains(flag) == true;
        int Stat(string stat) => set?.Stats.GetValueOrDefault(stat) ?? 0;
        var row = Poe2Spells.ProjectileRows.GetValueOrDefault(effect.Id);
        var stats = ReleaseStatsOf(Has, Stat("projectile_firing_forward_distance_override"), Stat("minimum_projectile_target_distance_+"),
            row?.CandidateRadius, effect.Id);
        var contact = PlayerContactAt(effect.Id, seconds);
        if (contact is null && (stats.ContactPosition || stats.ContactDirection))
            Poe2AnimationClips.NoteGap($"player {ClassRow.ObjectType} {effect.Id} contact position",
                "player-clips.json has no contactAt for the clip (regenerate it with scripts/re/poe2/player_clips.py): the projectiles start 30 units ahead of the player's cell");
        var fan = new Poe2Projectiles.FanStats(Stat("total_projectile_spread_angle_override"), Stat("multiple_projectiles_projectile_spread_+%"),
            Stat("fixed_projectile_spread"), Has("projectile_remove_default_spread"), Stat("minimum_per_projectile_spread_angle_degrees"),
            row?.UseTargetLocation == true, Has("reverse_projectile_spread"));
        return new VolleyGeometry(stats, contact, fan);
    }

    // A volley arrow's start cell and direction (cells) from the client's release (Poe2Projectiles.Fire, then Fan: the
    // arrow's own fan point), computed once for the volley at its release; null keeps the earlier straight line.
    private (double X, double Y, double Ux, double Uy)? AttackRelease(VolleyGeometry geo, SkillProjectile p, (int X, int Y) origin, (int X, int Y) aimCell)
    {
        if (!geo.Done)
        {
            geo.Done = true;
            float facing = Poe2Projectiles.Facing(origin, aimCell) ?? Poe2Projectiles.Facing(p.UseFrom, p.AimCell) ?? 0f;
            geo.Release = Poe2Projectiles.Fire(origin, aimCell, geo.Contact, facing, geo.Stats, OwnCellAim ? ReleaseSeed : null, _walkable,
                geo.Stats.CheckTargetsBetween ? ProjectileCandidates(p.Release) : null);
            if (geo.Release is { } made)
            {
                geo.Points = Poe2Projectiles.Fan(made, p.VolleyCount, geo.Fan);
                LastRelease = (made, geo.Points);
            }
        }
        if (geo.Release is not { } release || geo.Points is not { } points || p.VolleyIndex >= points.Length) return null;
        var spawn = release.SpawnCell;
        var u = (points[p.VolleyIndex] - release.Spawn).Unit();
        if (u.IsZero) return null;
        return (spawn.X, spawn.Y, u.X, u.Y);
    }

    // The live monsters in a projectile's area round a cell that it has not struck, the nearest first.
    private IEnumerable<int> ProjectileArea(SkillProjectile p, (int X, int Y) cell, double now) =>
        Enumerable.Range(0, _monsters.Count)
            .Where(i => _monsterLife[i] > 0 && !p.Struck.Contains(i) && Distance(MonsterCell(i, now), cell) <= p.Radius + AreaSlack)
            .OrderBy(i => Distance(MonsterCell(i, now), cell));

    // The nearest live monster within ChainCells of the point that the projectile has not struck.
    private int? ChainTarget(SkillProjectile p, (int X, int Y) point, double now)
    {
        int? best = null;
        double nearest = AttacksPoe2.ChainCells;
        for (int i = 0; i < _monsters.Count; i++)
        {
            if (_monsterLife[i] <= 0 || p.Struck.Contains(i)) continue;
            double d = Distance(MonsterCell(i, now), point);
            if (d <= nearest) (best, nearest) = (i, d);
        }
        return best;
    }
}
