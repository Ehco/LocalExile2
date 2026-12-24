using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>One monster's swings at a player with a shield under the combat rules: evaded, blocked and landed in turn, with
/// the off-hand emptied on the way. Every roll of the rules is given, and one that is not expected fails the test.</summary>
public class CombatRulesPoe2TestsShield
{
    const string Zombie = "Metadata/Monsters/Test/Zombie";
    const InstanceSessionPoe2.DefenceOutcome Hit = InstanceSessionPoe2.DefenceOutcome.Hit, Evaded = InstanceSessionPoe2.DefenceOutcome.Evaded,
        Blocked = InstanceSessionPoe2.DefenceOutcome.Blocked;
    const uint OffHand = Poe2Equipment.Offhand1Row + 1;   // its inventory
    const int Damage = 3, Block = 30;
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    static readonly Poe2Items.ItemType Shield = new("Metadata/Items/Armours/Shields/FourShieldStr1", 2492, "Test Shield", 3183614851, 2, 4, 1,
        42481, ["Base", "Mods", "Armour", "Sockets"], ItemClass: 26, Stance: 9, Wieldable: 12, ClassName: "Shield", Block: Block);
    static readonly Poe2Buffs ChillBuff = new([new("chilled", 1, false, 3, 1, true, ["action_speed_+%_final_from_chill"])]);

    // The rolls of 0 to 99 in order.
    sealed class Rolls(params int[] rolls) : Random
    {
        readonly Queue<int> _left = new(rolls);
        public int Left => _left.Count;
        public override int Next(int maximum) => maximum == 100 ? _left.Dequeue() : throw new InvalidOperationException($"a roll of {maximum}");
    }

    sealed class Encounter
    {
        public readonly InstanceSessionPoe2 Session;
        public readonly Rolls Rolls;
        public int Life { get; private set; }
        public double Freeze { get; private set; }
        public double Now { get; private set; }

