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
        Assert.Contains(sent, IsLife);
        Assert.Equal(48, session.PlayerLife);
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
}
