using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The healing well (PORTING-POE2.md, "The healing well"): a click walks up and uses it, which fills life,
/// mana and the flask bar's charges (ClientStrings 7528: "Wells are used to replenish your Life, Mana, and refill your
/// equipped Flasks").</summary>
public class HealingWellPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    const uint Player = InstanceSessionPoe2.DefaultPlayerId;

    static readonly Poe2Items.ItemType LifeFlask = new(Poe2Items.LesserLifeFlask, 2623, "Lesser Life Flask", 2593649162, 1, 2, 1, 36521,
        ["Base", "Quality", "LocalStats", "Charges", "Mods", "Usable", "Flask"], Flask: new(1, 50, 0, 30, 60, 10));
    static readonly Poe2Items.ItemType ManaFlask = new(Poe2Items.LesserManaFlask, 2632, "Lesser Mana Flask", 2132925928, 1, 2, 1, 36530,
        ["Base", "Quality", "LocalStats", "Charges", "Mods", "Usable", "Flask"], Flask: new(2, 0, 50, 20, 60, 10));
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> Types =
        new Dictionary<string, Poe2Items.ItemType> { [LifeFlask.Id] = LifeFlask, [ManaFlask.Id] = ManaFlask };

    // The camp's well as the Gateway creates it (server-objects.json's components, in .ot order).
    static ServerObjectPoe2 Well(int x, int y) => new(ServerObjectPoe2.HealingWellPath, x, y,
        ["Positioned", "BaseEvents", "InteractionAction", "Animated", "MinimapIcon", "StateMachine"]);

    // The click seen live on the camp's well (gateway-ring.log, 2026-11-30), with the object id and cell of the test's.
    static byte[] Click(uint id, int x, int y) =>
        Convert.FromHexString("01A5" + "00" + "2000C266" + "0402" + "FF" + "08" + id.ToString("X8") + x.ToString("X8") + y.ToString("X8"));

    // A level 1 Warrior (58 life, 48 mana) with both flasks, hit by a zombie for 40 at time 1 (as InstanceFlasksPoe2Tests).
    static InstanceSessionPoe2 InWorld(int wellX = 203, bool town = false)
    {
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 2000, MaximumAttackDistance: 7, MovementSpeed: 7, MaxAgroRange: 40);
        var attack = new Poe2Monsters.Attack(40, 40, 2000, 7, 21391, 26777);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(205, 200, 20, MonsterObjectPoe2.BaseComponents), variety, null, attack);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, Skills: WarriorSkills),
            walkSpeed: 10, monsters: [zombie], random: new Random(1), itemTypes: Types, startingFlasks: true, serverObjects: [Well(wellX, 200)],
            area: new Poe2Areas.Area(town ? "G1_town" : "G1_2", 1, 1, [], Town: town));
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    [Fact]
    public void The_well_is_known_by_its_type()
    {
        Assert.True(Well(0, 0).IsHealingWell);
        Assert.False(new ServerObjectPoe2(ServerObjectPoe2.StashPath, 0, 0, ["Positioned"]).IsHealingWell);
        Assert.True(ServerObjectPoe2.CanSerialize(ServerObjectPoe2.HealingWellPath, Well(0, 0).Components));
    }

    [Fact]
    public void A_click_on_the_well_fills_life_mana_and_the_flasks()
    {
        var session = InWorld();
        session.Tick(0);                                   // the zombie swings
        session.Tick(1);                                   // and hits for 40
        Assert.Equal(18, session.PlayerLife);
        session.Handle(Convert.FromHexString("008C0000000000"), 1);   // the life flask: 10 charges
        session.Handle(Convert.FromHexString("008C0000000001"), 1);   // the mana flask
        Assert.Equal([50, 50], session.Flasks.OrderBy(f => f.X).Select(f => f.Item.Charges));
        uint well = session.ServerObjectId(0);

        var started = session.Handle(Click(well, 203, 200), 1.2);

        // The interact action (0x1c8) at once, as for an NPC or the stash; the well is within reach.
        Assert.Equal("01C8", Convert.ToHexString(Assert.Single(started), 0, 2));
        var used = session.Tick(1.3);

        Assert.Contains(InstanceCombatPoe2.LifeUpdate(Player, 58), used);
        Assert.Equal(58, session.PlayerLife);
        Assert.Equal(2, used.Count(m => m[0] == 0x00 && m[1] == 0xde));   // one per flask refilled
        Assert.Equal([60, 60], session.Flasks.OrderBy(f => f.X).Select(f => f.Item.Charges));
        Assert.Equal(48, session.PlayerMana);
        // Saved with the inventory: the flask bar's items carry their charges.
        Assert.Contains(session.SavedItems, s => s.InventoryId == InstanceFlasksPoe2.FlaskInventoryId && s.TypeHash == LifeFlask.Hash);
    }

    [Fact]
    public void A_far_well_is_walked_to_first()
    {
        var session = InWorld(wellX: 230);
        session.Handle(Convert.FromHexString("008C0000000000"), 0);
        uint well = session.ServerObjectId(0);

        session.Handle(Click(well, 230, 200), 0);

        // 30 cells away, stopping 6 short at 10 cells a second: there 2.4 seconds later.
        Assert.DoesNotContain(session.Tick(1), m => m[0] == 0x00 && m[1] == 0xde);
        Assert.Contains(session.Tick(2.5), m => m[0] == 0x00 && m[1] == 0xde);
        Assert.Equal(60, session.Flasks.Single(f => f.X == 0).Item.Charges);
    }

    [Fact]
    public void A_full_character_s_use_sends_nothing()
    {
        var session = InWorld(town: true);
        uint well = session.ServerObjectId(0);

        session.Handle(Click(well, 203, 200), 0);

        var used = session.Tick(0.1);
        Assert.DoesNotContain(used, m => m[0] == 0x00 && m[1] == 0xde);
        Assert.DoesNotContain(used, m => m.Length > 1 && m[0] == 0x01 && m[1] == 0xcf);
    }
}
