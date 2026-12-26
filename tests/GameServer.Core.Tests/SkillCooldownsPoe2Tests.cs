using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Wave 83: the skills' cooldowns and stored uses (the record's cooldown and stats the client needs, the
/// server's copy of the client's cooldown records, the supports' and the player's recovery) and the charges skills
/// consume. Static work, not tried live.</summary>
public class SkillCooldownsPoe2Tests
{
    static Poe2Gems.Combat Combat(int cooldownMs, int uses = 0) => new(0, 0, [new(0, 0)], 5, CooldownMs: cooldownMs, Uses: uses);

    static SkillModifiers Supports(params (string Stat, int Value)[] stats)
    {
        var m = new SkillModifiers();
        foreach (var (stat, value) in stats)
        {
            m.Stats[stat] = m.Stats.GetValueOrDefault(stat) + value;
            SupportsPoe2.ApplyStat(m, stat, value);
        }
        return m;
    }

    // ---- The cooldown of a skill ---------------------------------------------------------------------------------------

    [Fact]
    public void A_gem_levels_cooldown_is_its_GEPL_cooldown_and_stored_uses()
    {
        var c = SkillCooldownPoe2.Of(Combat(3000, 2));
        Assert.Equal((3000, 2, 0), (c.BaseMs, c.Uses, c.RecoveryPercent));
        Assert.Equal(1.0, c.Rate);
        Assert.False(SkillCooldownPoe2.Of(Combat(0)).HasCooldown);
        Assert.Equal(1, SkillCooldownPoe2.Of(Combat(4000, 0)).Uses);     // StoredUses 0 is one use
    }

    [Fact]
    public void Recovery_increases_add_up_with_the_players_and_more_multiplies_the_rate()
    {
        var c = SkillCooldownPoe2.Of(Combat(2000), Supports(("base_cooldown_speed_+%", 30)), playerRecoveryPercent: 20);
        Assert.Equal(50, c.RecoveryPercent);
        Assert.Equal(1.5, c.Rate);
        var more = SkillCooldownPoe2.Of(Combat(2000), Supports(("base_cooldown_speed_+%", 50), ("base_cooldown_speed_+%_final", 20)));
        Assert.Equal(80, more.RecoveryPercent);                              // 1.5 × 1.2
        Assert.Equal(0, SkillCooldownPoe2.Of(Combat(2000), playerRecoveryPercent: -150).Rate);   // stalls, no negative rate
    }

    [Fact]
    public void Hourglass_gives_a_skill_without_a_cooldown_its_own_and_the_fixed_and_override_stats_win()
    {
        var hourglass = Supports(("support_hourglass_display_cooldown_time_ms", 10_000));
        Assert.Equal(10_000, SkillCooldownPoe2.Of(Combat(0), hourglass).BaseMs);
        Assert.Equal(2000, SkillCooldownPoe2.Of(Combat(2000), hourglass).BaseMs);   // the skill's own stays
        Assert.Equal(4000, SkillCooldownPoe2.Of(Combat(9000), skillStats: new Dictionary<string, int> { ["skill_cooldown_is_4_seconds"] = 1 }).BaseMs);
        Assert.Equal(1500, SkillCooldownPoe2.Of(Combat(9000), skillStats: new Dictionary<string, int> { ["skill_cooldown_time_override_ms"] = 1500 }).BaseMs);
        var added = SkillCooldownPoe2.Of(Combat(3000, 1), Supports(("base_cooldown_modifier_ms", -500), ("base_added_cooldown_count", 1)));
        Assert.Equal((2500, 2), (added.BaseMs, added.Uses));
    }

    [Fact]
    public void The_record_stats_are_the_uses_and_the_recovery_the_client_reads()
    {
        var c = new SkillCooldownPoe2(3000, 2, 25);
        (uint uses, uint total, uint speed) = Poe2Build.Is101 ? (0x4252u, 0x4253u, 0xc7du)
            : Poe2Build.Is100 ? (0x4251u, 0x4252u, 0xc7cu) : (0x437du, 0x437eu, 0xc9au);
        Assert.Equal([(uses, 2), (total, 2), (speed, 25)], c.RecordStats());
        Assert.Equal([(uses, 1), (total, 1)], new SkillCooldownPoe2(3000, 1, 0).RecordStats());
        Assert.Empty(SkillCooldownPoe2.None.RecordStats());
    }

