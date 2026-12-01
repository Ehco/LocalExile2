using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The boss framework's start and reset as the client needs them (live 2026-12-01, Beira): the intro stance
/// change of a boss created in its pre-emerge stance (BossBase.ot introsequence, CTS1BossFightStart), the big bar hidden
/// by disable_life_bar after the player's death, the fight's states, adds and pending hits cleared, and a barrage hit at
/// each contact of its clip.</summary>
public class BossResetPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] Resurrect = Convert.FromHexString("006C0000");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level2 = new(2, 20, 10, 10, 0, 0, 0);
    const string Beira = Act1BossScripts.Beira;
    const string Wolf = Act1BossScripts.BeiraWolf;
    const uint BossId = 0x1001;

    // Beira's melee, her wolf summon, her ice spear barrage and BossBase's starting effect, as bosses.py writes them.
    const string Json = """
        {"bosses": [
         {"id":"Metadata/Monsters/Hags/UrchinHagBoss","row":237,"name":"Beira of the Rotten Pack","areas":[{"area":"G1_2","level":2}],
          "killFlag":"G1_2UrchinHagBossKilled","bar":true,
          "skills":[
           {"effect":1198,"id":"MeleeAtAnimationSpeedUnique","active":"melee","castMs":1000,"levels":[[1,500,600]]},
           {"effect":6225,"id":"GTCarrionCroneWolfSummon","active":"geometry_trigger","castMs":1000,"levels":[[1,510,610]],"animation":"RaiseSpectre"},
           {"effect":6969,"id":"HagBossIceSpearBarrage","active":"empty_action_spell","castMs":3500,"levels":[[1,520,620]],"animation":"SpellProjectileCold"},
           {"effect":2735,"id":"CTS1BossFightStart","active":"change_to_stance1","castMs":1000,"levels":[[1,22701,28137]],"starting":true}
          ]}
        ]}
        """;

    static readonly Poe2Bosses Table = Poe2Bosses.Parse(Json);
    static readonly string[] States = ["boss_life_bar", "disable_life_bar", "first_aggro", "dead", "intro", "raising_wolves"];

    // Carrion_Crone.act: created in stance2 (her pre-emerge Idle), the barrage's clip ice_spear_combo_01 with five contacts.
    static readonly Poe2AnimationClips Clips = new(
        new Dictionary<string, Poe2AnimationClips.Variety>
        {
            [Beira] = new(["Metadata/Monsters/Hags/Carrion_Crone.ao"], false, true,
                new Dictionary<string, Poe2AnimationClips.Key>
                {
                    ["SpellProjectileCold"] = new([new Poe2AnimationClips.Entry("ice_spear_combo_01")]),
                    ["RaiseSpectre"] = new([new Poe2AnimationClips.Entry("raise_freeze_01")]),
                }, Stance: "stance2"),
        },
        new Dictionary<string, Poe2AnimationClips.Rig>
        {
            ["Metadata/Monsters/Hags/Carrion_Crone.ao"] = new("Art/Models/MONSTERS/Hags/rig.amd", new()
            {
                ["ice_spear_combo_01"] = new(3333, new() { ["contact"] = [502, 950, 1400, 1704, 2171] }),
                ["raise_freeze_01"] = new(4200, new() { ["contact"] = [400, 500, 600, 700, 800] }),
            }),
        },
        []);

    static Poe2Monster Monster(string id, ushort row, string[]? states, int x, uint life, bool dormant = false)
    {
        var v = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: states,
            AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 3, MaxAgroRange: 60, AttackEffect: 1,
            AttackLevels: [[1, 500, 600]]);
        var attack = Poe2Monsters.AttackOf(v, Level2);
        IReadOnlyList<GrantedSkillPoe2> skills = Table.Find(id) is { } boss ? Poe2Bosses.SkillsFor(boss, 2, attack) : [Poe2Monsters.Skill(attack!)];
        return new Poe2Monster(id, row, 2, new MonsterObjectPoe2(x, 200, life, v.Components, SharedStates: states, Skills: skills),
            v, Level2, attack) { Dormant = dormant };
    }

    static InstanceSessionPoe2 InWorld(BossScriptPoe2 script, int wolves = 0)
    {
        var monsters = new List<Poe2Monster> { Monster(Beira, 237, States, 215, 1000) };
        for (int n = 0; n < wolves; n++) monsters.Add(Monster(Wolf, 300, null, 215, 50, dormant: true));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: monsters, random: new Random(1)) { BossTable = Table, AnimationClips = Clips };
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

    static bool IsPlayerLife(byte[] m) => m[0] == 0x01 && m[1] == 0xcf && m[2] == 0 && m[3] == 0 && m[4] == 0x10 && m[5] == 0;

    static void KillPlayer(InstanceSessionPoe2 s) =>
        typeof(InstanceSessionPoe2).GetField("_playerLife", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .SetValue(s, 0);

    // The StateMachine data of the update (0x2f9, component 12): state k's (value, flags).
    static (int Value, int Flags) StateIn(byte[] update, int k)
    {
        int at = update.Length - States.Length * 2 + 2 * k;
        return (update[at], update[at + 1]);
    }

    [Fact]
    public void A_boss_created_in_its_pre_emerge_stance_starts_with_its_change_to_stance_1()
    {
        var session = InWorld(new BossScriptPoe2 { Phases = [new BossPhasePoe2("one")] });
        var start = Run(session, 0, 0.1);
        Assert.True(session.BossFighting(0));
        // BossBase.ot's starting effect, after her own three skills (0x102 + 3), in place.
        Assert.Contains(start, m => m.SequenceEqual(InstanceSkillsPoe2.ActionStarted(BossId, 215, 200, 215, 200, 0x105,
            InstanceSessionPoe2.MonsterActionFlags)));
        Assert.Equal(0x105u, Table.Find(Beira)!.SkillId(InstanceSessionPoe2.IntroStanceEffect));
    }

    [Fact]
    public void The_barrage_hits_at_each_contact_of_its_clip()
    {
        var timing = Clips.Swing(Beira, "SpellProjectileCold", 0x8001, null, (1, 0), (1, 0), 3.5, melee: false).Timing!;
        Assert.Equal([0.502, 0.950, 1.400, 1.704, 2.171], timing.ContactsSeconds.Select(c => Math.Round(c, 3)));
        Assert.Equal(3.333, timing.DurationSeconds, 3);
    }

    [Fact]
    public void Dying_to_the_boss_hides_its_bar_and_clears_its_fight()
    {
        // A pending area hit far ahead, the wolves woken, the phase's state set: all of it must go with the reset.
        var late = BossMovePoe2.Custom("GTCarrionCroneWolfSummon", (b, cast) =>
        {
            b.Schedule(cast.Start + 30, t => b.HitCircle(b.PlayerCell(t), 50, (100, 100), t));
            return [.. b.Summon(Wolf, 2, b.Cell(cast.Start), 5, cast.Start), .. b.SetState("raising_wolves", 1)];
        }, cooldown: 100);
        var session = InWorld(new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [late] }] }, wolves: 2);
        Run(session, 0, 3);
        Assert.Equal(1, session.BossStateValue(0, "raising_wolves"));
        Assert.False(session.IsDormant(1));
        Assert.False(session.IsDormant(2));

        KillPlayer(session);
        var reset = session.Handle(Resurrect, 3.1);
        Assert.False(session.BossFighting(0));
        // The adds go: removed from the client, kept back for the next attempt.
        Assert.Contains(reset, m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(BossId + 1)));
        Assert.Contains(reset, m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(BossId + 2)));
        Assert.True(session.IsDormant(1));
        Assert.True(session.IsDormant(2));
        // One StateMachine update: disable_life_bar 1 (BossBase.ot on_state_disable_life_bar_1 hides the bar; boss_life_bar
        // 0 has no handler), every other state back to the type's default (flag 0).
        var update = reset.Last(m => m[0] == 0x02 && m[1] == 0xf9 && m[2] == 0 && m[3] == 0 && m[4] == 0x10 && m[5] == 0x01);
        Assert.Equal((1, 2), StateIn(update, 1));            // disable_life_bar
        Assert.Equal((0, 0), StateIn(update, 0));            // boss_life_bar
        Assert.Equal((0, 0), StateIn(update, 5));            // raising_wolves
        Assert.Equal(0, session.BossStateValue(0, "raising_wolves"));
        // Back to her pre-emerge stance: the ChangeToStance2 basic action HagBoss.ot declares.
        Assert.Contains(reset, m => m.SequenceEqual(BossBasicActionsPoe2.Message(BossId, (215, 200), "ChangeToStance2")!));
    }

    [Fact]
    public void A_hit_the_first_attempt_scheduled_does_not_land_after_the_reset()
    {
        // A telegraph 30 s long: the player dies in between; the second attempt schedules its own 30 s after its start.
        var late = BossMovePoe2.Custom("GTCarrionCroneWolfSummon", (b, cast) =>
        {
            b.Schedule(cast.Start + 30, t => b.HitCircle(b.PlayerCell(t), 50, (100, 100), t));
            return [];
        }, cooldown: 1000);
        var session = InWorld(new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [late] }] });
        Run(session, 0, 3);
        KillPlayer(session);
        session.Handle(Resurrect, 3.1);
        int life = session.PlayerLife;
        Run(session, 3.2, 33.5, 0.5);                       // past the first attempt's 30 s, before the second's
        Assert.Equal(life, session.PlayerLife);
    }

    [Fact]
    public void A_new_attempt_shows_the_bar_again()
    {
        var session = InWorld(new BossScriptPoe2 { Phases = [new BossPhasePoe2("one")] });
        Run(session, 0, 0.2);
        KillPlayer(session);
        session.Handle(Resurrect, 0.3);
        Assert.Equal(1, session.BossStateValue(0, "disable_life_bar"));
        Run(session, 0.4, 4);                                 // the player is back in range: the fight starts again
        Assert.True(session.BossFighting(0));
        Assert.Equal(0, session.BossStateValue(0, "disable_life_bar"));
        Assert.Equal(1, session.BossStateValue(0, "boss_life_bar"));
    }
}
