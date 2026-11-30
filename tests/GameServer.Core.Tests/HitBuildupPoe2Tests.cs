using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Wave 92: the stun bar and the freeze / electrocute build-up in the action hit's bytes (HitBuildupPoe2,
/// InstanceSessionPoe2.StunBar.cs), the monsters' typed hits and ailments on the player (PlayerAilments.cs) and the charms
/// they fire (wave 95's charms, FlaskRules.cs).</summary>
public class HitBuildupPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Player = InstanceSessionPoe2.DefaultPlayerId;
    const uint SpellId = InstanceGemsPoe2.FirstGemSkillId;

    static bool Is(byte[] m, ushort id) => m.Length >= 2 && (m[0] << 8 | m[1]) == id;

    [Fact]
    public void The_buildup_byte_is_a_small_float()
    {
        Assert.Equal(0, HitBuildupPoe2.Decode(0));
        Assert.Equal(1.0, HitBuildupPoe2.Decode(0xe0));                    // e 7, m 0
        Assert.Equal(0.5, HitBuildupPoe2.Decode(0xc0));
        Assert.Equal(0.75, HitBuildupPoe2.Decode(0xd0));                   // (1 + 16/32) / 2
        Assert.Equal(1.0 / 64, HitBuildupPoe2.Decode(0x20));               // e 1: 2^-6
        Assert.Equal(31 / 2048.0, HitBuildupPoe2.Decode(0x1f));            // e 0: m × 2^-11
        Assert.Equal(1.9375, HitBuildupPoe2.Decode(0xfe));
        Assert.True(double.IsPositiveInfinity(HitBuildupPoe2.Decode(0xff)));

        Assert.Equal(0, HitBuildupPoe2.Encode(0));
        Assert.Equal(0xe0, HitBuildupPoe2.Encode(1.0));
        Assert.Equal(0xd0, HitBuildupPoe2.Encode(0.75));
        Assert.Equal(0xfe, HitBuildupPoe2.Encode(5));
        Assert.Equal(HitBuildupPoe2.Full, HitBuildupPoe2.Encode(double.PositiveInfinity));
        for (double share = 0.02; share < 1.9; share *= 1.37)
            Assert.InRange(HitBuildupPoe2.Decode(HitBuildupPoe2.Encode(share)), share * 0.95, share * 1.05);
    }

    [Fact]
    public void The_four_bytes_close_the_action_hit()
    {
        var hit = InstanceSkillsPoe2.ActionHit(Player, 0x42, InstanceSkillsPoe2.MeleeHitFlags, 0x40);
        Assert.Equal(new byte[4], HitBuildupPoe2.Of(hit));
        HitBuildupPoe2.Add(hit, HitBuildupPoe2.HeavyStun, 0.5);
        HitBuildupPoe2.Add(hit, HitBuildupPoe2.Electrocute, 0.25);
        HitBuildupPoe2.Add(hit, HitBuildupPoe2.Electrocute, 0.25);
        Assert.Equal(new byte[] { 0xc0, 0, 0xc0, 0 }, HitBuildupPoe2.Of(hit));
        // The message is otherwise unchanged: header, flags, kind 0x11, sequence, target, u16 0, angle.
        Assert.Equal("01CD" + Player.ToString("X8") + "00000000" + "00" + "0000" + "4201" + "11" + "FFFF" + "42" + "0000" + "40",
            Convert.ToHexString(hit[..^4]));
    }

    // ---- Monsters hit by the player ----------------------------------------------------------------------------------

    static Poe2HitTypes Levels(int poise, params (string Id, Poe2HitTypes.VarietyHits Hits)[] varieties) =>
        new([.. Enumerable.Range(1, 100).Select(_ => (poise, poise / 2))], varieties.ToDictionary(v => v.Id, v => v.Hits));

    static Poe2Gems.Gem Gem(int row, string name, string[] types, Poe2Gems.Combat combat) =>
        new($"Metadata/Items/Gems/SkillGem{row}", row, name, (uint)row, row, row, 1, Poe2Gems.SkillKind, 1, 100, 0, 0,
            new Poe2Gems.Effect(row, name, (uint)row, name, name), [new Poe2Gems.Level(1, 1, [1], combat)], SkillTypes: types);

    static readonly Poe2Gems.Gem Heavy = Gem(9001, "Heavy Strike", ["Attack", "MeleeSingleTarget", "Melee"], new(0, 0, [new(30000, 0, Stun: 500)]));

    static InstanceSessionPoe2 Warrior(Poe2Gems.Gem gem, int life, bool bar, Poe2HitTypes types)
    {
        var warrior = Poe2Classes.Of(CharacterClass.Warrior);
        int[] gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        var table = new Poe2Gems([gem], []);
        var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(warrior, null), 0);
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6,
            Skills: [.. Poe2StartingSkills.For(warrior), .. InstanceGemsPoe2.Skills(table, gems, hand)]);
        var monster = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(201, 200, (uint)life, MonsterObjectPoe2.BaseComponents));
        var session = new InstanceSessionPoe2(player, monsters: [monster], random: new Random(1), gems: gems, gemTable: table)
        {
            StunBar = bar, HitTypes = types,
        };
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] UseOn(uint skill, uint target, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF08" + target.ToString("X8") + x.ToString("X8") + y.ToString("X8"));

    [Fact]
    public void With_the_stun_bar_a_hit_carries_its_heavy_stun_share_and_the_server_keeps_the_scaled_bar()
    {
        // A threshold of 1000 (DefaultMonsterStats PoiseThreshold): the hit fills part of the bar, no heavy stun.
        var session = Warrior(Heavy, 10_000, bar: true, Levels(1000));
        var sent = session.Handle(UseOn(SpellId, session.MonsterId(0), 201, 200), 0).ToList();
        sent.AddRange(session.Tick(0.4));

        var hit = Assert.Single(sent, m => Is(m, InstanceSkillsPoe2.ActionHitId));
        var bytes = HitBuildupPoe2.Of(hit);
        double share = HitBuildupPoe2.Decode(bytes[HitBuildupPoe2.HeavyStun]);
        Assert.True(share > 0);
        Assert.Equal(0, bytes[HitBuildupPoe2.Freeze]);
        Assert.Equal(0, bytes[HitBuildupPoe2.Electrocute]);
        // The server's bar: the same share × HeavyStunDamageScale 0.58 (the byte rounds to 1/32 of its power of two).
        Assert.InRange(session.MonsterStunShare(0) / share, 0.58 * 0.96, 0.58 * 1.04);
    }

    [Fact]
    public void Without_the_stun_bar_the_bytes_stay_empty()
    {
        var session = Warrior(Heavy, 10_000, bar: false, Levels(1000));
        var sent = session.Handle(UseOn(SpellId, session.MonsterId(0), 201, 200), 0).ToList();
        sent.AddRange(session.Tick(0.4));

        var hit = Assert.Single(sent, m => Is(m, InstanceSkillsPoe2.ActionHitId));
        Assert.Equal(new byte[4], HitBuildupPoe2.Of(hit));
    }

    // Lightning Bolt that can electrocute (base_lightning_damage_can_electrocute): 3-13 lightning in radius 8 at the aim.
    static readonly Poe2Gems.Gem ElectrocutingBolt = SpellsPoe2Tests.SpellGem("LightningBoltPlayer", ["Spell", "Area", "Lightning"], 850,
        [new("LightningBoltPlayer", ["is_area_damage", "base_lightning_damage_can_electrocute"],
            new() { ["active_skill_base_area_of_effect_radius"] = 8 },
            new() { ["spell_minimum_base_lightning_damage"] = 3, ["spell_maximum_base_lightning_damage"] = 13 })], mana: 0);

    static byte[] CastAt(int dx, int dy) =>
        Convert.FromHexString("01A500" + SpellId.ToString("X8") + "0400FF00" + dx.ToString("X8") + dy.ToString("X8"));

    static List<byte[]> Cast(InstanceSessionPoe2 s, int dx, double from, double to)
    {
        var sent = s.Handle(CastAt(dx, 0), from).ToList();
        s.Handle(InstanceCombatPoe2Tests.Release, from);
        for (double t = from + 0.033; t <= to + 1e-9; t += 0.033) sent.AddRange(s.Tick(t));
        return sent;
    }

    [Fact]
    public void Lightning_that_can_electrocute_fills_the_electrocute_bar_and_electrocutes()
    {
        // A threshold of 4: one bolt (3-13 × 1.7) fills it.
        var s = SpellsPoe2Tests.InWorld(ElectrocutingBolt, 1000, (230, 200));
        s.StunBar = true;
        s.HitTypes = Levels(4);

        var sent = Cast(s, 30, 0, 0.6);

        var hit = Assert.Single(sent, m => Is(m, InstanceSkillsPoe2.ActionHitId));
        Assert.True(HitBuildupPoe2.Decode(HitBuildupPoe2.Of(hit)[HitBuildupPoe2.Electrocute]) >= 0.75);   // 3+ of 4
        Assert.True(s.MonsterElectrocuted(0, 0.6));
        Assert.Contains(InstanceCombatPoe2.StatsUpdate(s.MonsterId(0), [(InstanceSessionPoe2.IsElectrocutedKey, 1)]), sent);
        var after = new List<byte[]>();
        for (double t = 5.0; t <= 6.0; t += 0.1) after.AddRange(s.Tick(t));
        Assert.Contains(InstanceCombatPoe2.StatsUpdate(s.MonsterId(0), [(InstanceSessionPoe2.IsElectrocutedKey, 0)]), after);
        Assert.False(s.MonsterElectrocuted(0, 6.0));
    }

    [Fact]
    public void Lightning_without_the_electrocute_stat_builds_nothing()
    {
        var s = SpellsPoe2Tests.InWorld(SpellsPoe2Tests.Areas.LightningBolt, 1000, (230, 200));
        s.StunBar = true;
        s.HitTypes = Levels(4);

        var sent = Cast(s, 30, 0, 0.6);

        Assert.Equal(0, HitBuildupPoe2.Of(Assert.Single(sent, m => Is(m, InstanceSkillsPoe2.ActionHitId)))[HitBuildupPoe2.Electrocute]);
        Assert.False(s.MonsterElectrocuted(0, 0.6));
    }

    [Fact]
    public void Cold_fills_the_freeze_bar_at_the_clients_scale_and_freezes()
    {
        // Ice Nova: 6-8 cold, +100 % freeze multiplier: 12-16 a nova, × 2.1 on the server's bar against a threshold of 50.
        var s = SpellsPoe2Tests.InWorld(SpellsPoe2Tests.Areas.IceNova, 1000, (210, 200));
        s.StunBar = true;
        s.HitTypes = Levels(50);

        var sent = Cast(s, 10, 0, 0.7);
        var hit = Assert.Single(sent, m => Is(m, InstanceSkillsPoe2.ActionHitId));
        double share = HitBuildupPoe2.Decode(HitBuildupPoe2.Of(hit)[HitBuildupPoe2.Freeze]);
        Assert.InRange(share, 11 / 50.0, 17 / 50.0);
        Assert.InRange(s.MonsterBars(0).Freeze, share * 2.1 * 0.95, share * 2.1 * 1.05);
        Assert.False(s.IsMonsterFrozen(0, 0.7));

        Cast(s, 10, 1.1, 1.8);
        Assert.True(s.IsMonsterFrozen(0, 1.8));                             // 25-34 of 50 twice: full
        Assert.Equal(0, s.MonsterBars(0).Freeze);
    }

    // ---- Monsters hitting the player ----------------------------------------------------------------------------------

    const string IceZombie = "Metadata/Monsters/Test/IceZombie";

    static Poe2HitTypes.VarietyHits Hits(Poe2DamageType type, params (string, int)[] stats) =>
        new(new Poe2HitTypes.Hit("Test", new Dictionary<Poe2DamageType, int> { [type] = 100 }, stats.ToDictionary(s => s.Item1, s => s.Item2)), null);

    static readonly Poe2Buffs BuffTable = new([
        new("chilled", 1, false, 3, 1, true, ["action_speed_+%_final_from_chill"]),
        new("frozen", 2, true, 4, 0, true, []),
        new("shocked", 3, false, 5, 1, true, ["base_damage_taken_+%_from_shock"]),
        new("ignited", 0, false, 2, 0, false, []),
        new("poison", 13, false, 11, 0, false, []),
        new("bleeding", 153, false, 147, 0, false, []),
        new("utility_charm_freeze_immunity", 56, false, 423, 0, false, []),
    ]);

    static readonly Poe2Items.ItemType ThawingCharm = new("Metadata/Items/Flasks/FourCharm1", 2641, "Thawing Charm", 2506860582, 1, 1, 12,
        54965, ["Base", "Quality", "LocalStats", "Charges", "Mods", "Usable", "Flask"], ClassName: "UtilityFlask",
        Flask: new(Poe2Items.CharmFlaskType, 0, 0, 30, 40, 40, [new("utility_charm_freeze_immunity", [])]),
        Implicits: [new("CharmImplicitUseOnFreeze1", 26281, [new("local_flask_use_on_affected_by_freeze", 1, 1)])]);

    // The player (life 58) at (200, 200), a monster of `hits` in reach at (205, 200) that swings every 2 s for `damage`,
    // hitting at 1 s; optionally a Thawing Charm in the flask bar (wave 95's charms, switched on with it unless
    // `charmTriggers` says otherwise).
    static InstanceSessionPoe2 Fight(int damage, Poe2HitTypes.VarietyHits hits, bool ailments = true, bool charm = false,
        bool? charmTriggers = null, Poe2Items.ItemType? charmType = null)
    {
        var skills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
        var variety = new Poe2Monsters.Variety(IceZombie, 1736, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000,
            MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var attack = new Poe2Monsters.Attack(damage, damage, 2000, 7, 21391, 26777);
        var zombie = new Poe2Monster(IceZombie, 1736, 2, new MonsterObjectPoe2(205, 200, 20, MonsterObjectPoe2.BaseComponents),
            variety, null, attack);
        var charmBase = charmType ?? ThawingCharm;
        var types = new Dictionary<string, Poe2Items.ItemType> { [charmBase.Id] = charmBase };
        SavedItem[] items = charm ? [new(InstanceFlasksPoe2.FlaskInventoryId, 2, 0, charmBase.Hash, 1)] : [];
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: skills),
            monsters: [zombie], random: new Random(1), itemTypes: types, items: items)
        {
            PlayerAilments = ailments, HitTypes = Levels(40, (IceZombie, hits)), Buffs = BuffTable, AilmentRandom = new Random(5),
            CharmTriggers = charmTriggers ?? charm,
        };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    [Fact]
    public void A_hit_splits_into_its_types_and_the_rounding_goes_to_physical()
    {
        var hit = new Poe2HitTypes.Hit("x", new Dictionary<Poe2DamageType, int> { [Poe2DamageType.Physical] = 60, [Poe2DamageType.Fire] = 40 },
            new Dictionary<string, int>());
        Assert.Equal([(Poe2DamageType.Physical, 7), (Poe2DamageType.Fire, 4)], hit.Split(11));     // 4.4 fire
        Assert.Equal([(Poe2DamageType.Physical, 1)], Poe2HitTypes.Physical.Split(1));
    }

    [Fact]
    public void A_cold_hit_chills_and_freezes_the_player_who_then_cannot_act()
    {
        // 30 cold: a chill of 100 × 30 / 29 capped at 50 %, the freeze bar 30 × 2.0 = 60 of 58: frozen for 2 s.
        var s = Fight(30, Hits(Poe2DamageType.Cold));
        s.Tick(0);
        var hit = s.Tick(1);

        Assert.Equal(28, s.PlayerLife);
        Assert.True(s.PlayerFrozen(1.5));
        Assert.Contains("chilled", s.BuffsOn(Player));
        Assert.Contains("frozen", s.BuffsOn(Player));
        Assert.Contains(hit, m => Is(m, 0x1eb));
        // A skill use while frozen is dropped.
        Assert.Empty(s.Handle(Convert.FromHexString("01A500" + ActorSkillsPoe2.FirstSkillId.ToString("X8") + "0400FF00" + "00000005" + "00000000"), 1.5));
        Assert.False(s.PlayerFrozen(3.1));
    }

    [Fact]
    public void Without_the_switch_monster_hits_stay_untyped()
    {
        var s = Fight(30, Hits(Poe2DamageType.Cold), ailments: false);
        s.Tick(0);
        var hit = s.Tick(1);

        Assert.Equal(28, s.PlayerLife);
        Assert.False(s.PlayerFrozen(1.5));
        Assert.Empty(s.BuffsOn(Player));
        Assert.DoesNotContain(hit, m => Is(m, 0x1eb));
    }

    [Fact]
    public void A_thawing_charm_fires_on_the_freeze_spends_its_charges_and_thaws_the_player()
    {
        // Wave 92's freeze calls wave 95's OnPlayerAilment hook; the charm's cure is CleansePlayerAilment.
        var s = Fight(30, Hits(Poe2DamageType.Cold), charm: true);
        s.Tick(0);
        var hit = s.Tick(1);

        Assert.False(s.PlayerFrozen(1.5));                                   // cured at once
        Assert.Contains("utility_charm_freeze_immunity", s.BuffsOn(Player));
        Assert.DoesNotContain("frozen", s.BuffsOn(Player));
        Assert.Equal(0, s.Flasks.Single().Item.Charges);                    // 40 - 40
        Assert.Contains(hit, m => Is(m, 0xde));
        Assert.True(s.CharmActive(2, 0, 1.5));
        // Immune for its 3 s (PlayerAilmentImmune, asked before a freeze): the next hit at 3 s does not freeze.
        Assert.True(s.PlayerAilmentImmune(PlayerAilmentPoe2.Freeze, 3));
        s.Tick(2);
        s.Tick(3);
        Assert.False(s.PlayerFrozen(3.2));
    }

    static readonly Poe2Items.ItemType RubyCharm = new("Metadata/Items/Flasks/FourCharm5", 2645, "Ruby Charm", 2506860586, 1, 1, 12,
        54969, ["Base", "Quality", "LocalStats", "Charges", "Mods", "Usable", "Flask"], ClassName: "UtilityFlask",
        Flask: new(Poe2Items.CharmFlaskType, 0, 0, 30, 40, 40, [new("utility_charm_fire_resistance", [25])]),
        Implicits: [new("CharmImplicitUseOnFireDamage1", 26285, [new("local_flask_use_on_fire_damage_taken", 1, 1)])]);

    [Fact]
    public void A_ruby_charm_fires_on_fire_damage_and_its_resistance_lowers_the_next_fire_hit()
    {
        // Wave 92's typed hit calls wave 95's OnPlayerDamageTaken; the charm's 25 % comes off the fire while it runs.
        var s = Fight(20, Hits(Poe2DamageType.Fire, ("never_ignite", 1)), charm: true, charmType: RubyCharm);
        s.Tick(0);
        s.Tick(1);
        Assert.Equal(38, s.PlayerLife);                                     // the first hit lands whole
        Assert.Equal(0, s.Flasks.Single().Item.Charges);
        s.Tick(2);
        s.Tick(3);
        Assert.Equal(23, s.PlayerLife);                                     // 20 × 0.75
    }

    [Fact]
    public void Without_the_charm_switch_the_thawing_charm_stays_and_the_player_freezes()
    {
        var s = Fight(30, Hits(Poe2DamageType.Cold), charm: true, charmTriggers: false);
        s.Tick(0);
        s.Tick(1);

        Assert.True(s.PlayerFrozen(1.5));
        Assert.Equal(40, s.Flasks.Single().Item.Charges);
        Assert.DoesNotContain("utility_charm_freeze_immunity", s.BuffsOn(Player));
    }

    [Fact]
    public void Fire_ignites_and_burns_the_player_over_time()
    {
        // 10 fire against a threshold of 29: 34 % × 20 × (1 + 1000 %) — certain; 20 % of 10 a second for 4 s.
        var s = Fight(10, Hits(Poe2DamageType.Fire, ("ignite_chance_+%", 1000)));
        s.Tick(0);
        s.Tick(1);
        Assert.Equal(48, s.PlayerLife);
        Assert.Equal(2, s.PlayerDots(1.1)["ignite"], 3);
        Assert.Contains("ignited", s.BuffsOn(Player));
        for (double t = 1.1; t <= 1.95; t += 0.05) s.Tick(t);
        Assert.InRange(s.PlayerLife, 46, 47);                              // about 2 a second
    }

    [Fact]
    public void Poison_on_hit_stacks_and_lightning_shocks()
    {
        var poison = Fight(10, Hits(Poe2DamageType.Physical, ("global_poison_on_hit", 1)));
        poison.Tick(0);
        poison.Tick(1);
        Assert.Equal(2, poison.PlayerDots(1.1)["poison"], 3);                // 20 % of 10 physical a second
        Assert.Contains("poison", poison.BuffsOn(Player));

        // 30 lightning against 29: 100 % × 25 × (1 + 400 %) — certain; 20 % more damage taken.
        var shock = Fight(30, Hits(Poe2DamageType.Lightning, ("shock_chance_+%", 400)));
        shock.Tick(0);
        shock.Tick(1);
        Assert.Equal(0.2, shock.PlayerShock(1.5), 6);
        Assert.Contains("shocked", shock.BuffsOn(Player));
    }

    [Fact]
    public void The_chances_come_from_the_hits_stats()
    {
        Assert.Equal(1, InstanceSessionPoe2.PoisonChance(Hits(Poe2DamageType.Physical, ("global_poison_on_hit", 1)).Melee!));
        Assert.Equal(0.25, InstanceSessionPoe2.BleedChance(Hits(Poe2DamageType.Physical, ("bleed_on_hit_with_attacks_%", 25)).Melee!));
        Assert.Equal(1, InstanceSessionPoe2.BleedChance(Hits(Poe2DamageType.Physical, ("attacks_inflict_bleeding_on_hit", 1)).Melee!));
        Assert.Equal(0, InstanceSessionPoe2.PoisonChance(Poe2HitTypes.Physical));
        // The charms' triggers and immunities are wave 95's (Poe2FlaskRules).
        Assert.Equal(Poe2FlaskRules.CharmTrigger.Frozen, Poe2FlaskRules.TriggerOf(PlayerAilmentPoe2.Freeze));
        Assert.Equal(Poe2FlaskRules.CharmTrigger.FireDamage,
            Poe2FlaskRules.TriggerOf(new Dictionary<string, int> { ["local_flask_use_on_fire_damage_taken"] = 1 }));
        Assert.Equal([PlayerAilmentPoe2.Stun, PlayerAilmentPoe2.HeavyStun], Poe2FlaskRules.ImmunitiesOf("utility_charm_stun_immunity"));
    }

    [Fact]
    public void The_hit_types_file_reads_levels_varieties_and_stats()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                {"levels":[{"level":1,"poise":30,"ailment":15},{"level":2,"poise":40,"ailment":20}],
                 "varieties":{"Metadata/Monsters/A":{"poise":150,"melee":{"effect":"MeleeAtAnimationSpeedFire","types":{"physical":60,"fire":40}},
                   "ranged":{"effect":"P","types":{"fire":100},"stats":{"ignite_chance_+%":100}}}}}
                """);
            var t = Poe2HitTypes.Load(path);
            Assert.Equal(40, t.PoiseThreshold(2));
            Assert.Equal(15, t.AilmentThreshold(1));
            Assert.Equal(0, t.PoiseThreshold(3));
            Assert.Equal(150, t.Of("Metadata/Monsters/A")!.PoisePercent);
            Assert.Equal(40, t.HitOf("Metadata/Monsters/A", ranged: false).Types[Poe2DamageType.Fire]);
            Assert.Equal(100, t.HitOf("Metadata/Monsters/A", ranged: true).Stat("ignite_chance_+%"));
            Assert.Same(Poe2HitTypes.Physical, t.HitOf("Metadata/Monsters/B", ranged: false));
        }
        finally { File.Delete(path); }
    }
}
