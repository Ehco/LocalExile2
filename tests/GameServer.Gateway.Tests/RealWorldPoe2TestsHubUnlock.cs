using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit;
using Xunit.Abstractions;

namespace GameServer.Gateway.Tests;

/// <summary>The campaign's way to The Ziggurat Refuge on the local build (Agents/docs/poe2-endgame-unlock.md): no campaign
/// area gives an unlock flag by itself, Doryani in the Nexus of Nightmare does, and it lasts. Named after
/// <see cref="RealWorldPoe2Tests"/> so its filter runs both.</summary>
[Collection("Private campaign")]
public sealed partial class RealWorldPoe2TestsHubUnlock(ITestOutputHelper output, LocalBundles bundles) : IClassFixture<LocalBundles>, IDisposable
{
    // The stage needs the later NPCs, which install_data.py writes only when asked (server_objects_later).
    sealed class LaterStageFactAttribute : FactAttribute
    {
        public LaterStageFactAttribute()
        {
            string? stage = Environment.GetEnvironmentVariable("LE2_STAGE");
            Skip = string.IsNullOrWhiteSpace(stage) ? "Requires a private PoE2 1.0 data stage. See Agents/docs/poe2-1.0.md."
                : !Poe2Build.Is100 ? "The staged data is for the PoE2 1.0 profile."
                : File.Exists(Path.Combine(stage, Poe2ServerObjects.LaterPath)) ? null
                : "The stage has no server-objects-later.json. See Agents/docs/poe2-endgame-unlock.md.";
        }
    }

    const string DoryaniId = "Metadata/NPC/Four_Act6/DoryaniEndgameTransition";

    public void Dispose()
    {
        Poe2Endgame.Reset();
        Poe2Areas.ServeEndgame([]);
        Poe2Areas.ServeLaterActs([]);
        (Poe2Endgame.Rules, Poe2Endgame.Enabled, Poe2Endgame.OpenToAll, Poe2Travel.Enabled, Poe2Travel.Current) = (null, false, false, false, null);
    }

    [LaterStageFact]
    public void The_campaign_opens_the_hub_through_Doryani_alone()
    {
        string stage = Path.GetFullPath(Environment.GetEnvironmentVariable("LE2_STAGE")!);
        output.WriteLine(Program.UsePoe2LaterActs(ServerLevelsPoe2.ReadGameFile));
        output.WriteLine(Program.UsePoe2Endgame(ServerLevelsPoe2.ReadGameFile));
        Poe2Endgame.OpenToAll = false;
        var quests = Poe2Quests.Load(Path.Combine(stage, Poe2Quests.DefaultPath));
        var hub = Poe2Endgame.Hub!;

        // Every campaign area entered: still locked. Only the two last areas lead to the hub.
        Poe2Areas.Area[] campaign = [.. Poe2Areas.Act1, .. Poe2Areas.LaterActs];
        string[] walked = [.. campaign.SelectMany(a => quests.EnteredFlags(a.Id).Concat(Poe2LaterQuests.Granted(quests, a))).Distinct()];
        Assert.Contains("Visited-G6_6_2", walked);
        Assert.False(Poe2Endgame.Unlocked(walked));
        Assert.Equal(["G6_6_2", "G6_7"], campaign.Where(a => a.Connections.Contains(hub.Id)).Select(a => a.Id).Order());

        // Of all NPCs' options one gives an unlock flag. Its NPC is served with the default Game_POE2_LATER_OBJECTS too.
        var notes = new List<string>();
        var act1 = Poe2ServerObjects.Load(Path.Combine(stage, Poe2ServerObjects.DefaultPath));
        var later = Poe2ServerObjects.LoadLater(Path.Combine(stage, Poe2ServerObjects.LaterPath));
        var types = Poe2ServerObjects.WithLater(act1, later, liveLayoutsOnly: true, notes);
        var givers = act1.Values.Concat(later).DistinctBy(t => t.Id).SelectMany(t => t.Talks.Values.Where(o => Poe2Endgame.Unlocked([.. o.StartFlags, .. o.FinishFlags])).Select(o => (t.Id, o.Index)));
        Assert.Equal([(DoryaniId, 0)], givers);

        // He stands on open ground in the generated Nexus of Nightmare.
        var nexus = Poe2Areas.ById("G6_6_2")!;
        uint seed = Poe2Areas.CampaignSeed(nexus.Hash, 1);
        var level = bundles.Generate(nexus.Id, seed);
        var walkable = InstanceSessionPoe2.Walkable(level.Walk, level.Width, level.Height);
        var (exits, objects) = Program.Poe2Layout("test", nexus.Hash, seed, ServerLevelsPoe2.From(level));
        var doryani = Poe2ServerObjects.InArea(objects, types, notes).Single(o => o.TypePath == DoryaniId);
        Assert.True(walkable(doryani.GridX, doryani.GridY));
        output.WriteLine($"{nexus.Id} seed {seed}: Doryani at ({doryani.GridX}, {doryani.GridY}); exits {exits.Count}");

        InstanceSessionPoe2 Enter(Poe2Areas.Area area, IEnumerable<string> flags, List<string[]> saved, params ServerObjectPoe2[] placed)
        {
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: doryani.GridX, GridY: doryani.GridY - 5, Life: 5000, ClassRow: 6),
                walkSpeed: 10, serverObjects: placed, questFlags: flags, quests: quests, area: area, onQuestFlags: f => saved.Add([.. f]))
            { EndgameOn = true, EndgameCharacter = "Unlock test", LaterActsTravel = true };
            session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
            return session;
        }
        bool Travels(InstanceSessionPoe2 session)
        {
            session.Handle(Convert.FromHexString("005B00" + "196E" + "0000100200"), 5);
            return session.LeavingTo == hub.Hash;
        }

        Assert.Equal(0x196e, hub.Hash);
        Assert.False(Travels(Enter(Poe2Areas.ById("G4_town")!, quests.EnteredFlags("G4_town"), [])));
        Assert.False(Travels(Enter(nexus, walked, [], doryani)));

        var saved = new List<string[]>();
        var talk = Enter(nexus, walked, saved, doryani);
        talk.Handle(Convert.FromHexString("01A5" + "00" + "2000C266" + "0400" + "FF" + "08" + talk.ServerObjectId(0).ToString("X8")
            + doryani.GridX.ToString("X8") + doryani.GridY.ToString("X8")), 0);
        talk.Handle(Convert.FromHexString("01AC00"), 0);
        talk.Tick(2);
        talk.Handle(Convert.FromHexString("00A10000"), 2);
        Assert.DoesNotContain(saved, Poe2Endgame.Unlocked);
        talk.Handle(Convert.FromHexString("00A400"), 3);
        Assert.Contains("DoryaniGoToZigguratEndgameSeen", saved[^1]);

        // His second option, "Travel to Utzaal", goes there itself.
        talk.Handle(Convert.FromHexString("00A10001"), 4);
        Assert.Equal(hub.Hash, talk.LeavingTo);
        Assert.Contains("TravelledToEGZiggurat", saved[^1]);
        Assert.True(Travels(Enter(nexus, saved[^1], [])));

        // Another connection, from the save alone.
        Assert.True(Travels(Enter(Poe2Areas.ById("G6_town")!, saved[^1], [])));
        if (File.Exists(Path.Combine(stage, Poe2Monsters.EndgamePath))) FirstWaystone(stage, saved[^1]);
        else output.WriteLine("ATLAS-06 skipped. Include --endgame to exercise the waystone route.");
    }
}
