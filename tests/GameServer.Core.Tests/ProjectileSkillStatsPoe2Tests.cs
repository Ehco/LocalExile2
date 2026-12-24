using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A monster projectile skill's record carries its stat set (Poe2SkillRecordStats; PORTING-POE2.md, "Monster
/// projectiles and other delivered effects", *Why no monster projectile was drawn*): the client reads a skill's stats from
/// its record only, and its volley fires nothing while virtual_base_number_of_projectiles is 0.</summary>
public class ProjectileSkillStatsPoe2Tests
{
    // Client stat keys (Stats.datc64 row + 1) for 1.0.1, 1.0.0 and 0.5.5.
    static uint MonsterProjectileVariation => Poe2Build.Is100 ? 0x328u : 0x329u;
    static uint SkillBehaviourVariation => Poe2Build.Is101 ? 0x16e8u : Poe2Build.Is100 ? 0x16e7u : 0x1733u;
    static uint BaseIsProjectile => Poe2Build.Is100 ? 0x1e9u : 0x1eau;
    static uint ShowNumberOfProjectiles => Poe2Build.Is100 ? 0x32du : 0x32eu;
    static uint SkillFiresProjectiles => Poe2Build.Is101 ? 0x322au : Poe2Build.Is100 ? 0x3229u : 0x3312u;
    static uint BaseNumberOfProjectiles => Poe2Build.Is101 ? 0x454au : Poe2Build.Is100 ? 0x4549u : 0x467bu;
    static uint VirtualBaseNumberOfProjectiles => Poe2Build.Is101 ? 0x4c31u : Poe2Build.Is100 ? 0x4c2fu : 0x4d4eu;
    static uint ProjectileUsesContactPosition => Poe2Build.Is101 ? 0x10f3u : Poe2Build.Is100 ? 0x10f2u : 0x1132u;
    static uint ProjectileUsesContactDirection => Poe2Build.Is101 ? 0x18dfu : Poe2Build.Is100 ? 0x18deu : 0x192cu;

    // data/poe2/monster-skills.json and bosses.json excerpts (build 26744644).
    const string KitJson = """
    {"monsters": [
     {"id":"Metadata/Monsters/HuhuGrub/HuhuGrubLarvaeRanged1","name":"Flesh Larva","immobile":true,"tags":["melee","monster_barely_moves","monster_summons_adds","ranged"],"skills":[
      {"effect":1195,"id":"MeleeAtAnimationSpeed","active":"melee","castMs":1000,"levels":[[1,21391,26777]],"role":"move"},
      {"effect":5610,"id":"HuhuGrubLarvaeMortar","active":"monster_mortar","castMs":1300,"levels":[[1,25641,30911]],"animation":"SpellProjectile","cooldownMs":2500,"flags":["is_area_damage","base_is_projectile","projectile_uses_contact_position","global_poison_on_hit"],"projectile":{"id":"Metadata/Projectiles/HuhuGrubLarvaeMortar","speed":750,"radius":2,"mortar":1000},"spell":{"be":2.5,"inc":0.0175,"min":0.8,"max":1.2},"role":"move"}]},
     {"id":"Metadata/Monsters/Urchins/SlingUrchin1","name":"Vile Imp","tags":["melee","ranged"],"skills":[
      {"effect":1732,"id":"UrchinSlingProjectile","active":"monster_projectile_weapon","castMs":1000,"levels":[[1,22044,27480]],"animation":"Snipe","stats":{"monster_projectile_variation":1001,"spell_maximum_action_distance_+%":-40},"flags":["base_is_projectile","projectile_uses_contact_position","action_attack_or_cast_time_uses_animation_length","projectile_ballistic_angle_from_reference_event"],"projectile":{"id":"Metadata/Projectiles/SlingUrchinProjectile","speed":2250,"radius":2},"role":"move"},
      {"effect":1204,"id":"MeleeAtAnimationSpeedComboTEMP","active":"melee","castMs":1000,"levels":[[1,21399,26781,26782,26783,26784,26785,26786]],"animation":"MeleeCombo","role":"move"}]}
    ]}
    """;

