using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The passives' increased damage (Game_POE2_PASSIVE_DAMAGE) on every way the player hits: a basic attack, a melee
/// gem, a projectile and a spell, each once and by its own types. Every weapon and spell here deals 100.</summary>
public class PassiveRulesPoe2TestsAttackDamage
{
    const uint GemId = InstanceGemsPoe2.FirstGemSkillId, Weapon1 = 3, Weapon2 = 15;
    const int Life = 1_000_000;
    const ushort Any = 10, AnAttack = 11, Physical = 12, Melee = 13, Projectile = 14, Spell = 15, Area = 16, AttackArea = 17;
    static readonly ushort[] All = [Any, AnAttack, Physical, Melee, Projectile, Spell, Area, AttackArea];
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);

    static readonly Poe2Passives Nodes = new(new (ushort Node, string Stat, int Value)[]
    {
        (Any, "damage_+%", 10), (AnAttack, "attack_damage_+%", 20), (Physical, "physical_damage_+%", 7), (Melee, "melee_damage_+%", 5),
        (Projectile, "projectile_damage_+%", 11), (Spell, "spell_damage_+%", 30), (Area, "area_damage_+%", 3), (AttackArea, "attack_area_damage_+%", 1),
    }.ToDictionary(n => n.Node, n => new Poe2Passives.Node(n.Node, n.Stat, n.Stat, [(n.Stat, (uint)(0x7000 + n.Node), n.Value)])));

    static Poe2Items.ItemType Club(int damage = 100) => new("Metadata/Items/Weapons/OneHandWeapons/OneHandMaces/FourOneHandMace1", 2040, "Club", 0x5001,
        2, 3, 1, 1, ["Base", "Weapon"], ItemClass: 12, Weapon: new(damage, damage, 690, 13, 500), StartingClasses: [6], Attack: new(400, 400),
        Wieldable: 5, ClassName: "One Hand Mace");
    static readonly Poe2Items.ItemType Bow = new("Metadata/Items/Weapons/TwoHandWeapons/Bows/FourBow1", 2191, "Bow", 0x5002,
        2, 4, 1, 2, ["Base", "Weapon"], ItemClass: 13, Stance: 4, Weapon: new(100, 100, 833, 120, 500), Wieldable: 6, ClassName: "Bow");
    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Wand", 0x5003,
        1, 3, 1, 3, ["Base"], ItemClass: 8, Wieldable: 2, StartingClasses: [1],
        Grants: new(177, "WeaponGrantedChaosboltPlayer", "Chaos Bolt", 750, [[1, 6193, 7957, 100, 100]]));

    static Poe2Gems.Gem Attack(string[] types, Poe2Gems.HitFlags flags = 0, int radius = 0, params Poe2Gems.StatSet[] sets) =>
        new("Metadata/Items/Gems/Test", 700, "Test", 700, 700, 700, 1, Poe2Gems.SkillKind, 1, 0, 0, 0,
            new Poe2Gems.Effect(700, "TestAttack", 700, "test", "Test", Types: types, Sets: sets.Length > 0 ? sets : null),
            [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [new(0, radius, Projectiles: 1, Flags: flags)]))], SkillTypes: types);
    static readonly Poe2Gems.Gem Strike = Attack(["Attack", "Melee", "MeleeSingleTarget"]), Slam = Attack(["Attack", "Melee", "Slam", "Area"], radius: 20);
    static Poe2Gems.Gem Arrow(params Poe2Gems.StatSet[] sets) => Attack(["Attack", "Projectile", "RangedAttack"], Poe2Gems.HitFlags.Projectile, sets: sets);
    static readonly Poe2Gems.Gem Bolt = SpellsPoe2Tests.SpellGem("FrostboltPlayer", ["Spell", "Projectile", "ProjectilesFromUser", "Cold"], 800,
        [new("FrostboltPlayer", ["base_is_projectile"], [], new() { ["spell_minimum_base_cold_damage"] = 100, ["spell_maximum_base_cold_damage"] = 100 })], mana: 0);

    sealed class Fight
    {
        public readonly InstanceSessionPoe2 Session;
        double _now;

        public Fight(Poe2Items.ItemType weapon, Poe2Gems.Gem? gem, IEnumerable<int> passives, bool on = true, Poe2Items.ItemType? second = null,
            int x = 203, bool rules = false)
        {
            var table = gem is null ? null : new Poe2Gems([gem], []);
            int[] gems = gem is null ? [] : [Poe2Gems.Encode(gem.Row, 1, 0)];
            var starting = Poe2StartingSkills.For(Warrior, weapon);
            var level = new Poe2Monsters.LevelStats(2, 1, 1, 10, 0, 0, Armour: 300);
            var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, [.. MonsterObjectPoe2.BaseComponents]);
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: Warrior.Index,
                    Stats: Poe2StartingSkills.MainHandStats(Warrior, weapon),
                    Skills: table is null ? starting : [.. starting, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(starting))]),
                monsters: [new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(x, 200, Life, MonsterObjectPoe2.BaseComponents), variety, level)],
                random: new Random(1), gems: gems, gemTable: table, passives: passives, passiveNodes: Nodes,
                itemTypes: new[] { weapon, second ?? Bow }.DistinctBy(t => t.Id).ToDictionary(t => t.Id), weapon: weapon,
                items: second is null ? null : [new(Weapon1, 0, 0, weapon.Hash, 1), new(Weapon2, 0, 0, second.Hash, 1)]) { CombatRules = rules };
            Session.SetUpPassiveRules(null, true, damage: on);
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        }

        /// <summary>One use on the monster, or at the ground where it stands, and the damage it does.</summary>
        public int Use(uint skill, bool ground = false, double seconds = 3)
        {
            int before = Session.MonsterLife(0);
            var at = Session.MonsterCell(0, _now);
            Session.Handle(Convert.FromHexString("01A500" + skill.ToString("X8") + (ground
                ? "0400FF00" + (at.X - 200).ToString("X8") + (at.Y - 200).ToString("X8")
                : "0400FF08" + Session.MonsterId(0).ToString("X8") + at.X.ToString("X8") + at.Y.ToString("X8"))), _now);
            Session.Handle(InstanceCombatPoe2Tests.Release, _now);
            Run(seconds);
            return before - Session.MonsterLife(0);
        }

        public void Run(double seconds)
        {
            for (double end = _now + seconds; _now < end - 1e-9;) { _now = Math.Round(_now + 0.02, 2); Session.Tick(_now); }
        }

        public void Swap(byte set) => Session.Handle([0x00, 0xfe, 0x00, set], _now);
    }

    public enum Way { Swing, SwingAtGround, BowShot, WandBolt, WandBoltAtGround, StrikeGem, SlamGem, ArrowGem, SpellGem }

    static int Damage(Way way, IEnumerable<ushort> nodes, bool on = true, bool rules = false, int club = 100)
    {
        var (weapon, gem, skill) = way switch
        {
            Way.Swing or Way.SwingAtGround => (Club(club), null, Poe2StartingSkills.PunchId),
            Way.BowShot => (Bow, null, Poe2StartingSkills.PunchId),
            Way.WandBolt or Way.WandBoltAtGround => (Wand, (Poe2Gems.Gem?)null, Poe2StartingSkills.WeaponGrantedSkillId),
            Way.StrikeGem => (Club(club), Strike, GemId),
            Way.SlamGem => (Club(club), Slam, GemId),
            Way.ArrowGem => (Bow, Arrow(), GemId),
            _ => (Club(), Bolt, GemId),
        };
        return new Fight(weapon, gem, nodes.Select(n => (int)n), on, rules: rules).Use(skill, way is Way.SwingAtGround or Way.WandBoltAtGround);
    }

    [Theory]
    [InlineData(Way.Swing, 42, new[] { Projectile, Spell, Area, AttackArea })]             // 10 + 20 + 7 + 5
    [InlineData(Way.SwingAtGround, 42, new[] { Projectile, Spell, Area, AttackArea })]
    [InlineData(Way.StrikeGem, 42, new[] { Projectile, Spell, Area, AttackArea })]
    [InlineData(Way.SlamGem, 46, new[] { Projectile, Spell })]                             // and 3 + 1
    [InlineData(Way.BowShot, 48, new[] { Melee, Spell, Area, AttackArea })]                // 10 + 20 + 7 + 11
    [InlineData(Way.ArrowGem, 48, new[] { Melee, Spell, Area, AttackArea })]
    [InlineData(Way.WandBolt, 51, new[] { AnAttack, Physical, Melee, Area, AttackArea })]  // 10 + 30 + 11
    [InlineData(Way.WandBoltAtGround, 51, new[] { AnAttack, Physical, Melee, Area, AttackArea })]
    [InlineData(Way.SpellGem, 51, new[] { AnAttack, Physical, Melee, Area, AttackArea })]
    public void A_hit_takes_the_increases_of_its_own_types_once(Way way, int increase, ushort[] others)
    {
        Assert.Equal(100, Damage(way, []));
        Assert.Equal(100 + increase, Damage(way, All));
        Assert.Equal(100 + increase, Damage(way, All.Except(others)));
        Assert.Equal(100, Damage(way, others));
        Assert.Equal(100, Damage(way, All, on: false));
    }

    // Before the monster's armour, as a weapon that deals that much more.
    [Theory]
    [InlineData(Way.Swing, 142)]
    [InlineData(Way.StrikeGem, 142)]
    [InlineData(Way.SlamGem, 146)]
    public void Under_the_combat_rules_the_increase_comes_before_the_armour(Way way, int club)
    {
        int stronger = Damage(way, [], rules: true, club: club);
        Assert.InRange(stronger, 1, club - 1);
        Assert.Equal(stronger, Damage(way, All, rules: true));
    }

    [Fact]
    public void What_follows_an_arrow_takes_it_too()
    {
        var burst = Arrow(new("TestAttack", ["base_is_projectile"], new Dictionary<string, int>()),
            new("DetonatingArrowExplosionPlayer", ["is_area_damage"], new Dictionary<string, int> { ["active_skill_base_area_of_effect_radius"] = 10 }));
        Assert.Equal(200, new Fight(Bow, burst, []).Use(GemId));
        Assert.Equal(296, new Fight(Bow, burst, All.Select(n => (int)n)).Use(GemId));

        var cloud = Arrow(new("TestAttack", ["base_is_projectile"], new Dictionary<string, int>()),
            new("TestCloudPlayer", ["display_skill_poisons_without_hit", "poison_duration_is_skill_duration"],
                new Dictionary<string, int> { ["active_skill_base_area_of_effect_radius"] = 10, ["base_skill_effect_duration"] = 4000 }));
        Assert.Equal(1.48, Poison(All) / Poison([]), 6);

        double Poison(ushort[] nodes)
        {
            var fight = new Fight(Bow, cloud, nodes.Select(n => (int)n));
            fight.Use(GemId, seconds: 1);
            return fight.Session.MonsterSpellDot(0);
        }
    }

    [Fact]
    public void Each_weapon_set_has_its_own_increases()
    {
        // 10 on both sets, 20 on the first, 11 on the second.
        int[] passives = [Any, AnAttack, Projectile, Poe2Passives.EncodeWeaponSet(AnAttack, 1), Poe2Passives.EncodeWeaponSet(Projectile, 2)];
        var fight = new Fight(Club(), null, passives, second: Bow);
        Assert.Equal(130, fight.Use(Poe2StartingSkills.PunchId));
        fight.Swap(1);
        Assert.Equal(121, fight.Use(Poe2StartingSkills.PunchId));
        fight.Swap(0);
        Assert.Equal(130, fight.Use(Poe2StartingSkills.PunchId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void An_arrow_in_the_air_keeps_the_increase_it_left_with(bool gem)
    {
        int[] passives = [Any, AnAttack, Poe2Passives.EncodeWeaponSet(AnAttack, 1)];
        uint skill = gem ? GemId : Poe2StartingSkills.PunchId;
        Fight Shot() => new(Bow, gem ? Arrow() : null, passives, second: Club(), x: 250);
        var plain = Shot();
        int ticks = 1;
        for (plain.Use(skill, seconds: 0.02); plain.Session.MonsterLife(0) == Life; ticks++) plain.Run(0.02);

        // Fifty cells take it 0.14 s: it left a while before the swap.
        var fight = Shot();
        Assert.Equal(0, fight.Use(skill, seconds: (ticks - 3) * 0.02));
        fight.Swap(1);
        fight.Run(3);
        Assert.Equal(Life - 130, fight.Session.MonsterLife(0));
    }
}
