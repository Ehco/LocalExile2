using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The player's heavy stun windows (PORTING-POE2.md, wave 82, "When a player can be heavy-stunned"): the client
/// lifts a player's heavy stun immunity while one of six skills' actions holds Actor +0x2a1 bit 0x40, and the server
/// follows the same action from the 0x1c8 it sends (StunPoe2.WindowOf, InstanceSessionPoe2.Stun.cs).</summary>
public class HeavyStunWindowPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Player = InstanceSessionPoe2.DefaultPlayerId;
    static readonly uint Skill = InstanceGemsPoe2.FirstGemSkillId;

    [Fact]
    public void The_client_rule_lifts_the_immunity_in_its_own_order()
    {
        // 0x141e5787e-0x141e5793a: cannot_be_heavy_stunned and is_player_minion protect; then the stat, the action window,
        // the mount, all_hits_stun_you without must_sprint, an own hit with self_hits_apply_heavy_stun.
        Assert.False(StunPoe2.PlayerHeavyStunnable([]));
        Assert.True(StunPoe2.PlayerHeavyStunnable([], actionWindow: true));
        Assert.True(StunPoe2.PlayerHeavyStunnable([], mounted: true));
        Assert.False(StunPoe2.PlayerHeavyStunnable([(StunPoe2.SelfHitsApplyHeavyStunKey, 1)]));
        Assert.True(StunPoe2.PlayerHeavyStunnable([(StunPoe2.SelfHitsApplyHeavyStunKey, 1)], ownHit: true));
        Assert.False(StunPoe2.PlayerHeavyStunnable([(StunPoe2.CannotBeHeavyStunnedKey, 1)], actionWindow: true));
        Assert.False(StunPoe2.PlayerHeavyStunnable([(StunPoe2.IsPlayerMinionKey, 1)], mounted: true));
    }

    [Fact]
    public void Six_skills_own_a_window_by_their_action_type()
    {
        Assert.Equal("ShieldBlock", StunPoe2.WindowOf("shield_block")!.ActionType);         // Raise Shield
        Assert.Equal("ShieldBlock", StunPoe2.WindowOf("hazardous_holdout")!.ActionType);    // Kinetic Bash
        Assert.Equal(0.3, StunPoe2.WindowOf("parry")!.CloseSeconds);                         // end_parry
        Assert.Equal(0.416, StunPoe2.WindowOf("channel_shield_charge")!.OpenSeconds);        // begin_block
        Assert.Equal("ShieldDrum", StunPoe2.WindowOf("resonating_shield")!.ActionType);
        Assert.Equal("RuneWard", StunPoe2.WindowOf("runic_reprieve")!.ActionType);
        Assert.Null(StunPoe2.WindowOf("spark"));
        Assert.Null(StunPoe2.WindowOf(null));
    }

    [Fact]
    public void A_raised_shield_takes_the_heavy_stun()
    {
        // The zombie's 40 physical melee (106 stun) against 58 life: a full bar at once while the shield is raised.
        var session = Blocker("shield_block", seconds: 2);
        session.Tick(0);
        session.Handle(PressAt(Skill), 0.5);
        Assert.True(session.PlayerHeavyStunWindowOpen(0.9));
        var hit = session.Tick(1).ToList();

        var action = Assert.Single(hit, IsActionHit);
        Assert.Equal([HitBuildupPoe2.Full, 0, 0, 0], HitBuildupPoe2.Of(action));
        Assert.Contains(InstanceCombatPoe2.StatsUpdate(Player, [(StunPoe2.BaseHeavyStunDurationKey, 3000)]), hit);
        Assert.True(session.PlayerHeavyStunned(3.9));
        // The stun interrupts the action: its window is gone.
        Assert.False(session.PlayerHeavyStunWindowOpen(1.1));
    }

    [Fact]
    public void After_the_action_the_player_is_immune_again()
    {
        var session = Blocker("shield_block", seconds: 0.3);
        session.Tick(0);
        session.Handle(PressAt(Skill), 0.5);
        Assert.True(session.PlayerHeavyStunWindowOpen(0.7));
        Assert.False(session.PlayerHeavyStunWindowOpen(0.8));
        var action = Assert.Single(session.Tick(1), IsActionHit);

        Assert.Equal([0, 0, 0, 0], HitBuildupPoe2.Of(action[..^2]));                         // a light stun only
        Assert.Equal(StunPoe2.HitStunFlag, HitFlags(action) & StunPoe2.HitStunFlag);
        Assert.False(session.PlayerHeavyStunned(1.1));
    }

    [Fact]
    public void A_parry_lifts_the_immunity_until_its_end_parry_event()
    {
        var early = Blocker("parry", seconds: 2);
        early.Tick(0);
        early.Handle(PressAt(Skill), 0.5);                                                   // 0.5 to 0.8
        Assert.False(early.PlayerHeavyStunWindowOpen(0.85));
        Assert.Equal([0, 0, 0, 0], HitBuildupPoe2.Of(Assert.Single(early.Tick(1), IsActionHit)[..^2]));

        var late = Blocker("parry", seconds: 2);
        late.Tick(0);
        late.Handle(PressAt(Skill), 0.8);                                                    // 0.8 to 1.1
        Assert.Equal(HitBuildupPoe2.Full, HitBuildupPoe2.Of(Assert.Single(late.Tick(1), IsActionHit))[0]);
    }

    [Fact]
    public void A_shield_charge_lifts_it_from_its_begin_block_event()
    {
        var early = Blocker("channel_shield_charge", seconds: 3);
        early.Tick(0);
        early.Handle(PressAt(Skill), 0.7);                                                   // from 1.116
        Assert.False(early.PlayerHeavyStunWindowOpen(1));
        Assert.True(early.PlayerHeavyStunWindowOpen(1.2));
        Assert.NotEqual(HitBuildupPoe2.Full, HitBuildupPoe2.Of(Assert.Single(early.Tick(1), IsActionHit)[..^2])[0]);

        var on = Blocker("channel_shield_charge", seconds: 3);
        on.Tick(0);
        on.Handle(PressAt(Skill), 0.5);                                                      // from 0.916
        Assert.Equal(HitBuildupPoe2.Full, HitBuildupPoe2.Of(Assert.Single(on.Tick(1), IsActionHit))[0]);
    }

    [Fact]
    public void Another_skill_opens_no_window()
    {
        var session = Blocker("spark", seconds: 2);
        session.Tick(0);
        session.Handle(PressAt(Skill), 0.5);
        Assert.False(session.PlayerHeavyStunWindowOpen(0.9));
        Assert.False(session.PlayerHeavyStunned(1.1));
        session.Tick(1);
        Assert.False(session.PlayerHeavyStunned(1.1));
    }

    [Fact]
    public void The_bar_does_not_decay_during_such_an_action_and_for_its_delay_after()
    {
        // Character.ot: 2 s, then 50 % of the threshold a second; an action with
        // active_skill_does_not_decay_heavy_stun_during_action holds it to its end plus
        // active_skill_heavy_stun_decay_after_action_delay_ms.
        var p = new StunPoe2.Poise { DecayDelay = StunPoe2.PlayerDecayDelaySeconds, DecayShare = StunPoe2.PlayerDecaySharePerSecond };
        p.Hit(50, 100, MonsterRarity.Normal, 0, () => 1, 0);
        p.NoDecayUntil = 5;
        p.Decay(100, 4.9);
        Assert.Equal(50, p.Buildup, 6);
        p.Decay(100, 5.5);
        Assert.Equal(25, p.Buildup, 6);
    }

    // The Warrior (life 58) at (200, 200) with a gem of the given ActiveSkill in slot 0, whose action lasts `seconds`
    // (its stat set as the window skills': no decay during the action, 2000 ms after it); a zombie in reach at (205, 200)
    // swinging every 2 s for 40, hitting at 1 s. Stuns on (Game_POE2_STUN).
    static InstanceSessionPoe2 Blocker(string activeSkill, double seconds)
    {
        var gem = new Poe2Gems.Gem("Metadata/Items/Gem/SkillGemTest", 3965, activeSkill, 1, 404, 405, 4, Poe2Gems.SkillKind, 1, 0, 0, 0,
            new Poe2Gems.Effect(342, activeSkill + "Player", 2, activeSkill, activeSkill, CastMs: 1000, Types: ["Channel"],
                Sets: [new Poe2Gems.StatSet(activeSkill + "Player", [StunPoe2.NoDecayDuringActionFlag],
                    new Dictionary<string, int> { [StunPoe2.DecayAfterActionDelayStat] = 2000 })]),
            [new Poe2Gems.Level(1, 100, [200], new Poe2Gems.Combat(0, 0, [new(0, 0)]))]);
        var table = new Poe2Gems([gem], []);
        int[] gems = [Poe2Gems.Encode(3965, 1, 0)];
        var warrior = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var attack = new Poe2Monsters.Attack(40, 40, 2000, 7, 21391, 26777);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(205, 200, 20, MonsterObjectPoe2.BaseComponents),
            variety, null, attack);
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 100,
            Skills: [.. warrior, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(warrior))]);
        var session = new InstanceSessionPoe2(player, monsters: [zombie], random: new Random(1), gems: gems, gemTable: table)
        {
            StunMessages = true,
        };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        session.OverrideSkill(activeSkill, new SkillBehaviourPoe2((_, _) => []) { Held = false, Seconds = _ => seconds });
        return session;
    }

    // A press at the ground beside the player (flags 0x0400).
    static byte[] PressAt(uint skill) => Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + "00000005" + "00000000");

    static bool IsActionHit(byte[] m) => m.Length > 2 && m[0] == 0x01 && m[1] == 0xcd;
    static ushort HitFlags(byte[] m) => (ushort)(m[StunPoe2.ActionHitFlagsAt] << 8 | m[StunPoe2.ActionHitFlagsAt + 1]);
}
