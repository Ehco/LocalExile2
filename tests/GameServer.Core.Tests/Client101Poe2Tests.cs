using System.Buffers.Binary;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>What the first live runs of client 1.0.1 (built 2026-12-23) showed.</summary>
public class Client101Poe2Tests
{
    /// <summary>The roll plays on the spot without dodge_roll_travel_distance: 1.0.1 has it at 0x5700, and 0x5702 is
    /// another stat (live 2026-12-24).</summary>
    [Fact]
    public void The_rolls_record_has_its_travel_distance_under_the_clients_key()
    {
        Assert.Equal(Poe2Build.Is101 ? 0x5700u : Poe2Build.Is100 ? 0x56ffu : 0x57fau, InstanceSessionPoe2.DodgeRollTravelDistanceStat);
        Assert.Contains((InstanceSessionPoe2.DodgeRollTravelDistanceStat, 46), InstanceSessionPoe2.DodgeRollRecordStats);
    }

    /// <summary>The table lost its gems' tags when supports.json was there: every gem's hits counted as physical and none
    /// as an attack or a spell.</summary>
    [Fact]
    public void A_table_with_supports_keeps_its_gems_tags()
    {
        var effect = new Poe2Gems.Effect(1, "Test", 1, null, null);
        var gem = new Poe2Gems.Gem("Metadata/Items/Gems/Test", 7, "Test", 7, 1, 1, 1, Poe2Gems.SkillKind, 1, 0, 0, 0, effect, []);
        var table = new Poe2Gems([gem], []).WithTags(new Dictionary<int, IReadOnlyList<int>> { [7] = [0, Poe2SkillKinds.AttackTag] });
        var supports = new Poe2Supports([], [new(7, "Test", [], [], false)]);

        var tags = Poe2Gems.WithSupports(table, supports).Tags(gem);

        Assert.Equal([0, Poe2Build.Is101 ? 14 : 13], tags);
        Assert.Equal(Poe2SkillKinds.Element.Fire, Poe2SkillKinds.ElementsOfTags(tags));
    }

    [Fact]
    public void Usable_objects_allow_the_interaction_and_checkpoints_have_no_byte_for_it()
    {
        byte allowed = Poe2Build.Is101 ? (byte)1 : (byte)0;
        var npc = new ServerObjectPoe2("Metadata/NPC/Test", 1, 2, ["Positioned", "BaseEvents", "InteractionAction"]).Blob();
        Assert.Equal(allowed, npc[^2]);
        var checkpoint = new ServerObjectPoe2(ServerObjectPoe2.CheckpointPath, 1, 2, ["Positioned", "BaseEvents", "InteractionAction"]).Blob();
        Assert.Equal(0, checkpoint[^2]);
    }

    /// <summary>Client 1.0.1's Armour and Map read nothing. A byte too many in an item on the ground moves the object's
    /// last two: the interaction byte is taken for the task count, and the client stops with "Buffer Underflow".</summary>
    [Theory]
    [InlineData("Armour", 1)]
    [InlineData("Map", 3)]
    public void Armour_and_map_items_have_no_data_of_their_own_on_1_0_1(string component, int before)
    {
        const int header = 6;   // u32 type, u16 flags
        Assert.Equal(header + (Poe2Build.Is101 ? 0 : before), new Item(1, [component], 0).Payload().Length);
    }
}
