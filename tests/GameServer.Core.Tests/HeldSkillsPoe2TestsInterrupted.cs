using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A held attack whose swing a freeze cuts short, with a heavy stun on top that outlasts it: nothing lands or is
/// paid for until both are over, then the hold goes on once if the button is still held.</summary>
public class HeldSkillsPoe2TestsInterrupted
{
    const uint Punch = 0x102, Strike = InstanceGemsPoe2.FirstGemSkillId, Freezer = 0x1001;
    const int Life = 1000, MonsterLife = 100_000, Cost = 20;
    const string Zombie = "Metadata/Monsters/Test/Zombie";
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    static readonly byte[] Release = Convert.FromHexString("01AC00");
    static readonly Poe2Items.ItemType Club = Weapon(5, 13), Bow = Weapon(Poe2Items.BowWieldable, 120);

    static Poe2Items.ItemType Weapon(int wieldable, int range) =>
        new($"Metadata/Items/Weapons/Test{wieldable}", 1, "Test", 1, 2, 3, 1, 1, [], Weapon: new(100, 100, 800, range, 500), Wieldable: wieldable);

    // A gem's attack of 0.8 s with the weapon: a strike, or with a bow an arrow.
    static Poe2Gems Table(bool bow)
    {
        string[] types = bow ? ["Attack", "Projectile", "RangedAttack"] : ["Attack", "Melee", "MeleeSingleTarget"];
        var hit = bow ? new Poe2Gems.Hit(0, 0, Projectiles: 1, Flags: Poe2Gems.HitFlags.Projectile) : new(0, 0);
        return new([new("Metadata/Items/Gems/Test", 700, "Test", 700, 700, 700, 1, Poe2Gems.SkillKind, 1, 100, 0, 0,
            new Poe2Gems.Effect(700, "Test", 700, "Test", "Test", Types: types,
                Sets: [new("Test", bow ? ["base_is_projectile"] : [], new Dictionary<string, int>())]),
            [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [hit], Cost))], SkillTypes: types)], []);
    }

    sealed class Fight
    {
        public readonly InstanceSessionPoe2 Session;
        public double Now;
        public readonly List<double> Starts = [], Debits = [], Contacts = [];

        // The freezer at (204, 200) hits once at 10 s and the stunner at (200, 204) soon after 11 s; their next swings are far
        // off. The player freezes for 2 s and is then heavy-stunned for 3 s.
        public Fight(bool bow = false, bool stunned = true)
        {
            Poe2Monster Monster(int x, int y, int seconds, int damage, bool freezes) => new(Zombie + freezes, 1736, 2,
                new MonsterObjectPoe2(x, y, MonsterLife, MonsterObjectPoe2.BaseComponents),
                new Poe2Monsters.Variety(Zombie + freezes, 1736, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: seconds * 1000,
                    MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40), null, new(damage, damage, seconds * 1000, 7, 21391, 26777));
            Poe2HitTypes.VarietyHits Hits(Poe2DamageType type, params (string Id, int Value)[] stats) =>
                new(new("Test", new Dictionary<Poe2DamageType, int> { [type] = 100 }, stats.ToDictionary(s => s.Id, s => s.Value)), null);
            var table = Table(bow);
            int[] gems = [Poe2Gems.Encode(700, 1, 0)];
            var weapon = bow ? Bow : Club;
            var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(Warrior, weapon), Poe2StartingSkills.WeaponSetOneSource);
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: Life, Mana: 1000, ClassRow: 6,
                    Skills: [.. Poe2StartingSkills.For(Warrior), .. InstanceGemsPoe2.Skills(table, gems, hand)]),
                monsters: stunned ? [Monster(204, 200, 20, 20, true), Monster(200, 204, 22, 400, false)] : [Monster(204, 200, 20, 20, true)],
                random: new Random(1), gems: gems, gemTable: table)
            {
                PlayerAilments = true, StunMessages = true, PlayerHeavyStunnableOverride = true, Buffs = new([]),
                HitTypes = new([.. Enumerable.Range(1, 100).Select(_ => (1_000_000, 1_000_000))], new Dictionary<string, Poe2HitTypes.VarietyHits>
                {
                    [Zombie + true] = Hits(Poe2DamageType.Cold, ("active_skill_hit_damage_freeze_multiplier_+%_final", 10_000)),
                    [Zombie + false] = Hits(Poe2DamageType.Physical),
                }),
            };
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
            Session.Tick(0);
        }

        public void Until(double end)
        {
            while (Now < end - 1e-9)
            {
                Now = Math.Round(Now + 0.01, 2);
                int mana = Session.PlayerMana, life = Session.MonsterLife(0);
                Note(Session.Tick(Now), mana);
                if (Session.MonsterLife(0) < life) Contacts.Add(Now);
            }
        }

        public void Send(byte[] message)
        {
            int mana = Session.PlayerMana;
            Note(Session.Handle(message, Now), mana);
        }

        void Note(IEnumerable<byte[]> sent, int mana)
        {
            Starts.AddRange(sent.Where(m => m[0] == 0x01 && m[1] == 0xc8
                && BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) == InstanceSessionPoe2.DefaultPlayerId).Select(_ => Now));
            if (Session.PlayerMana < mana) Debits.Add(Now);
        }

        public void Clear() { Starts.Clear(); Debits.Clear(); Contacts.Clear(); }
    }

    static byte[] Press(uint skill, bool onMonster) => Convert.FromHexString("01A500" + skill.ToString("X8")
        + (onMonster ? "0400FF08" + Freezer.ToString("X8") + "000000CC" + "000000C8" : "0400FF00" + "00000004" + "00000000"));

    // The start of the swing that the freeze cuts, so far before it that the contact would come during the freeze.
    const double Pressed = 9.9, Frozen = 10;

    public static TheoryData<string, bool, bool> Uses()
    {
        var data = new TheoryData<string, bool, bool>();
        foreach (string attack in new[] { "punch", "strike", "arrow" })
            foreach (bool onMonster in new[] { true, false })
                foreach (bool holds in new[] { true, false })
                    data.Add(attack, onMonster, holds);
        return data;
    }

    [Theory]
    [MemberData(nameof(Uses))]
    public void Nothing_lands_until_the_freeze_and_the_longer_stun_are_over(string attack, bool onMonster, bool holds)
    {
        uint skill = attack == "punch" ? Punch : Strike;
        var fight = new Fight(bow: attack == "arrow");
        var session = fight.Session;
        fight.Until(Pressed);
        fight.Send(Press(skill, onMonster));
        Assert.Equal([Pressed], fight.Starts);
        int paid = skill == Strike ? 1 : 0;
        Assert.Equal(paid, fight.Debits.Count);

        fight.Until(10.5);
        Assert.True(session.PlayerFrozen(10.5) && !session.PlayerHeavyStunned(10.5));
        fight.Until(11.5);
        Assert.True(session.PlayerFrozen(11.5) && session.PlayerHeavyStunned(11.5));
        fight.Until(12.5);
        Assert.True(!session.PlayerFrozen(12.5) && session.PlayerHeavyStunned(12.5));
        if (!holds) fight.Send(Release);
        double free = 12.5;                                                // the stun's end, at its last frame
        while (session.PlayerHeavyStunned(Math.Round(free + 0.01, 2))) free = Math.Round(free + 0.01, 2);
        Assert.InRange(free, 13.9, 14.5);
        fight.Until(free);
        Assert.Empty(fight.Contacts);
        Assert.Equal([Pressed], fight.Starts);                             // no start, and nothing more paid
        Assert.Equal(paid, fight.Debits.Count);

        fight.Clear();
        fight.Until(free + 0.3);
        Assert.False(session.PlayerFrozen(fight.Now) || session.PlayerHeavyStunned(fight.Now));
        if (holds)
        {
            Assert.InRange(Assert.Single(fight.Starts), free, free + 0.03);
            Assert.Equal(paid, fight.Debits.Count);
            fight.Send(Release);
        }
        fight.Until(free + 2);
        Assert.Equal(holds ? 1 : 0, fight.Starts.Count);
        Assert.Equal(holds ? paid : 0, fight.Debits.Count);
        Assert.Equal(holds ? 1 : 0, fight.Contacts.Count);
    }

    // What has left the player is no longer its action: an arrow in the air when the freeze comes hits, and its hit names
    // the detached clone, for the action itself is gone.
    [Fact]
    public void An_arrow_shot_before_the_freeze_still_hits()
    {
        double Contact(double pressed)
        {
            var fight = new Fight(bow: true, stunned: false);
            fight.Until(pressed);
            fight.Send(Press(Strike, onMonster: false));
            fight.Send(Release);
            byte[] Hit(double now) => fight.Session.PlayerProjectileHit(Strike, Freezer, 0, 0, now);
            byte[] detached = InstanceSkillsPoe2.ProjectileHit(InstanceSessionPoe2.DefaultPlayerId, Freezer, 0, 0);
            Assert.NotEqual(detached, Hit(fight.Now));
            if (pressed > 6)
            {
                fight.Until(Frozen + 0.02);
                Assert.Equal(detached, Hit(fight.Now));
            }
            fight.Until(Frozen + 3);
            return fight.Contacts.Count == 0 ? 0 : Assert.Single(fight.Contacts);
        }
        double whole = Contact(5) - 5;                                     // from the press to the hit
        Assert.InRange(whole, 0.05, 1);
        Assert.InRange(Contact(Math.Round(Frozen - whole + 0.01, 2)), Frozen, Frozen + 0.05);
    }
}