    const string BossJson = """
    {"bosses": [
     {"id":"Metadata/Monsters/Hags/UrchinHagBoss","row":1,"name":"Beira of the Rotten Pack","areas":[{"area":"G1_2","level":3}],"killFlag":null,"bar":true,"lifeMultiplier":100,"damageMultiplier":100,"skills":[
      {"effect":1198,"id":"MeleeAtAnimationSpeedUnique","active":"melee","castMs":1000,"levels":[[1,21394,26779]]},
      {"effect":6967,"id":"HagBossIceSpear","active":"monster_projectile_spell","castMs":3500,"levels":[[1,27095,32248]],"stats":{"monster_projectile_variation":1112,"monster_penalty_against_minions_damage_+%_final_vs_player_minions":30},"flags":["base_is_projectile","projectile_uses_contact_position","projectile_uses_contact_direction","action_attack_or_cast_time_uses_animation_length"]},
      {"effect":6968,"id":"HagBossIceShard","active":"monster_projectile_spell","castMs":1000,"levels":[[1,27096,32249]],"animation":"Puncture","cooldownMs":6500,"stats":{"monster_projectile_variation":1006,"base_number_of_projectiles":13,"monster_penalty_against_minions_damage_+%_final_vs_player_minions":70},"flags":["base_is_projectile","projectile_uses_contact_position","use_scaled_contact_offset","projectile_uses_contact_direction","distribute_projectiles_over_contact_points","action_attack_or_cast_time_uses_animation_length"]}]}
    ]}
    """;

    static readonly Poe2MonsterSkills Kits = Poe2MonsterSkills.Parse(KitJson);
    static readonly Poe2Bosses Bosses = Poe2Bosses.Parse(BossJson);
    static readonly Poe2Monsters.LevelStats Level3 = new(3, 30, 5, 5, 5, 5, 5);

    static Dictionary<uint, int> AsMap(IReadOnlyList<(uint Key, int Value)>? stats) =>
        (stats ?? []).ToDictionary(s => s.Key, s => s.Value);

    static Poe2Monster Monster(string id, Poe2Monsters.RangedSkill? ranged = null)
    {
        var variety = new Poe2Monsters.Variety(id, 260, MonsterObjectPoe2.BaseComponents, AttackSpeed: 1000, MaximumAttackDistance: 4,
            MovementSpeed: 10, MaxAgroRange: 60, AttackEffect: id.Contains("Urchin") ? 1204 : 1195,
            AttackLevels: [[1, 21391, 26777]], Ranged: ranged);
        return new Poe2Monster(id, 260, 3, new MonsterObjectPoe2(200, 200, 100, MonsterObjectPoe2.BaseComponents), variety, Level3,
            Poe2Monsters.AttackOf(variety, Level3), Poe2Monsters.RangedOf(variety, Level3));
    }

    [Fact]
    public void Stat_keys_are_the_ones_the_clients_projectile_code_passes()
    {
        var keys = Poe2SkillStatKeys.ByName;
        Assert.Equal(MonsterProjectileVariation, keys["monster_projectile_variation"]);
        Assert.Equal(SkillBehaviourVariation, keys["skill_behaviour_variation"]);
        Assert.Equal(BaseIsProjectile, keys["base_is_projectile"]);
        Assert.Equal(ShowNumberOfProjectiles, keys["show_number_of_projectiles"]);
        Assert.Equal(SkillFiresProjectiles, keys["skill_fires_projectiles"]);
        Assert.Equal(BaseNumberOfProjectiles, keys["base_number_of_projectiles"]);
        Assert.Equal(VirtualBaseNumberOfProjectiles, keys["virtual_base_number_of_projectiles"]);
        Assert.Equal(ProjectileUsesContactPosition, keys["projectile_uses_contact_position"]);
        Assert.Equal(ProjectileUsesContactDirection, keys["projectile_uses_contact_direction"]);
    }

