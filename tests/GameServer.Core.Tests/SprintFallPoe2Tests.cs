using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A PoE2 player hit while sprinting falls (InstanceSessionPoe2.SprintFall.cs; PORTING-POE2.md, "Hit while
/// sprinting"). A zombie that reaches everywhere swings every 2 s and hits a second into the swing.</summary>
public class SprintFallPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] East = Convert.FromHexString("00630080B400000000");
    static readonly byte[] Roll = Convert.FromHexString("01A500000001030400FF0000000007FFFFFFE8");
    static readonly byte[] Punch = Convert.FromHexString("01A500000001020400FF0000000007FFFFFFE8");
    static readonly byte[] RollKeyUp = Convert.FromHexString("02E60000"), ButtonUp = Convert.FromHexString("01AC00");
    const string Zombie = "Metadata/Monsters/Zombies/CourtGuardZombieUnarmed";
    const ushort Node = 4000;
    const uint Player = InstanceSessionPoe2.DefaultPlayerId;
    const double Frame = 1 / 30.0;

    static readonly Poe2Items.ItemType Shield = new("Metadata/Items/Armours/Shields/FourShieldStr1", 2492, "Test Shield", 3183614851, 2, 4, 1,
        42481, ["Base", "Mods", "Armour", "Sockets"], ItemClass: 26, Stance: 9, Wieldable: 12, ClassName: "Shield", Block: 30);

    // The zombie's swing timed by its clip's contact event, for which the server sends the hit ahead (MonsterHitSyncPoe2Tests).
    static readonly Poe2AnimationClips Contact = Poe2AnimationClips.Parse("""
        {"build":"26744644","animations":{"Melee":[1,false]},
         "rigs":{"z.ao":{"amd":"x","clips":{"attack_01":{"length":2000,"events":{"contact":[1000]},"trail":[950,1050]}}}},
         "varieties":{"Metadata/Monsters/Zombies/CourtGuardZombieUnarmed":{"aos":["z.ao"],"skills":{},"slowToIdle":false,"usesAnimationLength":true,
            "acts":{"Melee":{"pool":[{"clip":"attack_01"}]}}}}}
        """);

    // Every roll the lowest: a shield blocks, and an evasion that can stop the hit does.
    sealed class Zeros : Random { public override int Next(int maximum) => 0; }

    // A fight walked frame by frame: what the client got, and when.
    sealed class Fight
    {
        public readonly InstanceSessionPoe2 Session;
        public readonly List<(double At, byte[] Message)> Sent = [];
        public double Now;

        public Fight(int damage = 1, uint life = 1000, uint shield = 0, int accuracy = 0, bool rules = false, bool offHand = false,
            Poe2HitTypes? types = null, bool contact = false, params (string Id, int Value)[] passive)
        {
            var warrior = Poe2Classes.Of(CharacterClass.Warrior);
            var variety = new Poe2Monsters.Variety(Zombie, 1736, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000,
                MaximumAttackDistance: 2000, MovementSpeed: 7, MaxAgroRange: 2000, AttackEffect: contact ? 1195 : -1);
            var zombie = new Poe2Monster(Zombie, 1736, 2, new MonsterObjectPoe2(205, 200, 20, MonsterObjectPoe2.BaseComponents), variety,
                new Poe2Monsters.LevelStats(2, 20, 10, 10, Accuracy: accuracy, Evasion: 0, Armour: 0), new(damage, damage, 2000, 2000, 21391, 26777));
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(200, 200, life, EnergyShield: shield, ClassRow: warrior.Index,
                    Skills: Poe2StartingSkills.For(warrior)), monsters: [zombie], random: new Random(1),
                itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Shield.Id] = Shield },
                items: offHand ? [new(Poe2Equipment.Offhand1Row + 1u, 0, 0, Shield.Hash, 1)] : null,
                passiveNodes: new Poe2Passives(new Dictionary<ushort, Poe2Passives.Node>
                    { [Node] = new(Node, "n", "n", [.. passive.Select((p, i) => (p.Id, 0x7000u + (uint)i, p.Value))]) }),
                passives: passive.Length == 0 ? null : [Poe2Passives.Encode(Node, 0)])
            { CombatRules = rules, CombatRandom = new Zeros(), PlayerAilments = types is not null, StunMessages = false };
            if (types is not null) Session.HitTypes = types;
            if (contact) Session.AnimationClips = Contact;
            Session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
            Session.Handle(East, 0);
        }

        public void Until(double time)
        {
            for (; Now < time - 1e-9; Now += Frame) Sent.AddRange(Session.Tick(Now).Select(m => (Now, m)));
        }

        public Fight Send(byte[] message)
        {
            Sent.AddRange(Session.Handle(message, Now).Select(m => (Now, m)));
            return this;
        }

        // Sprinting from half a second after `at`, the key held.
        public Fight Sprint(double at)
        {
            Until(at);
            return Send(Roll);
        }

        public int Hits => Sent.Count(s => IsHit(s.Message));
        public byte[] LastHit => Sent.Last(s => IsHit(s.Message)).Message;
        public bool Fell => Hits > 0 && HitBuildupPoe2.Of(LastHit)[HitBuildupPoe2.HeavyStun] == HitBuildupPoe2.Full;
        public int IndexOf(uint stat, int value) =>
            Sent.FindIndex(s => s.Message.SequenceEqual(InstanceCombatPoe2.StatsUpdate(Player, [(stat, value)])));
    }

    static bool IsHit(byte[] m) => m.Length > 2 && m[0] == 0x01 && m[1] == 0xcd;

    // When the first hit lands, and a time by which its messages are out.
    static readonly double HitAt = FirstHit();
    static double After => HitAt + 0.2;

    static double FirstHit()
    {
        var fight = new Fight();
        while (fight.Session.PlayerLife == 1000) fight.Until(fight.Now + Frame);
        return fight.Now - Frame;
    }

    [Theory]
    [InlineData(1, 0u)]     // a thousandth of the life: no stun by its size
    [InlineData(1, 50u)]    // and one the energy shield takes whole
    [InlineData(400, 0u)]
    public void A_hit_while_sprinting_knocks_the_player_down_whatever_its_damage(int damage, uint shield)
    {
        var fight = new Fight(damage, shield: shield).Sprint(HitAt - 0.8);
        fight.Until(HitAt);
        Assert.True(fight.Session.Sprinting);
        fight.Until(After);

        Assert.True(fight.Fell);
        Assert.False(fight.Session.Sprinting);
        Assert.True(fight.Session.PlayerHeavyStunned(HitAt + 2.9));
        Assert.False(fight.Session.PlayerHeavyStunned(HitAt + 3));
        if (shield > 0) Assert.Equal(1000, fight.Session.PlayerLife);
        // The client has the stun's length and what lifts its immunity before the hit, and that the sprint is over.
        int hit = fight.Sent.FindIndex(s => IsHit(s.Message));
        Assert.InRange(fight.IndexOf(StunPoe2.BaseHeavyStunDurationKey, 3000), 0, hit);
        Assert.InRange(fight.IndexOf(StunPoe2.AllHitsStunYouKey, 1), 0, hit);
        Assert.True(fight.IndexOf(StunPoe2.IsHeavyStunnedKey, 1) > 0);
        Assert.Contains(fight.Sent, s => s.Message.SequenceEqual(InstanceCombatPoe2.StatsUpdate(Player,
            [(InstanceSessionPoe2.IsSprintingStat, 0), (InstanceSessionPoe2.MoveSpeedFromSprintStat, 0), (Poe2CharacterStats.MovementVelocityPermyriad, 0)])));
    }

    [Fact]
    public void The_player_lies_for_3_seconds_acts_on_nothing_and_walks_on_after()
    {
        var fight = new Fight().Sprint(HitAt - 0.8);
        fight.Until(After);
        var at = fight.Session.Walk.Cell(fight.Now);
        int sent = fight.Sent.Count;
        // The roll's key let go and pressed again, and a punch's click: nothing starts.
        fight.Send(RollKeyUp).Send(Punch).Send(ButtonUp).Send(Roll);
        Assert.Null(fight.Session.RollEnd);
        fight.Until(HitAt + 2.9);
        Assert.Equal(at, fight.Session.Walk.Cell(fight.Now));
        Assert.DoesNotContain(fight.Sent.Skip(sent), s => s.Message[0] == 0x01 && s.Message[1] == 0xc8
            && s.Message.AsSpan(2, 4).SequenceEqual(new byte[] { 0, 0, (byte)(Player >> 8), (byte)(Player & 0xff) }));

        // The zombie's second hit, 2 s after the first, did not make it longer. The roll pressed on the ground was none, so
        // no sprint comes of its key.
        Assert.Equal(2, fight.Hits);
        double up = HitAt + 3;
        fight.Until(up + 0.8);
        Assert.False(fight.Session.PlayerStunned(fight.Now));
        Assert.False(fight.Session.Sprinting);
        Assert.InRange(fight.Session.Walk.Cell(fight.Now).X - at.X, 28, 31);   // 0.8 s at 37 cells/s
        Assert.True(fight.IndexOf(StunPoe2.IsHeavyStunnedKey, 0) > 0);
        Assert.True(fight.IndexOf(StunPoe2.AllHitsStunYouKey, 0) > 0);

        // Up again, it rolls and sprints.
        fight.Send(Roll);
        Assert.NotNull(fight.Session.RollEnd);
        fight.Until(fight.Now + 0.6);
        Assert.True(fight.Session.Sprinting);
    }

    [Fact]
    public void The_fall_does_not_wait_for_the_swings_contact()
    {
        static bool Now(byte[] hit) => (hit[StunPoe2.ActionHitFlagsAt + 2] & 1) != 0;
        if (!Poe2AnimationClips.Enabled || !InstanceSessionPoe2.ActionSequences || !InstanceSessionPoe2.MonsterHitSync) return;
        var walks = new Fight(contact: true);
        walks.Until(After);
        Assert.False(Now(walks.LastHit));       // a hit on who walks waits for it
        var fall = new Fight(contact: true).Sprint(HitAt - 0.8);
        fall.Until(After);
        Assert.True(fall.Fell);
        Assert.True(Now(fall.LastHit));
        byte[] queued = InstanceSkillsPoe2.ActionHit(0x1001, Player, InstanceSkillsPoe2.MeleeHitFlags, 7, sequence: 0x8001, applyNow: false);
        Assert.False(Now(queued));
        Assert.Equal(InstanceSkillsPoe2.ActionHit(0x1001, Player, InstanceSkillsPoe2.MeleeHitFlags, 7, sequence: 0x8001),
            InstanceSkillsPoe2.PlayedNow(queued));
    }

    [Fact]
    public void A_hit_on_a_walking_player_knocks_nobody_down()
    {
        var fight = new Fight();
        fight.Until(After);
        Assert.Equal(1, fight.Hits);
        Assert.False(fight.Fell);
        Assert.False(fight.Session.PlayerStunned(fight.Now));
        Assert.Equal(-1, fight.IndexOf(StunPoe2.AllHitsStunYouKey, 1));
    }

    [Theory]
    [InlineData(0.55, false)]   // the sprint's first tenth of a second
    [InlineData(0.65, true)]
    public void The_sprints_first_moments_are_safe(double rolledBefore, bool falls)
    {
        var fight = new Fight().Sprint(HitAt - rolledBefore);
        fight.Until(After);
        Assert.Equal(1, fight.Hits);
        Assert.Equal(falls, fight.Fell);
        Assert.Equal(!falls, fight.Session.Sprinting);
    }

    [Fact]
    public void A_roll_out_of_the_sprint_is_safe_too()
    {
        var fight = new Fight().Sprint(HitAt - 0.9);
        fight.Until(HitAt - 0.2);
        Assert.True(fight.Session.Sprinting);
        fight.Send(Roll);
        fight.Until(After);
        Assert.Equal(1, fight.Hits);
        Assert.False(fight.Fell);
        Assert.True(fight.Session.Sprinting);
    }

    [Theory]
    [InlineData(0.1, true)]     // sprint_end_stun_linger_duration_ms = 200
    [InlineData(0.3, false)]
    public void A_hit_right_after_the_sprint_still_knocks_the_player_down(double endedBefore, bool falls)
    {
        var fight = new Fight().Sprint(HitAt - 0.95);
        fight.Until(HitAt - endedBefore);
        fight.Send(RollKeyUp);
        Assert.False(fight.Session.Sprinting);
        fight.Until(After);
        Assert.Equal(falls, fight.Fell);
    }

    [Fact]
    public void An_evaded_or_blocked_hit_does_not()
    {
        foreach (var (fight, outcome) in new[]
        {
            (new Fight(rules: true, accuracy: 1, passive: ("base_evasion_rating", 100000)), InstanceSessionPoe2.DefenceOutcome.Evaded),
            (new Fight(rules: true, offHand: true), InstanceSessionPoe2.DefenceOutcome.Blocked),
        })
        {
            fight.Sprint(HitAt - 0.8).Until(After);
            Assert.Equal(outcome, fight.Session.LastDefence);
            Assert.True(fight.Session.Sprinting);
            Assert.False(fight.Session.PlayerStunned(fight.Now));
        }
    }

    [Fact]
    public void Damage_over_time_does_not()
    {
        var types = new Poe2HitTypes([.. Enumerable.Range(1, 100).Select(_ => (40, 20))], new Dictionary<string, Poe2HitTypes.VarietyHits>
        {
            [Zombie] = new(new("Test", new Dictionary<Poe2DamageType, int> { [Poe2DamageType.Physical] = 100 },
                new Dictionary<string, int> { ["attacks_inflict_bleeding_on_hit"] = 1 }), null),
        });
        var fight = new Fight(damage: 100, types: types).Sprint(HitAt + 0.1);   // hit walking, bleeding while it sprints
        fight.Until(HitAt + 0.8);
        Assert.True(fight.Session.Sprinting);
        int life = fight.Session.PlayerLife;
        fight.Until(HitAt + 1.8);
        Assert.True(fight.Session.PlayerLife < life);
        Assert.Equal(1, fight.Hits);
        Assert.True(fight.Session.Sprinting);
        Assert.False(fight.Session.PlayerStunned(fight.Now));
    }

    [Theory]
    [InlineData("cannot_be_heavy_stunned", 0)]
    [InlineData("cannot_be_heavy_stunned_while_sprinting", 0)]
    [InlineData("cannot_be_heavy_stunned_while_sprinting_if_hit_recently", 1)]   // the first hit finds nobody hit recently
    public void The_stats_that_keep_a_sprinter_up_do(string stat, int hitsBefore)
    {
        var fight = new Fight(passive: (stat, 1)).Sprint(HitAt + 2 * hitsBefore - 0.8);
        fight.Until(After + 2 * hitsBefore);
        Assert.Equal(hitsBefore + 1, fight.Hits);
        Assert.True(fight.Session.Sprinting);
        Assert.False(fight.Session.PlayerStunned(fight.Now));
        if (hitsBefore == 0) return;

        var first = new Fight(passive: (stat, 1)).Sprint(HitAt - 0.8);
        first.Until(After);
        Assert.True(first.Fell);
    }

    [Fact]
    public void With_Unwavering_Stance_a_hit_fills_35_percent_of_the_bar()
    {
        var fight = new Fight(passive: ("keystone_unwavering_stance", 1)).Sprint(HitAt - 0.8);
        fight.Until(After);
        Assert.False(fight.Fell);
        Assert.Equal(0.35, fight.Session.PlayerStunShare, 6);
        fight.Until(After + 2);
        Assert.True(fight.Session.Sprinting);
        fight.Until(After + 4);
        Assert.Equal(3, fight.Hits);
        Assert.True(fight.Fell);
    }

    [Fact]
    public void A_deadly_hit_stuns_nobody_and_a_resurrection_lifts_a_fall()
    {
        var dead = new Fight(damage: 2000).Sprint(HitAt - 0.8);
        dead.Until(After);
        Assert.Equal(0, dead.Session.PlayerLife);
        Assert.False(dead.Fell);
        Assert.False(dead.Session.Sprinting);
        Assert.False(dead.Session.PlayerStunned(dead.Now));

        // Knocked down by the first hit, dead by the second, up again at the checkpoint before the 3 s are over.
        var fight = new Fight(damage: 600).Sprint(HitAt - 0.8);
        fight.Until(HitAt + 2.2);
        Assert.Equal(0, fight.Session.PlayerLife);
        Assert.True(fight.Session.PlayerStunned(fight.Now));
        fight.Send([0x00, 0x6c, 0x00, 0x00]);
        fight.Until(fight.Now + 2 * Frame);
        Assert.Equal(1000, fight.Session.PlayerLife);
        Assert.False(fight.Session.PlayerStunned(fight.Now));
        Assert.True(fight.IndexOf(StunPoe2.IsHeavyStunnedKey, 0) > 0);
        Assert.True(fight.IndexOf(StunPoe2.AllHitsStunYouKey, 0) > 0);
        fight.Send(Roll);
        Assert.NotNull(fight.Session.RollEnd);
    }
}
