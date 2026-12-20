using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

[Collection(nameof(Poe2Uniques))]
public class JewelStatsPoe2Tests
{
    static readonly Poe2Items.ItemType Blade = new("Metadata/Items/Weapons/TwoHandWeapons/TwoHandSwords/FourTwoHandSwordUnique3",
        2019, "Primordial Blade", 168880640, 2, 4, 90, 4959, ["Base", "LocalStats", "Mods", "Wieldable", "Weapon", "Sockets"],
        ItemClass: 15, Stance: 6, Weapon: new(64, 119, 800, 16, 700), Attack: new(280, 240), Wieldable: 8, ClassName: "Two Hand Sword",
        Implicits: [new("SwordImplicitBejewelledDummyStat1", 28411, [new("dummy_display_stat_bejewelled_base", 1, 1)])], RuneSockets: 2);

    static Poe2Items.ItemType Jewel(string suffix, uint hash) => new("Metadata/Items/Jewels/Jewel" + suffix, 1, suffix,
        hash, 1, 1, 20, 1, ["Base", "LocalStats", "Mods"], ItemClass: 42, ClassName: "Jewel");

    static readonly Poe2Items.ItemType Ruby = Jewel("Str", 11), Emerald = Jewel("Dex", 12), Sapphire = Jewel("Int", 13),
        Diamond = Jewel("Diamond", 14) with { Tags = ["strjewel", "dexjewel", "intjewel"] };

    static readonly Poe2Items.ItemType Rune = new("Metadata/Items/SoulCores/RuneFire", 1, "Desert Rune", 15, 1, 1, 10, 1,
        ["Base", "Stack", "SoulCore"], Socketable: new(15, "Rune", true, [
            new("Martial Weapon", [], [new("local_minimum_added_fire_damage", 7), new("local_maximum_added_fire_damage", 11)]),
            new("Armour", [], [new("base_fire_damage_resistance_%", 14)])]));

    static readonly Dictionary<uint, Poe2Items.ItemType> Types = new[] { Blade, Ruby, Emerald, Sapphire, Diamond, Rune }.ToDictionary(t => t.Hash);
    static readonly Poe2Uniques.Unique Echo = new("Echo of Kalandra", 2584912558, Blade.Id, 54589, "Sword", 90, null, "weapon", null, false,
    [
        new("Physical", 8337, [new("local_physical_damage_+%", 150, 150)]),
        new("Fire", 23962, [new("local_physical_damage_%_to_gain_as_fire_per_ruby_jewel", 10, 10)]),
        new("Cold", 23006, [new("local_physical_damage_%_to_gain_as_cold_per_sapphire_jewel", 10, 10)]),
        new("Lightning", 12774, [new("local_physical_damage_%_to_gain_as_lightning_per_emerald_jewel", 10, 10)]),
        new("Diamond", 19116, [new("local_physical_damage_%_to_gain_as_each_type_per_diamond_jewel", 10, 10)]),
        new("SwordSkill", 50460, [new("sword_skill_gem_level_+", 5, 10)]),
    ]);
    static readonly Poe2Uniques Uniques = new([Echo]);

    static Poe2ItemProperties.WeaponStats Damage(params Poe2Items.ItemType[] jewels)
    {
        var sword = Uniques.Create(Echo, Types.Values.ToDictionary(t => t.Id), new Random(1))!;
        sword = sword with { Sockets = [.. jewels.Select(t => new ItemSocket(SocketColour.White, Poe2Items.Create(t)))] };
        return Poe2ItemProperties.Weapon(sword, Blade, null, Uniques, Types)!;
    }

    [Fact]
    public void Extra_damage_tracks_the_socket_contents_and_the_weapon_roll()
    {
        var empty = Damage();
        Assert.Equal((160, 298), (empty.TotalMinimum, empty.TotalMaximum));
        var pair = Damage(Ruby, Emerald);
        Assert.Equal((16, 30, 16, 30), (pair.FireMinimum, pair.FireMaximum, pair.LightningMinimum, pair.LightningMaximum));
        Assert.Equal((192, 358), (pair.TotalMinimum, pair.TotalMaximum));
        var doubleCold = Damage(Sapphire, Sapphire);
        Assert.Equal((32, 60, 0, 0), (doubleCold.ColdMinimum, doubleCold.ColdMaximum, doubleCold.FireMaximum, doubleCold.LightningMaximum));
        Assert.Equal(empty, Damage(Rune));
        Assert.Equal(0, Poe2ItemProperties.MaxRuneSockets(Blade));
    }

