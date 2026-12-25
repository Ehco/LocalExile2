using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>What worn items give the skills: gem levels, "more Spell Damage" and cast speed, in the skill records and in
/// what the server makes of a cast.</summary>
public class GearSkillsPoe2Tests
{
    const uint Main = 1, Weapon1 = 3, Offhand1 = 4, First = InstanceGemsPoe2.FirstGemSkillId, Bolt = Poe2StartingSkills.WeaponGrantedSkillId;
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    static readonly Poe2Items.ItemType Wand = new("Metadata/Items/Weapons/OneHandWeapons/Wands/FourWand1", 2154, "Withered Wand",
        0x11223344, 1, 3, 1, 100, ["Base", "Mods", "Wieldable", "Weapon", "Quality", "Sockets"], ItemClass: 8, Stance: 2, Wieldable: 2,
        ClassName: "Wand", Grants: new(177, "WeaponGrantedChaosboltPlayer", "Chaos Bolt", 750, [[1, 6193, 7957, 50, 90]]));
    static readonly Poe2Items.ItemType Focus = new("Metadata/Items/Armours/Focii/FourFocus1", 2500, "Twig Focus", 0x11223355, 2, 2, 1, 101,
        ["Base", "Mods", "Armour", "Sockets"], ItemClass: 27, Armour: new(0, 0, 10), Wieldable: 12, ClassName: "Focus");

    static Poe2ModTable.Mod Mod(ushort hash, string kind, string stat, int value) =>
        new(stat, hash, stat, kind, 1, 0, [stat], [new(stat, value, value)], [("default", 1)]);
    static readonly Poe2ModTable Table = new(
    [
        Mod(1, Poe2ModTable.Prefix, "chaos_spell_skill_gem_level_+", 1), Mod(2, Poe2ModTable.Prefix, "wand_mod_all_spell_damage_+%_final", 20),
        Mod(3, Poe2ModTable.Suffix, "base_cast_speed_+%", 25), Mod(4, Poe2ModTable.Prefix, "foci_mod_all_spell_damage_+%_final", 10),
        Mod(5, Poe2ModTable.Prefix, "fire_spell_skill_gem_level_+", 1), Mod(6, Poe2ModTable.Prefix, "chaos_spell_skill_gem_level_+", 50),
    ]);

    const ushort QuickCaster = 0x0f60;
    static readonly Poe2Passives Nodes = new(new Dictionary<ushort, Poe2Passives.Node>
        { [QuickCaster] = new(QuickCaster, "cast_speed1", "Cast Speed", [("base_cast_speed_+%", 0xd7, 10)]) });

    // Contagion at levels 1 and 2 (117 and 169 chaos a minute, gems.json), cast in a second.
    static readonly Poe2Gems.Gem Contagion = Leveled("ContagionPlayer", ["Spell", "Area", "Duration", "DamageOverTime", "Chaos"],
        ["spell_damage_modifiers_apply_to_skill_dot"], new() { ["base_skill_effect_duration"] = 5000, ["active_skill_base_area_of_effect_radius"] = 17 },
        level => new() { ["base_chaos_damage_to_deal_per_minute"] = level == 1 ? 117 : 169 });
    static readonly Poe2Gems.Gem Nova = Leveled("IceNovaPlayer", ["Spell", "Area", "Nova", "Cold"], ["is_area_damage"],
        new() { ["active_skill_base_area_of_effect_radius"] = 32 },
        _ => new() { ["spell_minimum_base_cold_damage"] = 100, ["spell_maximum_base_cold_damage"] = 100 });

    static Poe2Gems.Gem Leveled(string effect, string[] types, string[] flags, Dictionary<string, int> stats, Func<int, Dictionary<string, int>> damage)
    {
        Poe2Gems.Gem At(int level) => SpellsPoe2Tests.SpellGem(effect, types, 1000, [new(effect, flags, stats, damage(level))]);
        return At(1) with { Levels = [At(1).Levels[0], At(2).Levels[0] with { GemLevel = 2, EffectsPerLevelRow = 7001, StatSetRows = [8001] }] };
    }

    static SavedItem Item(uint inventory, Poe2Items.ItemType type, params (ushort Hash, int Value)[] mods) =>
        new(inventory, 0, 0, type.Hash, 1, Rarity: mods.Length > 0 ? (byte)1 : (byte)0, Mods: [.. mods.Select(m => new SavedMod(m.Hash, [m.Value]))]);

