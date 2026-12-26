using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Wave 95: flask and charm charges, a use's recovery with its mods, charms' triggers, and the endurance,
/// frenzy and power charges' limits, sources and loss on death.</summary>
public class FlaskRulesPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly byte[] PunchZombie = Convert.FromHexString("01A500000001020400FF08000010010000" + "00D2" + "000000C8");
    const uint FlaskBar = 12;

    // The data's values (data/poe2/item-types.json): Lesser Life Flask, Lesser Mana Flask, Thawing Charm, Ruby Charm.
    static readonly Poe2Items.FlaskValues Life1 = new(1, 50, 0, 30, 60, 10);
    static readonly Poe2Items.FlaskValues Mana1 = new(2, 0, 50, 20, 60, 10);
    static readonly Poe2Items.FlaskValues Thawing = new(3, 0, 0, 30, 40, 40, [new("utility_charm_freeze_immunity", [])]);

    static readonly Poe2Items.ItemType LifeFlask = new(Poe2Items.LesserLifeFlask, 2623, "Lesser Life Flask", 2593649162, 1, 2, 1, 36521,
        ["Base", "Flask"], Flask: Life1);
    static readonly Poe2Items.ItemType ManaFlask = new(Poe2Items.LesserManaFlask, 2632, "Lesser Mana Flask", 2132925928, 1, 2, 1, 36530,
        ["Base", "Flask"], Flask: Mana1);
    static readonly Poe2Items.ItemType ThawingCharm = new("Metadata/Items/Flasks/FourCharm1", 2641, "Thawing Charm", 2506860582, 1, 1, 12, 54965,
        ["Base", "Flask"], Flask: Thawing,
        Implicits: [new("CharmImplicitUseOnFreeze1", 26281, [new("local_flask_use_on_affected_by_freeze", 1, 1)])]);
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types = new Dictionary<string, Poe2Items.ItemType>
    {
        [LifeFlask.Id] = LifeFlask, [ManaFlask.Id] = ManaFlask, [ThawingCharm.Id] = ThawingCharm,
    };

    static Dictionary<string, int> S(params (string Id, int Value)[] stats) => stats.ToDictionary(s => s.Id, s => s.Value);

    // ---- Kills -----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(MonsterRarity.Normal, 0.5, 0.5)]
    [InlineData(MonsterRarity.Magic, 2, 1)]
    [InlineData(MonsterRarity.Rare, 10, 2.5)]
    [InlineData(MonsterRarity.Unique, 40, 10)]
    public void A_kill_gives_charges_by_power_and_rarity(MonsterRarity rarity, double flask, double charm)
    {
        Assert.Equal(flask, Poe2FlaskRules.FlaskChargesOnKill(rarity));
        Assert.Equal(charm, Poe2FlaskRules.CharmChargesOnKill(rarity));
    }

    [Fact]
    public void Charges_gained_add_up_and_the_killing_blow_support_multiplies()
    {
        var player = S(("flask_charges_gained_+%", 20), ("life_flask_charges_gained_+%", 10), ("charm_charges_gained_+%", 50));
        Assert.Equal(1.6, Poe2FlaskRules.ChargeGainFactor(Poe2FlaskRules.Kind.Life, S(("local_charges_added_+%", 30)), player), 6);
        Assert.Equal(1.2, Poe2FlaskRules.ChargeGainFactor(Poe2FlaskRules.Kind.Mana, null, player), 6);
        Assert.Equal(1.5, Poe2FlaskRules.ChargeGainFactor(Poe2FlaskRules.Kind.Charm, null, player), 6);
        Assert.Equal(1.2 * 1.5, Poe2FlaskRules.ChargeGainFactor(Poe2FlaskRules.Kind.Mana, null, player,
            S(("support_mana_flask_charges_gained_+%_final_from_killing_blow", 50))), 6);
    }

    // ---- A use -----------------------------------------------------------------------------------------------------

    [Fact]
    public void A_plain_flask_recovers_its_base_over_its_time()
    {
        var use = Poe2FlaskRules.UseOf(Life1, 0, null, null);
        Assert.Equal((60, 10, 50.0, 0.0, 3.0, 0.0), (use.MaxCharges, use.PerUse, use.Life, use.Mana, use.Seconds, use.Instant));
    }

    [Fact]
    public void The_flask_mods_change_the_amount_time_charges_and_instant_share()
    {
        // Opaque 45 %, quality 20, Dense 50 % speed, Simmering 20 % instant, Apprentice −15 % charges used, Wide +30 %.
        var local = S(("local_flask_amount_to_recover_+%", 45), ("local_flask_recovery_speed_+%", 50),
            ("local_flask_recovery_amount_%_to_recover_instantly", 20), ("local_charges_used_+%", -15), ("local_max_charges_+%", 30));
        var use = Poe2FlaskRules.UseOf(Life1, 20, local, S(("flask_life_to_recover_+%", 10)));
        Assert.Equal(78, use.MaxCharges);
        Assert.Equal(8, use.PerUse);                 // 10 × 0.85, rounded down
        Assert.Equal(87.5, use.Life, 6);             // 50 × (100 + 20 + 45 + 10) %
        Assert.Equal(2.0, use.Seconds, 6);           // 3 s / 1.5
        Assert.Equal(0.2, use.Instant, 6);
    }

    [Fact]
    public void Seething_is_instant_at_half_and_low_life_prefixes_need_low_life()
    {
        var seething = S(("local_flask_recovers_instantly", 1), ("local_flask_amount_to_recover_+%", -50));
        var use = Poe2FlaskRules.UseOf(Life1, 0, seething, null);
        Assert.Equal((25.0, 1.0), (use.Life, use.Instant));

        var prudent = S(("local_flask_amount_to_recover_+%_when_on_low_life", 60));
        Assert.Equal(50, Poe2FlaskRules.UseOf(Life1, 0, prudent, null, lowLife: false).Life);
        Assert.Equal(80, Poe2FlaskRules.UseOf(Life1, 0, prudent, null, lowLife: true).Life);
        Assert.Equal(1.0, Poe2FlaskRules.UseOf(Life1, 0, null, S(("life_flask_recovery_is_instant_while_on_low_life", 1)), lowLife: true).Instant);
    }

    [Fact]
    public void The_costs_prefixes_take_the_other_pool()
    {
        var impairing = S(("local_flask_life_to_recover_+%", 61), ("local_flask_removes_%_of_life_recovery_from_mana_on_use", 15));
        var use = Poe2FlaskRules.UseOf(Life1, 0, impairing, null);
        Assert.Equal(80.5, use.Life, 6);
        Assert.Equal(80.5 * 0.15, use.ManaCost, 6);
        Assert.Equal(0, use.LifeCost);
    }

    [Fact]
    public void A_charms_duration_has_its_mods_quality_and_the_players()
    {
        var use = Poe2FlaskRules.UseOf(Thawing, 10, S(("local_charm_duration_+%", 20)), S(("charm_duration_+%", 10)));
        Assert.Equal(3 * 1.4, use.CharmSeconds, 6);
        Assert.Equal(40, use.PerUse);
        Assert.Equal(0, use.Life);
    }

    [Fact]
    public void The_charm_implicits_name_their_triggers()
    {
        Assert.Equal(Poe2FlaskRules.CharmTrigger.Frozen, Poe2FlaskRules.TriggerOf(S(("local_flask_use_on_affected_by_freeze", 1))));
        Assert.Equal(Poe2FlaskRules.CharmTrigger.Stunned, Poe2FlaskRules.TriggerOf(S(("local_flask_use_on_stunned", 1))));
        Assert.Equal(Poe2FlaskRules.CharmTrigger.KilledRareOrUnique,
            Poe2FlaskRules.TriggerOf(S(("local_flask_use_on_killing_rare_or_unique_enemy", 1))));
        Assert.Equal(Poe2FlaskRules.CharmTrigger.Cursed, Poe2FlaskRules.TriggerOf(S(("local_charm_trigger_when_cursed", 1))));
        Assert.Equal(Poe2FlaskRules.CharmTrigger.Stunned, Poe2FlaskRules.TriggerOf(PlayerAilmentPoe2.HeavyStun));
        Assert.Equal([PlayerAilmentPoe2.Freeze], Poe2FlaskRules.ImmunitiesOf("utility_charm_freeze_immunity"));
    }

    // ---- Charge limits ---------------------------------------------------------------------------------------------

    [Fact]
    public void The_charge_maximum_and_duration_come_from_the_stats()
    {
        var stats = S(("max_frenzy_charges", 2), ("charge_duration_+%", 20), ("base_frenzy_charge_duration_+%", 30));
        int Stat(string id) => stats.GetValueOrDefault(id);
        Assert.Equal(2, SkillChargesPoe2.AddedMaximumOf(ChargeTypePoe2.Frenzy, Stat));
        Assert.Equal(0, SkillChargesPoe2.AddedMaximumOf(ChargeTypePoe2.Power, Stat));
        Assert.Equal(15 * 1.5, SkillChargesPoe2.SecondsOf(ChargeTypePoe2.Frenzy, Stat), 6);
        Assert.Equal(15 * 1.2, SkillChargesPoe2.SecondsOf(ChargeTypePoe2.Power, Stat), 6);
    }

    // ---- The session -----------------------------------------------------------------------------------------------

    static InstanceSessionPoe2 Session(MonsterRarity rarity = MonsterRarity.Normal, IEnumerable<SavedItem>? items = null, bool flasks = true)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, [.. MonsterObjectPoe2.BaseComponents]);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(210, 200, 1, MonsterObjectPoe2.BaseComponents) { Rarity = rarity }, variety);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, Skills: WarriorSkills),
            monsters: [zombie], random: new Random(1), itemTypes: Types, items: items, startingFlasks: flasks);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    [Fact]
    public void A_kill_restores_life_and_mana_once_in_addition_to_regeneration()
    {
        var baseline = Session();
        var rewarded = Session();
        rewarded.BonusPlayerStats["base_life_gained_on_enemy_death"] = 5;
        rewarded.BonusPlayerStats["base_mana_gained_on_enemy_death"] = 7;
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        foreach (var session in new[] { baseline, rewarded })
        {
            typeof(InstanceSessionPoe2).GetField("_playerLife", flags)!.SetValue(session, 20);
            typeof(InstanceSessionPoe2).GetField("_playerMana", flags)!.SetValue(session, 10);
            Kill(session);
            session.Tick(2);
        }
        Assert.Equal(baseline.PlayerLife + 5, rewarded.PlayerLife);
        Assert.Equal(baseline.PlayerMana + 7, rewarded.PlayerMana);
    }

    static List<byte[]> Kill(InstanceSessionPoe2 session)
    {
        session.Handle(PunchZombie, 0);
        session.Handle(InstanceCombatPoe2Tests.Release, 0);
        return [.. session.Tick(1)];
    }

    [Fact]
    public void Charges_have_the_maximum_and_duration_of_the_stats()
    {
        var session = Session();
        session.BonusPlayerStats["max_power_charges"] = 2;
        session.BonusPlayerStats["power_charge_duration_+%"] = 100;
        session.GainCharges(ChargeTypePoe2.Power, 9, 0);
        Assert.Equal(5, session.Charges(ChargeTypePoe2.Power, 0));
        Assert.Equal(5, session.Charges(ChargeTypePoe2.Power, 29.9));
        Assert.Equal(0, session.Charges(ChargeTypePoe2.Power, 30.1));
        session.GainCharges(ChargeTypePoe2.Frenzy, 9, 0);
        Assert.Equal(3, session.Charges(ChargeTypePoe2.Frenzy, 1));      // Character.ot's 3
        Assert.Equal(0, session.Charges(ChargeTypePoe2.Frenzy, 15.1));   // 15 s
    }

    [Fact]
    public void A_kill_with_an_on_kill_chance_gives_the_charge()
    {
        var session = Session();
        session.BonusPlayerStats["add_power_charge_on_kill_%_chance"] = 100;
        Kill(session);
        Assert.Equal(1, session.Charges(ChargeTypePoe2.Power, 1));
        Assert.Equal(0, session.Charges(ChargeTypePoe2.Frenzy, 1));
    }

    [Fact]
    public void One_more_charge_and_maximum_charges_on_gain()
    {
        var session = Session();
        session.BonusPlayerStats["chance_to_gain_1_more_frenzy_charge_%"] = 100;
        session.GainCharges(ChargeTypePoe2.Frenzy, 1, 0);
        Assert.Equal(2, session.Charges(ChargeTypePoe2.Frenzy, 0));
        session.BonusPlayerStats["gain_maximum_endurance_charges_on_endurance_charge_gained_%_chance"] = 100;
        session.GainCharges(ChargeTypePoe2.Endurance, 1, 0);
        Assert.Equal(3, session.Charges(ChargeTypePoe2.Endurance, 0));
    }

    [Fact]
    public void Death_takes_every_charge()
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var attack = new Poe2Monsters.Attack(500, 500, 2000, 7, 21391, 26777);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(205, 200, 20, MonsterObjectPoe2.BaseComponents), variety, null, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, Skills: WarriorSkills),
            monsters: [zombie], random: new Random(1));
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        session.GainCharges(ChargeTypePoe2.Endurance, 2, 0);
        session.Tick(0);
        session.Tick(1);                       // the zombie's hit kills
        Assert.Equal(0, session.PlayerLife);
        Assert.Equal(0, session.Charges(ChargeTypePoe2.Endurance, 1));
    }

    [Fact]
    public void A_charm_triggers_on_its_ailment_once_while_its_effect_lasts()
    {
        var session = Session(items: [new SavedItem(FlaskBar, 2, 0, ThawingCharm.Hash, 1)], flasks: false);
        Assert.Empty(session.OnPlayerAilment(PlayerAilmentPoe2.Freeze, 1));   // the switch is off by default
        session.CharmTriggers = true;
        Assert.Empty(session.OnPlayerAilment(PlayerAilmentPoe2.Shock, 1));    // not its trigger

        var used = session.OnPlayerAilment(PlayerAilmentPoe2.Freeze, 1);

        Assert.Contains(used, m => Convert.ToHexString(m, 0, 2) == "00DE");
        Assert.Equal(0, session.Flasks.Single().Item.Charges);
        Assert.True(session.CharmActive(2, 0, 3.9));
        Assert.True(session.PlayerAilmentImmune(PlayerAilmentPoe2.Freeze, 3.9));
        Assert.False(session.PlayerAilmentImmune(PlayerAilmentPoe2.Freeze, 4.1));
        Assert.Empty(session.OnPlayerAilment(PlayerAilmentPoe2.Freeze, 2));   // no charges, effect on
    }

    [Fact]
    public void A_charm_is_not_used_by_hand_and_kills_refill_it_by_half_power()
    {
        var session = Session(MonsterRarity.Unique, items: [new SavedItem(FlaskBar, 2, 0, ThawingCharm.Hash, 1)], flasks: false);
        session.CharmTriggers = true;
        session.OnPlayerAilment(PlayerAilmentPoe2.Freeze, 0);
        Assert.Equal(0, session.Flasks.Single().Item.Charges);
        Assert.Empty(session.Handle(Convert.FromHexString("008C0000000002"), 0));   // its slot pressed

        Kill(session);                                                               // a unique: Power 20, half is 10

        Assert.Equal(10, session.Flasks.Single().Item.Charges);
    }

    // ---- Skills that grant charges ---------------------------------------------------------------------------------

    // A melee strike gem (as AttackSkillsPoe2Tests' Heavy Strike) whose effect carries `stats`, in slot 0 of an unarmed
    // Warrior, against one still monster of `life` life at (201, 200).
    static InstanceSessionPoe2 WithStrike(Dictionary<string, int> stats, int life, MonsterRarity rarity = MonsterRarity.Normal, int multiplier = 30000)
    {
        const int row = 9002;
        var gem = new Poe2Gems.Gem($"Metadata/Items/Gems/SkillGem{row}", row, "Charge Strike", row, row, row, 1, Poe2Gems.SkillKind, 1, 100, 0, 0,
            new Poe2Gems.Effect(row, "Charge Strike", row, "Charge Strike", "Charge Strike", Sets: [new("ChargeStrike", [], stats)]),
            [new Poe2Gems.Level(1, 1, [1], new(0, 0, [new(multiplier, 0, Stun: 500)]))],
            SkillTypes: ["Attack", "MeleeSingleTarget", "Melee"]);
        int[] gems = [Poe2Gems.Encode(row, 1, 0)];
        var table = new Poe2Gems([gem], []);
        var warrior = Poe2Classes.Of(CharacterClass.Warrior);
        var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(warrior, null), 0);
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6,
            Skills: [.. Poe2StartingSkills.For(warrior), .. InstanceGemsPoe2.Skills(table, gems, hand)]);
        var monster = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(201, 200, (uint)life, MonsterObjectPoe2.BaseComponents) { Rarity = rarity });
        var session = new InstanceSessionPoe2(player, monsters: [monster], random: new Random(1), gems: gems, gemTable: table);
        session.Handle(AreaGenerated, 0);
        return session;
    }

    static byte[] UseOn(uint skill, uint target, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF08" + target.ToString("X8") + x.ToString("X8") + y.ToString("X8"));

    [Theory]
    [InlineData(MonsterRarity.Normal, 1)]
    [InlineData(MonsterRarity.Rare, 2)]
    public void Killing_palms_kill_grants_power_charges_by_rarity(MonsterRarity rarity, int expected)
    {
        var session = WithStrike(new()
        {
            ["skill_grant_X_power_charges_against_normal_and_magic_monsters"] = 1,
            ["skill_grant_X_power_charges_against_rare_monsters"] = 2,
            ["skill_grant_X_power_charges_against_unique_monsters"] = 3,
        }, life: 1, rarity);

        session.Handle(UseOn(InstanceGemsPoe2.FirstGemSkillId, session.MonsterId(0), 201, 200), 0);
        session.Tick(1);

        Assert.Equal(0, session.MonsterLife(0));
        Assert.Equal(expected, session.Charges(ChargeTypePoe2.Power, 1));
    }

    [Fact]
    public void A_heavy_stun_by_an_enduring_impact_skill_grants_an_endurance_charge()
    {
        var session = WithStrike(new() { ["chance_to_gain_endurance_charge_on_heavy_stunning_non_unique_enemy_%"] = 100 }, life: 40);

        session.Handle(UseOn(InstanceGemsPoe2.FirstGemSkillId, session.MonsterId(0), 201, 200), 0);
        session.Tick(0.4);
        session.Tick(0.5);

        Assert.True(session.MonsterHeavyStunned(0, 0.5));
        Assert.Equal(1, session.Charges(ChargeTypePoe2.Endurance, 0.5));
    }

    [Fact]
    public void A_skill_that_cannot_generate_a_type_grants_none()
    {
        var session = WithStrike(new()
        {
            ["skill_grant_X_power_charges_against_normal_and_magic_monsters"] = 1,
            ["skill_cannot_generate_power_charges"] = 1,
        }, life: 1);

        session.Handle(UseOn(InstanceGemsPoe2.FirstGemSkillId, session.MonsterId(0), 201, 200), 0);
        session.Tick(1);

        Assert.Equal(0, session.Charges(ChargeTypePoe2.Power, 1));
    }

    [Fact]
    public void A_flask_generates_charges_per_minute()
    {
        var session = Session();
        session.BonusPlayerStats["generate_x_charges_for_life_flasks_per_minute"] = 60;
        session.Handle(Convert.FromHexString("008C0000000000"), 0);   // 60 → 50
        session.Tick(0.5);
        session.Tick(5.5);
        Assert.Equal(55, session.Flasks.Single(f => f.X == 0).Item.Charges);
        Assert.Equal(60, session.Flasks.Single(f => f.X == 1).Item.Charges);
    }
}