    [Fact]
    public void Diamond_gains_each_type_once_from_the_original_physical_damage()
    {
        var pair = Damage(Diamond, Ruby);
        Assert.Equal((176, 32, 16, 16, 16), (pair.PhysicalMinimum, pair.FireMinimum, pair.ColdMinimum, pair.LightningMinimum, pair.ChaosMinimum));
    }

    [Fact]
    public void Ordinary_socketed_runes_get_the_effect_for_the_host_class()
    {
        var normal = Blade with { Implicits = null };
        var weapon = Poe2Items.Create(normal) with { Sockets = [new(SocketColour.White, Poe2Items.Create(Rune))] };
        var damage = Poe2ItemProperties.Weapon(weapon, normal, socketTypes: Types)!;
        Assert.Equal((7, 11), (damage.FireMinimum, damage.FireMaximum));
        var mixed = Rune with { Socketable = new(50, "SoulCore", true,
            [new("Martial Or Caster Weapon", [8, 14, 32], [new("curse_skill_gem_level_+", 1)])]) };
        Assert.Equal("curse_skill_gem_level_+", Assert.Single(Poe2ItemProperties.SocketedStats(mixed, normal)).Id);
        var helmet = new Poe2Items.ItemType("Helmet", 1, "Helmet", 3, 2, 2, 1, 1, ["Base", "Mods", "Armour", "Sockets"], ClassName: "Helmet");
        var armour = Poe2Items.Create(helmet) with { Sockets = weapon.Sockets };
        Assert.Equal(("base_fire_damage_resistance_%", 14), Assert.Single(Poe2ItemProperties.Stats(armour, helmet, null, null, Types)));
    }

    [Fact]
    public void Sword_levels_apply_to_supported_Perforate_only_while_worn_and_never_change_the_grant_or_save()
    {
        var before = Poe2Uniques.Current;
        try
        {
            Poe2Uniques.Current = Uniques;
            var sword = new SavedItem(3, 0, 0, Blade.Hash, 1, Rarity: (byte)ItemRarity.Unique, Name: [Echo.Word!.Value],
                Mods: [new(50460, [5])]);
            var perforate = new Poe2Gems.Gem("Perforate", 5359, "Perforate", 101, 1, 1, 1, Poe2Gems.SkillKind, 1, 0, 0, 0,
                new(1, "PerforatePlayer", 1, "perforate", "Perforate", Types: ["Attack", "Melee"]),
                [new(14, 20734, [26469, 26509], new(0, 0, [new(500, 0)], Mana: 18)),
                 new(19, 20739, [26474, 26514], new(0, 0, [new(3400, 0)], Mana: 27))], Weapons: [3, 8]);
            var general = perforate with { Id = "General", Name = "General", Hash = 102, Row = 6001, Weapons = [3, 5, 8] };
            var reflection = new Poe2Gems.Gem("Reflection", 5916, "Reflection", 1251456464, 1488, 2, 1, Poe2Gems.SkillKind, 1, 0, 0, 0,
                new(9957, "ReflectionPlayer", 3, "reflection", "Reflection", Minion: true, Types: ["Spell"]),
                [new(20, 29661, [60203]), new(25, 29666, [60208])], Weapons: [3, 8]);
            var support = new Poe2Gems.Gem("Support", 4100, "Support", 103, 4, 4, 1, Poe2Gems.SupportKind, 1, 0, 0, 0,
                new(4, "Support", 4, null, null), [new(1, 19917, [25133], new(0, 0, [], Support: new(CostMultiplier: 120)))]);
            var table = new Poe2Gems([perforate, general, reflection, support], []);
            int[] gems = [Poe2Gems.Encode(5359, 14, 0), Poe2Gems.Encode(6001, 14, 1), Poe2Gems.EncodeSupport(4100, 1, 0, 0)];
            var player = new PlayerObjectPoe2(200, 200, 58, Skills: InstanceGemsPoe2.Skills(table, gems));
            var session = new InstanceSessionPoe2(player, itemTypes: Types.Values.ToDictionary(t => t.Id), items: [sword],
                gemTable: table, gems: gems);
            session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
            GrantedSkillPoe2 Gem(uint slot) => session.PlayerSkills.Single(s => s.Id == InstanceGemsPoe2.FirstGemSkillId + slot);
            int Cost() => Gem(0).Stats!.Single(s => s.Key == InstanceGemsPoe2.ManaCostStat).Value;
            Assert.Equal((20739u, 32), (Gem(0).EffectsPerLevelRow, Cost()));
            Assert.Equal(26514u, Assert.Single(Gem(0).AdditionalStatSetRows!));
            Assert.Equal(20734u, Gem(1).EffectsPerLevelRow);
            Assert.Equal(29661u, session.PlayerSkills.Single(s => s.Id == Poe2StartingSkills.WeaponGrantedSkillId).EffectsPerLevelRow);
            session.Handle([0, 0xfe, 0, 1], 1);
            Assert.Equal((20734u, 22), (Gem(0).EffectsPerLevelRow, Cost()));
            session.Handle([0, 0xfe, 0, 0], 2);
            Assert.Equal((20739u, 32), (Gem(0).EffectsPerLevelRow, Cost()));
            Assert.Equal(gems, session.Gems);
        }
        finally { Poe2Uniques.Current = before; }
    }

