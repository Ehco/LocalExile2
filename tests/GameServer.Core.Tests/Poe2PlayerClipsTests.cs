using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The player's clips (Poe2PlayerClips) with an excerpt of data/poe2/player-clips.json (Steam build 26744644,
/// scripts/re/poe2/player_clips.py; the numbers are that file's) and the client's rules.</summary>
public sealed class Poe2PlayerClipsTests
{
    const string CB = "Metadata/Characters/Timelines/spell_projectile/chaos_bolt.atl|chaos_bolt_wand_unarmed_0";
    const string CO = "Metadata/Characters/Timelines/spell_aoe/contagion.atl|contagion_wand_unarmed_0";
    const string BC = "Metadata/Characters/Timelines/spell_mortar/bone_cone.atl|bone_cone_wand_unarmed_0";

    // The Witch's Wand stance: Chaosbolt::alternating (01a..04a then 01b..04b), Contagion, BoneCone (Unearth), each with
    // the template's duration bands; two made-up keys for the gaps (TestThen, TestPool).
    static readonly string Json = $$"""
    {
      "animations": {"Chaosbolt": [426, true], "Contagion": [431, true], "BoneCone": [439, true], "TestThen": [1, false], "TestPool": [2, false]},
      "effects": {"WeaponGrantedChaosboltPlayer": "Chaosbolt", "ContagionPlayer": "Contagion", "UnearthPlayer": "BoneCone",
                  "TestThenPlayer": "TestThen", "TestPoolPlayer": "TestPool"},
      "stances": [["Claw",false,null],["Dagger",false,null],["Wand",false,null],["OneHandSword",false,null],["Bow",false,null],
                  ["Staff",false,null],["TwoHandSword",false,3],["TwoHandMace",false,3],["Quiver",false,null],["Shield",true,null],
                  ["Spear",false,null],["SpiritShield",true,null],["Crossbow",false,null],["Sceptre",false,null],["Flail",false,null],
                  ["Buckler",true,null],["ThrownOneHandAxe",false,null],["ThrownTwoHandAxe",false,null],["ThrownShield",true,null],
                  ["Talisman",false,null]],
      "classes": {"Metadata/Characters/Int/IntFour": "Metadata/Characters/Int/IntFour.act"},
      "characters": {"Metadata/Characters/Int/IntFour.act": {"Wand": {"Chaosbolt": 0, "Contagion": 1, "BoneCone": 2, "TestThen": 3, "TestPool": 4} } },
      "chains": [
        [[{"clip": "{{CB}}1a_stationary", "min_duration": 0.75}, {"clip": "{{CB}}2a_stationary", "max_duration": 0.75, "min_duration": 0.6},
          {"clip": "{{CB}}3a_stationary", "max_duration": 0.6, "min_duration": 0.5}, {"clip": "{{CB}}4a_stationary", "max_duration": 0.5}],
         [{"clip": "{{CB}}1b_stationary", "min_duration": 0.75}, {"clip": "{{CB}}2b_stationary", "max_duration": 0.75, "min_duration": 0.6},
          {"clip": "{{CB}}3b_stationary", "max_duration": 0.6, "min_duration": 0.5}, {"clip": "{{CB}}4b_stationary", "max_duration": 0.5}]],
        [[{"clip": "{{CO}}1a_stationary", "min_duration": 0.8}, {"clip": "{{CO}}2a_stationary", "max_duration": 0.8, "min_duration": 0.65}]],
        [[{"clip": "{{BC}}1a_stationary", "min_duration": 0.8}, {"clip": "{{BC}}2a_stationary", "max_duration": 0.8, "min_duration": 0.65}]],
        [[{"clip": "{{CB}}1a_stationary"}], [{"clip": "{{CB}}2a_stationary"}]],
        [[{"clip": "{{CB}}1a_stationary"}, {"clip": "{{CB}}2a_stationary"}]]
      ],
      "clips": {
        "{{CB}}1a_stationary": {"length": 1000, "contact": [500]}, "{{CB}}2a_stationary": {"length": 750, "contact": [417]},
        "{{CB}}3a_stationary": {"length": 583, "contact": [340]}, "{{CB}}4a_stationary": {"length": 500, "contact": [334]},
        "{{CB}}1b_stationary": {"length": 1000, "contact": [500]}, "{{CB}}2b_stationary": {"length": 750, "contact": [417]},
        "{{CB}}3b_stationary": {"length": 583, "contact": [340]}, "{{CB}}4b_stationary": {"length": 500, "contact": [334]},
        "{{CO}}1a_stationary": {"length": 1000, "contact": [425]}, "{{CO}}2a_stationary": {"length": 750, "contact": [394]},
        "{{BC}}1a_stationary": {"length": 1000, "contact": [425]}, "{{BC}}2a_stationary": {"length": 750, "contact": [386]}
      }
    }
    """;

