using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A monster's melee hit on the player timed by the clip the client plays (InstanceSessionPoe2.AnimationClock.cs):
/// the plain melee of an attack effect without an Animation plays the Melee key, and a swing timed by its clip's contact
/// event sends its hit queued (0x1cd kind bit 0 clear, the swing's sequence) two server frames before that contact.</summary>
public class MonsterHitSyncPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const uint Prowler = 0x1001;

    // Excerpt of data/poe2/animation-clips.json (build 26744644): the Werewolf Prowler's Melee pool (attack_01 contact 697,
    // attack_02 contact 758) and its skills map, which names its OffMelee and Frenzy but not its plain melee (GrantedEffects
    // 1195 has no Animation).
    static readonly Poe2AnimationClips Clips = Poe2AnimationClips.Parse("""
    {"build":"26744644","animations":{"Melee":[1,false]},
     "rigs":{"Metadata/Monsters/Werewolves/WerewolfProwler.ao":{"amd":"x","clips":{
        "attack_01":{"length":1500,"events":{"contact":[697]},"trail":[631,729]},
        "attack_02":{"length":1500,"events":{"contact":[758]},"trail":[728,818]}}}},
     "varieties":{"Metadata/Monsters/Werewolves/WerewolfProwler1":{"aos":["Metadata/Monsters/Werewolves/WerewolfProwler.ao"],
        "skills":{"7055":"Frenzy","1196":"OffMelee"},"slowToIdle":false,"usesAnimationLength":true,
        "acts":{"Melee":{"pool":[{"clip":"attack_01"},{"clip":"attack_02"}]}}}}}
    """);

    // The player at (200, 200), the prowler at (204, 200), already in reach; its melee is GrantedEffects 1195. Its
    // contactMs (the averaged one the server used before) is 727.
    static InstanceSessionPoe2 InWorld()
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Werewolves/WerewolfProwler1", 600,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 1500, MaximumAttackDistance: 12, MovementSpeed: 7, MaxAgroRange: 40,
            AttackEffect: 1195, ContactMs: 727);
        var attack = new Poe2Monsters.Attack(10, 10, 1500, 12, 21391, 26777) with { ContactMs = 727 };
        var monster = new Poe2Monster(variety.Id, 600, 4, new MonsterObjectPoe2(204, 200, 20, MonsterObjectPoe2.BaseComponents),
            variety, null, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58,
            Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))), monsters: [monster], random: new Random(1))
        {
            AnimationClips = Clips,
        };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    // The contact the client plays for the prowler's n-th swing: its Melee entry chosen by the swing's own sequence.
    static double ContactOf(int n) =>
        Clips.Swing("Metadata/Monsters/Werewolves/WerewolfProwler1", "Melee", InstanceSessionPoe2.ActionSequence(n), null,
            (-4, 0), (-4, 0), 1.5, melee: true).Timing!.ContactSeconds;

    static bool IsHit(byte[] m) => m[0] == 0x01 && m[1] == 0xcd;
    static bool IsLife(byte[] m) => m[0] == 0x01 && m[1] == 0xcf;

    [Fact]
    public void The_plain_melee_without_an_animation_is_timed_by_the_melee_clip_not_the_averaged_contact()
    {
        bool sync = InstanceSessionPoe2.MonsterHitSync;
        InstanceSessionPoe2.MonsterHitSync = false;
        try
        {
            var session = InWorld();
            session.Tick(0);                                     // the swing starts
            double contact = ContactOf(1);
            Assert.Contains(contact, new[] { 0.697, 0.758 });
            Assert.DoesNotContain(session.Tick(contact - 0.001), IsLife);
            Assert.Contains(session.Tick(contact), IsLife);      // at the clip's contact, not at 0.727
        }
        finally { InstanceSessionPoe2.MonsterHitSync = sync; }
    }

    [Fact]
    public void A_contact_timed_hit_goes_queued_two_frames_before_the_contact()
    {
        if (!Poe2AnimationClips.Enabled || !InstanceSessionPoe2.ActionSequences || !InstanceSessionPoe2.MonsterHitSync) return;
        var session = InWorld();
        session.Tick(0);
        double contact = ContactOf(1), lead = InstanceSessionPoe2.QueuedHitLeadSeconds;
        Assert.Equal(2 * InstanceSessionPoe2.FrameMs / 1000.0, lead);

        Assert.Empty(session.Tick(contact - lead - 0.001));
        var sent = session.Tick(contact - lead);

        // The action hit names the swing's own sequence with bit 0 clear (kind 0x10): the client holds it for its contact.
        var hit = sent.Single(IsHit);
        Assert.Equal(InstanceSkillsPoe2.ActionHit(Prowler, InstanceSessionPoe2.DefaultPlayerId, InstanceSkillsPoe2.MeleeHitFlags,
            InstanceSkillsPoe2.HitAngle(-4, 0), InstanceSessionPoe2.ActionSequence(1), applyNow: false), hit);
        Assert.Equal(0x10, hit[15]);
        // The damage is decided with the hit, but its life update waits for the strike (DeferredDamage): the 0x1cd
        // carries no amount and the client sets the pool when it reads the 0x1cf.
        Assert.Equal(48, session.PlayerLife);
        if (InstanceSessionPoe2.DeferredDamage)
        {
            double damageAt = contact - InstanceSessionPoe2.DeferredDamageLeadSeconds;
            Assert.DoesNotContain(sent, IsLife);
            Assert.DoesNotContain(session.Tick(damageAt - 0.001), IsLife);
            Assert.Contains(session.Tick(damageAt), m => IsLife(m) && m.SequenceEqual(InstanceCombatPoe2.LifeUpdate(InstanceSessionPoe2.DefaultPlayerId, 48)));
        }
        else Assert.Contains(sent, IsLife);
    }

    [Fact]
    public void The_queued_kind_clears_only_the_apply_now_bit()
    {
        byte Kind(byte[] m) => m[15];
        Assert.Equal(0x11, Kind(InstanceSkillsPoe2.ActionHit(1, 2, 0x4201, 0, 0x8001)));
        Assert.Equal(0x10, Kind(InstanceSkillsPoe2.ActionHit(1, 2, 0x4201, 0, 0x8001, applyNow: false)));
        Assert.Equal(0x30, Kind(InstanceSkillsPoe2.ActionHit(1, 2, 0x4201, 0, 0x8001, InstanceSkillsPoe2.FirstDetachedClone, applyNow: false)));
        Assert.Equal(0x01, Kind(InstanceSkillsPoe2.ActionHit(1, 2, 0x4201, 0, sequence: null)));
        Assert.Throws<ArgumentException>(() => InstanceSkillsPoe2.ActionHit(1, 2, 0x4201, 0, sequence: null, applyNow: false));
    }

    // Excerpt of data/poe2/animation-clips.json (build 26744644): the Rotten Wolf's only Melee clip, attack_02, a Forward
    // Rectangle (156.069 units long, 121.387 wide) swept over 0.2402..0.3855 of its 866 ms, no contact event.
    const string Wolf = "Metadata/Monsters/Wolves/RottenWolf1_";
    static readonly Poe2AnimationClips WolfClips = Poe2AnimationClips.Parse("""
    {"build":"26744644","animations":{"Melee":[1,false]},
     "rigs":{"Metadata/Monsters/Wolves/WolfZombie.ao":{"amd":"x","clips":{
        "attack_02":{"length":866,"patterns":[{"shape":"Rectangle","direction":"Forward","rotation":0.0,"angle":0.0,
          "length":156.06900024414062,"width":121.38700103759766,"xScale":1.0,"offset":[0.0,0.0],"localOffset":[0.0,0.0],
          "keys":[[0.2402230054140091,0.0],[0.3854750096797943,1.0]]}]}}}},
     "varieties":{"Metadata/Monsters/Wolves/RottenWolf1_":{"aos":["Metadata/Monsters/Wolves/WolfZombie.ao"],
        "skills":{"7048":"SpellBuffCold"},"slowToIdle":false,"usesAnimationLength":true,
        "acts":{"Melee":{"pool":[{"clip":"attack_02"}]}}}}}
    """);

    // The wolf (MonsterVarieties: ModelSizeMultiplier 90, ObjectSize 2, MaximumAttackDistance 9) 4 cells east of the player.
    static InstanceSessionPoe2 WolfInWorld()
    {
        var variety = new Poe2Monsters.Variety(Wolf, 384, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2250,
            MinimumAttackDistance: 6, MaximumAttackDistance: 9, MovementSpeed: 30, ObjectSize: 2, MaxAgroRange: 105,
            AttackEffect: 1195, ModelSizeMultiplier: 90);
        var attack = new Poe2Monsters.Attack(10, 10, 2250, 9, 21391, 26777);
        var monster = new Poe2Monster(variety.Id, 600, 4, new MonsterObjectPoe2(204, 200, 20, MonsterObjectPoe2.BaseComponents),
            variety, null, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58,
            Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior))), monsters: [monster], random: new Random(1))
        {
            AnimationClips = WolfClips,
        };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    // When the wolf's sweep reaches the player 4 cells west: the segment leaves the centre of the wolf's cell (+0.5 cell)
    // and the player's square (3 cells, its targeting size, round its cell) starts 1 cell west of the wolf's, so the tip
    // touches it after 1.5 cells of R = 156.069 / 10.87 × 0.9 (the actor scale; more than its size 2 + 3).
    static double WolfSweepSeconds()
    {
        double range = 156.06900024414062 / Poe2AnimationClock.UnitsPerCell * 0.9;
        // The server times the clip in whole ms (Poe2AnimationClips.SwingOn).
        return Math.Round(866 * (0.2402230054140091 + 1.5 / range * (0.3854750096797943 - 0.2402230054140091))) / 1000;
    }

    [Fact]
    public void A_forward_rectangle_sweep_times_the_rotten_wolf()
    {
        var reach = new Poe2AnimationClock.Reach(0.9, 2, Poe2ClientReach.Player);
        var facing = Poe2AnimationClock.SwingFacing((-4, 0), 9);
        Assert.Equal((-9.0, 0.0), facing);
        var (timing, gap) = WolfClips.Swing(Wolf, "Melee", InstanceSessionPoe2.ActionSequence(1), null, facing, (-4, 0), 2.25,
            melee: true, reach);
        Assert.True(timing is not null, gap);
        Assert.Equal(("attack_02", "sweep"), (timing!.Clip, timing.Source));
        Assert.Equal(WolfSweepSeconds(), timing.ContactSeconds, 9);
        // Out of its reach (R 12.9 cells and the player's 3) the sweep never touches the player.
        Assert.Null(WolfClips.Swing(Wolf, "Melee", 0x8001, null, (-30, 0), (-17, 0), 2.25, true, reach).Timing);
    }

    [Fact]
    public void A_swept_swing_goes_queued_two_frames_before_its_sweep_and_its_damage_at_the_strike()
    {
        if (!Poe2AnimationClips.Enabled || !InstanceSessionPoe2.ActionSequences || !InstanceSessionPoe2.MonsterHitSync) return;
        var session = WolfInWorld();
        session.Tick(0);                                         // the swing starts
        double strike = WolfSweepSeconds(), lead = InstanceSessionPoe2.QueuedHitLeadSeconds;
        Assert.DoesNotContain(session.Tick(strike - lead - 0.001), IsHit);
        var sent = session.Tick(strike - lead);
        // Queued with the swing's sequence: the client plays it when its own sweep takes the player (0x141a16550 →
        // 0x14197d6b0), however late it started the swing.
        var hit = sent.Single(IsHit);
        Assert.Equal(0x10, hit[15]);
        Assert.Equal(InstanceSessionPoe2.ActionSequence(1), (ushort)(hit[16] << 8 | hit[17]));
        if (!InstanceSessionPoe2.DeferredDamage) return;
        double damageAt = strike - InstanceSessionPoe2.DeferredDamageLeadSeconds;
        Assert.DoesNotContain(sent, IsLife);
        Assert.DoesNotContain(session.Tick(damageAt - 0.001), IsLife);
        Assert.Contains(session.Tick(damageAt), IsLife);
    }

    [Fact]
    public void The_client_plays_a_queued_hit_at_a_contact_event_or_at_a_melee_sweep()
    {
        Assert.True(InstanceSessionPoe2.ClientPlaysQueued("contact", meleeAction: false));
        Assert.True(InstanceSessionPoe2.ClientPlaysQueued("sweep", meleeAction: true));
        // Only the Melee class sweeps its patterns (its +0x418 swing driver); another action's pattern plays nothing.
        Assert.False(InstanceSessionPoe2.ClientPlaysQueued("sweep", meleeAction: false));
    }

    [Fact]
    public void A_deferred_life_update_takes_the_life_when_it_goes_out()
    {
        // A later hit may have taken more life meanwhile: the held 0x1cf goes out with the life of then, not of the
        // decision, and the other messages unchanged.
        var session = InWorld();
        var stun = new byte[] { 0x01, 0xfc, 1, 2, 3 };
        var sent = session.RefreshPlayerPools([InstanceCombatPoe2.LifeUpdate(InstanceSessionPoe2.DefaultPlayerId, 99), stun,
            InstanceCombatPoe2.LifeUpdate(Prowler, 7)]).ToList();
        Assert.Equal(InstanceCombatPoe2.LifeUpdate(InstanceSessionPoe2.DefaultPlayerId, session.PlayerLife), sent[0]);
        Assert.Equal(stun, sent[1]);
        Assert.Equal(InstanceCombatPoe2.LifeUpdate(Prowler, 7), sent[2]);
    }
}
