using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public class CombatRoutePoe2Tests
{
    // Force the normal monster's 10% drop roll to succeed. Only the scroll is on the drop table.
    sealed class DropRandom : Random
    {
        public override double NextDouble() => 0.05;
    }

    // The session accepts canonical message IDs after the gateway's build translation.
    static void Click(InstanceSessionPoe2 session, uint action, uint target, double now)
    {
        session.Handle(Convert.FromHexString($"01A500{action:X8}0400FF08{target:X8}000000D2000000C8"), now);
        session.Handle(Convert.FromHexString("01AC00"), now);
    }

    [Fact]
    public void One_kill_rewards_once_and_the_manually_collected_scroll_survives_a_stash_rejoin()
    {
        const uint interact = 0x2000c266;
        var scroll = new Poe2Items.ItemType("Metadata/Items/Currency/CurrencyIdentification", 2, "Scroll of Wisdom",
            1351093167, 1, 1, 1, 2083, ["Base", "Usable", "Stack"], 40);
        var variety = new Poe2Monsters.Variety("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736,
            [.. MonsterObjectPoe2.BaseComponents], ExperienceMultiplier: 150);
        var zombie = new Poe2Monster(variety.Id, 1736, 2, new MonsterObjectPoe2(210, 200, 1, MonsterObjectPoe2.BaseComponents),
            variety, new Poe2Monsters.LevelStats(2, 1, 0, 18, 0, 0, 0));
        var chest = new ServerObjectPoe2(ServerObjectPoe2.StashPath, 210, 200,
            ["Positioned", "BaseEvents", "Animated", "MinimapIcon", "InteractionAction"],
            Model: "Metadata/Chests/Stashes/TownStash/townStash.ao");

        // Each fresh session receives only what the previous session sent to the save callbacks.
        var progress = new List<uint>();
        IReadOnlyList<SavedItem> items = [], stash = [];
        InstanceSessionPoe2 Enter(bool camp)
        {
            var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 46, ClassRow: 6,
                Experience: progress.LastOrDefault(), Skills: Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior)));
            var session = new InstanceSessionPoe2(player, monsters: camp ? [] : [zombie], serverObjects: camp ? [chest] : [],
                random: new DropRandom(), levelStarts: [0, 30, 100], onProgress: (xp, _) => progress.Add(xp),
                itemTypes: new Dictionary<string, Poe2Items.ItemType> { [scroll.Id] = scroll },
                items: items, stash: stash, onItems: saved => items = saved,
                onStashMove: (bag, tabs) => (items, stash) = (bag, tabs));
            session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
            return session;
        }

        var field = Enter(camp: false);
        Click(field, Poe2StartingSkills.PunchId, field.MonsterId(0), 0);
        var kill = field.Tick(1);
        Assert.Equal(0, field.MonsterLife(0));
        Assert.Single(kill, m => m.SequenceEqual(InstanceProgressionPoe2.PlayerExperience(field.PlayerId, 27)));
        var (dropId, drop) = Assert.Single(field.GroundItems);
        Assert.Equal(scroll.Hash, drop.Item.TypeHash);

        Click(field, Poe2StartingSkills.PunchId, field.MonsterId(0), 2);
        field.Tick(3);
        Assert.Equal(27u, Assert.Single(progress));
        Assert.Equal(dropId, Assert.Single(field.GroundItems).Key);
        Assert.Empty(field.MainInventory);
        Assert.Empty(items);

        Click(field, interact, dropId, 4);
        Assert.Single(field.Tick(5), m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(dropId)));
        Click(field, interact, dropId, 6);
        field.Tick(7);
        Assert.Empty(field.GroundItems);
        Assert.Equal(new SavedItem(1, 0, 0, scroll.Hash, 1), Assert.Single(items));

        var town = Enter(camp: true);
        uint stashId = town.ServerObjectId(0);
        Click(town, interact, stashId, 0);
        Assert.Contains(town.Tick(2), m => m.SequenceEqual(
            InstanceWaypointsPoe2.OpenUi(InstanceStashPoe2.OpenStashUi, stashId, InstanceStashPoe2.NoAffinity)));
        uint itemId = Assert.Single(town.MainInventory).Id;
        town.Handle(Convert.FromHexString($"002A0000000001{itemId:X8}000000"), 3);
        town.Handle(Convert.FromHexString("002C00000008000000000400000005000000"), 4);
        Assert.Null(town.Held);
        Assert.Empty(items);
        Assert.Equal(new SavedItem(0x800, 4, 5, scroll.Hash, 1), Assert.Single(stash));

        var rejoined = Enter(camp: true);
        Assert.Equal(27u, rejoined.Experience);
        Assert.Empty(rejoined.SavedItems);
        Assert.Equal(stash, rejoined.SavedStash);
        Assert.Equal(scroll.Hash, Assert.Single(rejoined.StashTab(0)).Item.TypeHash);
    }
}