    static readonly Poe2PlayerClips Clips = Poe2PlayerClips.Parse(Json);
    const string Witch = "Metadata/Characters/Int/IntFour";
    const int Wand = 2;

    [Theory]
    [InlineData(2, null, "Wand")]
    [InlineData(2, 11, "WandSpiritShield")]
    [InlineData(6, 8, "OneHandSwordQuiver")]   // a two-hander with an off hand takes its ItemStances +9 row
    [InlineData(6, null, "TwoHandSword")]
    [InlineData(null, null, "Unarmed")]
    [InlineData(null, 9, "Shield")]            // an off-hand row (+8) alone names the stance
    [InlineData(null, 1, "Unarmed")]
    [InlineData(5, 11, "Staff")]               // StaffSpiritShield -> Staff (0x141e61800)
    [InlineData(19, 13, "Talisman")]
    public void StanceIsBuiltAsTheClientDoes(int? main, int? off, string stance) => Assert.Equal(stance, Clips.Stance(main, off));

    [Fact]
    public void ContagionAndUnearthContactAtTheirClipRate()
    {
        // Contagion, cast 1.0 s: band 01 (min 0.8), the 1000 ms clip at rate 1, contact 425 ms (live 394.8 ms, one cast).
        var (contagion, gap) = Clips.Contact(Witch, "ContagionPlayer", Wand, null, 1.0);
        Assert.Null(gap);
        Assert.Equal(0.425, contagion!.Contacts.Single(), 6);
        // Unearth (BoneCone), cast 0.95 s: the same band, rate 1000/950, contact 403.75 ms (live 392-403 ms).
        var (unearth, _) = Clips.Contact(Witch, "UnearthPlayer", Wand, null, 0.95);
        Assert.Equal(0.40375, unearth!.Contacts.Single(), 6);
    }

    [Fact]
    public void DurationBandsPickTheClip()
    {
        // Chaos Bolt at 0.75 s: band 01 (02's max 0.75 excludes it), the 1000 ms clip at 1.333: contact 375 ms; its a and b
        // parts agree. At 0.7 s: band 02, the 750 ms clip at 750/700: 417 * 0.7 / 0.75 = 389.2 ms.
        Assert.Equal(0.375, Clips.Contact(Witch, "WeaponGrantedChaosboltPlayer", Wand, null, 0.75).Timing!.Contacts.Single(), 6);
        var t = Clips.Contact(Witch, "WeaponGrantedChaosboltPlayer", Wand, null, 0.7).Timing!;
        Assert.EndsWith("02a_stationary", t.Clip);
        Assert.Equal(0.417 * 0.7 / 0.75, t.Contacts.Single(), 6);
    }

    [Fact]
    public void WhatTheDataCannotTimeIsAGap()
    {
        Assert.Contains("'then' parts time differently", Clips.Contact(Witch, "TestThenPlayer", Wand, null, 0.5).Gap);
        Assert.Contains("several pool entries", Clips.Contact(Witch, "TestPoolPlayer", Wand, null, 0.5).Gap);
        Assert.Contains("below natural speed", Clips.Contact(Witch, "ContagionPlayer", Wand, null, 1.2).Gap);
        Assert.Contains("not in", Clips.Contact(Witch, "ContagionPlayer", 4, null, 1.0).Gap);   // no Bow stance in the excerpt
        Assert.Contains("no Animation key", Clips.Contact(Witch, "NoSuchPlayer", Wand, null, 1.0).Gap);
        Assert.Contains("no ACT", Clips.Contact("Metadata/Characters/Str/StrFour", "ContagionPlayer", Wand, null, 1.0).Gap);
    }

    [Fact]
    public void AdditiveLayerComesFromTheAnimationRow() => Assert.True(Clips.KeyOf("ContagionPlayer")!.Value.Additive);
}
