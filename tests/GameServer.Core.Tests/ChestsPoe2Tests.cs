using GameServer.Core.Protocol;
using System.Text.Json;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2 chests and breakables: the blob, the placement, the click that opens, the attack that breaks, the drops
/// (PORTING-POE2.md, wave 68).</summary>
public class ChestsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly byte[] WalkEast = Convert.FromHexString("00630080B400000000");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static byte[] Click(uint id) => Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");
    static byte[] Punch(uint id) => Convert.FromHexString("01A5" + "00" + "00000102" + "0400" + "FF" + "08" + id.ToString("X8") + "000000D2" + "000000C8");

    static readonly string[] ChestComponents =
        ["Positioned", "BaseEvents", "Animated", "Chest", "Stats", "ObjectMagicProperties", "InteractionAction"];

    static JsonElement Json(string s) => JsonDocument.Parse(s).RootElement.Clone();

    static readonly Poe2Chests.ChestType Mossy = new("Metadata/Chests/MossyChest11", ChestComponents,
        "Metadata/Chests/MossyChests/MossyChest11.ao", "Chest", 25, Drops: 10);
    static readonly Poe2Chests.ChestType Boulder = new("Metadata/Chests/MossyBoulder1", ChestComponents, "m.ao", "Boulder", 0,
        Drops: 2, Breakable: true);
    static readonly Poe2Chests.ChestType Campsite = new("Metadata/Terrain/Gallows/Act1/1_2/Objects/CampsiteChest",
        [.. ChestComponents, "StateMachine"], "Metadata/Chests/MossyChests/MossyChest11.ao", "Abandoned Stash", 564, Drops: 10,
        SharedStates: [[Json("\"open\""), Json("0")]]);
    static readonly Poe2Chests.ChestType Cauldron = new("Metadata/Terrain/Gallows/Act1/1_4/Objects/HagCauldron", ChestComponents,
        "w.ao", "Cauldron", 565, Drops: 2, Ambiguous: [.. ChestComponents, "StateMachine"]);

    static readonly Poe2Items.ItemType Wisdom = new("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom",
        1351093167, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40);

    sealed class Saved { public IReadOnlyList<int>? Opened; }

    // The player at (200, 200) walking 10 cells/s; no monsters, exits or server objects: chest i is 0x1001 + i.
    static InstanceSessionPoe2 Session(Saved saved, IReadOnlyList<ChestObjectPoe2> chests, IEnumerable<int>? opened = null)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: WarriorSkills),
            walkSpeed: 10, random: new Random(3), chests: chests, openedChests: opened, onChests: list => saved.Opened = list,
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Wisdom.Id] = Wisdom });
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static string Hex(byte[] b) => Convert.ToHexString(b);

    static string Interaction => Poe2Build.Is101 ? "01" : "00";

    [Fact]
    public void A_chest_blob_is_positioned_its_model_the_chest_bytes_and_empty_stats_and_magic_properties()
    {
        var chest = Poe2Chests.Of(Boulder, 1160, 1348);
        string b = Hex(chest.Blob());

        // Flags 02, no base data; Positioned 17 bytes; Animated 01 + u32 4 + "m.ao"; Chest 00 00 00; Stats 7 bytes;
        // ObjectMagicProperties 08 00 00 00 (normal, identified: a clear bit 3 draws "Unidentified", 0x1403e1960);
        // InteractionAction (enabled on 1.0.1), tasks 00.
        Assert.Equal("0200" + "88040000" + "44050000" + "00000000" + "0000" + "000000" + "01" + "04000000" + Hex("m.ao"u8.ToArray().SelectMany(c => new[] { c, (byte)0 }).ToArray())
            + "000000" + "00000000000000" + "08000000" + Interaction + "00", b);
        Assert.Equal("010000", Hex(chest.Open().ChestData()));
        Assert.Equal(3, chest.ComponentIndex("Chest"));
    }

    [Fact]
    public void A_magic_chest_writes_its_rarity_only_when_asked()
    {
        var chest = Poe2Chests.Of(Mossy, 0, 0, model: "m.ao", rarity: 1);
        string plain = Hex(chest.Blob()), rarity = Hex((chest with { SendRarity = true }).Blob());

        Assert.EndsWith("08000000" + Interaction + "00", plain);
        // u16 flags 09 00 (magic, identified), u8 0, the component's u8 0, then InteractionAction and tasks.
        Assert.EndsWith("0900" + "00" + "00" + Interaction + "00", rarity);
    }

    [Fact]
    public void The_campsite_chest_sends_its_open_state_and_sets_it_when_opened()
    {
        var chest = Poe2Chests.Of(Campsite, 1160, 1348, 0.08f);

        Assert.EndsWith(Interaction + "0100" + "0002" + "00", Hex(chest.Blob()));       // InteractionAction, 1 state 0 + 02, tasks
        Assert.EndsWith(Interaction + "0100" + "0102" + "00", Hex(chest.Open().Blob()));
        Assert.True(chest.Open().Opened);
    }

    [Fact]
    public void The_levels_chests_come_from_the_placed_objects_of_chest_types()
    {
        var table = Poe2Chests.Parse([Mossy, Boulder, Campsite, Cauldron], []);
        var notes = new List<string>();
        var chests = Poe2Chests.FromLevel(
            [new(Campsite.Id, "Metadata/Chests/MossyChests/MossyChest11.ao", "campsite_03.arm", 1160, 1348, 0.08f),
             new("Metadata/MiscellaneousObjects/Checkpoint", null, "r.arm", 10, 10, 0),
             new(Cauldron.Id, "w.ao", "witchhut_01.arm", 1276, 1175, 0)], table, new Random(1), notes);

        var c = Assert.Single(chests);
        Assert.Equal((Campsite.Id, 1160, 1348, 10), (c.TypePath, c.GridX, c.GridY, c.Drops));
        Assert.Contains(notes, n => n.Contains("HagCauldron"));
    }

    [Fact]
    public void The_pool_is_scattered_on_open_ground_away_from_the_arrival()
    {
        var table = Poe2Chests.Parse([Mossy, Boulder], [new Poe2Chests.Cluster("MossyBoulders", [Boulder.Id], Min: 1, Max: 3, Spread: 8)]);
        var pool = new Poe2Chests.Pool([Mossy.Id], ["MossyBoulders"]);
        bool Walkable(int x, int y) => x is >= 0 and < 400 && y is >= 0 and < 400;
        var chests = Poe2Chests.Scatter(pool, table, Walkable, 400, 400, 160_000, [(200, 200)], new Random(5));
        var again = Poe2Chests.Scatter(pool, table, Walkable, 400, 400, 160_000, [(200, 200)], new Random(5));

        Assert.Equal(160_000 / Poe2Chests.CellsPerChest, chests.Count(c => c.TypePath == Mossy.Id));
        Assert.Contains(chests, c => c.TypePath == Boulder.Id && c.Breakable);
        Assert.All(chests, c => Assert.True(Walkable(c.GridX, c.GridY)));
        Assert.All(chests.Where(c => c.TypePath == Mossy.Id), c =>
            Assert.True(Math.Abs(c.GridX - 200) + Math.Abs(c.GridY - 200) >= Poe2Chests.ClearOfArrival));
        Assert.Equal(chests.Select(c => (c.TypePath, c.GridX, c.GridY)), again.Select(c => (c.TypePath, c.GridX, c.GridY)));
    }

    [Fact]
    public void Chests_are_created_after_the_server_objects_and_ground_items_after_them()
    {
        var session = Session(new(), [Poe2Chests.Of(Mossy, 220, 200), Poe2Chests.Of(Boulder, 205, 200)]);
        var entered = session.EnterWorld();

        Assert.Equal(0x1001u, session.ChestId(0));
        Assert.Equal(0x1002u, session.ChestId(1));
        Assert.Contains(entered, m => m.SequenceEqual(InstanceProtocolPoe2.CreateObject(0x1001,
            InstanceEntities.ObjectTypeHash(Mossy.Id), Poe2Chests.Of(Mossy, 220, 200).Blob())));
    }

    [Fact]
    public void A_click_walks_to_the_chest_opens_it_once_and_drops_its_items_there()
    {
        var saved = new Saved();
        var session = Session(saved, [Poe2Chests.Of(Mossy, 230, 200)]);

        var echo = session.Handle(Click(0x1001), 0);
        Assert.Single(echo);
        Assert.Equal(InstanceSkillsPoe2.ActionStartedId, (ushort)(echo[0][0] << 8 | echo[0][1]));
        Assert.Empty(session.Tick(2.0));                              // 30 cells off, reach 3 + 1: 2.6 s of walking
        var opened = session.Tick(2.7);

        // The chest the client has opens (0x1e4, the player the opener: its open clip plays); it is not created again.
        Assert.Equal(ChestObjectPoe2.OpenedMessage(0x1001, InstanceSessionPoe2.DefaultPlayerId), opened[0]);
        Assert.DoesNotContain(opened, m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(0x1001)));
        Assert.True(opened.Count > 1);                                // then the drops
        Assert.All(session.GroundItems, g => Assert.Equal((230, 200), (g.Value.GridX, g.Value.GridY)));
        Assert.All(session.GroundItems.Keys, id => Assert.True(id >= 0x1002));
        Assert.Equal([0], saved.Opened);
        Assert.True(session.Chests[0].Opened);

        Assert.Empty(session.Handle(Click(0x1001), 3));               // opened: nothing more
        Assert.Empty(session.Tick(10));
    }

    [Fact]
    public void A_move_before_arrival_cancels_the_opening()
    {
        var session = Session(new(), [Poe2Chests.Of(Mossy, 230, 200)]);
        session.Handle(Click(0x1001), 0);
        session.Handle(WalkEast, 1);

        Assert.Empty(session.Tick(5));
        Assert.False(session.Chests[0].Opened);
    }

    [Fact]
    public void An_attack_breaks_a_breakable_at_the_swing_and_a_chest_opened_before_comes_open()
    {
        var saved = new Saved();
        var session = Session(saved, [Poe2Chests.Of(Mossy, 300, 300), Poe2Chests.Of(Boulder, 202, 200)], opened: [0]);

        Assert.True(session.Chests[0].Opened);
        Assert.Contains(session.EnterWorld(), m => m.SequenceEqual(InstanceProtocolPoe2.CreateObject(0x1001,
            InstanceEntities.ObjectTypeHash(Mossy.Id), Poe2Chests.Of(Mossy, 300, 300).Open().Blob())));

        Assert.Single(session.Handle(Punch(0x1002), 0));
        var broken = session.Tick(5);
        Assert.Equal(ChestObjectPoe2.OpenedMessage(0x1002, InstanceSessionPoe2.DefaultPlayerId), broken[0]);
        Assert.DoesNotContain(broken, m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(0x1002)));
        Assert.Equal([0, 1], saved.Opened);
    }

    [Fact]
    public void The_opened_message_is_the_header_the_opened_flag_and_the_opener()
    {
        // Reader 0x141f7b0a0: object header (u32 id, u32, u8, u16), u8 flags (bit 0 opened), u8, u32 opener; big-endian.
        Assert.Equal("01E4" + "00001001" + "00000000" + "00" + "0000" + "01" + "00" + "00001000",
            Hex(ChestObjectPoe2.OpenedMessage(0x1001, 0x1000)));
    }

    [Fact]
    public void Opening_the_campsite_chest_updates_its_open_state_after_the_opened_message()
    {
        var closed = Poe2Chests.Of(Campsite, 1160, 1348);
        var sent = InstanceSessionPoe2.ChestOpenedMessages(0x1001, closed, closed.Open(), 0x1000).ToList();

        Assert.Equal(2, sent.Count);
        Assert.Equal(ChestObjectPoe2.OpenedMessage(0x1001, 0x1000), sent[0]);
        // 0x2f9 to the StateMachine (component 7): 1 state, 0 timers, open = 1, 02.
        Assert.Equal(InstanceProgressionPoe2.ComponentUpdate(0x1001, 7, Convert.FromHexString("0100" + "0102")), sent[1]);
        // A figurine has neither: the opened message alone.
        var boulder = Poe2Chests.Of(Boulder, 0, 0);
        Assert.Single(InstanceSessionPoe2.ChestOpenedMessages(0x1002, boulder, boulder.Open(), 0x1000));
    }

    [Fact]
    public void A_transitionable_chest_steps_to_its_opened_state()
    {
        var type = Boulder with { Components = [.. ChestComponents, "Transitionable"] };
        var closed = Poe2Chests.Of(type, 0, 0);
        var sent = InstanceSessionPoe2.ChestOpenedMessages(0x1001, closed, closed.Open(), 0x1000).ToList();

        Assert.Equal(InstanceProgressionPoe2.ComponentUpdate(0x1001, 7, [2]), sent[^1]);
    }

    [Fact]
    public void A_slam_at_the_ground_breaks_the_breakables_in_its_area()
    {
        var saved = new Saved();
        var session = Session(saved, [Poe2Chests.Of(Boulder, 201, 200), Poe2Chests.Of(Mossy, 202, 200)]);
        // Punch at the ground one cell east (no target).
        session.Handle(Convert.FromHexString("01A5" + "00" + "00000102" + "0400" + "FF" + "00" + "00000001" + "00000000"), 0);
        session.Tick(5);

        Assert.True(session.Chests[0].Opened);                         // the boulder broke
        Assert.False(session.Chests[1].Opened);                        // a chest is opened by a click only
        Assert.Equal([0], saved.Opened);
    }
}
