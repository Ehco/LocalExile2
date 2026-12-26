using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    static InstanceSessionPoe2 Strike(int fire, Dictionary<string, int> stats, bool rules = false,
        int evasion = 0, int nativeFire = 0, int life = 10000, int phys = 100, int rarity = 0,
        int neighbours = 0, int manaCost = 0, int? maxPhys = null, Random? dice = null, int chaos = 0, int corpses = 0, int armour = 0, int breakAmount = 0, int cooldown = 0, int uses = 1,
        Dictionary<string, int>? resistance = null, (string Key, int Value)? ownCooldown = null, bool channel = false,
        Dictionary<string, int>? second = null, bool includeTriggers = true, bool slam = false,
        int wieldable = 5, string[]? nativeFlags = null, bool parry = false, int incoming = 0, int thorns = 0, Func<int, int, bool>? terrain = null)
    {
        string[] types = ["Attack", "Melee", "Strike", "Hit"];
        if (slam) types = ["Attack", "Melee", "Slam", "Area", "Hit"];
        if (channel) types = [.. types, "Channel"];
        var statsOfSet = new Dictionary<string, int>
            { ["active_skill_base_physical_damage_%_to_convert_to_fire"] = fire,
                ["active_skill_base_physical_damage_%_to_convert_to_chaos"] = chaos,
                ["apply_X_armour_break_on_hit"] = breakAmount };
        if (ownCooldown is { } cd) statsOfSet[cd.Key] = cd.Value;
        var set = new Poe2Gems.StatSet("Strike", nativeFlags ?? [], statsOfSet);
        var gem = new Poe2Gems.Gem("Metadata/Items/Gems/Strike", 700, "Strike", 700, 700, 700, 1,
            Poe2Gems.SkillKind, 1, 100, 0, 0, new(700, "Strike", 700, "Strike", "Strike", Types: types, Sets: [set]),
            [new(1, 1, [1], new(0, 0, [new(0, 0)], Mana: manaCost, CooldownMs: cooldown, Uses: uses))], SkillTypes: types);
        var support = Support(4219, stats, ["Attack"]);
        int[] saved = [Poe2Gems.Encode(gem.Row, 1, 0), Poe2Gems.EncodeSupport(support.Row, 1, 0, 0)];
        var gems = new List<Poe2Gems.Gem> { gem, support };
        if (second != null)
        {
            var other = gem with
            {
                Row = 701, Hash = 701, Id = gem.Id + "Other",
                Effect = gem.Effect with { Id = "OtherStrike", Row = 701, Hash = 701,
                    Sets = [set with { Flags = parry ? ["base_skill_applies_parry"] : [] }] },
                Levels = [gem.Levels[0] with { EffectsPerLevelRow = 2, StatSetRows = [2] }]
            };
            gems.Add(other);
            saved = [.. saved, Poe2Gems.Encode(other.Row, 1, 1)];
            if (second.Count != 0)
            {
                gems.Add(Support(4221, second, ["Attack"]));
                saved = [.. saved, Poe2Gems.EncodeSupport(4221, 1, 1, 0)];
            }
        }
        var table = new Poe2Gems(gems, []) { Triggers = includeTriggers ? SyntheticTriggers() : new Dictionary<(string, int), Poe2Gems.TriggerDamage>() };
        var warrior = Poe2Classes.Of(CharacterClass.Warrior);
        var club = new Poe2Items.ItemType("Metadata/Items/Weapons/Test5", 1, "Test", 1, 2, 3, 1, 1, [],
            Weapon: new(phys, maxPhys ?? phys, 800, 13, 500), Wieldable: wieldable);
        var handStats = Poe2StartingSkills.MainHandStats(warrior, club).ToDictionary(k => k.Key, k => k.Value);
        if (nativeFire > 0)
        {
            var (min, max) = InstanceGemsPoe2.DamageKeys[DamageType.Fire];
            handStats[min] = handStats[max] = nativeFire;
            handStats[Poe2StartingSkills.MainHandMinimumTotalDamage] += nativeFire;
            handStats[Poe2StartingSkills.MainHandMaximumTotalDamage] += nativeFire;
        }
        var hand = new InstanceGemsPoe2.Hand([.. handStats.Select(s => (s.Key, s.Value))], Poe2StartingSkills.WeaponSetOneSource);
        var player = new PlayerObjectPoe2(200, 200, Life: 1000, Mana: 1000, ClassRow: 6,
            Skills: [.. Poe2StartingSkills.For(warrior), .. InstanceGemsPoe2.Skills(table, saved, hand)]);
        var target = Target(201, life, resistance);
        target = target with { Object = target.Object with { Rarity = (MonsterRarity)rarity },
            LevelStats = new(2, 20, 10, 10, 0, Evasion: evasion, Armour: armour) };
        if (incoming > 0) target = AttackingZombie(incoming, life);
        var extra = Enumerable.Range(0, neighbours).Select(n => Target(206 + n));
        var session = new InstanceSessionPoe2(player, monsters: [target, .. extra, .. Enumerable.Range(0, corpses).Select(n => Target(210 + n, 0))], random: dice ?? new Random(1), gems: saved, gemTable: table,
            passiveNodes: ThornPassive(thorns), passives: thorns > 0 ? [Poe2Passives.Encode(99, 0)] : null, walkable: terrain)
            { CombatRules = rules, AilmentRandom = new Random(1), CombatRandom = new Random(1) };
        session.Handle(Ready, 0);
        return session;
    }

    static Poe2Monster AttackingZombie(int incoming, int life)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        return new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(201, 200, (uint)life, MonsterObjectPoe2.BaseComponents),
            variety, null, new Poe2Monsters.Attack(incoming, incoming, 2000, 7, 21391, 26777));
    }

    static Poe2Passives? ThornPassive(int thorns) =>
        thorns == 0 ? null : new Poe2Passives(new Dictionary<ushort, Poe2Passives.Node>
        {
            [99] = new(99, "thorns", "Thorns", [("thorns_minimum_physical_damage", 0, thorns), ("thorns_maximum_physical_damage", 0, thorns)])
        }, respecPrices: [1]);

    static int Swing(InstanceSessionPoe2 s, double now = 0, int frames = 60, bool firstHitOnly = false, uint slot = 0)
    {
        int hp = s.MonsterLife(0);
        var use = Convert.FromHexString("01A500" + (Id + slot).ToString("X8") + "0400FF0800001001000000C9000000C8");
        Assert.NotEmpty(s.Handle(use, now));
        s.Handle(Release, now + 0.01);
        for (int t = 1; t <= frames; t++)
        {
            s.Tick(now + t / 30.0);
            if (firstHitOnly && s.MonsterLife(0) < hp) break;
        }
        return hp - s.MonsterLife(0);
    }

    [Theory]
    [InlineData(100, 0)]
    [InlineData(60, 40)]
    [InlineData(0, 100)]
    public void Forbidden_elements_are_not_restored_by_normalising_attack_damage(int convert, int expected)
    {
        var s = Strike(convert, new() { ["deal_no_elemental_damage"] = 1 });
        Assert.Equal(expected, Swing(s));
    }

    [Theory]
    [InlineData(100, 75)]
    [InlineData(60, 95)]
    [InlineData(0, 125)]
    public void Gain_and_elemental_penalty_follow_the_skills_conversion_once(int convert, int expected)
    {
        var s = Strike(convert, new() { ["non_skill_base_all_damage_%_to_gain_as_physical"] = 25,
            ["support_steel_infusion_elemental_damage_+%_final"] = -50 });
        Assert.Equal(expected, Swing(s));
    }

    [Theory]
    [InlineData(100, 40, 210)]
    [InlineData(50, 40, 185)]
    [InlineData(0, 40, 160)]
    public void A_hand_with_native_elemental_damage_only_converts_the_physical_part(int convert, int extra, int expected)
    {
        var s = Strike(convert, new() { ["support_test_fire_damage_+%_final"] = 50 }, nativeFire: extra);
        Assert.Equal(expected, Swing(s));
    }

    [Fact]
    public void Physical_exclusion_does_not_cancel_the_skills_elemental_conversion()
    {
        Assert.Equal(80, Swing(Strike(80, new() { ["deal_no_physical_damage"] = 1 })));
    }

    [Fact]
    public void Heightened_accuracy_bypasses_evasion_only_for_a_full_life_target()
    {
        var s = Strike(0, new() { ["cannot_miss_against_full_life_enemies"] = 1,
            ["support_additional_accurary_rating_+%_final"] = 50 }, rules: true, evasion: 10000000);
        Assert.Equal(100, Swing(s));
        Assert.Equal(0, Swing(s, 2.1));
        Assert.True(s.LastAttackMissed);
    }
}
