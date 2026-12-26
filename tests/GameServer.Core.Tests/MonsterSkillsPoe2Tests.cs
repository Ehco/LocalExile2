using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Regular monsters with their whole skill set and AI hints (PORTING-POE2.md, wave 96): data/poe2/monster-skills.json
/// entries (excerpts of scripts/re/poe2/monster_skills.py's output), the kits built from them, and the session's AI.</summary>
public partial class MonsterSkillsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    const uint First = 0x1001;
    const string LarvaId = "Metadata/Monsters/HuhuGrub/HuhuGrubLarvaeRanged1", ZombieId = "Metadata/Monsters/FungusZombie/FungusZombieMedium",
        WitchId = "Metadata/Monsters/CrazedCannibalPicts/PictFemaleStaff", ImpId = "Metadata/Monsters/Urchins/SlingUrchin1",
        SummonerId = "Metadata/Monsters/SkeletonGolemancer/SkeletonGolemancer", ChildId = "Metadata/Monsters/Skeletons/Basic/GraveSkeletonUnarmedStance2";

    // The generator's entries (build 26744644), trimmed to the fields the server reads.
    const string Json = """
    {"monsters": [
     {"id":"Metadata/Monsters/HuhuGrub/HuhuGrubLarvaeRanged1","name":"Flesh Larva","immobile":true,"mobileState":{"state":"multistage","value":2},"tags":["melee","monster_barely_moves","monster_summons_adds","ranged"],"skills":[
      {"effect":1195,"id":"MeleeAtAnimationSpeed","active":"melee","castMs":1000,"levels":[[1,21391,26777]],"role":"move"},
      {"effect":5610,"id":"HuhuGrubLarvaeMortar","active":"monster_mortar","castMs":1300,"levels":[[1,25641,30911]],"animation":"SpellProjectile","cooldownMs":2500,"projectile":{"id":"Metadata/Projectiles/HuhuGrubLarvaeMortar","speed":750,"radius":2,"mortar":1000},"spell":{"be":2.5,"inc":0.0175,"min":0.8,"max":1.2},"role":"move"},
      {"effect":7000,"id":"HuhuGrubRangedStanceChange","active":"empty_action_spell","castMs":470,"levels":[[1,27128,32281]],"animation":"SpellAreaOfEffect","role":"move"}]},
     {"id":"Metadata/Monsters/FungusZombie/FungusZombieMedium","name":"Fungal Zombie","tags":["melee","monster_has_on_death_mechanic"],"skills":[
      {"effect":6952,"id":"FungusZombieCausticOnDeathMedium","active":"monster_cast_ground_effect","castMs":1000,"levels":[[1,27080,32234]],"stats":{"base_skill_effect_duration":4000,"active_skill_area_of_effect_radius_+%_final":-50},"role":"death"},
      {"effect":6954,"id":"FungusZombieExplodeOnDeathMedium","active":"geometry_spell","castMs":1000,"levels":[[1,27082,32236]],"stats":{"active_skill_area_of_effect_radius_+%_final":-40},"spell":{"be":5.5,"inc":0.013,"min":0.8,"max":1.2},"role":"death"},
      {"effect":1195,"id":"MeleeAtAnimationSpeed","active":"melee","castMs":1000,"levels":[[1,21391,26777]],"role":"move"}]},
     {"id":"Metadata/Monsters/CrazedCannibalPicts/PictFemaleStaff","name":"Cultist Witch","tags":["caster","monster_barely_moves","ranged"],"skills":[
      {"effect":7659,"id":"MPSAzmeriPictStaffProj","active":"monster_projectile_spell","castMs":1000,"levels":[[1,28315,33904]],"animation":"SpellProjectile","stats":{"monster_projectile_variation":231,"spell_maximum_action_distance_+%":-40},"projectile":{"id":"Metadata/Projectiles/AzmeriPictFemaleStaffProj","speed":650,"radius":2},"spell":{"be":4.0,"inc":0.0175,"min":0.8,"max":1.2},"role":"move"},
      {"effect":7661,"id":"AzmeriPictStaffTeleport","active":"teleport_no_los","castMs":1000,"levels":[[1,28317,33906]],"animation":"Teleport","cooldownMs":6000,"stats":{"teleport_additional_distance_between_self_and_target":10},"role":"move"}]},
     {"id":"Metadata/Monsters/Urchins/SlingUrchin1","name":"Vile Imp","tags":["melee","ranged"],"skills":[
      {"effect":1732,"id":"UrchinSlingProjectile","active":"monster_projectile_weapon","castMs":1000,"levels":[[1,22044,27480]],"animation":"Snipe","stats":{"monster_projectile_variation":1001,"spell_maximum_action_distance_+%":-40},"projectile":{"id":"Metadata/Projectiles/SlingUrchinProjectile","speed":2250,"radius":2},"role":"move"},
      {"effect":1204,"id":"MeleeAtAnimationSpeedComboTEMP","active":"melee","castMs":1000,"levels":[[1,21399,26781,26782,26783,26784,26785,26786]],"animation":"MeleeCombo","role":"move"}]},
     {"id":"Metadata/Monsters/SkeletonGolemancer/SkeletonGolemancer","name":"Dread Servant","tags":["caster","monster_barely_moves","monster_summons_adds","raises_dead"],"skills":[
      {"effect":1851,"id":"SSMBoneGolemancerSkeletons","active":"summon_specific_monsters_on_target","castMs":1000,"levels":[[1,23000,27796]],"animation":"SpellAreaOfEffectChaos","cooldownMs":4500,"summon":{"variety":"Metadata/Monsters/Skeletons/Basic/GraveSkeletonUnarmedStance2","count":3},"role":"move"}]},
     {"id":"Metadata/Monsters/Hags/UrchinHag1","name":"Vile Hag","tags":["caster","melee","monster_barely_moves","monster_summons_adds","raises_dead"],"skills":[
      {"effect":1195,"id":"MeleeAtAnimationSpeed","active":"melee","castMs":1000,"levels":[[1,21391,26777]],"role":"move"},
      {"effect":1689,"id":"ReviveUrchin","active":"necromancer_revive_skeleton","castMs":1100,"levels":[[1,21997,27436]],"animation":"Revive","role":"move"},
      {"effect":6936,"id":"UrchinCollectorDelayedBlast","active":"delayed_blast","castMs":2500,"levels":[[1,27064,32218]],"animation":"SpellAreaOfEffect","cooldownMs":5000,"stats":{"ignite_chance_+%":200},"flags":["is_area_damage"],"spell":{"be":10.0,"inc":0.0175,"min":0.8,"max":1.2},"released":{"misc":"HagDelayedBlast","ao":"Metadata/Effects/Spells/monsters_effects/Act1_FOUR/UrchingCollector/UrchinCollector_Blast_02.ao","contactMs":1470,"lengthMs":2670,"artRadius":300},"role":"move"},
      {"effect":6965,"id":"HagRaiseDeadAoE","active":"execute_corpse_geal","castMs":1670,"levels":[[1,27093,32246]],"animation":"SpellBuff","cooldownMs":5000,"stats":{"spell_maximum_action_distance_+%":-60},"role":"move"}]}
    ]}
    """;

    static readonly Poe2MonsterSkills Table = Poe2MonsterSkills.Parse(Json);
    static readonly Poe2Monsters.LevelStats Level10 = new(10, 100, 10, 10, 10, 10, 10);

    static Poe2Monster Monster(string id, int x, int y = 200, int maxAttack = 4, int speed = 10, Poe2Monsters.RangedSkill? ranged = null,
        int attackEffect = 1195, int[][]? attackLevels = null, bool dormant = false)
    {
        var variety = new Poe2Monsters.Variety(id, 260, MonsterObjectPoe2.BaseComponents, AttackSpeed: 1000, MaximumAttackDistance: maxAttack,
            MovementSpeed: speed, MaxAgroRange: 60, AttackEffect: attackEffect, AttackLevels: attackLevels ?? [[1, 21391, 26777]], Ranged: ranged);
        var attack = Poe2Monsters.AttackOf(variety, Level10);
        var shot = Poe2Monsters.RangedOf(variety, Level10);
        var m = new Poe2Monster(id, 260, 10, new MonsterObjectPoe2(x, y, 100, MonsterObjectPoe2.BaseComponents), variety, Level10, attack, shot)
        {
            Dormant = dormant,
        };
        return m with { Kit = Poe2MonsterSkills.Build(Table.Find(id), m) };
    }

    static InstanceSessionPoe2 InWorld(bool kits, params Poe2Monster[] monsters)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5000, Skills: WarriorSkills),
            monsters: monsters, random: new Random(1)) { MonsterSkillsEnabled = kits };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    // Everything the session sends from 0 to `until`, tick by tick.
    static List<(double At, byte[] Message)> Run(InstanceSessionPoe2 session, double until, double from = 0)
    {
        var sent = new List<(double, byte[])>();
        for (double t = from; t <= until + 1e-9; t += 0.05) sent.AddRange(session.Tick(t).Select(m => (t, m)));
        return sent;
    }

    static bool IsWalk(byte[] m, uint id) =>
        m.Length >= 6 && m.AsSpan(0, 6).SequenceEqual(InstanceMovementPoe2.DirectionMoveEcho(id, 0, 0, 0, 0).AsSpan(0, 6));

    static bool IsAction(byte[] m, uint id, uint skill)
    {
        // 0x1c8: the object id after the opcode, then the variable-length positions; the skill id (u32), the action's own
        // sequence (u16) and a 0 byte end it.
        var probe = InstanceSkillsPoe2.ActionStarted(id, 0, 0, 0, 0, skill, 0);
        byte[] skillId = [(byte)(skill >> 24), (byte)(skill >> 16), (byte)(skill >> 8), (byte)skill];
        return m.AsSpan(0, 6).SequenceEqual(probe.AsSpan(0, 6)) && m.Length >= 17 && m.AsSpan(m.Length - 7, 4).SequenceEqual(skillId);
    }

    [Fact]
    public void A_long_reach_does_not_leave_a_dashing_monster_outside_its_own_impact()
    {
        var body = Monster(ZombieId, 230, maxAttack: 21);
        var move = new MonsterMove("Charge", 0x102, MonsterMoveKind.Dash, 0, 1, 0.6, 10, 40, 8, (20, 20), false)
            { Basic = true };
        var kit = new MonsterKit(ZombieId, false, null, false, false, 0, [move], [], [], null, null);
        var s = InWorld(true, body with { Kit = kit });
        Run(s, 0.95);
        Assert.InRange(s.MonsterCell(0, 0.95).X, 201, 208);
        Assert.True(s.PlayerLife < 5000);
    }

    [Theory]
    [InlineData(2, true)]
    [InlineData(12, true)]
    [InlineData(4, false)]
    public void Area_origin_decides_whether_a_monster_must_approach_before_casting(int origin, bool mustApproach)
    {
        var body = Monster(ZombieId, 230);
        var geometry = new GeometrySkill("Burst", new(1, 1, origin, 13, 13, 0, 7, 0, 0, false, false, false), 1, 0);
        var move = new MonsterMove("Burst", 0x102, MonsterMoveKind.Area, 0, 1, 0.6, 0, 30, 7, (20, 20), true)
            { Basic = true, Geometry = geometry, ActorScale = 1 };
        var kit = new MonsterKit(ZombieId, false, null, false, false, 0, [move], [], [], null, null);
        var s = InWorld(true, body with { Kit = kit });
        Run(s, 6);
        Assert.Equal(mustApproach, s.MonsterCell(0, 6).X < 230);
        Assert.True(s.PlayerLife < 5000);
    }

    [Fact]
    public void The_larva_kit_is_immobile_with_its_mortar_and_the_records_number_every_skill()
    {
        var kit = Monster(LarvaId, 225).Kit!;

        Assert.True(kit.Immobile);
        Assert.Equal(new Poe2MonsterSkills.MobileStateData("multistage", 2), kit.MobileState);
        Assert.Equal([0x102u, 0x103u, 0x104u], kit.Records.Select(r => r.Id));
        Assert.Equal(0x102u, kit.MeleeSkillId);
        var mortar = Assert.Single(kit.Moves, m => m.Kind == MonsterMoveKind.Mortar);
        Assert.Equal((0x103u, 2.5, 1.3), (mortar.SkillId, mortar.CooldownSeconds, mortar.ActionSeconds));
        Assert.DoesNotContain(kit.Moves, m => m.Effect == "HuhuGrubRangedStanceChange");   // a stance change is not a move
        Assert.True(Assert.Single(kit.Moves, m => m.Kind == MonsterMoveKind.Melee).Generic);
        Assert.False(kit.KeepsDistance && !kit.BarelyMoves);
    }

    [Fact]
    public void A_monster_spell_hits_for_poe2db_numbers()
    {
        // poe2db, Flesh Larva (HuhuGrubLarvaeRanged1, level 55): HuhuGrubLarvaeMortar deals 126.9 to 190.4.
        Assert.Equal((127, 190), Poe2MonsterSkills.SpellHit(new(2.5, 0.0175, 0.8, 1.2), 0, 55, scale: 1));
        // The playability scale and the rarity's share apply on top.
        Assert.Equal((63, 95), Poe2MonsterSkills.SpellHit(new(2.5, 0.0175, 0.8, 1.2), 0, 55, scale: 0.5));
    }

    [Fact]
    public void The_imp_keeps_its_sling_as_the_first_record_and_its_melee_moves_with_its_place()
    {
        var sling = new Poe2Monsters.RangedSkill(1732, [[1, 22044, 27480]], "Metadata/Projectiles/SlingUrchinProjectile", 2250, 2, -40);
        var kit = Monster(ImpId, 230, ranged: sling, attackEffect: 1204, attackLevels: [[1, 21399, 26781, 26782, 26783, 26784, 26785, 26786]]).Kit!;

        Assert.Equal((0x103u, 0x102u), (kit.MeleeSkillId, kit.RangedSkillId));
        Assert.Equal(5, kit.Records.Single(r => r.Id == 0x103).AdditionalStatSetRows!.Count);
        Assert.NotNull(kit.Records.Single(r => r.Id == 0x102).Stats);    // the projectile carries its numbers as before
        var throwMove = Assert.Single(kit.Moves, m => m.Kind == MonsterMoveKind.Projectile);
        Assert.Equal(30, throwMove.MaxCells);                              // 50 × (1 − 40 %), as wave 45
        Assert.True(throwMove.Basic);
    }

    [Fact]
    public void An_immobile_larva_never_walks_and_mortars_the_player_from_its_burrow()
    {
        var session = InWorld(true, Monster(LarvaId, 225));

        var sent = Run(session, 8);

        Assert.DoesNotContain(sent, s => IsWalk(s.Message, First));
        var mortars = sent.Where(s => IsAction(s.Message, First, 0x103)).ToList();
        Assert.InRange(mortars.Count, 2, 4);                                // 2.5 s cooldown over 8 s
        for (int k = 1; k < mortars.Count; k++) Assert.True(mortars[k].At - mortars[k - 1].At >= 2.5 - 1e-9);
        Assert.True(session.PlayerLife < 5000);                             // the shells landed on a player standing still
        Assert.Equal((225, 200), session.MonsterCell(0, 8));
    }

    [Fact]
    public void Without_the_switch_the_same_larva_chases_as_before()
    {
        var session = InWorld(false, Monster(LarvaId, 225));

        var sent = Run(session, 2);

        Assert.Contains(sent, s => IsWalk(s.Message, First));
        Assert.DoesNotContain(sent, s => IsAction(s.Message, First, 0x103));
    }

    [Fact]
    public void A_fungal_zombie_explodes_round_its_corpse()
    {
        var session = InWorld(true, Monster(ZombieId, 202));
        var kit = session.KitMoves(0);
        Assert.Single(kit);                                                // its melee only; the two death skills are not moves

        session.DamageMonsterQuietly(0, 1000, 0.1).ToList();
        int before = session.PlayerLife;
        var sent = Run(session, 1, from: 0.15);

        Assert.True(session.PlayerLife < before);
        var hit = InstanceSkillsPoe2.ActionHit(First, InstanceSessionPoe2.DefaultPlayerId, InstanceSessionPoe2.MonsterShotHitFlags, 0, sequence: null);
        Assert.Contains(sent, s => s.Message.AsSpan(0, 6).SequenceEqual(hit.AsSpan(0, 6)));
        int after = session.PlayerLife;
        Run(session, 3, from: 1.05);
        Assert.Equal(after, session.PlayerLife);                           // once
    }

    [Fact]
    public void The_cultist_witch_teleports_away_from_a_player_who_comes_near()
    {
        var session = InWorld(true, Monster(WitchId, 208, speed: 9));

        var sent = Run(session, 8);

        var teleport = InstanceMovementPoe2.Teleport(First, 0, 0);
        var blink = sent.FirstOrDefault(s => s.Message.AsSpan(0, 6).SequenceEqual(teleport.AsSpan(0, 6)));
        Assert.NotNull(blink.Message);
        Assert.True(Distance(session.MonsterCell(0, blink.At), (200, 200)) >= 25);
        Assert.Contains(sent, s => IsAction(s.Message, First, 0x102));       // and casts its bolt
    }

    [Fact]
    public void A_summoner_wakes_its_children_kept_back()
    {
        var summoner = Monster(SummonerId, 220);
        var child = Monster(ChildId, 220, dormant: true);
        var session = InWorld(true, summoner, child);
        Assert.True(session.IsDormant(1));

        var sent = Run(session, 6);

        Assert.Contains(sent, s => IsAction(s.Message, First, 0x102));
        Assert.False(session.IsDormant(1));
        Assert.Contains(sent, s => s.Message[0] == 0x02 && s.Message[1] == 0xf7);    // the child created
    }

    [Fact]
    public void A_ranged_monster_steps_back_from_a_player_in_its_face()
    {
        // The witch without its bolt or teleport: a ranged caster that does not barely move, with a shot on cooldown.
        var entry = Table.Find(WitchId)! with { Tags = ["caster", "ranged"] };
        var bolt = entry.Skills[0] with { CooldownMs = 60_000 };
        var only = entry with { Skills = [bolt] };
        var m = Monster(WitchId, 208, speed: 20);              // out of its melee reach (4 + 2), inside 35 % of its range
        m = m with { Kit = Poe2MonsterSkills.Build(only, m) };
        var session = InWorld(true, m);

        Run(session, 3);

        Assert.True(Distance(session.MonsterCell(0, 3), (200, 200)) > 12);
    }

    [Fact]
    public void Every_generated_entry_builds_a_kit()
    {
        if (!File.Exists(Poe2MonsterSkills.DefaultPath)) return;            // data/ is not in the repository
        var table = Poe2MonsterSkills.Load();
        Assert.True(table.Count > 100);
        Assert.True(table.Find(LarvaId)!.Immobile);
        foreach (var id in new[] { LarvaId, ZombieId, WitchId, ImpId, SummonerId })
            Assert.NotNull(Poe2MonsterSkills.Build(table.Find(id), Monster(id, 220)));
    }

    const string HagId = "Metadata/Monsters/Hags/UrchinHag1";

    [Fact]
    public void The_hags_delayed_blast_lands_at_its_effects_contact_not_at_the_casts()
    {
        var blast = Assert.Single(Monster(HagId, 220).Kit!.Moves, m => m.Effect == "UrchinCollectorDelayedBlast");
        Assert.Equal(0x104u, blast.SkillId);                                // the 0x1c8 skill the live log shows
        Assert.Equal(MonsterMoveKind.Area, blast.Kind);
        Assert.Equal(("HagDelayedBlast", 1470, 2670), (blast.Released!.Misc, blast.Released.ContactMs, blast.Released.LengthMs));
        Assert.Equal(1.47, blast.LandsAfterSeconds, 6);
        Assert.Equal(300 / InstanceSessionPoe2.UnitsPerCell, blast.RadiusCells, 6);   // the art's radius, 27.6 cells

        var session = InWorld(true, Monster(HagId, 220));
        var sent = Run(session, 9);

        var cast = sent.First(s => IsAction(s.Message, First, 0x104));
        // The blast's effect object (0x2f7) at the release, its hit (0x1cd from the hag) 1.47 s after it, the object
        // removed (0x2fa) when its 2.67 s clip ends.
        var created = sent.First(s => s.At >= cast.At && s.Message[0] == 0x02 && s.Message[1] == 0xf7);
        var hit = InstanceSkillsPoe2.ActionHit(First, InstanceSessionPoe2.DefaultPlayerId, InstanceSessionPoe2.MonsterShotHitFlags, 0, sequence: null);
        var landed = sent.First(s => s.At > cast.At && s.Message.AsSpan(0, 6).SequenceEqual(hit.AsSpan(0, 6)));
        Assert.InRange(landed.At - created.At, 1.47 - 0.05 - 1e-9, 1.47 + 0.05 + 1e-9);   // both on 50 ms ticks
        Assert.True(landed.At - cast.At >= 1.47);
        Assert.DoesNotContain(sent, s => s.At > cast.At && s.At < created.At + 1.4 && s.Message.AsSpan(0, 6).SequenceEqual(hit.AsSpan(0, 6)));
        var removed = InstanceProtocolPoe2.RemoveObject(0);
        Assert.Contains(sent, s => s.At >= created.At + 2.67 - 0.05 - 1e-9 && s.At <= created.At + 2.67 + 0.05 + 1e-9
            && s.Message.AsSpan(0, 2).SequenceEqual(removed.AsSpan(0, 2)));
    }

    [Fact]
    public void The_generated_hag_carries_its_released_effect()
    {
        if (!File.Exists(Poe2MonsterSkills.DefaultPath)) return;            // data/ is not in the repository
        var blast = Poe2MonsterSkills.Load().Find(HagId)!.Skills.Single(s => s.Id == "UrchinCollectorDelayedBlast");
        Assert.Equal(new Poe2MonsterSkills.ReleasedData("HagDelayedBlast",
            "Metadata/Effects/Spells/monsters_effects/Act1_FOUR/UrchingCollector/UrchinCollector_Blast_02.ao", 1470, 2670, 300), blast.Released);
    }

    // The action sequence a 0x1c8 carries (its last three bytes: u16 sequence, u8 0).
    static ushort SequenceOf(byte[] action) => (ushort)(action[^3] << 8 | action[^2]);

    // Whether m is the 0x1cd from `attacker` on the player whose header, flags, kind, sequence and detach index are the
    // given ones (the angle and the build-up bytes after them differ per hit).
    static bool IsProjectileHit(byte[] m, uint attacker, ushort? sequence, byte index)
    {
        var probe = InstanceSkillsPoe2.ActionHit(attacker, InstanceSessionPoe2.DefaultPlayerId, InstanceSessionPoe2.MonsterShotHitFlags, 0,
            sequence, index);
        int head = probe.Length - 7;    // up to the target (compact), before u16 0, the angle and the four build-up bytes
        return m.Length == probe.Length && m.AsSpan(0, head).SequenceEqual(probe.AsSpan(0, head));
    }

    [Fact]
    public void The_larva_mortar_flies_at_its_shells_speed()
    {
        var mortar = Assert.Single(Monster(LarvaId, 225).Kit!.Moves, m => m.Kind == MonsterMoveKind.Mortar);
        // MonsterMortar 1000 (the skill's skill_behaviour_variation) → Projectiles HuhuGrubLarvaeMortar, 750 units/s.
        Assert.Equal("Metadata/Projectiles/HuhuGrubLarvaeMortar", mortar.Shot!.Id);
        Assert.Equal(750 / InstanceSessionPoe2.UnitsPerCell, mortar.Shot.CellsPerSecond, 6);
    }

    [Fact]
    public void A_larva_shell_lands_naming_its_mortars_detached_clone()
    {
        var session = InWorld(true, Monster(LarvaId, 225));

        var sent = Run(session, 6);

        var cast = sent.First(s => IsAction(s.Message, First, 0x103));
        ushort sequence = SequenceOf(cast.Message);
        Assert.NotEqual(InstanceSessionPoe2.NoActionSequence, sequence);
        // The landing's 0x1cd: kind 0x31, the mortar's own sequence, the first detached clone (index 2), which owns the
        // client's shell.
        Assert.Contains(sent, s => s.At > cast.At && IsProjectileHit(s.Message, First, sequence, InstanceSkillsPoe2.FirstDetachedClone));
        Assert.DoesNotContain(sent, s => IsProjectileHit(s.Message, First, null, 0));
    }

    [Fact]
    public void Without_the_binding_a_shell_lands_as_a_plain_hit()
    {
        var session = InWorld(true, Monster(LarvaId, 225));
        session.ProjectileHitAction = false;

        var sent = Run(session, 6);

        Assert.Contains(sent, s => IsProjectileHit(s.Message, First, null, 0));
    }

    [Fact]
    public void An_imps_sling_stone_names_the_throw_that_fired_it()
    {
        var sling = new Poe2Monsters.RangedSkill(1732, [[1, 22044, 27480]], "Metadata/Projectiles/SlingUrchinProjectile", 2250, 2, -40);
        var session = InWorld(true, Monster(ImpId, 220, ranged: sling, attackEffect: 1204, attackLevels: [[1, 21399, 26781, 26782, 26783, 26784, 26785, 26786]]));

        var sent = Run(session, 4);

        var throws = sent.Where(s => IsAction(s.Message, First, 0x102)).ToList();
        Assert.NotEmpty(throws);
        var hits = sent.Where(s => s.Message.Length > 2 && s.Message[0] == 0x01 && s.Message[1] == 0xcd).ToList();
        Assert.NotEmpty(hits);
        Assert.All(hits, h => Assert.Contains(throws, t => t.At < h.At
            && IsProjectileHit(h.Message, First, SequenceOf(t.Message), InstanceSkillsPoe2.FirstDetachedClone)));
    }

    static double Distance((int X, int Y) a, (int X, int Y) b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
}
