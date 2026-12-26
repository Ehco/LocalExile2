using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    const uint Id = InstanceGemsPoe2.FirstGemSkillId;
    static readonly byte[] Ready = Convert.FromHexString("009A003533F5D53A64F181");
    static byte[] Use(uint id = Id) => Convert.FromHexString("01A500" + id.ToString("X8") + "0400FF000000000600000000");
    static readonly byte[] Release = Convert.FromHexString("01AC00");

    static Poe2Gems.Gem Spell(int mana = 10, int ms = 0, int uses = 1, string[]? types = null)
    {
        types ??= ["Spell", "Fire", "Hit", "Cooldown"];
        return new("Metadata/Items/Gems/SkillGemTest", 600, "Test", 0x11112222, 36, 36, 3, Poe2Gems.SkillKind,
            1, 0, 0, 100, new(36, "TestPlayer", 0x33334444, "test_skill", "Test", CastMs: 500, Types: types),
            [.. Enumerable.Range(1, 5).Select(level => new Poe2Gems.Level(level, (uint)(100 + level), [(uint)(200 + level)],
                new(0, 0, [new(0, 0)], mana + level - 1, CooldownMs: ms, Uses: uses)))],
            SkillTypes: types);
    }

    internal static Poe2Gems.Gem Support(int row, Dictionary<string, int> stats, string[]? allowed = null,
        string[]? excluded = null, int cost = 100) =>
        new Poe2Gems.Gem("Metadata/Items/Gems/Test" + row, row, "Support", (uint)(500000 + row), 120, 150, 1,
            Poe2Gems.SupportKind, 1, 0, 0, 100, new(50, "Support" + row, (uint)row, null, null),
            [new(1, (uint)(15000 + row), [(uint)(20000 + row)])], GemType: 1)
        {
            SupportData = new(row, "Support", "Support" + row, 1, 1, allowed ?? [], [], excluded ?? [],
                false, false, [new(1, cost, stats)]),
        };

    static InstanceSessionPoe2 Session(Poe2Gems.Gem gem, Poe2Gems.Gem[] supports,
        int life = 200, int mana = 400, Poe2Monster[]? monsters = null, Action<SkillCastPoe2>? observed = null, Random? dice = null, uint shield = 0, bool flasks = false)
    {
        var table = new Poe2Gems([gem, .. supports], []) { Triggers = SyntheticTriggers() };
        int[] saved = [Poe2Gems.Encode(gem.Row, 1, 0),
            .. supports.Select((s, k) => Poe2Gems.EncodeSupport(s.Row, 1, 0, k))];
        var witch = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
        var player = new PlayerObjectPoe2(200, 200, Life: (uint)life, EnergyShield: shield, Mana: (uint)mana, ClassRow: 1,
            Skills: [.. witch, .. InstanceGemsPoe2.Skills(table, saved, InstanceGemsPoe2.HandOf(witch))]);
        var session = new InstanceSessionPoe2(player, random: dice ?? new Random(1), gems: saved, gemTable: table, monsters: monsters ?? [],
            itemTypes: flasks ? TestFlasks : null, startingFlasks: flasks);
        session.Handle(Ready, 0);
        session.OverrideSkill("test_skill", new SkillBehaviourPoe2((_, cast) => { observed?.Invoke(cast); return []; }));
        return session;
    }

    [Theory]
    [InlineData("Fire")]
    [InlineData("Cold")]
    [InlineData("Lightning")]
    [InlineData("Chaos")]
    [InlineData("Physical")]
    public void Masteries_raise_records_combat_and_uses_but_not_saved_levels(string type)
    {
        var gem = Spell(types: ["Spell", type]);
        var sup = Support(4317, new() { [$"supported_{type.ToLowerInvariant()}_skill_gem_level_+"] = 1 }, [type]);
        var refused = Support(4319, new() { ["supported_active_skill_gem_level_+"] = 3 }, ["Bow"]);
        SkillCastPoe2? cast = null;
        var s = Session(gem, [sup, refused], observed: value => cast = value);
        int before = s.PlayerMana;
        Assert.NotEmpty(s.Handle(Use(), 0));
        Assert.NotNull(cast);
        Assert.Equal(2, cast.Level);
        Assert.Equal(102u, cast.Skill.EffectsPerLevelRow);
        Assert.Equal(11, cast.Combat!.Mana);
        Assert.Equal(11, before - s.PlayerMana);
        Assert.Contains(Poe2Gems.Encode(600, 1, 0), s.Gems);
        Assert.Equal(101u, InstanceGemsPoe2.Skill(gem, 1, 1)!.EffectsPerLevelRow);
        Assert.Equal(105u, InstanceGemsPoe2.Skill(gem, 5, 0, null, [(sup, 1)])!.EffectsPerLevelRow);
    }

    [Theory]
    [InlineData("no_other_supports", 3, 0, 4)]
    [InlineData("no_other_supports", 3, 1, 1)]
    [InlineData("one_other_support", 2, 0, 1)]
    [InlineData("one_other_support", 2, 1, 3)]
    [InlineData("two_other_supports", 2, 1, 1)]
    [InlineData("two_other_supports", 2, 2, 3)]
    public void Only_matching_accepted_support_counts_change_the_row(string suffix, int added, int other, int expected)
    {
        var gem = Spell();
        var boost = Support(4944, new() { ["supported_active_skill_gem_level_+_if_" + suffix] = added });
        var rejected = Support(5000, new() { ["base_cast_speed_+%"] = 9 }, ["Attack"]);
        var list = new List<(Poe2Gems.Gem, int)> { (rejected, 1), (boost, 1) };
        for (int n = 0; n < other; n++) list.Add((Support(5010 + n, new() { ["base_cast_speed_+%"] = 10 }), 1));
        var skill = InstanceGemsPoe2.Skill(gem, 1, 0, null, list)!;
        Assert.Equal((uint)(100 + expected), skill.EffectsPerLevelRow);
        Assert.Equal(9 + expected, InstanceGemsPoe2.SupportedCombat(gem, 1, list)!.Mana);
        Assert.Empty(SupportsPoe2.Modifiers(gem, list).Unapplied);
    }

    [Fact]
    public void Quality_is_still_reported_even_when_the_level_is_supported()
    {
        var sup = Support(4935, new() { ["supported_active_skill_gem_level_+"] = 1, ["supported_active_skill_gem_quality_%"] = 5 });
        Assert.Equal(102u, InstanceGemsPoe2.Skill(Spell(), 1, 0, null, [(sup, 1)])!.EffectsPerLevelRow);
        Assert.Equal(["supported_active_skill_gem_quality_%"], SupportsPoe2.Modifiers(Spell(), [(sup, 1)]).Unapplied);
    }

    [Fact]
    public void Second_wind_gives_two_uses_refuses_a_third_and_recharges_at_half_rate()
    {
        var gem = Spell(ms: 4000);
        var sup = Support(4197, new() { ["support_double_number_of_cooldown_uses"] = 1, ["base_cooldown_speed_+%_final"] = -50 },
            ["Cooldown"], ["Instant"], cost: 150);
        var s = Session(gem, [sup]);
        Assert.Equal(2, s.SkillUsesLeft(Id, 0));
        Assert.NotEmpty(s.Handle(Use(), 0));
        Assert.NotEmpty(s.Handle(Use(), 1));
        int left = s.PlayerMana;
        Assert.Empty(s.Handle(Use(), 2));
        Assert.Equal(left, s.PlayerMana);
        Assert.Equal(0, s.SkillUsesLeft(Id, 7));
        Assert.Equal(1, s.SkillUsesLeft(Id, 8.1));
        var m = SupportsPoe2.Modifiers(gem, [(sup, 1)]);
        Assert.Equal(6, SkillCooldownPoe2.Of(Spell(ms: 2000, uses: 3).At(1)!.Combat, m).Uses);
        Assert.False(SkillCooldownPoe2.Of(Spell().At(1)!.Combat, m).HasCooldown);
        Assert.Empty(m.Unapplied);
    }

    [Fact]
    public void The_current_culling_stat_only_culls_rare_and_unique_targets()
    {
        var sup = Support(4243, new() { ["culling_strike_vs_rare_or_unique_enemy"] = 1 });
        var m = SupportsPoe2.Modifiers(Spell(), [(sup, 1)]);
        Assert.False(m.Culls(0, 0.01));
        Assert.False(m.Culls(1, 0.01));
        Assert.True(m.Culls(2, 0.01));
        Assert.True(m.Culls(3, 0.01));
        Assert.False(m.Culls(3, 0.5));
        Assert.Empty(m.Unapplied);
    }

    [Fact]
    public void Lifetap_pays_once_in_life_and_cannot_spend_the_last_point_or_pay_on_cooldown()
    {
        var gem = Spell(ms: 4000);
        var sup = Support(4078, new() { ["blood_magic_skill_life_cost_+%_final"] = 0,
            ["base_skill_cost_life_instead_of_mana_%"] = 100 }, excluded: ["Persistent"]);
        var s = Session(gem, [sup], life: 11, mana: 1);
        Assert.NotEmpty(s.Handle(Use(), 0));
        Assert.Equal(1, s.PlayerLife);
        Assert.Equal(1, s.PlayerMana);
        Assert.Empty(s.Handle(Use(), 1));
        Assert.Equal(1, s.PlayerLife);
        var shortLife = Session(gem, [sup], life: 10, mana: 100);
        Assert.Empty(shortLife.Handle(Use(), 0));
        Assert.Equal(10, shortLife.PlayerLife);
        Assert.Equal(100, shortLife.PlayerMana);
        Assert.Equal(1, shortLife.SkillUsesLeft(Id, 0));
        Assert.Empty(SupportsPoe2.Modifiers(gem, [(sup, 1)]).Unapplied);
        var record = InstanceGemsPoe2.Skill(gem, 1, 0, null, [(sup, 1)])!;
        Assert.DoesNotContain(record.Stats ?? [], v => v.Key == InstanceGemsPoe2.ManaCostStat && v.Value != 0);
        if (Poe2Build.Is101) Assert.Contains(record.Stats!, v => v.Key == 0x324bu && v.Value == 10);
    }

    [Fact]
    public void A_partial_cost_fails_atomically_and_respects_both_multipliers()
    {
        var sup = Support(4078, new() { ["blood_magic_skill_life_cost_+%_final"] = 50, ["base_skill_cost_life_instead_of_mana_%"] = 50 }, cost: 200);
        var normal = Session(Spell(), [sup], life: 50, mana: 30);
        Assert.NotEmpty(normal.Handle(Use(), 0));
        Assert.Equal(35, normal.PlayerLife);
        Assert.Equal(20, normal.PlayerMana);
        var shortMana = Session(Spell(), [sup], life: 50, mana: 9);
        Assert.Empty(shortMana.Handle(Use(), 0));
        Assert.Equal(50, shortMana.PlayerLife);
        Assert.Equal(9, shortMana.PlayerMana);
    }
}