    [Fact]
    public void The_skill_records_third_u32_is_the_cooldown()
    {
        var w = new BlobWriter();
        ActorSkillsPoe2.WriteRecord(w, new GrantedSkillPoe2(0x112, 7, 9, CooldownMs: 3000));
        var b = w.ToArray();
        // u32 id, u8 source, (u8, u32 GEPL), (u8, u32 GESSPL), u8 flags, u8 supports, then u32, u32, u32 cooldown, u8.
        Assert.Equal(0u, BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(17)));
        Assert.Equal(3000u, BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(25)));
    }

    [Fact]
    public void A_gem_with_a_cooldown_carries_it_in_its_record_and_stats()
    {
        var gem = Gem(cooldownMs: 6000, uses: 2);
        var skill = InstanceGemsPoe2.Skill(gem, 1, 0)!;
        if (!InstanceGemsPoe2.CooldownsOnSkillBar) return;                 // Game_POE2_COOLDOWN_BAR=0 on this machine
        Assert.Equal(6000u, skill.CooldownMs);
        Assert.Contains((SkillCooldownPoe2.TotalCooldownCountStat, 2), skill.Stats!);
        Assert.Contains((SkillCooldownPoe2.BaseCooldownCountStat, 2), skill.Stats!);
        var plain = InstanceGemsPoe2.Skill(Gem(), 1, 0)!;
        Assert.Equal(0u, plain.CooldownMs);
        Assert.DoesNotContain(plain.Stats ?? [], s => s.Key == SkillCooldownPoe2.TotalCooldownCountStat);
    }

    // ---- The server's cooldown records -------------------------------------------------------------------------------

    [Fact]
    public void Uses_come_back_one_at_a_time_at_the_rate_they_were_spent_with()
    {
        var t = new SkillCooldownsPoe2();
        var c = new SkillCooldownPoe2(2000, 2, 100);                         // 2 s base, twice as fast: 1 s each
        Assert.True(t.TrySpend(1, c, 0));
        Assert.True(t.TrySpend(1, c, 0.2));
        Assert.False(t.TrySpend(1, c, 0.5));
        Assert.Equal(1.0, t.NextReady(1, 0.5));
        Assert.Equal(1, t.UsesLeft(1, c, 1.1));
        Assert.Equal(0, t.UsesLeft(1, c, 1.1) - 1);
        Assert.Equal(2, t.UsesLeft(1, c, 2.0));                              // the second from 1 s to 2 s
        // A use spent at a lower rate keeps it: the client's entry keeps its own rate.
        Assert.True(t.TrySpend(1, c with { RecoveryPercent = 0 }, 3));
        Assert.Equal(5.0, t.NextReady(1, 3));
    }

    [Fact]
    public void A_use_back_within_the_grace_is_taken_and_a_pause_holds_the_cooldown()
    {
        var t = new SkillCooldownsPoe2();
        var c = new SkillCooldownPoe2(1000, 1, 0);
        Assert.True(t.TrySpend(5, c, 0));
        Assert.False(t.Ready(5, c, 0.9));
        Assert.True(t.Ready(5, c, 1 - SkillCooldownsPoe2.Grace / 2));
        Assert.True(t.TrySpend(5, c, 0.98));
        Assert.Equal(1.98, t.NextReady(5, 0.98));
        t.Shift(0.5);                                                         // paused half a second
        Assert.False(t.Ready(5, c, 2.0));
        Assert.True(t.Ready(5, c, 2.48));
    }

    [Fact]
    public void A_stalled_use_never_comes_back_and_a_refund_gives_it_back()
    {
        var t = new SkillCooldownsPoe2();
        var stalled = new SkillCooldownPoe2(1000, 1, -100);
        Assert.True(t.TrySpend(3, stalled, 0));
        Assert.False(t.Ready(3, stalled, 100));
        Assert.Equal(double.PositiveInfinity, t.NextReady(3, 100));
        t.Refund(3, 100);
        Assert.True(t.Ready(3, stalled, 100));
        Assert.True(t.TrySpend(9, SkillCooldownPoe2.None, 0));               // no cooldown: always
        Assert.Null(t.NextReady(9, 0));
    }

    // ---- In the session ----------------------------------------------------------------------------------------------

    const uint GemId = InstanceGemsPoe2.FirstGemSkillId;

    static Poe2Gems.Gem Gem(int cooldownMs = 0, int uses = 0, IReadOnlyDictionary<string, int>? stats = null) =>
        new("Metadata/Items/Gems/SkillGemTestCooldown", 600, "Test", 0x11112222, 36, 36, 3, Poe2Gems.SkillKind, 1, 0, 0, 100,
            new Poe2Gems.Effect(36, "TestPlayer", 0x33334444, "test_cooldown", "Test", CastMs: 500, Types: ["Spell"],
                Sets: [new Poe2Gems.StatSet("TestPlayer", [], stats ?? new Dictionary<string, int>())]),
            [new Poe2Gems.Level(1, 100, [200], Combat(cooldownMs, uses))]);

    static Poe2Gems.Gem Recovery(int percent) =>
        new Poe2Gems.Gem("Metadata/Items/Gems/SupportGemTestRecovery", 4100, "Recovery", 0x51A2B3C4, 1100, 900, 1,
            Poe2Gems.SupportKind, 1, 0, 0, 100, new Poe2Gems.Effect(600, "SupportRecoveryPlayer", 0x51A2B3C5, null, null),
            [new Poe2Gems.Level(1, 19917, [25133], new Poe2Gems.Combat(0, 0, [new(0, 0)], 0))])
        {
            SupportData = new Poe2Supports.Support(4100, "Recovery", "SupportRecoveryPlayer", 1, 1, [], [], [], false, false,
                [new Poe2Supports.SupportLevel(1, 100, new Dictionary<string, int> { ["base_cooldown_speed_+%"] = percent })]),
        };

    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");

    static InstanceSessionPoe2 InWorld(Poe2Gems.Gem gem, Poe2Gems.Gem? support = null)
    {
        var table = new Poe2Gems(support is null ? [gem] : [gem, support], []);
        int[] gems = support is null ? [Poe2Gems.Encode(600, 1, 0)] : [Poe2Gems.Encode(600, 1, 0), Poe2Gems.EncodeSupport(4100, 1, 0, 0)];
        var witch = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50, Mana: 400, ClassRow: 1,
            Skills: [.. witch, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(witch))]);
        var session = new InstanceSessionPoe2(player, random: new Random(1), gems: gems, gemTable: table);
        session.Handle(AreaGenerated, 0);
        session.OverrideSkill("test_cooldown", new SkillBehaviourPoe2((_, _) => []));
        return session;
    }

    static byte[] UseAt(uint skill, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8"));

    static InstanceSessionPoe2 WithTimeSnap(uint mana)
    {
        var snap = new Poe2Gems.Gem("TimeSnap", 601, "Time Snap", 123, 37, 37, 4, Poe2Gems.SkillKind, 1, 0, 0, 0,
            new(37, "TimeSnapPlayer", 123, "time_snap", "Time Snap", CastMs: 600, Types: ["Spell", "Cooldown", "AttackInPlace"]),
            [new(1, 101, [201], new(0, 0, [], 20, CooldownMs: 40000, Uses: 1))]);
        var table = new Poe2Gems([Gem(20000, 2), snap], []);
        int[] saved = [Poe2Gems.Encode(600, 1, 0), Poe2Gems.Encode(601, 1, 1)];
        var player = new PlayerObjectPoe2(200, 200, Life: 100, Mana: mana, ClassRow: 1, Skills: InstanceGemsPoe2.Skills(table, saved));
        var session = new InstanceSessionPoe2(player, gems: saved, gemTable: table);
        session.Handle(AreaGenerated, 0);
        session.OverrideSkill("test_cooldown", new SkillBehaviourPoe2((_, _) => []) { Held = false });
        return session;
    }

    [Fact]
    public void Time_snap_restores_other_charges_on_completion_and_keeps_its_own_cooldown()
    {
        var s = WithTimeSnap(100);
        Assert.NotEmpty(s.Handle(UseAt(GemId, 10, 0), 0));
        Assert.NotEmpty(s.Handle(UseAt(GemId, 10, 0), 0.7));
        Assert.Equal(0, s.SkillUsesLeft(GemId, 1.5));
        Assert.NotEmpty(s.Handle(UseAt(GemId + 1, 10, 0), 1.5));
        Assert.Equal(70, s.PlayerMana);
        s.Tick(1.8);
        Assert.Equal(0, s.SkillUsesLeft(GemId, 1.8));
        s.Tick(2.2);
        Assert.Equal(2, s.SkillUsesLeft(GemId, 2.2));
        Assert.Equal(0, s.SkillUsesLeft(GemId + 1, 2.2));
        Assert.NotEmpty(s.Handle(UseAt(GemId, 10, 0), 2.3));
        Assert.Empty(s.Handle(UseAt(GemId + 1, 10, 0), 3.1));
        Assert.Equal(1, s.SkillUsesLeft(GemId, 3.1));
        Assert.Equal(1, s.SkillUsesLeft(GemId + 1, 42));
    }

    [Fact]
    public void Time_snap_with_insufficient_mana_does_not_restore_a_charge()
    {
        var s = WithTimeSnap(24);
        Assert.NotEmpty(s.Handle(UseAt(GemId, 10, 0), 0));
        Assert.Empty(s.Handle(UseAt(GemId + 1, 10, 0), 1));
        Assert.Equal(19, s.PlayerMana);
        s.Tick(2);
        Assert.Equal(1, s.SkillUsesLeft(GemId, 2));
        Assert.Equal(1, s.SkillUsesLeft(GemId + 1, 2));
    }

    [Fact]
    public void The_engine_refuses_a_use_on_cooldown_without_echo_or_cost()
    {
        var session = InWorld(Gem(cooldownMs: 4000));
        Assert.NotEmpty(session.Handle(UseAt(GemId, 10, 0), 0));
        int mana = session.PlayerMana;
        Assert.Empty(session.Handle(UseAt(GemId, 10, 0), 2));
        Assert.Equal(mana, session.PlayerMana);
        Assert.Equal(0, session.SkillUsesLeft(GemId, 3));
        Assert.NotEmpty(session.Handle(UseAt(GemId, 10, 0), 4.0));
    }

    [Fact]
    public void A_supports_cooldown_recovery_shortens_the_cooldown()
    {
        var session = InWorld(Gem(cooldownMs: 4000), Recovery(100));
        Assert.NotEmpty(session.Handle(UseAt(GemId, 10, 0), 0));
        Assert.Equal(2.0, session.CooldownEnds(GemId));
        Assert.Empty(session.Handle(UseAt(GemId, 10, 0), 1.5));
        Assert.NotEmpty(session.Handle(UseAt(GemId, 10, 0), 2.0));
    }

    [Fact]
    public void A_skill_that_consumes_charges_takes_them_and_the_buff_follows()
    {
        var session = InWorld(Gem(stats: new Dictionary<string, int> { ["lightning_strike_damage_+%_final_per_power_charge"] = 20 }));
        session.Buffs = new Poe2Buffs([new Poe2Buffs.Buff("power_charge", 32, false, 46, 0, false, [])]);
        var gained = session.GainCharges(ChargeTypePoe2.Power, 2, 0);
        Assert.Equal(["01EB"], gained.Select(m => Convert.ToHexString(m, 0, 2)));
        Assert.Equal(2, session.Charges(ChargeTypePoe2.Power, 0));
        var sent = session.Handle(UseAt(GemId, 10, 0), 1);
        Assert.Contains("01EC", sent.Select(m => Convert.ToHexString(m, 0, 2)));   // the buff goes with the last charge
        Assert.Equal(0, session.Charges(ChargeTypePoe2.Power, 1));
    }

    // ---- Charges -----------------------------------------------------------------------------------------------------

    [Fact]
    public void Charges_cap_at_the_maximum_refresh_on_gain_and_end_together()
    {
        var c = new SkillChargesPoe2();
        Assert.Equal(2, c.Gain(ChargeTypePoe2.Frenzy, 2, 0));
        Assert.Equal(3, c.Gain(ChargeTypePoe2.Frenzy, 5, 10));                // capped, the timer from 10 s
        Assert.Equal(3, c.Count(ChargeTypePoe2.Frenzy, 24.9));
        Assert.Equal(0, c.Count(ChargeTypePoe2.Frenzy, 25));
        c.Gain(ChargeTypePoe2.Power, 3, 0);
        Assert.Equal(1, c.Consume(ChargeTypePoe2.Power, 1, 1));
        Assert.Equal(2, c.Consume(ChargeTypePoe2.Power, int.MaxValue, 1));
        Assert.Equal(0, c.Count(ChargeTypePoe2.Power, 1));
        c.Gain(ChargeTypePoe2.Endurance, 1, 0);
        c.Shift(5);
        Assert.Equal(1, c.Count(ChargeTypePoe2.Endurance, 19));
    }

    [Theory]
    [InlineData("skill_consume_frenzy_charge_to_gain_skill_speed_+%_final", ChargeTypePoe2.Frenzy, 1)]
    [InlineData("skill_consume_power_charge_to_gain_critical_strike_chance_+%_final", ChargeTypePoe2.Power, 1)]
    [InlineData("consume_endurance_charges_on_use_to_recover_%_maximum_life_per_charge", ChargeTypePoe2.Endurance, int.MaxValue)]
    [InlineData("spiral_volley_damage_+%_final_per_frenzy_charge_consumed", ChargeTypePoe2.Frenzy, int.MaxValue)]
    [InlineData("mantra_of_illusions_bonus_illusions_when_consuming_power_charge", ChargeTypePoe2.Power, 1)]
    [InlineData("lightning_strike_damage_+%_final_per_power_charge", ChargeTypePoe2.Power, int.MaxValue)]
    [InlineData("flicker_strike_additional_flickers_from_power_charges", ChargeTypePoe2.Power, int.MaxValue)]
    [InlineData("ancestral_cry_duration_+%_final_per_removable_endurance_charge", ChargeTypePoe2.Endurance, int.MaxValue)]
    [InlineData("zero_projectiles_if_no_power_charges", ChargeTypePoe2.Power, int.MaxValue)]
    public void A_skills_stats_say_which_charges_it_consumes(string stat, ChargeTypePoe2 type, int most)
    {
        var consumed = SkillChargesPoe2.ConsumedBy([stat]);
        Assert.Equal(most, consumed[type]);
        Assert.Single(consumed);
    }

    [Theory]
    [InlineData("chance_to_gain_endurance_charge_on_armour_break_%")]
    [InlineData("consume_frenzy_power_and_endurance_charge_every_x_ms")]
    [InlineData("charge_mastery_skill_speed_+%_with_frenzy_charges")]
    [InlineData("skill_cannot_generate_power_charges")]
    [InlineData("power_charge_duration_+%")]
    [InlineData("consume_parry_debuff_on_hit_to_gain_X_frenzy_charges")]                // Disengage: a gain
    [InlineData("electric_spit_empowered_channel_consume_power_charge_per_X_ms")]       // Oil Barrage: a channel's drain
    public void Gains_drains_and_masteries_are_not_consumption(string stat) => Assert.Empty(SkillChargesPoe2.ConsumedBy([stat]));

    [Fact]
    public void A_support_that_forbids_consuming_wins_and_a_supports_scaling_stat_does_not_consume()
    {
        Assert.Empty(SkillChargesPoe2.ConsumedBy(["lightning_strike_damage_+%_final_per_power_charge"], ["cannot_consume_power_frenzy_endurance_charges"]));
        Assert.Empty(SkillChargesPoe2.ConsumedBy([], ["elemental_power_elemental_damage_+%_final_per_power_charge"]));
        Assert.Equal(1, SkillChargesPoe2.ConsumedBy([], ["support_consume_power_charge_to_gain_curse_duration_+%_final"])[ChargeTypePoe2.Power]);
    }
}
