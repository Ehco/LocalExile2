using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public class SupportLevelPoe2Tests
{
    [Fact]
    public void Higher_levels_round_trip_without_changing_legacy_entries()
    {
        var distinct = new HashSet<int>();
        for (int level = 1; level <= 40; level++)
        for (int slot = 0; slot < InstanceGemsPoe2.SkillSlotCount; slot++)
        for (int socket = 0; socket < InstanceGemsPoe2.SupportSocketCount; socket++)
        {
            int value = Poe2Gems.EncodeSupport(4253, level, slot, socket);
            if (level <= 15)
                Assert.Equal(int.MinValue | 4253 | slot << 24 | level << 20 | socket << 16, value);
            Assert.True(Poe2Gems.IsSupport(value));
            Assert.Equal((4253, level, slot, socket), Poe2Gems.DecodeSupport(value));
            Assert.True(distinct.Add(value));
        }
    }

    [Fact]
    public void An_extension_cannot_replace_a_different_gem_or_a_normal_level()
    {
        var gem = SpellsPoe2Tests.Spark with { Kind = Poe2Gems.SupportKind };
        var other = gem with { Row = 4276, Id = "other", Hash = 12 };
        var table = new Poe2Gems([gem, other], []);
        var sockets = InstanceGemsPoe2.SavedSupports(table,
            [Poe2Gems.EncodeSupport(gem.Row, 15, 0, 0), Poe2Gems.EncodeSupport(other.Row, 20, 0, 0),
             Poe2Gems.EncodeSupport(gem.Row, 7, 0, 1), Poe2Gems.EncodeSupport(gem.Row, 20, 0, 1)]);
        Assert.Equal((gem, 15), sockets[0][0]);
        Assert.Equal((gem, 7), sockets[0][1]);
    }

    [Fact]
    public void Sorted_saves_keep_two_extended_supports_and_a_readable_legacy_entry_for_each()
    {
        var skill = SpellsPoe2Tests.Spark;
        var support = new Poe2Gems.Gem("support", 4275, "Test", 11, 21, 31, 1, Poe2Gems.SupportKind, 1, 0, 0, 100,
            new(11, "Test", 11, null, null), [new(1, 402, [502]), new(40, 403, [503])], GemType: 1);
        var table = new Poe2Gems([skill, support, support with { Row = 4276, Id = "other", Hash = 12 }], []);
        int[] saved = [Poe2Gems.Encode(skill.Row, 1, 14), Poe2Gems.EncodeSupport(4275, 16, 14, 0),
            Poe2Gems.EncodeSupport(4276, 40, 14, 1)];
        for (int n = 0; n < 2; n++)
        {
            var player = new PlayerObjectPoe2(200, 200, Life: 55, Mana: 44, Skills: InstanceGemsPoe2.Skills(table, saved));
            var session = new InstanceSessionPoe2(player, gemTable: table, gems: saved);
            saved = [.. session.Gems.Distinct().Order()];
            var sockets = InstanceGemsPoe2.SavedSupports(table, saved);
            Assert.Equal(16, sockets[14][0].Level);
            Assert.Equal(40, sockets[14][1].Level);
            Assert.Equal(5, saved.Length);
            // Decode with the original masks, which ignore out-of-range sockets.
            var legacy = saved.Where(v => v < 0 && ((v >> 16) & 15) < 2).ToArray();
            Assert.Equal([Poe2Gems.EncodeSupport(4275, 15, 14, 0), Poe2Gems.EncodeSupport(4276, 15, 14, 1)], legacy);
        }
    }
}