    static InstanceSessionPoe2 InWorld(Poe2Gems.Gem gem, params SavedItem[] items)
    {
        var table = new Poe2Gems([gem], []);
        int[] gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        var witch = Poe2Classes.Of(CharacterClass.Witch);
        var starting = Poe2StartingSkills.For(witch, Wand);
        var player = new PlayerObjectPoe2(200, 200, 58, Mana: 48, ClassRow: witch.Index,
            Skills: [.. starting, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(starting))]);
        var zombie = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(220, 200, 1000, MonsterObjectPoe2.BaseComponents),
            new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, [], ObjectSize: 3));
        var session = new InstanceSessionPoe2(player, monsters: [zombie], random: new Random(1), gems: gems, gemTable: table,
            itemTypes: new[] { Wand, Focus }.ToDictionary(t => t.Id), weapon: Wand, items: items, mods: Table,
            questPassivePoints: 1, passiveNodes: Nodes);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static GrantedSkillPoe2 Skill(InstanceSessionPoe2 s, uint id = First) => s.PlayerSkills.Single(x => x.Id == id);
    static int CastSpeed(GrantedSkillPoe2 skill) => (skill.Stats ?? []).Where(s => s.Key == InstanceGemsPoe2.CombinedCastSpeedStat).Sum(s => s.Value);

    static void Cast(InstanceSessionPoe2 s, double now)
    {
        s.Handle(Convert.FromHexString("01A500" + First.ToString("X8") + "0400FF00" + 20.ToString("X8") + 0.ToString("X8")), now);
        s.Handle(InstanceCombatPoe2Tests.Release, now);
    }

    static double Dot(InstanceSessionPoe2 s, double from = 0)
    {
        Cast(s, from);
        for (double t = from; t <= from + 1.2; t += 0.033) s.Tick(t);
        return s.MonsterSpellDot(0);
    }

    // How long after the cast the debuff or hit is there.
    static double Lands(InstanceSessionPoe2 s, double from = 0)
    {
        Cast(s, from);
        for (double t = from; t < from + 2; t += 0.001) { s.Tick(t); if (s.MonsterSpellDot(0) > 0) return t - from; }
        return double.NaN;
    }

    static void Move(InstanceSessionPoe2 s, uint from, uint item, uint to, double now)
    {
        s.Handle(Convert.FromHexString($"003900{from:X8}{item:X8}00000000FF0000"), now);
        s.Handle(Convert.FromHexString($"003800{to:X8}000000000000000000FF0000"), now);
    }

    [Theory]
    [InlineData("chaos_spell_skill_gem_level_+", true)]
    [InlineData("spell_skill_gem_level_+", true)]
    [InlineData("chaos_skill_gem_level_+", true)]
    [InlineData("all_skill_gem_level_+", true)]
    [InlineData("fire_spell_skill_gem_level_+", false)]
    [InlineData("melee_skill_gem_level_+", false)]
    [InlineData("minion_skill_gem_level_+", false)]
    [InlineData("corrupted_spell_skill_gem_level_+", false)]
    [InlineData("supported_chaos_skill_gem_level_+", false)]
    [InlineData("chaos_damage_+%", false)]
    public void A_level_stat_counts_for_the_skills_it_names(string stat, bool counts) =>
        Assert.Equal(counts, InstanceSessionPoe2.RaisesLevelOf(stat, type => type is "Spell" or "Chaos" or "Area"));

    [Fact]
    public void Plus_levels_raise_the_gems_record_and_its_damage()
    {
        var plain = InWorld(Contagion, Item(Weapon1, Wand));
        var worn = InWorld(Contagion, Item(Weapon1, Wand, (1, 1)));

        Assert.Equal((7000u, 8000u), (Skill(plain).EffectsPerLevelRow, Skill(plain).StatSetsPerLevelRow));
        Assert.Equal((7001u, 8001u), (Skill(worn).EffectsPerLevelRow, Skill(worn).StatSetsPerLevelRow));
        Assert.Equal(117 / 60.0, Dot(plain), 6);
        Assert.Equal(169 / 60.0, Dot(worn), 6);
        Assert.Equal([Poe2Gems.Encode(Contagion.Row, 1, 0)], worn.Gems);                       // the gem's own level is kept
        Assert.Equal(7000u, Skill(InWorld(Contagion, Item(Weapon1, Wand, (5, 1)))).EffectsPerLevelRow);     // fire spells only
        Assert.Equal(7001u, Skill(InWorld(Contagion, Item(Weapon1, Wand, (6, 50)))).EffectsPerLevelRow);    // the gem's last level
    }

    [Fact]
    public void A_wands_and_a_focuss_more_spell_damage_multiply()
    {
        Assert.Equal(117 / 60.0 * 1.2, Dot(InWorld(Contagion, Item(Weapon1, Wand, (2, 20)))), 6);
        Assert.Equal(117 / 60.0 * 1.2 * 1.1, Dot(InWorld(Contagion, Item(Weapon1, Wand, (2, 20)), Item(Offhand1, Focus, (4, 10)))), 6);

        int Hit(params SavedItem[] items)
        {
            var s = InWorld(Nova, items);
            Dot(s);
            return 1000 - s.MonsterLife(0);
        }
        Assert.Equal((100, 120), (Hit(Item(Weapon1, Wand)), Hit(Item(Weapon1, Wand, (2, 20)))));
    }

    [Fact]
    public void Cast_speed_goes_to_the_client_and_times_the_servers_cast()
    {
        var plain = InWorld(Contagion, Item(Weapon1, Wand));
        var fast = InWorld(Contagion, Item(Weapon1, Wand, (3, 25)));

        Assert.Equal((0, 25), (CastSpeed(Skill(plain)), CastSpeed(Skill(fast))));
        Assert.Equal(1.25, Lands(plain) / Lands(fast), 2);
    }

    [Fact]
    public void The_wands_own_spell_takes_them_too()
    {
        var s = InWorld(Contagion, Item(Weapon1, Wand, (2, 20), (3, 25)));

        Assert.Equal((60, 108, 600), (s.WeaponSpell!.MinimumDamage, s.WeaponSpell.MaximumDamage, s.WeaponSpell.AttackMs));
        Assert.Equal(25, CastSpeed(Skill(s, Bolt)));
        var plain = InWorld(Contagion, Item(Weapon1, Wand));
        Assert.Equal((50, 90, 750), (plain.WeaponSpell!.MinimumDamage, plain.WeaponSpell.MaximumDamage, plain.WeaponSpell.AttackMs));
    }

    [Fact]
    public void Changing_the_wand_for_another_of_its_base_sends_the_skills_again()
    {
        var s = InWorld(Contagion, Item(Weapon1, Wand), Item(Main, Wand, (1, 1), (2, 20), (3, 25)));
        uint better = s.MainInventory.Single().Id;

        s.Handle(Convert.FromHexString($"003900{Main:X8}{better:X8}00000000FF0000"), 1);
        var sent = s.Handle(Convert.FromHexString($"003800{Weapon1:X8}000000000000000000FF0000"), 1);   // swaps with the cursor

        Assert.Equal(7001u, Skill(s).EffectsPerLevelRow);
        Assert.Equal(25, CastSpeed(Skill(s)));
        Assert.Contains(sent, m => m.AsSpan().SequenceEqual(InstanceGemsPoe2.ActorSkills(s.PlayerId, [Skill(s, Bolt), Skill(s)])));
        Assert.Equal(169 / 60.0 * 1.2, Dot(s, 2), 6);
    }

    [Fact]
    public void Taking_the_focus_off_takes_its_bonus()
    {
        var s = InWorld(Contagion, Item(Weapon1, Wand), Item(Offhand1, Focus, (3, 25), (1, 1)));
        Assert.Equal((7001u, 25), (Skill(s).EffectsPerLevelRow, CastSpeed(Skill(s))));

        Move(s, Offhand1, s.Worn[Poe2Equipment.Offhand1Row].Single().Id, Main, 1);

        Assert.Equal((7000u, 0), (Skill(s).EffectsPerLevelRow, CastSpeed(Skill(s))));
        Assert.Equal(117 / 60.0, Dot(s, 2), 6);
    }

    [Fact]
    public void A_cast_speed_passive_adds_to_the_wands()
    {
        var s = InWorld(Contagion, Item(Weapon1, Wand, (3, 25)));

        var sent = s.Handle(new GameServer.Core.Protocol.Login.LoginWriter().U16(InstancePassivesPoe2.AllocateId).U8(0).U16(QuickCaster)
            .U8(0).U16(0).U8(0).ToArray(), 1);

        Assert.Equal(35, CastSpeed(Skill(s)));
        Assert.Contains(sent, m => m.AsSpan().SequenceEqual(InstanceGemsPoe2.ActorSkills(s.PlayerId, [Skill(s, Bolt), Skill(s)])));
    }
}
