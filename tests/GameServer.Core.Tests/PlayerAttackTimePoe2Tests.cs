using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The player's attack duration, hand and melee reach as the client takes them (Poe2AttackTime,
/// Poe2ClientReach; PORTING-POE2.md, "Hit timing from animation data", "The player", *The attack duration* and
/// *The player's melee reach*).</summary>
public class PlayerAttackTimePoe2Tests
{
    [Fact]
    public void Attack_timing_uses_the_clients_stat_rows()
    {
        Assert.Equal(Poe2Build.Is100 ? 0x11du : 0x11cu, Poe2AttackTime.MainHandAttackSpeedStat);
        Assert.Equal(Poe2Build.Is100 ? 0x11eu : 0x11du, Poe2AttackTime.OffHandAttackSpeedStat);
        Assert.Equal(Poe2Build.Is101 ? 0x1f16u : Poe2Build.Is100 ? 0x1f15u : 0x1f7bu, Poe2AttackTime.MainHandTotalBaseAttackDurationStat);
        Assert.Equal(Poe2Build.Is101 ? 0x1f17u : Poe2Build.Is100 ? 0x1f16u : 0x1f7cu, Poe2AttackTime.OffHandTotalBaseAttackDurationStat);
        Assert.Equal(Poe2Build.Is101 ? 0x4c3u : Poe2Build.Is100 ? 0x4c2u : 0x4ceu, Poe2AttackTime.OffHandMaximumAttackDistanceStat);
    }

    [Fact]
    public void Only_the_clients_hit_animation_rows_are_always_clamped()
    {
        Assert.True(Poe2AnimationClock.AlwaysClamped(5));
        // The two 1.0 ranges overlap. Check the union and both boundaries for each profile.
        int first = Poe2Build.Is101 ? 0xa6 : Poe2Build.Is100 ? 0xa5 : 0x92;
        for (int row = 0x91; row <= 0xaa; row++)
            Assert.Equal(row >= first && row < first + 4, Poe2AnimationClock.AlwaysClamped(row));
    }

    [Fact]
    public void The_duration_is_the_hand_base_over_the_speed_plus_the_added_time()
    {
        Assert.Equal(0.606, Poe2AttackTime.Seconds(606, 0), 6);                    // unarmed Punch
        Assert.Equal(0.69 / 0.6, Poe2AttackTime.Seconds(690, -40), 6);             // Boneshatter's 60 % with a club
        Assert.Equal(1.0 / 1.25, Poe2AttackTime.Seconds(0, 25), 6);                // a 0 base: the client's 1.0 s
        Assert.Equal(0.69 + 1.0, Poe2AttackTime.Seconds(690, 0, 1000), 6);         // total_attack_time_+_ms after the speed
        Assert.Equal(0.69 / 0.01, Poe2AttackTime.Seconds(690, -100), 6);           // max(0.01, …)
    }

    [Theory]
    [InlineData(Poe2AttackTime.HandTag.Main, true, true, 0xffff, true)]
    [InlineData(Poe2AttackTime.HandTag.Off, true, true, 0, false)]
    [InlineData(Poe2AttackTime.HandTag.Both, true, true, 0xffff, true)]
    [InlineData(Poe2AttackTime.HandTag.None, true, false, 0xffff, true)]       // one weapon
    [InlineData(Poe2AttackTime.HandTag.None, false, false, 0xffff, true)]      // unarmed: neither hand's item passes
    [InlineData(Poe2AttackTime.HandTag.None, false, true, 0, false)]           // the off hand alone
    [InlineData(Poe2AttackTime.HandTag.None, true, true, 0xffff, false)]       // both: odd sequence, the off hand
    [InlineData(Poe2AttackTime.HandTag.None, true, true, 0x8002, true)]        // both: even, the main hand
    public void The_hand_is_the_key_part_tag_else_the_usable_hands(Poe2AttackTime.HandTag tag, bool main, bool off, int sequence, bool mainHand) =>
        Assert.Equal(mainHand, Poe2AttackTime.UsesMainHand(tag, main, off, (ushort)sequence));

