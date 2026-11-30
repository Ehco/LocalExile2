using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Light stun, heavy stun and primed for stun (PORTING-POE2.md, wave 82: StunPoe2, InstanceSessionPoe2.Stun.cs).</summary>
public class StunPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Player = InstanceSessionPoe2.DefaultPlayerId;

    [Fact]
    public void The_light_stun_chance_is_the_hit_against_the_threshold_from_15_percent()
    {
        Assert.Equal(0, StunPoe2.LightStunChance(14, 100));
        Assert.Equal(0.15, StunPoe2.LightStunChance(15, 100), 6);
        Assert.Equal(0.5, StunPoe2.LightStunChance(50, 100), 6);
        Assert.Equal(1, StunPoe2.LightStunChance(250, 100));
        Assert.Equal(0, StunPoe2.LightStunChance(50, 0));
    }

    [Fact]
    public void Physical_and_melee_hits_build_up_more()
    {
        // The player's: 50 % more each; the monsters' (Monster.ot): physical 100 %, melee 33 % more.
        Assert.Equal(225, StunPoe2.StunDamage(100, 0, physical: true, melee: true, byPlayer: true), 6);
        Assert.Equal(150, StunPoe2.StunDamage(100, 0, physical: false, melee: true, byPlayer: true), 6);
        Assert.Equal(266, StunPoe2.StunDamage(100, 0, physical: true, melee: true, byPlayer: false), 6);
        Assert.Equal(200, StunPoe2.StunDamage(100, 0, physical: true, melee: false, byPlayer: false), 6);
        Assert.Equal(0, StunPoe2.StunDamage(100, -100, physical: true, melee: true, byPlayer: true));   // Boneshatter's strike
        Assert.Equal(300, StunPoe2.StunDamage(100, 200, physical: false, melee: false, byPlayer: true), 6);
    }

    static double Never() => 1;
    static double Always() => 0;

    [Fact]
    public void A_full_buildup_heavy_stuns_for_two_seconds_and_starts_again()
    {
        var p = new StunPoe2.Poise();
        Assert.Equal(StunPoe2.Outcome.None, p.Hit(10, 100, MonsterRarity.Normal, 0, Never, 0));
        Assert.Equal(StunPoe2.Outcome.None, p.Hit(80, 100, MonsterRarity.Normal, 0, Never, 1));
        Assert.Equal(StunPoe2.Outcome.Heavy, p.Hit(10, 100, MonsterRarity.Normal, 0, Never, 2));
        Assert.Equal(0, p.Buildup);
        Assert.True(p.HeavyStunned(3.9));
        Assert.False(p.Stunned(4.1));
        // No build-up while heavy-stunned.
        Assert.Equal(StunPoe2.Outcome.None, p.Hit(50, 100, MonsterRarity.Normal, 0, Always, 3));
        Assert.Equal(0, p.Buildup);
    }

    [Fact]
    public void A_light_stun_is_rolled_from_its_chance()
    {
        var p = new StunPoe2.Poise();
        Assert.Equal(StunPoe2.Outcome.None, p.Hit(30, 100, MonsterRarity.Normal, 0, () => 0.31, 0));      // 30 %: a miss
        Assert.Equal(StunPoe2.Outcome.Light, p.Hit(30, 100, MonsterRarity.Normal, 0, () => 0.29, 1));     // a hit
        Assert.True(p.Stunned(1.49));
        Assert.False(p.Stunned(1.51));                                                                      // 0.5 s
        Assert.Equal(60, p.Buildup, 6);                                                                     // both built up
        var q = new StunPoe2.Poise();
        Assert.Equal(StunPoe2.Outcome.None, q.Hit(10, 100, MonsterRarity.Normal, 0, () => throw new InvalidOperationException(), 0));
    }

    [Fact]
    public void The_buildup_decays_after_eight_seconds_without_a_hit()
    {
        var p = new StunPoe2.Poise();
        p.Hit(50, 100, MonsterRarity.Normal, 0, Never, 0);
        p.Decay(100, 8);
        Assert.Equal(50, p.Buildup, 6);
        p.Decay(100, 10);                                                                                   // 5 % a second
        Assert.Equal(40, p.Buildup, 6);
        p.Decay(100, 30);
        Assert.Equal(0, p.Buildup);
    }

    [Fact]
    public void A_crushing_blow_on_a_primed_target_heavy_stuns_it()
    {
        var p = new StunPoe2.Poise();
        p.Hit(45, 100, MonsterRarity.Normal, 0, Never, 0);
        Assert.True(p.Primed(100, MonsterRarity.Normal));       // 40 % for a normal monster
        Assert.False(p.Primed(100, MonsterRarity.Rare));        // 60 % for a rare one
        Assert.Equal(StunPoe2.Outcome.None, p.Hit(1, 100, MonsterRarity.Rare, StunPoe2.CrushingStunPercent, Never, 1));
        Assert.Equal(StunPoe2.Outcome.Heavy, p.Hit(1, 100, MonsterRarity.Normal, StunPoe2.CrushingStunPercent, Never, 2));
    }

    [Fact]
    public void The_actor_animation_message_is_header_float_and_row()
    {
        Assert.Equal(Convert.FromHexString("01FC" + "00000042" + "00000000" + "00" + "0000" + "40000000" + "00E7"),
            StunPoe2.ActorAnimation(0x42, 2f, StunPoe2.HeavyStunAnimation));
    }

    // The player (life 58) at (200, 200), a zombie in reach at (205, 200) that swings every 2 s for `damage`, hitting at 1 s.
    static InstanceSessionPoe2 Fight(int damage, bool stuns)
    {
        var skills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var attack = new Poe2Monsters.Attack(damage, damage, 2000, 7, 21391, 26777);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(205, 200, 20, MonsterObjectPoe2.BaseComponents),
            variety, null, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: skills),
            monsters: [zombie], random: new Random(1)) { StunMessages = stuns };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    [Fact]
    public void A_big_monster_hit_heavy_stuns_the_player()
    {
        // 40 physical melee: 106 stun against a threshold of 58 life.
        var session = Fight(40, stuns: true);
        session.Tick(0);
        var hit = session.Tick(1);

        Assert.Equal(18, session.PlayerLife);
        Assert.Contains(StunPoe2.ActorAnimation(Player, 2f, StunPoe2.HeavyStunAnimation), hit);
        Assert.Contains(InstanceCombatPoe2.StatsUpdate(Player, [(StunPoe2.IsHeavyStunnedKey, 1)]), hit);
        Assert.True(session.PlayerHeavyStunned(2.9));
        // A skill use while stunned is dropped.
        Assert.Empty(session.Handle(Convert.FromHexString("01A500" + ActorSkillsPoe2.FirstSkillId.ToString("X8") + "0400FF00" + "00000005" + "00000000"), 1.5));
        Assert.Contains(InstanceCombatPoe2.StatsUpdate(Player, [(StunPoe2.IsHeavyStunnedKey, 0)]), session.Tick(3.05));
        Assert.False(session.PlayerStunned(3.05));
    }

    [Fact]
    public void Without_the_switch_the_player_is_not_stunned_and_nothing_is_sent()
    {
        var session = Fight(40, stuns: false);
        session.Tick(0);
        var hit = session.Tick(1);

        Assert.Equal(18, session.PlayerLife);
        Assert.DoesNotContain(hit, m => m[0] == 0x01 && m[1] == 0xfc);
        Assert.False(session.PlayerStunned(1.5));
    }

    [Fact]
    public void A_small_hit_on_the_player_builds_up_without_a_stun()
    {
        // 4 damage: 10.6 stun, 18 % of 58 at most a light stun's chance (rolled); the build-up stays.
        var session = Fight(4, stuns: true);
        session.StunRandom = new Random(0);
        session.Tick(0);
        session.Tick(1);
        Assert.InRange(session.PlayerStunShare, 0.18, 0.19);
        Assert.False(session.PlayerHeavyStunned(1.2));
    }
}