    [Fact]
    public void Restored_jewels_reach_combat_and_attack_supports_preserve_the_damage_split()
    {
        var before = Poe2Uniques.Current;
        try
        {
            Poe2Uniques.Current = Uniques;
            var mods = new Poe2ModTable([new("Life", 41, "Life", "prefix", 1, 1, [], [new("base_maximum_life", 1, 30)], [])]);
            var jewel = new SavedItem(0, 0, 0, Ruby.Hash, 1, Rarity: (byte)ItemRarity.Magic, Mods: [new(41, [17])]);
            var sword = new SavedItem(3, 0, 0, Blade.Hash, 1, Rarity: (byte)ItemRarity.Unique, Name: [Echo.Word!.Value],
                Mods: [.. Echo.Mods.Select(m => new SavedMod(m.Hash, [m.Stats[0].Min]))],
                Craft: new(Sockets: [Ruby.Hash, Sapphire.Hash], Jewels: new Dictionary<int, SavedItem> { [0] = jewel }));
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(200, 200, 58), mods: mods,
                itemTypes: Types.Values.ToDictionary(t => t.Id), items: [sword]);
            var skill = session.PlayerSkills.Single(s => s.Id == Poe2StartingSkills.WeaponAttackId);
            var stats = skill.Stats!.ToDictionary(s => s.Key, s => s.Value);
            var attack = AttackPoe2.Of(skill)!;
            Assert.Equal((192, 358), (attack.MinimumDamage, attack.MaximumDamage));
            Assert.Equal(160, stats[Poe2StartingSkills.MainHandMinimumPhysicalDamage]);
            Assert.Equal(16, stats[Poe2Build.Is100 ? 0x104u : 0x103u]);
            Assert.Equal(30, stats[Poe2Build.Is100 ? 0x101u : 0x100u]);
            Assert.Equal(17, session.CombatStats(0)["base_maximum_life"]);

            var support = new SkillModifiers { NoDamage = DamageTypeSet.Fire };
            support.Applied.Add(1);
            var supported = InstanceGemsPoe2.SupportedStats(skill.Stats, support)!.ToDictionary(s => s.Key, s => s.Value);
            Assert.Equal(0, supported[InstanceGemsPoe2.DamageKeys[DamageType.Fire].Min]);
            Assert.Equal(16, supported[InstanceGemsPoe2.DamageKeys[DamageType.Cold].Min]);
            Assert.Equal(176, supported[Poe2StartingSkills.MainHandMinimumTotalDamage]);
        }
        finally { Poe2Uniques.Current = before; }
    }
}
