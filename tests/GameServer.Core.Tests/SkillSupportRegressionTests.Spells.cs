using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    static Poe2Monster Target(int x = 206, int life = 10000, Dictionary<string, int>? resist = null)
    {
        const string id = "Metadata/Monsters/Zombies/CourtGuardZombieUnarmed";
        return new Poe2Monster(id, 1736, 2, new MonsterObjectPoe2(x, 200, (uint)life, MonsterObjectPoe2.BaseComponents),
            new Poe2Monsters.Variety(id, 1736, [], ObjectSize: 3))
            { Rolled = resist == null ? null : new(MonsterRarity.Normal, [], [], resist) };
    }

    static Poe2Gems.Gem Nova(string element = "fire", int damage = 100, Dictionary<string, int>? extra = null)
    {
        var stats = new Dictionary<string, int>(extra ?? []) { ["active_skill_base_area_of_effect_radius"] = 28 };
        return SpellsPoe2Tests.SpellGem("IceNovaPlayer", ["Spell", "Area", "Hit", "Damage", "Nova",
            char.ToUpperInvariant(element[0]) + element[1..]], 1000,
            [new("IceNovaPlayer", ["is_area_damage"], stats, new()
            {
                [$"spell_minimum_base_{element}_damage"] = damage, [$"spell_maximum_base_{element}_damage"] = damage,
            })]);
    }

    static void Cast(InstanceSessionPoe2 s, double now = 0)
    {
        Assert.NotEmpty(s.Handle(Use(), now));
        s.Handle(Release, now + 0.01);
        for (int tick = 1; tick <= 25; tick++) s.Tick(now + tick / 30d);
    }

    static Poe2Gems.Gem WithLegacy(Poe2Gems.Gem sup, int more) =>
        sup with { Levels = [new(1, 10002, [10003], new(0, 0, [], Support: new(MoreDamage: more)))] };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Modern_and_legacy_fields_are_alternatives_for_one_support(bool legacyOnly)
    {
        var sup = WithLegacy(Support(4310, new() { ["support_controlled_destruction_spell_damage_+%_final"] = 30 }), 30);
        if (legacyOnly) sup = sup with { SupportData = null };
        var s = Session(Nova(), [sup], monsters: [Target()]);
        Cast(s);
        Assert.Equal(130, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void An_incompatible_legacy_projection_cannot_affect_a_spell()
    {
        var sup = WithLegacy(Support(4310, new() { ["support_controlled_destruction_spell_damage_+%_final"] = 30 }, ["Attack"]), 30);
        var s = Session(Nova(), [sup], monsters: [Target()]);
        Cast(s);
        Assert.Equal(100, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void An_elemental_spell_with_no_allowed_damage_does_not_leak_one_damage_or_an_ailment()
    {
        var sup = WithLegacy(Support(4110, new() { ["deal_no_elemental_damage"] = 1, ["base_deal_no_chaos_damage"] = 1,
            ["support_brutality_physical_damage_+%_final"] = 30 }), 30);
        var s = Session(Nova("cold", 150), [sup], monsters: [Target()]);
        Cast(s);
        Assert.Equal(10000, s.MonsterLife(0));
        Assert.Equal(0, s.MonsterChillSlow(0, 1));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Elemental_penetration_is_local_to_a_supported_hit_and_clamped_at_zero(bool rules)
    {
        var pen = Support(4093, new() { ["base_penetrate_elemental_resistances_%"] = 30 });
        var s = Session(Nova(), [pen], monsters: [
            Target(resist: new() { ["base_fire_damage_resistance_%"] = 50 }),
            Target(resist: new() { ["base_fire_damage_resistance_%"] = 20 }), Target()]);
        s.CombatRules = rules;
        Cast(s);
        Assert.Equal(80, 10000 - s.MonsterLife(0));
        Assert.Equal(100, 10000 - s.MonsterLife(1));
        Assert.Equal(100, 10000 - s.MonsterLife(2));
        Assert.Equal(0.5, s.MonsterTakenMore(0, Poe2SkillKinds.Element.Fire, 1), 8);
        Assert.Empty(s.GemModifiers(Id).Unapplied);
    }

    [Theory]
    [InlineData("fire", 100)]
    [InlineData("cold", 50)]
    [InlineData("chaos", 50)]
    public void Ignoring_fire_resistance_does_not_ignore_other_types(string type, int expected)
    {
        var sup = Support(4094, new() { ["hits_ignore_enemy_fire_resistance"] = 1 });
        var s = Session(Nova(type), [sup], monsters: [Target(resist: new() { [$"base_{type}_damage_resistance_%"] = 50 })]);
        Cast(s);
        Assert.Equal(expected, 10000 - s.MonsterLife(0));
        Assert.Empty(s.GemModifiers(Id).Unapplied);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_gained_physical_share_keeps_its_own_defence_and_does_not_chill(bool rules)
    {
        var sup = WithLegacy(Support(4108, new() { ["non_skill_base_all_damage_%_to_gain_as_physical"] = 25,
            ["support_steel_infusion_elemental_damage_+%_final"] = -50 }), -50);
        var s = Session(Nova("cold", 100), [sup], monsters: [Target(resist: new() { ["base_cold_damage_resistance_%"] = 50 })]);
        s.CombatRules = rules;
        Cast(s);
        Assert.Equal(50, 10000 - s.MonsterLife(0)); // 50 cold × 0.5 plus 25 physical
    }
}
