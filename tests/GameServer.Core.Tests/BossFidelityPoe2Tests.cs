using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Wave 89: the boss moves' numbers against the game data (scripts/re/poe2/boss_skill_audit.py), the bosses'
/// basic actions (stance changes and emerges as 0x1c8 with the ActionTypes HASH16 &amp; 0x3fff skill id) and the single
/// boss damage scale (Game_POE2_BOSS_DAMAGE_SCALE).</summary>
public class BossFidelityPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level2 = new(2, 20, 10, 10, 0, 0, 0);
    const uint BossId = 0x1001;
    const string Beira = Act1BossScripts.Beira;

    static readonly Poe2Bosses Table = Poe2Bosses.Parse("""
        {"bosses": [
         {"id":"Metadata/Monsters/Hags/UrchinHagBoss","row":237,"name":"Beira of the Rotten Pack","areas":[{"area":"G1_2","level":2}],
          "killFlag":"G1_2UrchinHagBossKilled","bar":true,"lifeMultiplier":98,"damageMultiplier":133,
          "skills":[{"effect":100,"id":"MeleeAtAnimationSpeedUnique","active":"melee","castMs":1000,"levels":[[1,500,600]]}]}
        ]}
        """);

    static readonly Poe2Monsters.Variety BeiraVariety = new(Beira, 237, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"],
        SharedStates: ["boss_life_bar", "first_aggro", "dead", "raising_wolves"], Name: "Beira of the Rotten Pack", AttackSpeed: 1695,
        MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 3, MaxAgroRange: 60, AttackEffect: 100, AttackLevels: [[1, 500, 600]]);

    static InstanceSessionPoe2 InWorld(BossScriptPoe2 script, bool basicActions)
    {
        var attack = Poe2Monsters.AttackOf(BeiraVariety, Level2);
        var beira = new Poe2Monster(Beira, 237, 2, new MonsterObjectPoe2(205, 200, 1000, BeiraVariety.Components,
            SharedStates: BeiraVariety.SharedStates, Skills: Poe2Bosses.SkillsFor(Table.Find(Beira)!, 2, attack)), BeiraVariety, Level2, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5000, Skills: WarriorSkills),
            monsters: [beira], random: new Random(1)) { BossTable = Table, BossBasicActions = basicActions };
        session.OverrideBoss(Beira, script);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static List<byte[]> Run(InstanceSessionPoe2 s, double from, double to, double step = 0.05)
    {
        var sent = new List<byte[]>();
        for (double t = from; t <= to + 1e-9; t += step) sent.AddRange(s.Tick(t));
        return sent;
    }

    static IEnumerable<byte[]> Damage(InstanceSessionPoe2 s, int amount, double now) =>
        ((IEnumerable<byte[]>)typeof(InstanceSessionPoe2).GetMethod("DamageMonsterQuietly",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(s, [0, amount, now])!).ToList();

    static readonly BossScriptPoe2 TwoPhases = new()
    {
        Phases = [new BossPhasePoe2("one"), new BossPhasePoe2("two", 0.5)],
    };

    static byte[] Basic(uint id) => InstanceSkillsPoe2.ActionStarted(BossId, 205, 200, 205, 200, id, InstanceSessionPoe2.MonsterActionFlags);

    [Fact]
    public void Basic_action_ids_are_the_ActionTypes_HASH16_with_bit_29_and_miss_the_boss_skills()
    {
        // ActionTypes build 26744644: the HASH16 with bit 29 (0x142198dc0), as the client's own Interaction 0x2000C266.
        Assert.Equal(0x200016c7u, BossBasicActionsPoe2.SkillId("ChangeToStance1"));
        Assert.Equal(0x200016c4u, BossBasicActionsPoe2.SkillId("ChangeToStance2"));
        Assert.Equal(0x20004101u, BossBasicActionsPoe2.SkillId("Emerge"));
        Assert.Equal(0x2000239bu, BossBasicActionsPoe2.SkillId("Emerge2"));
        Assert.Null(BossBasicActionsPoe2.SkillId("NoSuchAction"));
        foreach (var name in BossBasicActionsPoe2.Hash16.Keys)
            Assert.False(BossBasicActionsPoe2.SkillId(name) is >= ActorSkillsPoe2.FirstSkillId and < ActorSkillsPoe2.FirstSkillId + 64, name);
    }

    [Fact]
    public void The_ot_table_agrees_with_the_Act_1_list_and_poe2db()
    {
        // poe2db's Beira page: "Actor basic actions: ChangeToStance1, ChangeToStance2".
        Assert.Equal(["ChangeToStance1", "ChangeToStance2"], BossBasicActionsPoe2.For(Beira));
        foreach (var (variety, actions) in Act1BossScripts.BasicActions)
            Assert.Equal(actions, BossBasicActionsPoe2.For(variety));
        Assert.Empty(BossBasicActionsPoe2.For("Metadata/Monsters/NoSuchBoss"));
    }

    [Fact]
    public void A_phase_plays_its_stance_change_and_a_reset_goes_back_to_stance_1()
    {
        var session = InWorld(TwoPhases, basicActions: true);
        Run(session, 0, 0.3);
        Damage(session, 600, 0.4);
        var sent = Run(session, 0.45, 0.8);
        Assert.Equal(1, session.BossPhase(0));
        Assert.Contains(sent, m => m.SequenceEqual(Basic(0x200016c4)));             // ChangeToStance2 in place

        typeof(InstanceSessionPoe2).GetField("_playerLife", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(session, 0);
        var reset = session.Handle(Convert.FromHexString("006C0000"), 1);
        Assert.Contains(reset, m => m.SequenceEqual(Basic(0x200016c7)));            // ChangeToStance1 (no Immediate for Beira)
    }

    [Fact]
    public void Basic_actions_are_off_unless_switched_on_and_only_for_declared_actions()
    {
        var off = InWorld(TwoPhases, basicActions: false);
        Run(off, 0, 0.3);
        Damage(off, 600, 0.4);
        Assert.DoesNotContain(Run(off, 0.45, 0.8), m => m.SequenceEqual(Basic(0x200016c4)));

        // A third phase would be ChangeToStance3, which Beira does not declare: nothing.
        var phase = new BossPhasePoe2("three", 0.2);
        Assert.Null(BossBasicActionsPoe2.ForPhase(Beira, phase, 2));
        Assert.Equal("ChangeToStance2", BossBasicActionsPoe2.ForPhase(Beira, new BossPhasePoe2("two", 0.5), 1));
        Assert.Null(BossBasicActionsPoe2.ForPhase(Beira, new BossPhasePoe2("one"), 0));
        Assert.Null(BossBasicActionsPoe2.ForPhase(Beira, new BossPhasePoe2("two", 0.5) { EnterBasicAction = "Emerge" }, 1));
    }

    [Fact]
    public void The_Act_1_phases_name_their_stance_change()
    {
        // Beira is created in stance2 (her pre-emerge Idle, Carrion_Crone.act): her phase 2 is no stance change.
        Assert.Null(Act1BossScripts.BeiraScript.Phases[1].EnterBasicAction);
        Assert.Null(BossBasicActionsPoe2.ForPhase(Act1BossScripts.Beira, Act1BossScripts.BeiraScript.Phases[1], 1, "stance2"));
        Assert.Equal("ChangeToStance1", BossBasicActionsPoe2.ForIntro(Act1BossScripts.Beira, "stance2"));
        Assert.Null(BossBasicActionsPoe2.ForIntro(Act1BossScripts.Beira, null));
        Assert.Equal("ChangeToStance2", BossBasicActionsPoe2.ToStance(Act1BossScripts.Beira, "stance2"));
        Assert.Equal("ChangeToStance2", Act1BossScripts.MillerScript.Phases[1].EnterBasicAction);
        // The Executioner's stance2 is his pre-emerge stance (GuillotineExecutioner.act): "impatient" plays his
        // EASExecutionerChangeTo2h and no stance change. The Crowbell's bell is stance3 (CrowBell.act "with bell").
        Assert.Equal(BossPhasePoe2.NoBasicAction, Act1BossScripts.ExecutionerScript.Phases[1].EnterBasicAction);
        Assert.Null(BossBasicActionsPoe2.ForPhase(Act1BossScripts.Executioner, Act1BossScripts.ExecutionerScript.Phases[1], 1));
        Assert.Equal("EASExecutionerChangeTo2h", Act1BossScripts.ExecutionerScript.Phases[1].EnterEffect);
        Assert.Equal("ChangeToStance3", Act1BossScripts.CrowbellScript.Phases[1].EnterBasicAction);
        foreach (var (keys, script) in Act1BossScripts.All)
            foreach (var p in script.Phases.Where(p => !string.IsNullOrEmpty(p.EnterBasicAction)))
                Assert.True(BossBasicActionsPoe2.Declares(keys[0], p.EnterBasicAction!), $"{keys[0]} {p.EnterBasicAction}");
    }

    [Fact]
    public void The_boss_damage_scale_is_one_number_that_can_be_one_to_one()
    {
        Assert.Equal(1.0, Poe2Bosses.ParseScale("1"));
        Assert.Equal(1.0, Poe2Bosses.ParseScale("1.0"));
        Assert.Equal(0.75, Poe2Bosses.ParseScale("0,75"));
        Assert.Null(Poe2Bosses.ParseScale("0"));
        Assert.Null(Poe2Bosses.ParseScale("much"));
        Assert.Null(Poe2Bosses.ParseScale(null));
        // A hit built at the monsters' 50 % is doubled for 1:1, kept at 0.5.
        Assert.Equal(2.0, Poe2Bosses.Rescale(1.0, 50));
        Assert.Equal(1.0, Poe2Bosses.Rescale(0.5, 50));
        if (Poe2Bosses.DamageScaleOverride is null)
        {
            Assert.Equal(Poe2Monsters.DamageScalePercent / 100.0, Poe2Bosses.DamageScale);
            Assert.Equal(1.0, Poe2Bosses.HitRescale);
        }
        // Act 1 spells: the scale is their last factor.
        var full = Act1BossScripts.SpellDamage(40, 4.25, scale: 1.0);
        var half = Act1BossScripts.SpellDamage(40, 4.25, scale: 0.5);
        Assert.InRange(full.Max / (double)half.Max, 1.98, 2.02);
    }

    [Fact]
    public void Monster_spell_damage_matches_poe2db_for_Beira()
    {
        // poe2db (Beira, level 2): HagBossIceSpear 14.78–22.18 cold (BaseEffectiveness 4.25), GSCarrionCroneSpikeExplode
        // 15.65–23.48 (4.5), HagBossDetonateDead 43.49–65.23 (12.5), GSCarrionCroneWaveDamageShape 3.479–5.218 (1.0).
        foreach (var (effectiveness, min, max) in new[] { (4.25, 14.78, 22.18), (4.5, 15.65, 23.48), (12.5, 43.49, 65.23), (1.0, 3.479, 5.218) })
        {
            // B3's fit, within 0.1 % (poe2db rounds to four figures).
            Assert.InRange(effectiveness * Act1BossScripts.SpellBase(2) * 0.8, min * 0.999, min * 1.001);
            Assert.InRange(effectiveness * Act1BossScripts.SpellBase(2) * 1.2, max * 0.999, max * 1.001);
        }
    }

    static BossMovePoe2 MoveOf(string variety, string effect, int phase = 0) =>
        InstanceSessionPoe2.BossScripts.Find(variety)!.Phases[phase].Moves.First(m => m.Effect == effect);

    [Fact]
    public void The_audit_fixes_hold()
    {
        // Act 1 (GrantedEffectsPerLevel / GESSPL BaseMultiplier of the hit the move fires).
        Assert.Equal(3, MoveOf(Act1BossScripts.RustKing, "RustKingBossSummonSkeletonsGT").CooldownSeconds);
        Assert.Equal(1.5, MoveOf(Act1BossScripts.Crowbell, "DTTCrowbellLeapSlam").DamageMore);
        // The enraged leap is stance2's (CrowBell.act "enrage, no bell"); the bell phase is stance3: not among its moves.
        Assert.DoesNotContain(Act1BossScripts.CrowbellScript.Phases[1].Moves, m => m.Effect == "DTTCrowbellLeapSlamEnraged");
        Assert.Equal(1.4, MoveOf(Act1BossScripts.Crowbell, "CrowbellBellCharge", 1).DamageMore);
        Assert.Equal(3.0, MoveOf(Act1BossScripts.Devourer, "MudBurrowerEpicBurrowNoRetarget").DamageMore);
        Assert.Equal(1.25, MoveOf(Act1BossScripts.Brambleghast, "GTAzmeriCarnivorousPlantVineCascade").DamageMore);
        Assert.Equal(0.75, MoveOf(Act1BossScripts.KingInTheMists, "GTVoodooKingVineCascade").DamageMore);
        // Act 2/3: attacks are 1 + their BaseMultiplier, not one spell's ratio shared by the boss.
        const string torGul = "Metadata/Monsters/GiantSnakeSkeletonBoss/GiantSkeletonSnakeBoss_";
        Assert.Equal(2.0, MoveOf(torGul, "MAASGiantSnakeBossSweepLeft").DamageMore);
        Assert.Equal(2.5, MoveOf(torGul, "GASkeletonSnakeBossHeadSlam").DamageMore);
        Assert.Equal(2.5, MoveOf("Metadata/Monsters/PerennialKingHumanBoss", "GAPerennialKingSwordSlam").DamageMore);
        Assert.Equal(1.7, MoveOf("Metadata/Monsters/SerpentClanMonster/SerpentClanCasterBoss", "SerpentClanTailWhip").DamageMore);
        Assert.Equal(0.8, MoveOf("Metadata/Monsters/VaalMonsters/ViperNapuatzi/ViperNapuatzi", "MAASViperNapuatziSerpentStrike").DamageMore);
    }

    [Fact]
    public void Monster_base_damage_ignores_attack_time_as_Path_of_Building_says()
    {
        // PoB-PoE2 Spectres.lua: 617 of 619 monsters have baseDamageIgnoresAttackSpeed = true (none false), so their hit is
        // the level's damage × DamageMultiplier, not × the attack time (Poe2Monsters.AttackOf leaves it out).
        var slow = BeiraVariety with { AttackSpeed = 3000 };
        var fast = BeiraVariety with { AttackSpeed = 500 };
        Assert.Equal(Poe2Monsters.AttackOf(slow, Level2)!.MaximumDamage, Poe2Monsters.AttackOf(fast, Level2)!.MaximumDamage);
    }
}