    [Fact]
    public void Beiras_shard_record_carries_its_variation_and_thirteen_projectiles()
    {
        var beira = Bosses.Find("Metadata/Monsters/Hags/UrchinHagBoss")!;
        var records = Poe2Bosses.SkillsFor(beira, 3, null);
        var shard = Assert.Single(records, r => r.Id == 0x104);                 // the 0x1c8 skill of the live fight
        var stats = AsMap(shard.RecordStats);
        Assert.Equal(1006, stats[MonsterProjectileVariation]);
        Assert.Equal(13, stats[BaseNumberOfProjectiles]);
        Assert.Equal(1, stats[BaseIsProjectile]);
        Assert.Equal(1, stats[SkillFiresProjectiles]);
        Assert.Equal(13, stats[VirtualBaseNumberOfProjectiles]);              // was 0: the volley fired nothing
        Assert.Equal(1, stats[ProjectileUsesContactPosition]);
        Assert.Equal(1, stats[ProjectileUsesContactDirection]);
        // The spear (one projectile) gets max(1, 0); the melee nothing.
        Assert.Equal(1, AsMap(records.Single(r => r.Id == 0x103).RecordStats)[VirtualBaseNumberOfProjectiles]);
        Assert.Null(records.Single(r => r.Id == 0x102).SkillStats);
    }

    [Fact]
    public void The_larvas_mortar_record_names_its_shell_and_fires_one()
    {
        var m = Monster("Metadata/Monsters/HuhuGrub/HuhuGrubLarvaeRanged1");
        var kit = Poe2MonsterSkills.Build(Kits.Find(m.VarietyId), m)!;
        var mortar = Assert.Single(kit.Records, r => r.Id == 0x103);
        var stats = AsMap(mortar.RecordStats);
        Assert.Equal(1000, stats[SkillBehaviourVariation]);                    // MonsterMortar 1000: HuhuGrubLarvaeMortar
        Assert.Equal(1, stats[SkillFiresProjectiles]);
        Assert.Equal(1, stats[VirtualBaseNumberOfProjectiles]);
        Assert.Null(kit.Records.Single(r => r.Id == 0x102).SkillStats);        // the melee
    }

    [Fact]
    public void A_skill_id_from_the_data_names_the_mortar_row_before_the_projectile_field()
    {
        var stats = AsMap(Poe2SkillRecordStats.For("monster_mortar", null, ["base_is_projectile"], skillId: 1079, mortarVariation: 1000));
        Assert.Equal(1079, stats[SkillBehaviourVariation]);
        // A constant skill_behaviour_variation is the stat set's own and stays.
        stats = AsMap(Poe2SkillRecordStats.For("monster_mortar", new Dictionary<string, int> { ["skill_behaviour_variation"] = 7 }, ["base_is_projectile"], skillId: 1079));
        Assert.Equal(7, stats[SkillBehaviourVariation]);
    }

    [Fact]
    public void The_sling_record_keeps_its_hand_and_adds_its_stat_set()
    {
        var ranged = new Poe2Monsters.RangedSkill(1732, [[1, 22044, 27480]], "Metadata/Projectiles/SlingUrchinProjectile", 2250, 2, -40, ReleaseMs: 896);
        var m = Monster("Metadata/Monsters/Urchins/SlingUrchin1", ranged);
        var kit = Poe2MonsterSkills.Build(Kits.Find(m.VarietyId), m)!;
        var sling = Assert.Single(kit.Records, r => r.Id == 0x102);
        Assert.NotNull(sling.Stats);                                            // the hand's numbers (weapon stats)
        Assert.DoesNotContain(sling.Stats!, s => s.Key == SkillFiresProjectiles); // what the monster's Stats component copies
        var stats = AsMap(sling.RecordStats);
        Assert.Equal(1001, stats[MonsterProjectileVariation]);
        Assert.Equal(1, stats[VirtualBaseNumberOfProjectiles]);
        Assert.Equal(sling.Stats!.Count + sling.SkillStats!.Count, sling.RecordStats!.Count);
    }