    [Fact]
    public void The_gem_and_support_speeds_fold_into_one_percent()
    {
        Assert.Equal(0, AttacksPoe2.SpeedPercent(null));
        Assert.Equal(-40, AttacksPoe2.SpeedPercent(new(0, 0, [], AttackSpeed: -40)));
        // Boneshatter with a support of 15 % more attack speed: 0.6 × 1.15 = 0.69.
        Assert.Equal(-31, AttacksPoe2.SpeedPercent(new(0, 0, [], AttackSpeed: -40, ActionTimeMultiplier: 1 / 1.15)));
        // The server times the swing with the same whole percent the record carries.
        Assert.Equal(Poe2AttackTime.Seconds(690, -31), AttacksPoe2.AttackSeconds(690, new(0, 0, [], AttackSpeed: -40, ActionTimeMultiplier: 1 / 1.15)), 9);
    }

    static readonly Poe2Gems.Gem Boneshatter = new("Metadata/Items/Gems/SkillGemBoneshatter", 572, "Boneshatter", 572, 1, 1, 1,
        Poe2Gems.SkillKind, 1, 100, 0, 0,
        new Poe2Gems.Effect(572, "BoneshatterPlayer", 572, "boneshatter", "Boneshatter", Types: ["Attack", "Melee", "MeleeSingleTarget"]),
        [new Poe2Gems.Level(1, 10, [11], new Poe2Gems.Combat(0, 0, [new(0, 0)], AttackSpeed: -40))],
        SkillTypes: ["Attack", "Melee", "MeleeSingleTarget"], Weapons: [5, 10]);

    static int? Stat(GrantedSkillPoe2 skill, uint key) => skill.Stats?.Where(s => s.Key == key).Select(s => (int?)s.Value).FirstOrDefault();

    static Poe2Items.ItemType Weapon(int ms, int range) =>
        new("w", 1, "w", 1, 1, 3, 1, 0, [], Wieldable: 5, Weapon: new Poe2Items.WeaponValues(5, 10, ms, range, 500));

    [Fact]
    public void An_attack_record_carries_its_speed_and_the_off_hand_timing()
    {
        var row = Poe2Classes.Of(CharacterClass.Warrior);
        var one = InstanceGemsPoe2.Skill(Boneshatter, 1, 0, new(Poe2StartingSkills.MainHandStats(row, Weapon(690, 13)), 0x40))!;
        Assert.Equal(-40, Stat(one, Poe2AttackTime.MainHandAttackSpeedStat));
        Assert.Null(Stat(one, Poe2AttackTime.OffHandAttackSpeedStat));
        Assert.Equal(690, Stat(one, Poe2AttackTime.MainHandTotalBaseAttackDurationStat));

        var dual = InstanceGemsPoe2.Skill(Boneshatter, 1, 0, new(Poe2StartingSkills.MainHandStats(row, Weapon(690, 13), Weapon(645, 11)), 0x40))!;
        Assert.Equal(-40, Stat(dual, Poe2AttackTime.OffHandAttackSpeedStat));
        Assert.Equal(645, Stat(dual, Poe2AttackTime.OffHandTotalBaseAttackDurationStat));
        Assert.Equal(11, Stat(dual, Poe2AttackTime.OffHandMaximumAttackDistanceStat));
    }

    [Fact]
    public void A_shield_gives_no_off_hand_timing()
    {
        var shield = new Poe2Items.ItemType("s", 2, "s", 2, 2, 2, 1, 0, [], ClassName: "Shield", Block: 20);
        Assert.Empty(Poe2StartingSkills.OffHandStats(shield));
        Assert.Empty(Poe2StartingSkills.OffHandStats(null));
    }

    [Fact]
    public void The_player_melee_maximum_is_the_hands_distance_plus_the_bonus()
    {
        Assert.Equal(8, Poe2ClientReach.PlayerMeleeMaximumDistance(8, 0));
        Assert.Equal(13 + 20, Poe2ClientReach.PlayerMeleeMaximumDistance(13, 20));
        Assert.Equal(19 + 0, Poe2ClientReach.PlayerMeleeMaximumDistance(13, 0, areaPercent: 150));   // trunc(19.5)
        Assert.Equal(13, Poe2ClientReach.HandMaximumDistance(1, 13, 11));
        Assert.Equal(11, Poe2ClientReach.HandMaximumDistance(2, 13, 11));
        Assert.Equal(11, Poe2ClientReach.HandMaximumDistance(3, 13, 11));
        Assert.Equal(13, Poe2ClientReach.HandMaximumDistance(0, 13, 11));
    }