        // A zombie in reach that swings every 2 s, hitting at 1 s. Its accuracy 1 against the evasion 7 is a 40 % chance:
        // from a counter at 20, swings 2, 5, 7, 10 and 12 pass the evasion and the others do not.
        public Encounter(Poe2DamageType type, (string Id, int Value)[] stats, params int[] blockRolls)
        {
            var sheet = Poe2CharacterStats.For(Warrior, 1);
            var variety = new Poe2Monsters.Variety(Zombie, 1736, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000,
                MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
            var zombie = new Poe2Monster(Zombie, 1736, 2, new MonsterObjectPoe2(205, 200, 20, MonsterObjectPoe2.BaseComponents), variety,
                new Poe2Monsters.LevelStats(2, 20, 10, 10, Accuracy: 1, Evasion: 0, Armour: 0), new(Damage, Damage, 2000, 7, 21391, 26777));
            var hits = new Poe2HitTypes.VarietyHits(new("Test", new Dictionary<Poe2DamageType, int> { [type] = 100 },
                stats.ToDictionary(s => s.Id, s => s.Value)), null);
            Rolls = new([20, .. blockRolls]);
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(200, 200, (uint)sheet.MaximumLife, ClassRow: Warrior.Index, Stats: sheet.Stats,
                    Skills: Poe2StartingSkills.For(Warrior)), monsters: [zombie], random: new Random(1),
                itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Shield.Id] = Shield }, items: [new(OffHand, 0, 0, Shield.Hash, 1)])
            {
                CombatRules = true, CombatRandom = Rolls, PlayerAilments = true, Buffs = ChillBuff,
                HitTypes = new([.. Enumerable.Range(1, 100).Select(_ => (40, 20))], new Dictionary<string, Poe2HitTypes.VarietyHits> { [Zombie] = hits }),
            };
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), -InstanceSessionPoe2.ArrivalSeconds);
            Assert.Equal(7, Session.PlayerEvasion(0), 6);
            Life = Session.PlayerLife;
            Session.Tick(0);
        }

        // The next swing: its outcome, and the life and the freeze bar after it.
        public void Swing(InstanceSessionPoe2.DefenceOutcome expected)
        {
            int life = Session.PlayerLife;
            double freeze = Session.PlayerFreezeShare;
            Now += 1;
            Session.Tick(Now);
            Assert.Equal(expected, Session.LastDefence);
            (Life, Freeze) = (Session.PlayerLife, Session.PlayerFreezeShare);
            Assert.Equal(life - (expected == Hit ? Damage : 0), Life);
            if (expected != Hit) Assert.True(Freeze <= freeze, $"{expected} at {Now}: freeze {freeze} → {Freeze}");
            Now += 1;
            Session.Tick(Now);
        }
    }

    static byte[] PickUp(uint inventory, uint item) =>
        Convert.FromHexString("003900" + inventory.ToString("X8") + item.ToString("X8") + "00000000" + "FF" + "00" + "00");

    static byte[] Place(uint inventory) =>
        Convert.FromHexString("003800" + inventory.ToString("X8") + "00000000" + "00000000" + "00" + "FF" + "00" + "00");

    static byte[] Swap(byte set) => [0x00, 0xfe, 0x00, set];

    [Theory]
    [InlineData(false)]   // the shield taken off and put on again
    [InlineData(true)]    // the other weapon set, with nothing in its off-hand
    public void Swings_are_evaded_blocked_or_landed_by_the_off_hand_in_use(bool bySet)
    {
        // The block rolls of the swings that pass the evasion with the shield: 29 is a block at 30 %, 30 is not.
        var fight = new Encounter(Poe2DamageType.Cold, [], Block - 1, Block, 0);
        var session = fight.Session;
        uint Worn() => session.Worn[Poe2Equipment.Offhand1Row].Single().Id;
        Assert.Equal(Block, session.PlayerBlockChance(0));

        fight.Swing(Evaded);
        fight.Swing(Blocked);
        fight.Swing(Evaded);
        fight.Swing(Evaded);
        Assert.Equal(0, fight.Freeze);
        Assert.DoesNotContain("chilled", session.BuffsOn(session.PlayerId));
        fight.Swing(Hit);
        Assert.True(fight.Freeze > 0);
        Assert.Contains("chilled", session.BuffsOn(session.PlayerId));
        fight.Swing(Evaded);

        // Without the shield nothing rolls a block: the 0 left, which would be one, stays for the shield's return.
        session.Handle(bySet ? Swap(1) : PickUp(OffHand, Worn()), fight.Now);
        Assert.Equal(0, session.PlayerBlockChance(fight.Now));
        double before = session.PlayerFreezeShare;
        fight.Swing(Hit);
        Assert.True(fight.Freeze > before);
        fight.Swing(Evaded);
        fight.Swing(Evaded);
        fight.Swing(Hit);
        Assert.Equal(1, fight.Rolls.Left);

        session.Handle(bySet ? Swap(0) : Place(OffHand), fight.Now);
        Assert.Equal(Block, session.PlayerBlockChance(fight.Now));
        fight.Swing(Evaded);
        fight.Swing(Blocked);
        Assert.Equal(0, fight.Rolls.Left);
    }

    [Fact]
    public void An_avoided_hit_neither_bleeds_nor_poisons()
    {
        var fight = new Encounter(Poe2DamageType.Physical, [("attacks_inflict_bleeding_on_hit", 1), ("global_poison_on_hit", 1)], 0, Block);

        fight.Swing(Evaded);
        fight.Swing(Blocked);
        fight.Swing(Evaded);
        fight.Swing(Evaded);
        Assert.Empty(fight.Session.PlayerDots(fight.Now));
        fight.Swing(Hit);
        Assert.Equal(["bleeding", "poison"], fight.Session.PlayerDots(fight.Now).Keys.Order());
    }
}
