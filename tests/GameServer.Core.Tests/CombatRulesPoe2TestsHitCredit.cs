using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Which skill a monster's kill, stun or armour break gives its charges: the last one that landed, under the
/// combat rules' misses. Two bow skills, First and Second, against still zombies with evasion.</summary>
public class CombatRulesPoe2TestsHitCredit
{
    const uint First = InstanceGemsPoe2.FirstGemSkillId, Second = First + 1;
    const string PowerOnKill = "skill_grant_X_power_charges_against_normal_and_magic_monsters",
        FrenzyOnKill = "skill_grant_X_frenzy_charges_against_normal_and_magic_monsters",
        EnduranceOnStun = "chance_to_gain_endurance_charge_on_heavy_stunning_non_unique_enemy_%",
        EnduranceOnBreak = "chance_to_gain_endurance_charge_on_armour_break_%";
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    static readonly Poe2Items.ItemType Bow = new("Metadata/Items/Weapons/TestBow", 1, "Test", 1, 2, 3, 1, 1, [],
        Weapon: new(100, 100, 800, 120, 500), Wieldable: Poe2Items.BowWieldable);

    // The start of a monster's evasion counter: at 5 % to hit, 99 lands the first attack and 0 misses it. The counter starts
    // anew when no attack met the monster for 3.33 s, and an attack that lands leaves it where the next one misses.
    sealed class Counter : Random
    {
        public bool Lands = true;
        public int Landed;   // each attack that lands rolls for a critical hit
        public override int Next(int maxValue) => Lands ? maxValue - 1 : 0;
        public override double NextDouble() { Landed++; return 0.999; }
    }

