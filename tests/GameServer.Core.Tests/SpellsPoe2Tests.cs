using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using System.Text.RegularExpressions;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The player's spells from skill gems (PORTING-POE2.md, wave 62): one test class per mechanic (projectiles,
/// areas, novas, chains, ground effects, storms, orbs, channels, damage over time, ailments, cooldown, mana), on gems
/// built like gems.json's "spell" values at level 1.</summary>
public class SpellsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WitchSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
    const uint SpellId = InstanceGemsPoe2.FirstGemSkillId;

    static Dictionary<string, int> S(params (string, int)[] stats) => stats.ToDictionary(s => s.Item1, s => s.Item2);

    internal sealed record Part(string Id, string[] Flags, Dictionary<string, int> Stats, Dictionary<string, int> Damage, Dictionary<string, int>? Added = null);

    // A spell gem at level 1 in K0's layout of gems.json: its effect id (one of SpellKeys), types, cast time, stat sets
    // (constant stats, the level's damage by the Stats names, the level's stats); its mana cost and cooldown.
    internal static Poe2Gems.Gem SpellGem(string effect, string[] types, int castMs, Part[] parts, int mana = 5, int cooldownMs = 0, int uses = 0) =>
        new("Metadata/Items/Gems/SkillGem" + effect, 900, effect, 0x12345678, 500, 600, 3, Poe2Gems.SkillKind, 1, 0, 0, 100,
            new Poe2Gems.Effect(100, effect, 0x87654321, effect, effect, CastMs: castMs, Types: types,
                Sets: [.. parts.Select(p => new Poe2Gems.StatSet(p.Id, p.Flags, p.Stats))]),
            [new Poe2Gems.Level(1, 7000, [.. parts.Select((_, i) => (uint)(8000 + i))], new Poe2Gems.Combat(0, 0, [], mana,
                CooldownMs: cooldownMs, Uses: uses, Sets: [.. parts.Select((p, i) => LevelSet(i, p))]))]);

    // The level's set as K0's gems.py writes it: damage {element: (min, max)}, dot {element: per minute}.
    static Poe2Gems.LevelSet LevelSet(int set, Part p)
    {
        var damage = new Dictionary<string, (int Min, int Max)>();
        var dot = new Dictionary<string, int>();
        foreach (var (name, value) in p.Damage)
        {
            if (Regex.Match(name, "^spell_(minimum|maximum)_base_(\\w+)_damage$") is { Success: true } m)
            {
                var old = damage.GetValueOrDefault(m.Groups[2].Value);
                damage[m.Groups[2].Value] = m.Groups[1].Value == "minimum" ? (value, old.Max) : (old.Min, value);
            }
            else if (Regex.Match(name, "^base_(\\w+)_damage_to_deal_per_minute$") is { Success: true } d) dot[d.Groups[1].Value] = value;
        }
        return new Poe2Gems.LevelSet(set, p.Added ?? [], damage, dot);
    }

    // The Witch at (200, 200) with the spell in slot 0, and monsters of `life` that stand still (no variety: no AI).
    internal static InstanceSessionPoe2 InWorld(Poe2Gems.Gem gem, int life, params (int X, int Y)[] monsters)
    {
        var table = new Poe2Gems([gem], []);
        int[] gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48,
            Skills: [.. WitchSkills, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(WitchSkills))]);
        // The Rotting Guard's body: MonsterVarieties ObjectSize 3 (monster-varieties.json), which a projectile's touch
        // test reads (Poe2Projectiles.Touches).
        var list = monsters.Select(m => new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(m.X, m.Y, (uint)life, MonsterObjectPoe2.BaseComponents),
            new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, [], ObjectSize: 3))).ToList();
        var session = new InstanceSessionPoe2(player, monsters: list, random: new Random(1), gems: gems, gemTable: table);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] CastAt(int dx, int dy) =>
        Convert.FromHexString("01A500" + SpellId.ToString("X8") + "0400FF00" + dx.ToString("X8") + dy.ToString("X8"));

    static byte[] CastOn(uint target, int x, int y) =>
        Convert.FromHexString("01A500" + SpellId.ToString("X8") + "0400FF08" + target.ToString("X8") + x.ToString("X8") + y.ToString("X8"));

    // A click: the use, then the button let go at once (C→S 0x1ac), as the client sends it.
    static IReadOnlyList<byte[]> Cast(InstanceSessionPoe2 s, byte[] use, double now)
    {
        var sent = s.Handle(use, now);
        s.Handle(InstanceCombatPoe2Tests.Release, now);
        return sent;
    }

    static IEnumerable<string> Ids(IEnumerable<byte[]> messages) => messages.Select(m => Convert.ToHexString(m, 0, 2));

    static List<byte[]> Run(InstanceSessionPoe2 s, double from, double to, double step = 0.033)
    {
        var all = new List<byte[]>();
        for (double t = from; t <= to + 1e-9; t += step) all.AddRange(s.Tick(t));
        return all;
    }

    // Spark at level 1: 1-10 lightning, 4 projectiles, 2 s, 700 ms (gems.json).
    internal static readonly Poe2Gems.Gem Spark = SpellGem("SparkPlayer", ["Spell", "Projectile", "ProjectilesFromUser", "Lightning", "Duration"], 700,
        [new("SparkPlayer", ["base_is_projectile"], S(("base_skill_effect_duration", 2000)),
            S(("spell_minimum_base_lightning_damage", 1), ("spell_maximum_base_lightning_damage", 10)), S(("base_number_of_projectiles", 4))),
         new("SparkColdInfusedPlayer", ["projectiles_nova"], S(("base_spell_cast_time_ms", 500)),
            S(("spell_minimum_base_cold_damage", 7), ("spell_maximum_base_cold_damage", 11)))]);

    public class Projectiles
    {
        [Fact]
        public void Spark_resolves_to_a_projectile_spell_with_its_values()
        {
            var def = Poe2Spells.Resolve(Spark, 1)!;

            Assert.Equal(SpellKind.Projectile, def.Kind);
            Assert.Equal("SparkPlayer", def.Main!.Id);
            Assert.Equal([new SpellDamage(Poe2DamageType.Lightning, 1, 10)], def.Main.Hit);
            Assert.Equal(4, def.Main.Projectiles);
            Assert.Equal(700, def.CastTimeMs);
        }

        [Fact]
        public void A_spark_hits_the_first_monster_on_its_line_after_the_cast_and_its_flight_with_a_lightning_hit()
        {
            var s = InWorld(Spark, 100, (230, 200), (200, 260));

            var echo = Cast(s, CastAt(30, 0), 0);
            Assert.Equal("01C8", Ids(echo).First());
            Assert.Contains("01CF", Ids(echo));                              // the mana spent

            // Released at 2/3 of 700 ms, then 30 cells at 92 cells/s: about 0.79 s.
            var early = Run(s, 0.033, 0.7);
            Assert.Equal(100, s.MonsterLife(0));
            var sent = Run(s, 0.733, 0.9);
            Assert.InRange(s.MonsterLife(0), 90, 99);
            var hit = sent.First(m => Convert.ToHexString(m, 0, 2) == "01CD");
            Assert.Equal(InstanceSessionPoe2.SpellHitFlags([Poe2DamageType.Lightning]), (ushort)(hit[13] << 8 | hit[14]));
            Assert.Equal(0x4088, InstanceSessionPoe2.SpellHitFlags([Poe2DamageType.Lightning]));
            Assert.Equal(100, s.MonsterLife(1));                             // off every spark's line
        }

        // The kind byte of a 0x1cd (after the header and the u16 flags) and what follows it.
        const int KindAt = 2 + 4 + 4 + 1 + 2 + 2;

        [Fact]
        public void A_spark_hit_after_the_cast_has_ended_names_the_casts_detached_clone()
        {
            var s = InWorld(Spark, 1000, (230, 200));

            Cast(s, CastAt(30, 0), 0);
            // The hit lands about 0.79 s in, after the 700 ms action: the client's current action is gone.
            var hit = Run(s, 0.033, 1.2).First(m => Convert.ToHexString(m, 0, 2) == "01CD");

            // Apply now (0x01), a sequence (0x10) and a detach index (0x20): the server's action sequence 0xffff and the
            // first clone, 2; then the target.
            Assert.Equal(0x31, hit[KindAt]);
            Assert.Equal(0xffff, hit[KindAt + 1] << 8 | hit[KindAt + 2]);
            Assert.Equal(InstanceSkillsPoe2.FirstDetachedClone, hit[KindAt + 3]);
            Assert.Equal(2, InstanceSkillsPoe2.FirstDetachedClone);
            Assert.Equal(InstanceSkillsPoe2.ProjectileHit(InstanceSessionPoe2.DefaultPlayerId, s.MonsterId(0), 0x4088, hit[^5]), hit);
        }

        [Fact]
        public void A_spark_hit_while_the_cast_is_the_clients_current_action_names_the_cast()
        {
            // A monster beside the player: struck at the release (2/3 of 700 ms), before the client's volley has made
            // the clone and while the cast is its current action (PlayerProjectileHit).
            var s = InWorld(Spark, 1000, (203, 200));

            Cast(s, CastAt(30, 0), 0);
            var hit = Run(s, 0.033, 0.69).First(m => Convert.ToHexString(m, 0, 2) == "01CD");

            // Apply now and a sequence (0x11), no detach index: matched to the current action by its sequence.
            Assert.Equal(0x11, hit[KindAt]);
            Assert.Equal(InstanceSkillsPoe2.ActionHit(InstanceSessionPoe2.DefaultPlayerId, s.MonsterId(0), 0x4088, hit[^5],
                InstanceSkillsPoe2.ServerActionSequence), hit);
        }

        [Fact]
        public void A_spark_hit_names_whichever_cast_of_spark_the_client_is_playing_and_the_clone_after_the_last()
        {
            // Two casts 0.75 s apart. The first cast's hit (about 0.79 s) lands while the second is the current action:
            // the same skill, so the same stats. The second's (about 1.54 s) lands after its action (0.75 + 0.7 s).
            var s = InWorld(Spark, 100000, (230, 200));
            Cast(s, CastAt(30, 0), 0);
            Run(s, 0.033, 0.75);
            Cast(s, CastAt(30, 0), 0.75);
            var during = Run(s, 0.783, 1.44).Where(m => Convert.ToHexString(m, 0, 2) == "01CD").ToList();
            var after = Run(s, 1.473, 2.5).Where(m => Convert.ToHexString(m, 0, 2) == "01CD").ToList();

            Assert.NotEmpty(during);
            Assert.All(during, h => Assert.Equal(0x11, h[KindAt]));
            Assert.NotEmpty(after);
            Assert.All(after, h => Assert.Equal(0x31, h[KindAt]));
        }

        [Fact]
        public void A_spark_hit_after_a_move_has_dropped_the_cast_names_the_clone()
        {
            // A step away from the aim drops the client's action (MoveKeepsAction); the spark released already (at 2/3 of
            // the 0.7 s cast without clip data) flies on. A step before the release drops the cast with it (the client
            // never released it; InstanceSessionPoe2.ActionQueue.cs).
            var s = InWorld(Spark, 1000, (230, 200));

            Cast(s, CastAt(30, 0), 0);
            Run(s, 0.033, 0.47);
            var w = new GameServer.Core.Protocol.Login.LoginWriter().U16(0x63).U8(0);
            foreach (int v in new[] { -1, 0, 0, 0 }) InstanceProtocol.CompactInt(w, v);
            s.Handle(w.U8(0).ToArray(), 0.48);
            var hit = Run(s, 0.5, 1.2).First(m => Convert.ToHexString(m, 0, 2) == "01CD");

            Assert.Equal(0x31, hit[KindAt]);
        }

        [Fact]
        public void Without_the_cast_switch_a_spark_hit_names_the_clone_even_while_the_cast_plays()
        {
            var s = InWorld(Spark, 1000, (203, 200));
            s.ProjectileHitCast = false;

            Cast(s, CastAt(30, 0), 0);
            var hit = Run(s, 0.033, 0.69).First(m => Convert.ToHexString(m, 0, 2) == "01CD");

            Assert.Equal(0x31, hit[KindAt]);
        }

        [Fact]
        public void Without_the_switch_a_spark_hit_goes_without_an_action_as_before()
        {
            var s = InWorld(Spark, 1000, (230, 200));
            s.ProjectileHitAction = false;

            Cast(s, CastAt(30, 0), 0);
            var hit = Run(s, 0.033, 1.2).First(m => Convert.ToHexString(m, 0, 2) == "01CD");

            Assert.Equal(0x01, hit[KindAt]);
        }

        [Fact]
        public void An_area_spell_hit_is_not_bound_to_a_clone()
        {
            var s = InWorld(Areas.IceNova, 1000, (205, 200));

            Cast(s, CastAt(0, 0), 0);
            var hit = Run(s, 0.033, 1.5).First(m => Convert.ToHexString(m, 0, 2) == "01CD");

            Assert.Equal(0x01, hit[KindAt]);
        }

        [Fact]
        public void Several_projectiles_fan_out_as_the_clients_fan()
        {
            // 4 sparks at a target 40 cells away (Spark's row aims at the target's distance): the client's step
            // atan(60 / D) between neighbours, symmetric round the aim, left to right (Poe2Projectiles.Fan).
            var s = InWorld(Spark, 1000, (300, 300));

            Cast(s, CastAt(40, 0), 0);
            Run(s, 0.033, 1);

            var (release, points) = s.LastRelease!.Value;
            Assert.Equal(4, points.Length);
            var v = release.Target - release.Spawn;
            double aim = Math.Atan2(v.Y, v.X), step = Math.Atan(60.0 / v.Length);
            double[] angles = [.. points.Select(p => Math.Atan2(p.Y - release.Spawn.Y, p.X - release.Spawn.X) - aim)];
            Assert.Equal([-1.5 * step, -0.5 * step, 0.5 * step, 1.5 * step], angles, (a, b) => Math.Abs(a - b) < 1e-4);
        }

        [Fact]
        public void A_spark_cast_on_a_monster_leaves_towards_where_the_monster_is_at_the_release()
        {
            // The monster walks from the aim (30 cells along x) to 40 cells along y during the cast (released at about
            // 0.47 s): the client's action aims at its target object's position (0x14197d4a0), so the sparks go there.
            var s = InWorld(Spark, 1000, (230, 200));
            var walk = s.MonsterWalkOf(0);
            walk.Speed = 200;
            walk.Go((200, 240), 0);

            Cast(s, CastOn(s.MonsterId(0), 230, 200), 0);
            Run(s, 0.033, 2);

            Assert.True(s.MonsterLife(0) < 1000);
        }

        [Fact]
        public void A_spark_cast_at_the_ground_keeps_its_cell_when_a_monster_walks_away_from_it()
        {
            var s = InWorld(Spark, 1000, (230, 200));
            var walk = s.MonsterWalkOf(0);
            walk.Speed = 200;
            walk.Go((200, 240), 0);

            Cast(s, CastAt(30, 0), 0);
            Run(s, 0.033, 2);

            Assert.Equal(1000, s.MonsterLife(0));                           // no spark's line passes (200, 240)
        }

        // Frostbolt: 5-8 cold, piercing, 4 s at 300 units/s; its explosion 9-13 cold, radius 24.
        static readonly Poe2Gems.Gem Frostbolt = SpellGem("FrostboltPlayer", ["Spell", "Projectile", "ProjectilesFromUser", "Cold"], 800,
            [new("FrostboltPlayer", ["base_is_projectile", "always_pierce"], S(("projectile_maximum_range_override", 60)),
                S(("spell_minimum_base_cold_damage", 5), ("spell_maximum_base_cold_damage", 8))),
             new("FrostboltExplosionPlayer", ["is_area_damage"], S(("active_skill_base_area_of_effect_radius", 24)),
                S(("spell_minimum_base_cold_damage", 9), ("spell_maximum_base_cold_damage", 13)))]);

        [Fact]
        public void A_piercing_bolt_hits_everything_on_its_line_and_explodes_where_it_stops()
        {
            // 60 units of range: 55 cells. One monster on the line, one past it, one by the end of the flight off the line.
            var s = InWorld(Frostbolt, 1000, (215, 200), (230, 200), (255, 215));

            Cast(s, CastAt(50, 0), 0);
            Run(s, 0.033, 3);

            Assert.True(s.MonsterLife(0) < 1000);
            Assert.True(s.MonsterLife(1) < 1000);
            Assert.InRange(s.MonsterLife(2), 1000 - 13, 999);              // the explosion only (radius 22 + slack)
        }

        // Essence Drain: 5-9 chaos, then 550 chaos a minute for 4 s.
        static readonly Poe2Gems.Gem EssenceDrain = SpellGem("EssenceDrainPlayer", ["Spell", "Projectile", "ProjectilesFromUser", "Chaos", "DamageOverTime"], 800,
            [new("EssenceDrainPlayer", ["base_is_projectile"], [], S(("spell_minimum_base_chaos_damage", 5), ("spell_maximum_base_chaos_damage", 9))),
             new("EssenceDrainDotPlayer", [], S(("base_skill_effect_duration", 4000)), S(("base_chaos_damage_to_deal_per_minute", 550)))]);

        [Fact]
        public void Essence_drain_leaves_its_damage_over_time_on_the_monster_hit()
        {
            var s = InWorld(EssenceDrain, 1000, (220, 200));

            Cast(s, CastOn(s.MonsterId(0), 220, 200), 0);
            Run(s, 0.033, 0.8);
            int afterHit = s.MonsterLife(0);
            Assert.InRange(afterHit, 991, 995);
            Assert.Equal(550 / 60.0, s.MonsterSpellDot(0), 3);

            Run(s, 0.833, 5.5);
            // 4 s at 9.17 a second: about 36 more.
            Assert.InRange(afterHit - s.MonsterLife(0), 33, 38);
            Assert.Equal(0, s.MonsterSpellDot(0));
        }
    }

    public class Areas
    {
        // Frost Bomb: 7-11 cold in radius 24 after its 4 s detonation; 6 s cooldown, one use.
        static readonly Poe2Gems.Gem FrostBomb = SpellGem("FrostBombPlayer", ["Spell", "Area", "Cold", "Orb", "Cooldown"], 800,
            [new("FrostBombPlayer", ["is_area_damage"], S(("active_skill_base_area_of_effect_radius", 24), ("base_skill_detonation_time", 4000)),
                S(("spell_minimum_base_cold_damage", 7), ("spell_maximum_base_cold_damage", 11)))], cooldownMs: 6000, uses: 1);

        [Fact]
        public void A_delayed_area_hits_round_the_aim_when_it_detonates()
        {
            var s = InWorld(FrostBomb, 100, (240, 200), (255, 200), (200, 240));

            Cast(s, CastAt(40, 0), 0);
            Run(s, 0.033, 4.4);
            Assert.Equal(100, s.MonsterLife(0));                             // released at 0.53 s, detonates at 4.53 s
            Run(s, 4.433, 4.7);

            Assert.InRange(s.MonsterLife(0), 89, 93);
            Assert.InRange(s.MonsterLife(1), 89, 93);                        // 15 cells off: inside 24 × 0.92 + slack
            Assert.Equal(100, s.MonsterLife(2));
        }

        [Fact]
        public void A_spell_on_cooldown_is_refused_until_its_use_comes_back()
        {
            var s = InWorld(FrostBomb, 100, (240, 200));

            Assert.NotEmpty(Cast(s, CastAt(40, 0), 0));
            Assert.Empty(Cast(s, CastAt(40, 0), 1));
            Assert.NotEmpty(Cast(s, CastAt(40, 0), 6.1));
        }

        // Lightning Bolt: 3-13 lightning in radius 8 at the aim, +200 % shock chance.
        internal static readonly Poe2Gems.Gem LightningBolt = SpellGem("LightningBoltPlayer", ["Spell", "Area", "Lightning"], 850,
            [new("LightningBoltPlayer", ["is_area_damage"], S(("active_skill_base_area_of_effect_radius", 8), ("active_skill_shock_chance_+%_final", 200)),
                S(("spell_minimum_base_lightning_damage", 3), ("spell_maximum_base_lightning_damage", 13)))], mana: 0);

        [Fact]
        public void An_area_at_the_aim_hits_at_the_release()
        {
            var s = InWorld(LightningBolt, 100, (230, 200), (240, 200));

            Cast(s, CastAt(30, 0), 0);
            Run(s, 0.033, 0.6);

            Assert.InRange(s.MonsterLife(0), 87, 97);
            Assert.Equal(100, s.MonsterLife(1));                             // 10 cells off: outside 8 × 0.92 + slack
        }

        // Ice Nova: 6-8 cold round the player, radius 32, +100 % freeze multiplier and chill effect.
        internal static readonly Poe2Gems.Gem IceNova = SpellGem("IceNovaPlayer", ["Spell", "Area", "Nova", "Cold"], 1000,
            [new("IceNovaPlayer", ["is_area_damage"], S(("active_skill_base_area_of_effect_radius", 32)),
                S(("spell_minimum_base_cold_damage", 6), ("spell_maximum_base_cold_damage", 8)),
                S(("active_skill_hit_damage_freeze_multiplier_+%_final", 100), ("active_skill_chill_effect_+%_final", 100))),
             new("IceNovaColdInfusedPlayer", [], S(("active_skill_base_area_of_effect_radius", 16)),
                S(("spell_minimum_base_cold_damage", 15), ("spell_maximum_base_cold_damage", 22)))]);

        [Fact]
        public void A_nova_hits_round_the_player_and_chills()
        {
            var s = InWorld(IceNova, 100, (220, 200), (200, 225), (240, 200));

            Assert.Equal(SpellKind.Nova, s.SpellOf(SpellId)!.Kind);
            Cast(s, CastAt(10, 0), 0);
            Run(s, 0.033, 0.7);

            Assert.InRange(s.MonsterLife(0), 92, 94);
            Assert.InRange(s.MonsterLife(1), 92, 94);
            Assert.Equal(100, s.MonsterLife(2));                             // 40 cells: outside 29 + slack
            Assert.InRange(s.MonsterChillSlow(0, 0.8), 0.2, 0.5);
            Assert.False(s.IsMonsterFrozen(0, 0.8));
        }

        [Fact]
        public void Enough_cold_build_up_freezes_a_monster()
        {
            // 30 life: 6-8 cold doubled is 12-16 build-up a nova; the third at the latest freezes.
            var s = InWorld(IceNova, 30, (210, 200));

            Cast(s, CastAt(10, 0), 0);
            Run(s, 0.033, 0.7);
            Assert.False(s.IsMonsterFrozen(0, 0.7));
            Cast(s, CastAt(10, 0), 1.1);
            Cast(s, CastAt(10, 0), 2.2);
            Run(s, 1.1, 3.0);

            Assert.True(s.IsMonsterFrozen(0, 3.0));
            Assert.False(s.IsMonsterFrozen(0, 8.0));
        }
    }

    public class Chains
    {
        // Arc: 1-13 lightning, 5 chains.
        static readonly Poe2Gems.Gem Arc = SpellGem("ArcPlayer", ["Spell", "Projectile", "Chains", "Lightning"], 1100,
            [new("ArcPlayer", ["base_is_projectile"], S(("shock_effect_+%", 50)),
                S(("spell_minimum_base_lightning_damage", 1), ("spell_maximum_base_lightning_damage", 13)), S(("number_of_chains", 2)))]);

        [Fact]
        public void An_arc_strikes_the_monster_nearest_the_aim_then_chains_to_the_nearest_others()
        {
            // Two chains: 0 (at the aim) → 1 (12 cells) → 2 (15 cells); 3 is beyond the chains, 4 out of chain reach.
            var s = InWorld(Arc, 1000, (240, 200), (252, 200), (252, 215), (240, 185), (300, 300));

            Assert.Equal(SpellKind.Chain, s.SpellOf(SpellId)!.Kind);
            Cast(s, CastAt(40, 0), 0);
            Run(s, 0.033, 1);

            Assert.True(s.MonsterLife(0) < 1000);
            Assert.True(s.MonsterLife(1) < 1000);
            Assert.True(s.MonsterLife(2) < 1000 || s.MonsterLife(3) < 1000);
            Assert.False(s.MonsterLife(2) < 1000 && s.MonsterLife(3) < 1000);
            Assert.Equal(1000, s.MonsterLife(4));
        }

        // Orb of Storms: 1-8 lightning, a bolt every 1 s (here) at the nearest monster in radius 56, 3 chains, 12 s.
        static readonly Poe2Gems.Gem OrbOfStorms = SpellGem("OrbOfStormsPlayer", ["Spell", "Lightning", "Area", "Chains", "Orb", "Duration"], 800,
            [new("OrbOfStormsPlayer", [], S(("active_skill_base_area_of_effect_radius", 56), ("base_skill_effect_duration", 4000),
                ("orb_of_storms_base_bolt_frequency_ms", 1000), ("orb_of_storms_maximum_number_of_hits", 6), ("arc_chain_distance", 35)),
                S(("spell_minimum_base_lightning_damage", 1), ("spell_maximum_base_lightning_damage", 8)), S(("number_of_chains", 3)))]);

        [Fact]
        public void An_orb_strikes_with_chaining_bolts_until_it_expires()
        {
            var s = InWorld(OrbOfStorms, 1000, (230, 200), (240, 210));

            Cast(s, CastAt(30, 0), 0);
            var sent = Run(s, 0.033, 6);

            int hits = sent.Count(m => Convert.ToHexString(m, 0, 2) == "01CD");
            Assert.Equal(8, hits);                                           // 4 bolts, each on both monsters
            Assert.DoesNotContain("01CD", Ids(Run(s, 6.033, 8)));            // the orb is gone
        }
    }

    // The enemy of a spell for one enemy, cast at the ground (InstanceSessionPoe2.SpellPick).
    public class PickedEnemies
    {
        static Poe2Gems.Gem Small(string id, string[] types, int castMs, int durationMs = 0) => SpellGem(id, types, castMs,
            [new(id, ["is_area_damage"], S(("active_skill_base_area_of_effect_radius", 5), ("base_skill_effect_duration", durationMs),
                ("living_bomb_base_number_of_bombs_allowed", 9)),
                S(("spell_minimum_base_fire_damage", 10), ("spell_maximum_base_fire_damage", 15)))]);

        // The spells with their own cast times; areas small enough for one enemy, no chains.
        static Poe2Gems.Gem Gem(string id) => id switch
        {
            "LivingBombPlayer" => Small(id, ["Spell", "Damage", "Area", "Fire", "Duration"], 600, 1000),
            "LightningWarpPlayer" => Small(id, ["Spell", "Area", "Travel"], 500),
            "ArcPlayer" => Small(id, ["Spell", "Chains"], 1100),
            "ExsanguinatePlayer" => Small(id, ["Spell", "Chains"], 1000),
            _ => SpellGem(id, ["Spell", "Area", "Duration", "DamageOverTime", "Chaos"], 1000, [new(id, [],
                S(("base_skill_effect_duration", 5000), ("active_skill_base_area_of_effect_radius", 17)), S(("base_chaos_damage_to_deal_per_minute", 6000)))]),
        };

        static InstanceSessionPoe2 Running(string id, params (int From, int To)[] monsters)
        {
            var s = InWorld(Gem(id), 1000, [.. monsters.Select(m => (m.From, 200))]);
            for (int i = 0; i < monsters.Length; i++)
            {
                var walk = s.MonsterWalkOf(i);
                walk.Speed = 200;
                walk.Go((monsters[i].To, 200), 0);
            }
            return s;
        }

        [Theory]
        [InlineData("ContagionPlayer")]
        [InlineData("LivingBombPlayer")]
        [InlineData("LightningWarpPlayer")]
        [InlineData("ArcPlayer")]
        [InlineData("ExsanguinatePlayer")]
        public void The_enemy_nearest_the_cursor_when_the_cast_starts_is_the_one_struck(string id)
        {
            // A pack runs past the player during the cast: 0 is next to the cursor (225, 200) at the press, 1 is there at the release.
            var s = Running(id, (227, 150), (245, 225));

            Cast(s, CastAt(25, 0), 0);
            Run(s, 0.033, 2.5);

            Assert.True(s.MonsterLife(0) < 1000);
            Assert.Equal(1000, s.MonsterLife(1));
        }

        [Theory]
        [InlineData("ContagionPlayer")]
        [InlineData("LivingBombPlayer")]
        [InlineData("LightningWarpPlayer")]
        [InlineData("ArcPlayer")]
        [InlineData("ExsanguinatePlayer")]
        public void With_none_in_reach_when_the_cast_starts_the_one_at_the_cursor_at_the_release_is_struck(string id)
        {
            var s = Running(id, (290, 225));

            Cast(s, CastAt(25, 0), 0);
            Run(s, 0.033, 2.5);

            Assert.True(s.MonsterLife(0) < 1000);
        }

        [Theory]
        [InlineData("ContagionPlayer")]
        [InlineData("LivingBombPlayer")]
        [InlineData("LightningWarpPlayer")]
        [InlineData("ArcPlayer")]
        [InlineData("ExsanguinatePlayer")]
        public void Each_cast_of_a_held_spell_chooses_again(string id)
        {
            var s = Running(id, (227, 150), (245, 225));

            s.Handle(CastAt(25, 0), 0);
            Run(s, 0.033, 4);

            Assert.True(s.MonsterLife(0) < 1000);
            Assert.True(s.MonsterLife(1) < 1000);
        }

        [Theory]
        [InlineData("LivingBombPlayer", 12)]
        [InlineData("LightningWarpPlayer", 21)]
        public void An_enemy_out_of_the_spells_reach_of_the_cursor_is_not_struck(string id, int off)
        {
            var s = InWorld(Gem(id), 1000, (230 + off, 200));

            Cast(s, CastAt(30, 0), 0);
            Run(s, 0.033, 2.5);

            Assert.Equal(1000, s.MonsterLife(0));
        }
    }

    public class GroundAndStorms
    {
        // Flame Wall: 5-8 fire on cast, 105 fire a minute for 4.5 s, a wall 50 long.
        static readonly Poe2Gems.Gem FlameWall = SpellGem("FlameWallPlayer", ["Spell", "DamageOverTime", "Area", "Duration", "Fire", "Wall"], 1000,
            [new("FlameWallPlayer", ["is_area_damage"], S(("number_of_allowed_firewalls", 3), ("console_cast_on_self_custom_range", 15)),
                S(("spell_minimum_base_fire_damage", 5), ("spell_maximum_base_fire_damage", 8), ("base_fire_damage_to_deal_per_minute", 105)),
                S(("wall_maximum_length", 50), ("base_skill_effect_duration", 4500)))]);

        [Fact]
        public void A_wall_hits_the_monsters_in_it_then_burns_them_for_its_duration()
        {
            // The wall across the aim 30 cells east: from (230, 177) to (230, 223).
            var s = InWorld(FlameWall, 1000, (230, 215), (230, 240), (250, 200));

            Cast(s, CastAt(30, 0), 0);
            Run(s, 0.033, 0.7);
            int afterHit = s.MonsterLife(0);
            Assert.InRange(afterHit, 992, 995);
            Assert.Equal(1, s.SpellGroundEffects);

            Run(s, 0.733, 6);
            Assert.InRange(afterHit - s.MonsterLife(0), 5, 9);              // 1.75 a second for 4.5 s
            Assert.Equal(1000, s.MonsterLife(1));
            Assert.Equal(1000, s.MonsterLife(2));
            Assert.Equal(0, s.SpellGroundEffects);
        }

        // Thunderstorm: 1-5 lightning bolts of radius 8 in a storm of radius 23, every 350 ms for 2 s (here).
        static readonly Poe2Gems.Gem Thunderstorm = SpellGem("ThunderstormPlayer", ["Spell", "Area", "Duration", "Lightning", "Storm"], 900,
            [new("ThunderstormPlayer", ["is_area_damage"], S(("active_skill_base_area_of_effect_radius", 23), ("active_skill_base_secondary_area_of_effect_radius", 8),
                ("lightning_storm_hit_frequency_ms", 350), ("base_skill_effect_duration", 2000)),
                S(("spell_minimum_base_lightning_damage", 1), ("spell_maximum_base_lightning_damage", 5)))]);

        [Fact]
        public void A_storm_strikes_the_monsters_in_it_for_its_duration()
        {
            var s = InWorld(Thunderstorm, 1000, (240, 200), (300, 200));

            Cast(s, CastAt(40, 0), 0);
            var sent = Run(s, 0.033, 4);

            Assert.Equal(5, sent.Count(m => Convert.ToHexString(m, 0, 2) == "01CD"));   // 2 s / 0.35 s
            Assert.Equal(1000, s.MonsterLife(1));
        }

        // Contagion: 117 chaos a minute for 5 s in radius 17, spread on death.
        static readonly Poe2Gems.Gem Contagion = SpellGem("ContagionPlayer", ["Spell", "Area", "Duration", "DamageOverTime", "Chaos"], 1000,
            [new("ContagionPlayer", [], S(("base_skill_effect_duration", 5000), ("active_skill_base_area_of_effect_radius", 17)),
                S(("base_chaos_damage_to_deal_per_minute", 1170)))]);

        [Fact]
        public void Contagion_burns_the_monsters_in_its_area_and_spreads_when_one_dies()
        {
            // 0 takes it and dies (10 life at 19.5 a second); 1, 16 cells from 0 and outside the cast's area, catches it.
            var s = InWorld(Contagion, 10, (240, 200), (256, 200));

            Assert.Equal(SpellKind.Contagion, s.SpellOf(SpellId)!.Kind);
            Cast(s, CastAt(36, 0), 0);
            Run(s, 0.033, 0.7);
            Assert.True(s.MonsterSpellDot(0) > 0);
            Assert.Equal(0, s.MonsterSpellDot(1));

            Run(s, 0.733, 1.6);
            Assert.Equal(0, s.MonsterLife(0));
            Assert.True(s.MonsterSpellDot(1) > 0);
            Run(s, 1.633, 3);
            Assert.Equal(0, s.MonsterLife(1));
        }
    }

    public class Debuffs
    {
        // Living Bomb: 10-15 fire in radius 25 round its monster when its duration (2 s here) ends.
        static readonly Poe2Gems.Gem LivingBomb = SpellGem("LivingBombPlayer", ["Spell", "Damage", "Area", "Fire", "Duration"], 600,
            [new("LivingBombPlayer", ["is_area_damage"], S(("base_skill_effect_duration", 2000), ("active_skill_base_area_of_effect_radius", 25)),
                S(("spell_minimum_base_fire_damage", 10), ("spell_maximum_base_fire_damage", 15)))]);

        [Fact]
        public void A_bomb_explodes_round_its_monster_when_its_time_is_up()
        {
            var s = InWorld(LivingBomb, 1000, (230, 200), (245, 200), (300, 200));

            Cast(s, CastOn(s.MonsterId(0), 230, 200), 0);
            Run(s, 0.033, 2.2);
            Assert.Equal(1000, s.MonsterLife(0));                            // planted at 0.4 s, explodes at 2.4 s
            Run(s, 2.233, 2.7);

            Assert.InRange(s.MonsterLife(0), 985, 990);
            Assert.InRange(s.MonsterLife(1), 985, 990);
            Assert.Equal(1000, s.MonsterLife(2));
        }

        // Profane Ritual: 1200 chaos a minute in radius 22 for 2 s, no hit.
        static readonly Poe2Gems.Gem Ritual = SpellGem("ProfaneRitualPlayer", ["Spell", "Chaos", "Duration", "Area", "DamageOverTime"], 1000,
            [new("ProfaneRitualPlayer", [], S(("base_skill_effect_duration", 2000), ("active_skill_base_area_of_effect_radius", 22)),
                S(("base_chaos_damage_to_deal_per_minute", 1200)))]);

        [Fact]
        public void An_area_of_damage_over_time_burns_the_monsters_in_it_for_its_duration()
        {
            var s = InWorld(Ritual, 1000, (230, 200), (260, 200));

            Cast(s, CastAt(30, 0), 0);
            Run(s, 0.033, 4);

            Assert.InRange(1000 - s.MonsterLife(0), 36, 44);                // 20 a second for 2 s
            Assert.Equal(1000, s.MonsterLife(1));
        }
    }

    public class Channels
    {
        // Incinerate: 2-4 fire in a cone (20° each side, radius 58) every 250 ms while held.
        static readonly Poe2Gems.Gem Incinerate = SpellGem("IncineratePlayer", ["Spell", "Fire", "Channel", "Area", "DamageOverTime"], 250,
            [new("IncineratePlayer", ["is_area_damage"], S(("incinerate_cone_angle", 20), ("active_skill_base_area_of_effect_radius", 58)),
                S(("spell_minimum_base_fire_damage", 2), ("spell_maximum_base_fire_damage", 4), ("base_fire_damage_to_deal_per_minute", 101)))], mana: 0);

        [Fact]
        public void A_channel_hits_in_its_cone_while_held_and_stops_on_release()
        {
            var s = InWorld(Incinerate, 10_000, (230, 205), (200, 230));

            var first = s.Handle(CastAt(30, 0), 0);
            Assert.Single(first, m => Convert.ToHexString(m, 0, 2) == "01C8");
            var held = Run(s, 0.033, 1.2);
            Assert.DoesNotContain("01C8", Ids(held));                        // one action for the whole channel
            int hits = held.Count(m => Convert.ToHexString(m, 0, 2) == "01CD");
            Assert.InRange(hits, 4, 5);
            Assert.Equal(10_000, s.MonsterLife(1));                          // behind the cone

            s.Handle(InstanceCombatPoe2Tests.Release, 1.2);
            var after = Run(s, 1.4, 2.5);
            Assert.DoesNotContain("01CD", Ids(after));
        }
    }

    public class Costs
    {
        [Fact]
        public void A_spell_without_enough_mana_is_not_cast()
        {
            var expensive = SpellGem("LightningBoltPlayer", ["Spell", "Area", "Lightning"], 850,
                [new("LightningBoltPlayer", ["is_area_damage"], S(("active_skill_base_area_of_effect_radius", 8)),
                    S(("spell_minimum_base_lightning_damage", 3), ("spell_maximum_base_lightning_damage", 13)))], mana: 1000);
            var s = InWorld(expensive, 100, (230, 200));

            Assert.Empty(Cast(s, CastAt(30, 0), 0));
            Run(s, 0.033, 1);
            Assert.Equal(100, s.MonsterLife(0));
        }

        [Fact]
        public void A_shocked_monster_takes_more_damage()
        {
            // Lightning Bolt's +200 % shock chance on 10-life monsters: shocked at once.
            var s = InWorld(Areas.LightningBolt, 30, (230, 200));
            Cast(s, CastAt(30, 0), 0);
            Run(s, 0.033, 0.7);

            Assert.True(s.MonsterShockFactor(0, 0.8) > 1 || s.MonsterLife(0) == 0);
        }

        [Fact]
        public void A_held_spell_casts_again_when_its_cast_ends()
        {
            var s = InWorld(Spark, 10_000, (230, 200));

            s.Handle(CastAt(30, 0), 0);
            var sent = Run(s, 0.033, 1.5);

            Assert.Equal(2, sent.Count(m => Convert.ToHexString(m, 0, 2) == "01C8"));   // at 0.7 and 1.4
        }
    }

    public class WeaponSpells
    {
        // Firebolt (a staff's own spell): 7-10 fire, its explosion radius 7; GEPL 7000 as the gem table has it.
        static readonly Poe2Gems.Gem Firebolt = SpellGem("FireboltPlayer", ["Spell", "Projectile", "ProjectilesFromUser", "Fire", "Area"], 900,
            [new("FireboltPlayer", ["base_is_projectile"], S(("projectile_maximum_range_override", 100)),
                S(("spell_minimum_base_fire_damage", 7), ("spell_maximum_base_fire_damage", 10))),
             new("FireboltExplosionPlayer", ["is_area_damage"], S(("active_skill_base_area_of_effect_radius", 7)), [])], mana: 0);

        static readonly Poe2Items.ItemType Staff = new("Metadata/Items/Weapons/TwoHandWeapons/Staves/FourStaff1", 2200, "Ashen Staff", 2,
            1, 4, 1, 0, ["Base"], ItemClass: 8, Wieldable: 2, StartingClasses: [1],
            Grants: new(28, "FireboltPlayer", "Firebolt", 900, [[1, 7000, 8000, 7, 10]]));

        [Fact]
        public void A_weapons_own_spell_found_in_the_gem_table_is_played_as_that_spell()
        {
            var table = new Poe2Gems([Firebolt], []);
            var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48,
                Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch), Staff));
            var monsters = new[] { (230, 200), (233, 203), (250, 230) }.Select(m => new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
                new MonsterObjectPoe2(m.Item1, m.Item2, 1000, MonsterObjectPoe2.BaseComponents))).ToList();
            var s = new InstanceSessionPoe2(player, monsters: monsters, random: new Random(1), gemTable: table, weapon: Staff);
            s.Handle(AreaGenerated, 0);

            Assert.Equal("FireboltPlayer", s.SpellOf(Poe2StartingSkills.WeaponGrantedSkillId)!.EffectId);
            s.Handle(Convert.FromHexString("01A500" + Poe2StartingSkills.WeaponGrantedSkillId.ToString("X8") + "0400FF00" + 30.ToString("X8") + 0.ToString("X8")), 0);
            s.Handle(InstanceCombatPoe2Tests.Release, 0);
            Run(s, 0.033, 2);

            Assert.True(s.MonsterLife(0) < 1000);                            // struck
            Assert.True(s.MonsterLife(1) < 1000);                            // in the explosion (4 cells off)
            Assert.Equal(1000, s.MonsterLife(2));
        }
    }

    public class Data
    {
        [Fact]
        public void A_stat_both_constant_and_per_level_adds_up()
        {
            var gem = SpellGem("FrostBombPlayer", ["Spell", "Area"], 800,
                [new("FrostBombPlayer", [], S(("active_skill_base_area_of_effect_radius", 24)),
                    S(("spell_minimum_base_cold_damage", 7), ("spell_maximum_base_cold_damage", 11)), S(("active_skill_base_area_of_effect_radius", 7)))]);

            Assert.Equal(31, Poe2Spells.Resolve(gem, 1)!.Main!.Radius);
        }

        [Fact]
        public void The_gem_table_loads_the_spell_values()
        {
            string path = Path.Combine(Path.GetTempPath(), $"gems-{Guid.NewGuid():N}.json");
            File.WriteAllText(path, """
                {"skills":[
                 {"id":"Metadata/Items/Gems/SkillGemSpark","row":4500,"name":"Spark","hash":1,"kind":"skill",
                  "effect":{"row":36,"id":"SparkPlayer","hash":2,"activeSkill":"spark","castMs":700,"types":["Spell","Projectile"],
                   "sets":[{"id":"SparkPlayer","flags":["base_is_projectile"],"stats":{"base_skill_effect_duration":2000}},{"id":"SparkColdInfusedPlayer","flags":["projectiles_nova"],"stats":{}}]},
                  "levels":[[1,100,[200,201],{"attackMs":0,"reach":0,"hits":[[0,0]],"mana":5,
                   "sets":[{"set":0,"stats":{"base_number_of_projectiles":4},"damage":{"lightning":[1,10]}},{"set":1,"stats":{},"damage":{"cold":[7,11]}}]}]]}
                ],"uncut":[]}
                """);
            try
            {
                var gem = Poe2Gems.Load(path).FindRow(4500)!;
                var def = Poe2Spells.Resolve(gem, 1)!;

                Assert.Equal(SpellKind.Projectile, def.Kind);
                Assert.Equal(700, def.CastMs);
                Assert.Equal(2000, def.Main!.DurationMs);
                Assert.Equal(4, def.Main.Projectiles);
                Assert.Equal([new SpellDamage(Poe2DamageType.Lightning, 1, 10)], def.Main.Hit);
            }
            finally { File.Delete(path); }
        }

        [Theory]
        [InlineData(new[] { "Spell", "Projectile", "Chains" }, true, SpellKind.Projectile)]
        [InlineData(new[] { "Spell", "Chains", "Lightning" }, false, SpellKind.Chain)]
        [InlineData(new[] { "Spell", "Area", "Nova" }, false, SpellKind.Nova)]
        [InlineData(new[] { "Spell", "Area", "Storm" }, false, SpellKind.Storm)]
        [InlineData(new[] { "Spell", "Channel", "Area" }, false, SpellKind.Channel)]
        [InlineData(new[] { "Spell", "Area" }, false, SpellKind.Area)]
        [InlineData(new[] { "Spell", "Area", "AppliesCurse" }, false, SpellKind.None)]
        [InlineData(new[] { "Spell", "Minion", "Area" }, false, SpellKind.None)]
        public void Spells_are_classified_by_their_types(string[] types, bool projectile, SpellKind kind)
        {
            var part = Poe2Spells.Payload("X", (projectile ? new[] { "base_is_projectile" } : []).ToHashSet(), new Dictionary<string, int>(),
                new Dictionary<string, (int Min, int Max)> { ["fire"] = (1, 2) }, new Dictionary<string, int>());

            Assert.Equal(kind, Poe2Spells.KindOf("SomethingPlayer", types.ToHashSet(), [part]));
        }

        [Fact]
        public void A_spell_without_damage_is_left_to_the_other_skills()
        {
            var part = Poe2Spells.Payload("X", new HashSet<string> { "base_deal_no_damage" }, new Dictionary<string, int>(),
                new Dictionary<string, (int Min, int Max)> { ["fire"] = (1, 2) }, new Dictionary<string, int>());

            Assert.Equal(SpellKind.None, Poe2Spells.KindOf("BuffPlayer", new HashSet<string> { "Spell", "Area" }, [part]));
        }
    }
}
