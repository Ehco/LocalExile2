using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    const string Vitality = "support_vitality_life_regeneration_rate_per_minute_%";
    const string Precision = "support_precision_accuracy_rating_+%";
    const string Clarity = "support_clarity_mana_regeneration_rate_+%";
    const string Herbalism = "support_herbalism_life_recovery_+%_from_life_flasks";
    const string Cannibalism = "support_cannibalism_recover_%_maximum_life_on_kill";

    static Poe2Gems.Gem AuraSupport(int row, string stat, int value, int spirit, string[]? types = null) =>
        Support(row, new() { [stat] = value }, types ?? ["Persistent", "Buff", "AND"]) with
        { Levels = [new(1, (uint)(15000 + row), [(uint)(20000 + row)], new(0, 0, []) { Spirit = spirit })] };

    static InstanceSessionPoe2 Aura(Poe2Gems.Gem[] supports, int spirit = 100, bool lifetap = true,
        bool kill = false, bool rules = false, Poe2Monster? attacker = null, int thorns = 0)
    {
        string[] types = ["Persistent", "Buff", "Herald", "Fire"];
        var herald = new Poe2Gems.Gem("Metadata/Items/Gem/HeraldOfAshPlayer", 542, "Herald", 542, 542, 542, 3,
            Poe2Gems.SkillKind, 1, 0, 0, 100, new(542, "HeraldOfAshPlayer", 542, "HeraldOfAshPlayer", "Herald", Types: types),
            [new(1, 1, [1], new(0, 0, []) { Spirit = 30 })], SkillTypes: types);
        var gem = kill ? Nova() : Spell(100);
        if (kill) gem = gem with { Levels = [gem.Levels[0] with { Combat = gem.Levels[0].Combat! with { Mana = 100 } }] };
        var pay = Support(4078, new() { ["base_skill_cost_life_instead_of_mana_%"] = 100 });
        var table = new Poe2Gems([gem, herald, pay, .. supports], []) { Triggers = SyntheticTriggers() };
        var saved = new List<int> { Poe2Gems.Encode(gem.Row, 1, 0), Poe2Gems.Encode(542, 1, 1) };
        if (lifetap) saved.Add(Poe2Gems.EncodeSupport(pay.Row, 1, 0, 0));
        saved.AddRange(supports.Select((s, k) => Poe2Gems.EncodeSupport(s.Row, 1, 1, k)));
        var witch = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
        var player = new PlayerObjectPoe2(200, 200, Life: 1000, Mana: 1000, ClassRow: 1,
            Skills: [.. witch, .. InstanceGemsPoe2.Skills(table, saved, InstanceGemsPoe2.HandOf(witch))]);
        var life = new Poe2Items.ItemType(Poe2Items.LesserLifeFlask, 2623, "Lesser Life Flask", 2593649162, 1, 2, 1, 36521,
            ["Base", "Flask"], Flask: new(1, 50, 0, 30, 60, 10));
        var s = new InstanceSessionPoe2(player, random: new Random(1), gems: saved, gemTable: table,
            monsters: attacker is not null ? [attacker] : kill ? [Target(life: 10)] : [], startingFlasks: true,
            passiveNodes: ThornPassive(thorns), passives: thorns > 0 ? [Poe2Passives.Encode(99, 0)] : null,
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [life.Id] = life })
            { BonusSpirit = spirit, CombatRules = rules };
        s.Handle(Ready, 0);
        s.OverrideSkill("test_skill", new SkillBehaviourPoe2((_, _) => []));
        s.Tick(0);
        return s;
    }

    [Fact]
    public void Spirit_accounts_for_accepted_supports_only_and_rechecks_after_gear_changes()
    {
        var s = Aura([AuraSupport(4149, Vitality, 60, 20), AuraSupport(4249, Precision, 30, 10)], 59);
        Assert.Empty(s.ActivePersistent);
        double accuracy = s.PlayerAccuracy(0);
        s.BonusSpirit = 60;
        s.Tick(1);
        Assert.Equal([Id + 1], s.ActivePersistent);
        Assert.Equal(60, s.SpiritReserved);
        Assert.Equal(accuracy * 1.3, s.PlayerAccuracy(1), 6);
        s.BonusSpirit = 59;
        s.Tick(2);
        Assert.Equal(0, s.SpiritReserved);
        Assert.Equal(accuracy, s.PlayerAccuracy(2));
        s.BonusSpirit = 60;
        s.Tick(3);
        Assert.Equal(60, s.SpiritReserved);
        var refused = Aura([AuraSupport(4249, Precision, 30, 10, ["Bow"])], 30);
        Assert.Equal(30, refused.SpiritReserved);
        Assert.Equal(accuracy, refused.PlayerAccuracy(0));
    }

    [Theory]
    [InlineData(false, 60, 20)]
    [InlineData(true, 60, 20)]
    [InlineData(false, 120, 40)]
    [InlineData(true, 120, 40)]
    public void Vitality_heals_only_while_active_and_does_not_require_optional_combat_rules(bool rules, int amount, int cost)
    {
        var s = Aura([AuraSupport(cost == 20 ? 4149 : 4150, Vitality, amount, cost)], rules: rules);
        Assert.NotEmpty(s.Handle(Use(), 0));
        s.Handle(Release, 0.01);
        Assert.Equal(900, s.PlayerLife);
        s.Tick(1);
        Assert.Equal(900 + amount / 6, s.PlayerLife);
        s.Handle(Use(Id + 1), 1);
        s.Handle(Release, 1.01);
        Assert.Empty(s.ActivePersistent);
        s.Tick(2);
        Assert.Equal(900 + amount / 6, s.PlayerLife);
        s.Handle(Use(Id + 1), 2);
        s.Handle(Release, 2.01);
        s.Tick(3);
        Assert.Equal(900 + 2 * (amount / 6), s.PlayerLife);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Clarity_modifies_only_passive_mana_regeneration(bool rules)
    {
        var s = Aura([AuraSupport(4336, Clarity, 50, 20)], 50, lifetap: false, rules: rules);
        Assert.NotEmpty(s.Handle(Use(), 0));
        s.Handle(Release, 0.01);
        Assert.Equal(900, s.PlayerMana);
        s.Tick(1);
        Assert.Equal(900 + (int)(1000 * InstanceSessionPoe2.ManaRegenPerSecond * 1.5), s.PlayerMana);
        Assert.Equal(1000, s.PlayerLife);
    }

    [Theory]
    [InlineData(45, 965)]
    [InlineData(44, 950)]
    public void Herbalism_is_added_to_life_flask_recovery_when_its_reservation_fits(int spirit, int life)
    {
        var s = Aura([AuraSupport(4151, Herbalism, 30, 15)], spirit);
        Assert.NotEmpty(s.Handle(Use(), 0));
        s.Handle(Release, 0.01);
        Assert.NotEmpty(s.Handle(Convert.FromHexString("008C0000000000"), 0.02));
        s.Tick(3.1);
        Assert.Equal(life, s.PlayerLife);
    }

    [Theory]
    [InlineData(45, 920)]
    [InlineData(44, 900)]
    public void Cannibalism_recovers_max_life_once_on_a_player_kill(int spirit, int life)
    {
        var s = Aura([AuraSupport(4153, Cannibalism, 2, 15)], spirit, kill: true);
        Cast(s);
        Assert.Equal(0, s.MonsterLife(0));
        Assert.Equal(life, s.PlayerLife);
        s.Tick(2);
        Assert.Equal(life, s.PlayerLife);
    }
}
