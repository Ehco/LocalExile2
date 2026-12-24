using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Tests;

/// <summary>A PoE2 character's base life, mana and attributes (PORTING-POE2.md, wave 17).</summary>
public class Poe2CharacterStatsTests
{
    [Theory]
    // 16 + 12 per level + 2 per strength; 30 + 4 per level + 2 per intelligence.
    [InlineData(CharacterClass.Witch, 1, 42, 64, 7, 7, 15)]
    [InlineData(CharacterClass.Warrior, 1, 58, 48, 15, 7, 7)]
    [InlineData(CharacterClass.Huntress, 1, 42, 48, 7, 15, 7)]
    [InlineData(CharacterClass.Mercenary, 1, 50, 48, 11, 11, 7)]
    [InlineData(CharacterClass.Druid, 1, 50, 56, 11, 7, 11)]
    [InlineData(CharacterClass.Witch, 10, 150, 100, 7, 7, 15)]
    [InlineData(CharacterClass.Sorceress, 100, 1230, 460, 7, 7, 15)]
    public void A_class_has_its_base_life_mana_and_attributes_at_a_level(CharacterClass cls, int level,
        int life, int mana, int strength, int dexterity, int intelligence)
    {
        var sheet = Poe2CharacterStats.For(Poe2Classes.Of(cls), level);

        Assert.Equal(new Poe2CharacterStats.Sheet(life, mana, strength, dexterity, intelligence), sheet);
    }

    [Fact]
    public void A_level_below_one_counts_as_one()
    {
        var witch = Poe2Classes.Of(CharacterClass.Witch);

        Assert.Equal(Poe2CharacterStats.For(witch, 1), Poe2CharacterStats.For(witch, 0));
    }

    [Fact]
    public void Without_attributes_the_sheet_is_the_clients_own_level_one_default()
    {
        // Live 2026-11-04: with no stats sent, the character panel showed 28 life and 34 mana.
        var bare = new Poe2Classes.Row(1, CharacterClass.Witch, "Metadata/Characters/Int/IntFour", 0, 0, 0);

        var sheet = Poe2CharacterStats.For(bare, 1);

        Assert.Equal(28, sheet.MaximumLife);
        Assert.Equal(34, sheet.MaximumMana);
    }

    [Fact]
    public void The_stats_are_the_five_values_by_client_key()
    {
        var sheet = new Poe2CharacterStats.Sheet(MaximumLife: 42, MaximumMana: 64, Strength: 7, Dexterity: 8, Intelligence: 15);

        // Then the attributes again as the client's requirement stats (it checks gems and items against those, 0x141e0b1f0).
        Assert.Equal(Poe2Build.Is101
            ? new (uint, int)[] { (0xf0, 42), (0xf1, 64), (0x232, 7), (0x238, 8), (0x235, 15),
                (0x3783, 7), (0x3784, 8), (0x3785, 15), (0x4c24, 7), (0x4c25, 8), (0x4c26, 15) }
            : Poe2Build.Is100 ? new (uint, int)[] { (0xf0, 42), (0xf1, 64), (0x232, 7), (0x238, 8), (0x235, 15),
                (0x3782, 7), (0x3783, 8), (0x3784, 15), (0x4c22, 7), (0x4c23, 8), (0x4c24, 15) }
            : new (uint, int)[] { (0xef, 42), (0xf0, 64), (0x233, 7), (0x239, 8), (0x236, 15),
                (0x3876, 7), (0x3877, 8), (0x3878, 15), (0x4d41, 7), (0x4d42, 8), (0x4d43, 15) }, sheet.Stats);
    }

    // The client shows the maximum energy shield sent; the passive's base stat alone left it at 0/0 (live 2026-11-29).
    [Fact]
    public void Energy_shield_passives_give_the_maximum_energy_shield()
    {
        var sheet = Poe2CharacterStats.For(Poe2Classes.Of(CharacterClass.Witch), 1,
            [("base_maximum_energy_shield", 0x81, 10), ("base_maximum_energy_shield", 0x81, 10), ("maximum_energy_shield_+%", 0x82, 50)]);

        Assert.Equal(30, sheet.MaximumEnergyShield);
        Assert.Contains((Poe2CharacterStats.MaximumEnergyShield, 30), sheet.Stats);
        Assert.DoesNotContain(sheet.Stats, s => s.Key == 0x81);
    }

    // The client walks at the final movement_velocity_+permyriad; the base stat alone changed nothing (live 2026-11-29).
    [Fact]
    public void A_movement_speed_increase_goes_out_as_the_final_permyriad()
    {
        var sheet = Poe2CharacterStats.For(Poe2Classes.Of(CharacterClass.Witch), 1, [("base_movement_velocity_+%", 0xad, 30), ("base_movement_velocity_+%", 0xad, 20)]);

        Assert.Equal(50, sheet.MovementPercent);
        Assert.Contains((Poe2CharacterStats.MovementVelocityPermyriad, 5000), sheet.Stats);
        Assert.DoesNotContain(Poe2CharacterStats.For(Poe2Classes.Of(CharacterClass.Witch), 1).Stats,
            s => s.Key == Poe2CharacterStats.MovementVelocityPermyriad);
    }
}