    static Poe2Gems.Gem Gem(ushort row, int stun, string[] flags, Dictionary<string, int> stats) =>
        new($"Metadata/Items/Gems/Test{row}", row, $"Test{row}", row, row, row, 1, Poe2Gems.SkillKind, 1, 100, 0, 0,
            new Poe2Gems.Effect(row, $"Test{row}", row, $"Test{row}", $"Test{row}", Types: ["Attack", "Projectile", "RangedAttack"],
                Sets: [new($"Test{row}", ["base_is_projectile", .. flags], stats)]),
            [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [new(0, 0, Stun: stun, Projectiles: 1, Flags: Poe2Gems.HitFlags.Projectile)]))],
            SkillTypes: ["Attack", "Projectile", "RangedAttack"]);

    sealed class Fight
    {
        public readonly InstanceSessionPoe2 Session;
        readonly Counter _counter = new();
        double _now;

        public Fight(int life, Dictionary<string, int> first, Dictionary<string, int> second, bool poison = false, int stun = 0)
        {
            var table = new Poe2Gems([Gem(700, stun, poison ? ["global_poison_on_hit"] : [], first), Gem(701, 0, [], second)], []);
            int[] gems = [Poe2Gems.Encode(700, 1, 0), Poe2Gems.Encode(701, 1, 1)];
            var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(Warrior, Bow), Poe2StartingSkills.WeaponSetOneSource);
            var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5800, Mana: 4800, ClassRow: 6,
                Skills: [.. Poe2StartingSkills.For(Warrior), .. InstanceGemsPoe2.Skills(table, gems, hand)]);
            Poe2Monster Zombie(int x, int y) => new("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
                new MonsterObjectPoe2(x, y, (uint)life, MonsterObjectPoe2.BaseComponents),
                LevelStats: new(2, life, 10, 10, Accuracy: 0, Evasion: 1_000_000, Armour: 0));
            Session = new InstanceSessionPoe2(player, monsters: [Zombie(215, 200), Zombie(200, 215)], random: new Random(1), gems: gems, gemTable: table)
                { CombatRules = true, CombatRandom = _counter, AilmentRandom = new Random(1) };
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        }

        // One use of the skill at a monster, until its arrow met it; whether it landed. `fresh` starts the monster's counter
        // anew, to land or to miss. Two misses in a row cannot be told apart, so a miss follows an attack that landed.
        public bool Shoot(uint skill, int monster = 0, bool? fresh = null)
        {
            if (fresh is bool lands) (_counter.Lands, _now) = (lands, _now + 4);
            int landed = _counter.Landed;
            bool missed = Session.LastAttackMissed;
            Use(skill, monster);
            for (double end = _now + 3; !Met() && _now < end;) Session.Tick(_now += 0.02);
            Assert.True(Met());
            return _counter.Landed > landed;

            bool Met() => _counter.Landed > landed || (Session.LastAttackMissed && !missed);
        }

        // Both skills at monster 0, First's arrow and then Second's, with one tick for both of them.
        public void ShootTogether()
        {
            Use(First, 0);
            _now += 1.5;
            Use(Second, 0);
            Assert.Equal(0, _counter.Landed);
            Session.Tick(_now += 1.5);
            Assert.Equal((1, true), (_counter.Landed, Session.LastAttackMissed));
        }

        void Use(uint skill, int monster)
        {
            var (x, y) = monster == 0 ? (15, 0) : (0, 15);
            Session.Handle(Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8")), _now);
            Session.Handle(Convert.FromHexString("01AC00"), _now + 0.01);
        }

        public int Charges(ChargeTypePoe2 type) => Session.Charges(type, _now);

        public void RunUntilDead()
        {
            for (double end = _now + 3; Session.MonsterLife(0) > 0 && _now < end;) Session.Tick(_now += 0.02);
            Assert.Equal(0, Session.MonsterLife(0));
        }

        // The endurance charge of a full armour break by the skill credited with the monster's last hit.
        public bool BreakGives(int monster)
        {
            int before = Charges(ChargeTypePoe2.Endurance);
            _ = Session.OnMonsterArmourBroken(monster, _now).ToList();
            return Charges(ChargeTypePoe2.Endurance) > before;
        }
    }

    static Dictionary<string, int> Stat(string id, int value) => new() { [id] = value };

    [Fact]
    public void A_later_kill_gives_the_charges_of_the_skill_that_landed_not_of_one_that_missed()
    {
        // First leaves the zombie about 30 of 130 life and a poison that takes the rest.
        var fight = new Fight(130, Stat(PowerOnKill, 1), Stat(FrenzyOnKill, 1), poison: true);
        Assert.True(fight.Shoot(First));
        int left = fight.Session.MonsterLife(0);
        Assert.InRange(left, 1, 40);
        Assert.False(fight.Shoot(Second));
        Assert.InRange(fight.Session.MonsterLife(0), 1, left);

        fight.RunUntilDead();

        Assert.Equal((1, 0), (fight.Charges(ChargeTypePoe2.Power), fight.Charges(ChargeTypePoe2.Frenzy)));
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public void A_stun_gives_the_charges_of_the_skill_that_landed_not_of_one_that_missed(bool firstGives, int expected)
    {
        var gives = Stat(EnduranceOnStun, 100);
        var fight = new Fight(130, firstGives ? gives : [], firstGives ? [] : gives, stun: 500);

        fight.ShootTogether();

        Assert.InRange(fight.Session.MonsterLife(0), 1, 40);
        Assert.Equal(expected, fight.Charges(ChargeTypePoe2.Endurance));
    }

    [Fact]
    public void A_later_hit_that_lands_takes_the_credit_over()
    {
        var fight = new Fight(5000, [], Stat(EnduranceOnBreak, 100));
        Assert.True(fight.Shoot(First));
        Assert.False(fight.Shoot(Second));
        Assert.False(fight.BreakGives(0));

        Assert.True(fight.Shoot(Second, fresh: true));
        Assert.True(fight.BreakGives(0));

        Assert.False(fight.Shoot(First, fresh: false));
        Assert.True(fight.BreakGives(0));
        Assert.True(fight.Shoot(First, fresh: true));
        Assert.False(fight.BreakGives(0));
    }

    [Fact]
    public void Each_monster_keeps_its_own_credit()
    {
        var fight = new Fight(5000, Stat(EnduranceOnBreak, 100), []);
        Assert.True(fight.Shoot(First));
        Assert.False(fight.Shoot(Second));
        Assert.True(fight.Shoot(Second, monster: 1));
        Assert.False(fight.Shoot(First, monster: 1));

        Assert.Equal((true, false), (fight.BreakGives(0), fight.BreakGives(1)));
    }

    [Fact]
    public void A_monster_only_missed_gives_nobody_its_charges()
    {
        var fight = new Fight(5000, Stat(EnduranceOnBreak, 100), []);
        Assert.False(fight.Shoot(First, fresh: false));
        Assert.False(fight.BreakGives(0));
    }
}
