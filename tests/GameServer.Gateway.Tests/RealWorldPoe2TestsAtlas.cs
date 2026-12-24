using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;
using GameServer.Storage;

namespace GameServer.Gateway.Tests;

public sealed partial class RealWorldPoe2TestsHubUnlock
{
    // Continue from the actual Doryani conversation. The local Atlas uses chat, not the client panel.
    void FirstWaystone(string stage, string[] flags)
    {
        const string name = "Waystone";
        string Data(string file) => Path.Combine(stage, file);
        var types = Poe2Items.Load(Data(Poe2Items.DefaultPath));
        var stone = Assert.Single(types.Values, t => t.WaystoneTier == 1);
        var hub = Poe2Endgame.Hub!;
        var refuge = ServerLevelsPoe2.From(bundles.Generate(hub.Id, 1));
        var (_, townObjects) = Program.Poe2Layout("test", hub.Hash, 1, refuge);
        var waypoint = Poe2Areas.WaypointArrival(townObjects, refuge.Walkable!);
        Assert.NotNull(waypoint);
        Assert.True(refuge.Walkable!(waypoint.Value.X, waypoint.Value.Y));
        output.WriteLine($"{hub.Id} seed 1, waypoint arrival {waypoint}");
        var warrior = Poe2Classes.Of(CharacterClass.Warrior);
        var folder = Directory.CreateTempSubdirectory("le2-waystone-");
        string path = Path.Combine(folder.FullName, "character.db");
        static byte[] Chat(string command) => new LoginWriter().U16(InstanceShopPoe2.ChatId).U8(0).WStr(command).U8(0).ToArray();

        Program.PreparedMap Prepare(Poe2Endgame.OpenMap map)
        {
            var layout = ServerLevelsPoe2.From(bundles.Generate(map.Area, map.Seed));
            var (exits, objects) = Program.Poe2Layout("test", map.Hash, map.Seed, layout);
            var spawn = Poe2Areas.Arrival(hub.Hash, exits, objects, layout.Walkable!)
                ?? Poe2Travel.FallbackArrival(objects, exits, layout.Walkable!);
            Assert.NotNull(spawn);

            // Isolate objective credit from pack placement and boss balance. Keep the generated room and boss identity.
            var bosses = Poe2Bosses.Load(Data(Poe2Bosses.DefaultPath));
            var spots = layout.Points.Where(p => p.Name == "mapboss").Select(p => Program.Poe2BossSpot(p, layout))
                .Concat(objects.Where(o => o.Type.EndsWith("BossRoomMinimapIcon", StringComparison.Ordinal)).Select(o => (o.X, o.Y, o.Rotation)));
            var placed = bosses.Place(map.Area, objects, spots, new HashSet<string>());
            var varieties = Program.Poe2EndgameVarieties(Poe2Monsters.Load(Data(Poe2Monsters.DefaultPath)),
                Data(Poe2Monsters.EndgamePath), on: true);
            var levels = Poe2Monsters.LoadLevels(Data(Poe2Monsters.DefaultLevelsPath));
            var named = Poe2Endgame.Rules!.BossesOf(map.Area);
            var boss = Assert.Single(Poe2Monsters.InArea(placed, varieties, (byte)map.Run.AreaLevel, levels, []),
                m => named.Contains(m.VarietyId, StringComparer.OrdinalIgnoreCase));
            output.WriteLine($"{map.Area} seed {map.Seed}, entry {spawn}, {boss.VarietyId.Split('/')[^1]} at ({boss.Object.GridX}, {boss.Object.GridY})");
            return new(layout, spawn.Value, [boss with { Attack = null, Ranged = null, Object = boss.Object with { Life = 1 } }]);
        }

        InstanceSessionPoe2 Join(AccountService service, Program.PreparedMap? map = null, Poe2Waystones.MapRun? run = null)
        {
            var character = service.FindCharacter(name)!;
            Assert.True(Poe2Endgame.Unlocked(character.QuestFlags!));
            var spawn = map?.Entry ?? waypoint.Value;
            var session = new InstanceSessionPoe2(new(spawn.X, spawn.Y, 100, Name: name, ClassRow: warrior.Index,
                Skills: Poe2StartingSkills.For(warrior)), random: new Random(1), walkable: (map?.Layout ?? refuge).Walkable,
                area: map is null ? hub : Poe2Areas.ById(Poe2Endgame.OpenOf(name)!.Area), monsters: map?.Monsters,
                itemTypes: types, items: character.Items, questFlags: character.QuestFlags)
            {
                EndgameOn = true, EndgameCharacter = name, PrepareMap = Prepare, MapRun = run,
                CommitWaystone = items => service.SetItems(name, items).Ok,
                OnAtlas = atlas => Assert.True(service.SetAtlas(name, character.Id, atlas).Ok),
                EndgameLog = output.WriteLine
            };
            session.Handle(Convert.FromHexString("009A000000000000000000"), 0);
            Assert.True(session.InWorld);
            return session;
        }

        bool before = MonsterObjectPoe2.AllowNoDataExtras;
        try
        {
            MonsterObjectPoe2.AllowNoDataExtras = true;
            Poe2Endgame.Reset();
            var state = Poe2Endgame.StateOf(name)!;
            var node = Assert.Single(state.Runnable, n => n.Area == "MapCrypt");
            var initial = state.Revealed.Select(n => n.Id).ToArray();
            var expected = node.Links.Except(initial).Order().ToArray();
            Assert.NotEmpty(expected);
            output.WriteLine($"Atlas {state.Seed}, initial nodes {string.Join(", ", initial)}");

            using (var db = new SaveDatabase(path))
            {
                var store = new SqliteAccountStore(db);
                var account = new Account(Guid.NewGuid(), "AtlasProbe", "hash", "salt", DateTimeOffset.UtcNow);
                store.AddAccount(account);
                var service = new AccountService(store);
                Assert.True(service.CreateCharacter(account.Id, name, CharacterClass.Warrior).Ok);
                Assert.True(service.SetQuestFlags(name, flags).Ok);
                Assert.True(service.SetItems(name, [new SavedItem(1, 0, 0, stone.Hash, 1)]).Ok);
                var town = Join(service);
                Assert.Single(town.MainInventory, e => e.Item.TypeHash == stone.Hash);
                town.Handle(Chat($"/atlas run {node.Id}"), 1);
                var active = town.EnteringMap;
                Assert.NotNull(active);
                Assert.Equal(active.Hash, town.LeavingTo);
                Assert.Equal(6, active.PortalsLeft);
                Assert.Equal(5, Poe2Endgame.OpenOf(name)!.PortalsLeft);
                Assert.DoesNotContain(town.MainInventory, e => e.Item.TypeHash == stone.Hash);
                Assert.DoesNotContain(service.FindCharacter(name)!.Items!, e => e.TypeHash == stone.Hash);
                var run = Program.Poe2EndgameRun("test", name, null, active.Hash, active.Seed, 1);
                Assert.Same(active.Run, run);
                var map = Program.PreparedFor(name, active.Hash, active.Seed, 1);
                Assert.NotNull(map);
                var session = Join(service, map, run);
                Assert.Equal(InstanceSessionPoe2.MapObjective.MapBoss, session.Objective);
                Assert.False(state.IsCompleted(node.Id));
                double now = RealWorldPoe2Tests.WalkToBossAndFight(map, session);
                Assert.True(state.IsCompleted(node.Id));
                Assert.Equal(expected, state.Revealed.Select(n => n.Id).Except(initial).Order());
                session.Handle(Chat("/atlas hub"), now + 1);
                Assert.Equal(hub.Hash, session.LeavingTo);
                Assert.Equal(5, Poe2Endgame.OpenOf(name)!.PortalsLeft);
            }

            // A reconnect keeps an open run in this Gateway. Its portals are volatile across a restart.
            using var reopened = new SaveDatabase(path);
            var accounts = new AccountService(new SqliteAccountStore(reopened));
            var back = Join(accounts);
            Assert.DoesNotContain(back.MainInventory, e => e.Item.TypeHash == stone.Hash);
            Assert.True(Poe2Endgame.OpenOf(name)!.Completed);
            Assert.True(Poe2Endgame.StateOf(name)!.IsCompleted(node.Id));
            Assert.Equal(5, Poe2Endgame.OpenOf(name)!.PortalsLeft);
            back.Handle(Chat("/atlas enter"), 1);
            Assert.Equal(1UL, back.EnteringMap!.Instance);
            Assert.Equal(4, Poe2Endgame.OpenOf(name)!.PortalsLeft);
            Assert.Equal(back.EnteringMap.Hash, back.LeavingTo);

            Poe2Endgame.Reset();
            Assert.Null(Poe2Endgame.OpenOf(name));
            var saved = accounts.FindCharacter(name)!.Poe2Atlas;
            Assert.NotNull(saved);
            var recovered = Poe2Endgame.StateOf(name, saved)!;
            Assert.Equal(state.Seed, recovered.Seed);
            Assert.Equal([0, node.Id], recovered.Completed.Order());
            Assert.Equal(expected, recovered.Revealed.Select(n => n.Id).Except(initial).Order());
            Assert.False(recovered.CanRun(node.Id));
        }
        finally
        {
            MonsterObjectPoe2.AllowNoDataExtras = before;
            folder.Delete(recursive: true);
        }
    }
}

public sealed partial class RealWorldPoe2Tests
{
    internal static double WalkToBossAndFight(Program.PreparedMap map, InstanceSessionPoe2 session)
    {
        double now = 0;
        var boss = Assert.Single(map.Monsters).Object;
        var route = new Routes(map.Layout, map.Entry, [], []).To((boss.GridX, boss.GridY), 0);
        Walk(session, route, ref now);
        Assert.True(Fight(session, 0, ref now) > 0);
        Assert.Equal(0, session.MonsterLife(0));
        return now;
    }
}
