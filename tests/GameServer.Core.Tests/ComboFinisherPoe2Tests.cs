using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public class ComboFinisherPoe2Tests
{
    const uint First = InstanceGemsPoe2.FirstGemSkillId;
    const int Mana = 1000;

    // A normal Strike and two independently supported finishers using the same fixed-damage hand.
    static InstanceSessionPoe2 Session(int required = 2, int more = 40, bool slam = false,
        int cost = 10, uint mana = Mana, int builderCost = 0)
    {
        Poe2Gems.Gem Skill(int row, string tag, int costOfSkill)
        {
            string[] types = ["Attack", "Melee", "Hit", tag];
            return new($"Metadata/Items/Gems/Test{row}", row, "Test", (uint)row, row, row, 1, Poe2Gems.SkillKind, 1, 100, 0, 0,
                new Poe2Gems.Effect(row, $"Test{row}", (uint)row, "Test", "Test", Types: types),
                [new(1, (uint)row, [(uint)row], new(0, 0, [new(0, 15)], Mana: costOfSkill))], SkillTypes: types);
        }
        var builder = Skill(700, slam ? "Slam" : "Strike", builderCost);
        var a = Skill(701, "Strike", cost);
        var b = Skill(702, "Slam", 10);
        var support = Skill(703, "Support", 0) with
        {
            Kind = Poe2Gems.SupportKind, GemType = 1,
            SupportData = new(703, "Finisher", "Finisher", 1, 1, ["Melee"], [], [], false, false,
                [new(1, 100, new Dictionary<string, int>
                {
                    ["support_combo_finisher_required_number_of_combo_stacks"] = required,
                    ["support_combo_finisher_damage_+%_final"] = more
                })])
        };
        var table = new Poe2Gems([builder, a, b, support], []);
        int[] saved = [Poe2Gems.Encode(700, 1, 0), Poe2Gems.Encode(701, 1, 1), Poe2Gems.Encode(702, 1, 2),
            Poe2Gems.EncodeSupport(703, 1, 1, 0), Poe2Gems.EncodeSupport(703, 1, 2, 0)];
        var warrior = Poe2Classes.Of(CharacterClass.Warrior);
        var club = new Poe2Items.ItemType("Metadata/Items/Weapons/TestClub", 1, "Test", 1, 2, 3, 1, 1, [],
            Weapon: new(100, 100, 800, 13, 500), Wieldable: 5);
        var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(warrior, club), Poe2StartingSkills.WeaponSetOneSource);
        var player = new PlayerObjectPoe2(200, 200, Life: 1000, Mana: mana, ClassRow: warrior.Index,
            Skills: [.. Poe2StartingSkills.For(warrior), .. InstanceGemsPoe2.Skills(table, saved, hand)]);
        var target = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(201, 200, 10000, MonsterObjectPoe2.BaseComponents));
        var s = new InstanceSessionPoe2(player, monsters: [target], gems: saved, gemTable: table, random: new Random(1));
        s.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return s;
    }

    static byte[] Use(InstanceSessionPoe2 s, int slot, bool ground = false) =>
        Convert.FromHexString($"01A500{First + slot:X8}0400FF" + (ground ? "000000000100000000" : $"08{s.MonsterId(0):X8}000000C9000000C8"));

    static int Swing(InstanceSessionPoe2 s, int slot, double now, bool ground = false)
    {
        int before = s.MonsterLife(0);
        Assert.NotEmpty(s.Handle(Use(s, slot, ground), now));
        s.Handle(Convert.FromHexString("01AC00"), now + .01);
        for (int k = 1; k <= 30; k++) s.Tick(now + k / 30d);
        return before - s.MonsterLife(0);
    }

    [Fact]
    public void A_ground_strike_can_hit_the_target()
    {
        var s = Session();
        Assert.Equal(100, Swing(s, 0, 0, true));
    }

    [Theory]
    [InlineData(6, 40, false)]
    [InlineData(8, 50, true)]
    public void Only_a_ready_finisher_can_pay_and_get_its_damage(int required, int more, bool ground)
    {
        var s = Session(required, more);
        for (int n = 0; n < required; n++)
        {
            Assert.Empty(s.Handle(Use(s, 1, ground), n * 2));
            Assert.Equal(Mana, s.PlayerMana);
            Assert.Equal(100, Swing(s, 0, n * 2 + .1));
        }
        Assert.Equal(100 + more, Swing(s, 1, required * 2, ground));
        Assert.Empty(s.Handle(Use(s, 1), required * 2 + 1.1));
        Assert.Equal(100 + more, Swing(s, 2, required * 2 + 1.2));
    }

    [Fact]
    public void A_slam_does_not_build_combo()
    {
        var s = Session(1, slam: true);
        Assert.Equal(100, Swing(s, 0, 0));
        Assert.Empty(s.Handle(Use(s, 1), 2));
    }

    [Fact]
    public void Inactivity_expires_the_counter()
    {
        var s = Session(1);
        Assert.Equal(100, Swing(s, 0, 0));
        Assert.Empty(s.Handle(Use(s, 1), 7));
    }

    [Fact]
    public void A_held_finisher_cannot_pay_twice_or_recharge_itself()
    {
        var s = Session(1);
        Assert.Equal(100, Swing(s, 0, 0));
        int before = s.MonsterLife(0);
        Assert.NotEmpty(s.Handle(Use(s, 1), 2));
        for (int k = 1; k <= 90; k++) s.Tick(2 + k / 30d);
        Assert.Equal(140, before - s.MonsterLife(0));
    }

    [Fact]
    public void A_real_weapon_swap_clears_combo_but_reselecting_the_active_set_does_not()
    {
        var s = Session(1);
        Swing(s, 0, 0);
        s.Handle([0x00, 0xfe, 0x00, 0], 1.2);
        Assert.Equal(140, Swing(s, 1, 1.5));
        s.Handle([0x00, 0xfe, 0x00, 1], 3);
        Assert.Equal(1, s.WeaponSet);
        s.Handle([0x00, 0xfe, 0x00, 0], 3.1);
        Assert.Empty(s.Handle(Use(s, 2), 3.5));
    }

    [Fact]
    public void Failed_payment_leaves_the_earned_combo_available()
    {
        var s = Session(1, cost: 100, mana: 100, builderCost: 15);
        Swing(s, 0, 0);
        Assert.Empty(s.Handle(Use(s, 1), 1.5));
        Assert.InRange(s.PlayerMana, 85, 99);
        // Wait for regeneration, but less than the combo timeout.
        for (int k = 1; k <= 120; k++) s.Tick(1.5 + k / 30d);
        Assert.Equal(140, Swing(s, 1, 5.6));
    }
}