    [Fact]
    public void The_step_distance_shrinks_with_attack_speed_and_extends_the_test()
    {
        Assert.Equal(10, Poe2ClientReach.MeleeStepDistance(10, 0));
        Assert.Equal(8, Poe2ClientReach.MeleeStepDistance(10, 25));    // round(10 / 1.25)
        Assert.Equal(10, Poe2ClientReach.MeleeStepDistance(10, -40));  // slower keeps it
        var guard = Poe2ClientReach.Body.Monster(3);
        // max 8: (7 + 3)² = 100 holds, 121 does not; a step of 4 reaches (7 + 4 + 3)².
        Assert.True(Poe2ClientReach.InRange((0, 0), (10, 0), 0, 8, Poe2ClientReach.Player, guard));
        Assert.False(Poe2ClientReach.InRange((0, 0), (11, 0), 0, 8, Poe2ClientReach.Player, guard));
        Assert.True(Poe2ClientReach.InRange((0, 0), (14, 0), 0, 8, Poe2ClientReach.Player, guard, step: 4));
        Assert.False(Poe2ClientReach.InRange((0, 0), (15, 0), 0, 8, Poe2ClientReach.Player, guard, step: 4));
        Assert.Equal(14, Poe2ClientReach.Reach(8, Poe2ClientReach.Player, guard, step: 4));
    }

    [Fact]
    public void A_punch_on_a_rotting_guard_stops_where_the_live_walk_ins_did()
    {
        // Live 2026-11-29 (gateway-held/release/speed, track-combat2): nine Punch walk-ins on Rotting Guards (ObjectSize 3)
        // stopped at d² 58–100, the tracked ones on the first frame inside (8 − 1 + 3)² after frames at 121 and 106.
        var guard = Poe2ClientReach.Body.Monster(3);
        int max = Poe2ClientReach.PlayerMeleeMaximumDistance(Poe2StartingSkills.UnarmedAttackDistance, 0);
        Assert.Equal(10, Poe2ClientReach.Reach(max, Poe2ClientReach.Player, guard));
        Assert.True(Poe2ClientReach.InRange((1153, 1309), (1153, 1318), 0, max, Poe2ClientReach.Player, guard));    // 81
        Assert.False(Poe2ClientReach.InRange((1153, 1307), (1153, 1318), 0, max, Poe2ClientReach.Player, guard));   // 121
    }

    const string Clip = "Metadata/Characters/Timelines/melee/attack.atl|attack_";

    // The dual-wield Melee (Melee::dual_alternating): part a with_main_hand, part b with_off_hand.
    static readonly Poe2PlayerClips Dual = Poe2PlayerClips.Parse($$$"""
    {
      "animations": {"Melee": [1, false]},
      "effects": {"MeleePlayer": "Melee"},
      "stances": [["OneHandSword",false,null]],
      "classes": {"Metadata/Characters/Str/StrFour": "Metadata/Characters/Str/StrFour.act"},
      "characters": {"Metadata/Characters/Str/StrFour.act": {"OneHandSwordOneHandSword": {"Melee": 0} } },
      "chains": [[[{"clip": "{{{Clip}}}a", "hand": 1}], [{"clip": "{{{Clip}}}b", "hand": 2}]]],
      "clips": {"{{{Clip}}}a": {"length": 1000, "contact": [500]}, "{{{Clip}}}b": {"length": 1000, "contact": [500]}}
    }
    """);

    [Fact]
    public void Each_part_of_the_dual_chain_takes_its_own_hands_duration()
    {
        const string str = "Metadata/Characters/Str/StrFour";
        // Both swords alike: the parts time alike.
        var (same, gap) = Dual.Contact(str, "MeleePlayer", 0, 0, 0.69, _ => 0.69);
        Assert.Null(gap);
        Assert.Equal(0.345, same!.Contacts.Single(), 6);
        // A faster off hand: the b swing's contact differs; which part plays is not known, so it is a gap.
        var (_, differs) = Dual.Contact(str, "MeleePlayer", 0, 0, 0.69, h => h == Poe2AttackTime.HandTag.Off ? 0.645 : 0.69);
        Assert.Contains("differently", differs);
    }
}
