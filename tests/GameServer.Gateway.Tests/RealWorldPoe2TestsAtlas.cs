using System.Buffers.Binary;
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
        var ranger = Poe2Classes.Of(CharacterClass.Ranger);
        var bow = types["Metadata/Items/Weapons/TwoHandWeapons/Bows/FourBowVerisium5"];
        var tree = Poe2PassiveTree.Load(Data(Poe2PassiveTree.DefaultPath));
        var passives = Poe2Passives.Load(Data(Poe2Passives.DefaultPath), Data(Poe2Passives.DefaultPricesPath));
        // Allocate a connected path from the Ranger's evasion start through the nearby Dexterity nodes.
        ushort[] pathToDex = [13828, 1140, 15507, 48401, 10909, 61312, 21280, 28050, 30047, 60505, 63888,
            35901, 27500, 11825, 26432, 12890, 42658, 63566];
        const ushort dex = 14927;
        Assert.Empty(tree.Unconnected(pathToDex.ToDictionary(n => n, _ => (byte)0), ranger.Index, 0));
        Assert.All(pathToDex.Skip(1), n => Assert.Contains(dex, passives.Find(n)!.Choices!));
        var allocations = pathToDex.Select(n => Poe2Passives.Encode(n, n == pathToDex[0] ? (ushort)0 : dex)).ToArray();
        var sheet = Poe2CharacterStats.For(ranger, 65, passives.Modifiers(allocations.Select(Poe2Passives.Decode)));
        Assert.True(sheet.Dexterity >= bow.Requirements!.Dexterity);
        var thresholds = Poe2Experience.LoadExperience(Data("data"));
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
            Assert.NotNull(boss.Attack);
            Assert.NotNull(boss.Variety);
            Assert.NotNull(boss.LevelStats);
            Assert.Equal(Poe2Monsters.Life(boss.Variety, boss.LevelStats), boss.Object.Life);
            output.WriteLine($"HP {boss.Object.Life}, attack {boss.Attack.AttackMs} ms, reach {boss.Attack.Reach}, contact {boss.Attack.ContactMs} ms");
            return new(layout, spawn.Value, [boss]);
        }

        InstanceSessionPoe2 Join(AccountService service, Program.PreparedMap? map = null, Poe2Waystones.MapRun? run = null)
        {
            var character = service.FindCharacter(name)!;
            Assert.True(Poe2Endgame.Unlocked(character.QuestFlags!));
            var spawn = map?.Entry ?? waypoint.Value;
            var session = new InstanceSessionPoe2(new(spawn.X, spawn.Y, (uint)sheet.MaximumLife, Name: name, ClassRow: ranger.Index,
                Experience: character.Experience, Stats: sheet.Stats, Skills: Poe2StartingSkills.For(ranger, bow)),
                objectType: ranger.ObjectType, weapon: bow, levelStarts: thresholds, random: new Random(1), walkable: (map?.Layout ?? refuge).Walkable,
                passives: character.Passives, passiveNodes: passives,
                area: map is null ? hub : Poe2Areas.ById(Poe2Endgame.OpenOf(name)!.Area), monsters: map?.Monsters,
                itemTypes: types, items: character.Items, questFlags: character.QuestFlags)
            {
                EndgameOn = true, EndgameCharacter = name, PrepareMap = Prepare, MapRun = run,
                CommitWaystone = items => service.SetItems(name, items).Ok,
                OnAtlas = atlas => Assert.True(service.SetAtlas(name, character.Id, atlas).Ok),
                EndgameLog = output.WriteLine
            };
            session.SetUpPassiveRules(tree, rules: true);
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
                Assert.True(service.CreateCharacter(account.Id, name, CharacterClass.Ranger).Ok);
                Assert.True(service.SetLevel(name, 65).Ok);
                Assert.True(service.SetProgress(name, thresholds[64], 0).Ok);
                Assert.True(service.SetPassives(name, allocations).Ok);
                Assert.True(service.SetQuestFlags(name, flags).Ok);
                Assert.True(service.SetItems(name, [new SavedItem(1, 0, 0, stone.Hash, 1),
                    new SavedItem(InstanceInventoriesPoe2.InventoryId(Poe2Equipment.Weapon1Row), 0, 0, bow.Hash, 1, ItemLevel: 65)]).Ok);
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
                double now = RealWorldPoe2Tests.WalkToBossAndFight(map, session, output.WriteLine);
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
    internal static double WalkToBossAndFight(Program.PreparedMap map, InstanceSessionPoe2 session, Action<string> log)
    {
        double now = 0;
        var boss = Assert.Single(map.Monsters).Object;
        var route = new Routes(map.Layout, map.Entry, [], []).To((boss.GridX, boss.GridY), 0);
        int stop = route.FindLastIndex(p => Distance(p, (boss.GridX, boss.GridY)) > 60 * 60);
        Walk(session, route.GetRange(0, stop + 1), ref now);
        Assert.Equal(65, session.Level);
        Assert.Equal((int)boss.Life, session.MonsterLife(0));
        Assert.Contains(session.PlayerSkills, s => s.Id == Poe2StartingSkills.WeaponAttackId);
        int swings = 0;
        double deadline = now + 600;
        while (session.MonsterLife(0) > 0 && now < deadline && session.PlayerLife > 0)
        {
            var messages = session.Tick(now += .033);
            if (!messages.Any(m => Code(m) == InstanceSkillsPoe2.ActionStartedId &&
                BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) == session.MonsterId(0))) continue;
            var pos = session.MonsterCell(0, now);
            var start = session.Walk.Cell(now);
            // Retreat during the windup, shoot after clearing melee range and step back before the next swing.
            swings++;
            var retreat = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }
                .Select(d => Enumerable.Range(0, 16).Select(i => (X: start.X + i * d.Item1, Y: start.Y + i * d.Item2)).ToList())
                .Where(line => line.All(p => map.Layout.Walkable!(p.X, p.Y)))
                .MaxBy(line => Distance(line[^1], pos));
            Assert.NotNull(retreat);
            Walk(session, retreat, ref now);
            session.Handle(Convert.FromHexString($"01A500{Poe2StartingSkills.WeaponAttackId:X8}0400FF08{session.MonsterId(0):X8}{pos.X:X8}{pos.Y:X8}"), now);
            session.Handle(Convert.FromHexString("01AC00"), now);
            // 627 ms covers the 833 ms bow's release point and leaves time to walk back.
            for (int tick = 0; tick < 19; tick++) session.Tick(now += .033);
            retreat.Reverse();
            Walk(session, retreat, ref now);
        }
        log($"Swings {swings}, boss {session.MonsterLife(0)}, player {session.PlayerLife}, t={now}");
        Assert.True(swings > 1);
        Assert.True(session.PlayerLife > 0);
        Assert.Equal(0, session.MonsterLife(0));
        return now;
    }
}
