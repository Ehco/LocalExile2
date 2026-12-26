using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    [Theory]
    [InlineData("skill_cooldown_is_4_seconds", 1, 4)]
    [InlineData("skill_cooldown_time_override_ms", 2500, 2.5)]
    public void Attack_cooldowns_from_the_skill_stat_set_apply_even_without_a_level_cooldown(string name, int value, double seconds)
    {
        var s = Strike(0, new(), manaCost: 10, ownCooldown: (name, value));
        Assert.Equal(1, s.SkillUsesLeft(Id, 0));
        Assert.NotEmpty(s.Handle(Use(), 0));
        s.Handle(Release, .01);
        Assert.Equal(990, s.PlayerMana);
        // Outside the existing 50 ms grace the skill must be refused without spending.
        Assert.Equal(0, s.SkillUsesLeft(Id, seconds - 0.1));
        Assert.Empty(s.Handle(Use(), seconds - SkillCooldownsPoe2.Grace - 0.01));
        Assert.Equal(990, s.PlayerMana);
        Assert.Equal(1, s.SkillUsesLeft(Id, seconds + .01));
        Assert.NotEmpty(s.Handle(Use(), seconds + .02));
        Assert.Equal(980, s.PlayerMana);
        Assert.NotEmpty(s.Handle(Use(), 2 * seconds));
        Assert.Equal(970, s.PlayerMana);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_held_channel_keeps_pulsing_but_the_next_press_requires_a_ready_use(bool channel)
    {
        var s = Strike(0, new(), manaCost: 5, cooldown: 6000, channel: channel);
        var hit = Convert.FromHexString("01A500" + Id.ToString("X8") + "0400FF0800001001000000C9000000C8");
        Assert.NotEmpty(s.Handle(hit, 0));
        for (int n = 1; n <= 66; n++) s.Tick(n / 30.0);
        int hits = (10000 - s.MonsterLife(0)) / 100;
        if (channel) Assert.True(hits >= 2, $"Got {hits} pulses");
        else Assert.Equal(1, hits);
        Assert.Equal(0, s.SkillUsesLeft(Id, 2.2));
        s.Handle(Release, 2.21);
        int mana = s.PlayerMana;
        Assert.Empty(s.Handle(hit, 2.22));
        Assert.Equal(mana, s.PlayerMana);
        Assert.NotEmpty(s.Handle(hit, 8.5));
    }

    const string PayInLife = "base_skill_cost_life_instead_of_mana_%";
    const string AtaluiStat = "gain_%_of_damage_as_physical_per_20_life_cost_up_to_40_%";
    const string CooldownRecoveryLife = "restore_%_life_on_skill_use_per_1000_ms_cooldown";

    static Poe2Gems.Gem Price(Poe2Gems.Gem gem, int cost, int ms = 0) =>
        gem with { Levels = [gem.Levels[0] with { Combat = gem.Levels[0].Combat! with { Mana = cost, CooldownMs = ms } }] };

    [Theory]
    [InlineData(19, 0)]
    [InlineData(20, 2)]
    [InlineData(60, 6)]
    [InlineData(400, 40)]
    [InlineData(500, 40)]
    public void Atalui_adds_physical_damage_once_per_full_twenty_life_paid_and_is_capped(int cost, int more)
    {
        var sup = Support(4079, new() { [PayInLife] = 100, [AtaluiStat] = 2 });
        var s = Session(Price(Nova(), cost), [sup], life: 1000, monsters: [Target()]);
        Cast(s);
        Assert.Equal(1000 - cost, s.PlayerLife);
        Assert.Equal(400, s.PlayerMana);
        Assert.Equal(100 + more, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void Atalui_uses_the_final_cost_and_obeys_damage_exclusions()
    {
        var sup = Support(4079, new() { [PayInLife] = 100, [AtaluiStat] = 2 }, cost: 150);
        var s = Session(Price(Nova(), 40), [sup, Support(5000, new() { ["deal_no_physical_damage"] = 1 })],
            life: 1000, monsters: [Target()]);
        Cast(s);
        Assert.Equal(940, s.PlayerLife);
        Assert.Equal(100, 10000 - s.MonsterLife(0));
        var attack = Strike(0, new() { [PayInLife] = 100, [AtaluiStat] = 2 }, manaCost: 60);
        Assert.Equal(106, Swing(attack));
        Assert.Equal(940, attack.PlayerLife);
    }

    [Fact]
    public void Attacks_spend_one_use_and_do_not_charge_again_during_cooldown()
    {
        var s = Strike(0, new() {["support_double_number_of_cooldown_uses"] = 1, ["base_cooldown_speed_+%_final"] = -50},
            manaCost: 20, cooldown: 3000);
        Assert.Equal(2, s.SkillUsesLeft(Id, 0));
        Assert.NotEmpty(s.Handle(Use(), 0));
        s.Handle(Release, 0.01);
        Assert.Equal(1, s.SkillUsesLeft(Id, 1));
        Assert.NotEmpty(s.Handle(Use(), 1.1));
        s.Handle(Release, 1.11);
        Assert.Equal(0, s.SkillUsesLeft(Id, 2.2));
        Assert.Empty(s.Handle(Use(), 2.2));
        Assert.Equal(960, s.PlayerMana);
        Assert.Equal(0, s.SkillUsesLeft(Id, 5.8));
        Assert.Equal(1, s.SkillUsesLeft(Id, 6.01));
        Assert.Equal(2, s.SkillUsesLeft(Id, 12.01));
    }

    [Fact]
    public void Attacks_without_enough_life_do_not_spend_a_cooldown()
    {
        var s = Strike(0, new() { [PayInLife] = 100 }, manaCost: 1000, cooldown: 3000);
        Assert.Empty(s.Handle(Use(), 0));
        Assert.Equal(1, s.SkillUsesLeft(Id, 0));
        Assert.Equal(1000, s.PlayerLife);
    }

    [Theory]
    [InlineData(0, 900)]
    [InlineData(2000, 920)]
    [InlineData(6000, 960)]
    public void Second_wind_III_heals_only_on_successful_cooldown_spend(int ms, int after)
    {
        var m = Support(4199, new() { [CooldownRecoveryLife] = 1, ["base_cooldown_speed_+%_final"] = -40 });
        var s = Session(Spell(mana: 100, ms: ms), [m, Support(4078, new() { [PayInLife] = 100 })], life: 1000);
        Assert.NotEmpty(s.Handle(Use(), 0));
        s.Handle(Release, 0.01);
        Assert.Equal(after, s.PlayerLife);
        if (ms == 0) return;
        Assert.Empty(s.Handle(Use(), 1));
        Assert.Equal(after, s.PlayerLife);
    }

    [Fact]
    public void Second_wind_III_heals_only_once_on_an_attack()
    {
        var s = Strike(0, new() { [PayInLife] = 100, [CooldownRecoveryLife] = 1 }, manaCost: 100, cooldown: 6000);
        Assert.Equal(100, Swing(s));
        Assert.Equal(960, s.PlayerLife);
        Assert.Empty(s.Handle(Use(), 2.1));
        Assert.Equal(960, s.PlayerLife);
    }
}