    [Fact]
    public void The_record_writes_its_own_stats_after_the_hands_in_one_list()
    {
        var hand = Poe2StartingSkills.WeaponStats(2, 5, 1000, 20);
        IReadOnlyList<(uint, int)> own = [(MonsterProjectileVariation, 1001), (Poe2StartingSkills.MainHandMinimumPhysicalDamage, 99)];
        var split = new GrantedSkillPoe2(0x102, 22044, 27480, hand, SkillStats: own);
        var merged = new GrantedSkillPoe2(0x102, 22044, 27480, [.. hand, (MonsterProjectileVariation, 1001)]);
        var a = new BlobWriter(); ActorSkillsPoe2.WriteRecord(a, split);
        var b = new BlobWriter(); ActorSkillsPoe2.WriteRecord(b, merged);
        Assert.Equal(b.ToArray(), a.ToArray());                                 // a key already in Stats is not repeated
    }

    [Fact]
    public void Virtual_base_number_of_projectiles_follows_the_clients_calculator()
    {
        Assert.Equal(0, Poe2SkillRecordStats.VirtualBaseNumberOfProjectiles(null, ["projectile_uses_contact_position"]));
        Assert.Equal(1, Poe2SkillRecordStats.VirtualBaseNumberOfProjectiles(null, ["base_is_projectile"]));
        Assert.Equal(1, Poe2SkillRecordStats.VirtualBaseNumberOfProjectiles(null, ["show_number_of_projectiles"]));
        Assert.Equal(4, Poe2SkillRecordStats.VirtualBaseNumberOfProjectiles(new Dictionary<string, int> { ["base_number_of_projectiles"] = 4 }, ["base_is_projectile"]));
        // With a per-power-charge count: removed charges (none for a monster) × it + the base, at least 0.
        Assert.Equal(0, Poe2SkillRecordStats.VirtualBaseNumberOfProjectiles(
            new Dictionary<string, int> { ["lightning_strike_base_number_of_projectiles_per_power_charge"] = 1 }, ["base_is_projectile"]));
    }

    [Fact]
    public void Skills_that_fire_no_projectile_and_the_switch_send_nothing()
    {
        Assert.Empty(Poe2SkillRecordStats.For("melee", new Dictionary<string, int> { ["active_skill_base_area_of_effect_radius"] = 12 }, ["is_area_damage"]));
        bool was = Poe2SkillRecordStats.Enabled;
        try
        {
            Poe2SkillRecordStats.Enabled = false;
            Assert.Empty(Poe2SkillRecordStats.For("monster_projectile_spell", new Dictionary<string, int> { ["monster_projectile_variation"] = 1006 }, ["base_is_projectile"]));
        }
        finally { Poe2SkillRecordStats.Enabled = was; }
    }

    [Fact]
    public void Every_generated_projectile_skill_has_its_stats_named()
    {
        // data/ is not in the repository: checked when the generated files are there.
        foreach (var (path, skills) in new (string, Func<IEnumerable<(string Active, IReadOnlyDictionary<string, int>? Stats, string[]? Flags)>>)[]
                 {
                     (Poe2MonsterSkills.DefaultPath, () => Poe2MonsterSkills.Load().All.SelectMany(e => e.Skills).Select(s => (s.Active, s.Stats, s.Flags))),
                     (Poe2Bosses.DefaultPath, () => Poe2Bosses.Load().All.SelectMany(b => b.Skills).Select(s => (s.Active, s.Stats, s.Flags))),
                 })
        {
            if (!File.Exists(path)) continue;
            foreach (var (active, stats, flags) in skills())
            {
                if (!Poe2SkillRecordStats.FiresProjectiles(stats, flags) && !Poe2SkillRecordStats.MortarKinds.Contains(active)) continue;
                foreach (string name in (stats?.Keys ?? []).Concat(flags ?? []))
                    Assert.True(Poe2SkillStatKeys.ByName.ContainsKey(name), $"{path}: {name} has no key (rerun scripts/re/poe2/skill_stat_keys.py)");
            }
        }
    }
}
