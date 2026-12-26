using System.Text.Json;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit;
using Xunit.Abstractions;

namespace GameServer.Gateway.Tests;

/// <summary>Which pack members become monsters with the scripted bosses off and on (<c>Game_POE2_BOSSES</c>, which also sets
/// <see cref="MonsterObjectPoe2.AllowNoDataExtras"/>): on made-up varieties, and with LE2_STAGE on the local Act 1 packs.
/// Named after <see cref="RealWorldPoe2Tests"/> so its filter runs both.</summary>
[Collection("Private campaign")]
public sealed class RealWorldPoe2TestsPacks(ITestOutputHelper output, LocalBundles bundles) : IClassFixture<LocalBundles>
{
    const string Preload = "Preload";

    sealed class LocalWorldTheoryAttribute : TheoryAttribute
    {
        public LocalWorldTheoryAttribute() => Skip =
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("LE2_STAGE")) ? "Requires a private PoE2 1.0 data stage. See Agents/docs/poe2-1.0.md."
            : Poe2Build.Is100 ? null : "The staged data is for the PoE2 1.0 profile.";
    }

    // The same members made monsters with the switch off, then on.
    static (IReadOnlyList<Poe2Monster> Off, IReadOnlyList<Poe2Monster> On, IReadOnlyList<string> OffNotes) Both(
        IReadOnlyList<Poe2Areas.PlacedObject> members, IReadOnlyDictionary<string, Poe2Monsters.Variety> varieties, byte level,
        IReadOnlyList<Poe2Monsters.LevelStats> levels)
    {
        bool before = MonsterObjectPoe2.AllowNoDataExtras;
        try
        {
            var notes = new List<string>();
            MonsterObjectPoe2.AllowNoDataExtras = false;
            var off = Poe2Monsters.InArea(members, varieties, level, levels, notes);
            MonsterObjectPoe2.AllowNoDataExtras = true;
            return (off, Poe2Monsters.InArea(members, varieties, level, levels, []), notes);
        }
        finally { MonsterObjectPoe2.AllowNoDataExtras = before; }
    }

    static Poe2Monsters.Variety Variety(string name, params string[] added) =>
        new($"Metadata/Monsters/Test/{name}", 1, [.. MonsterObjectPoe2.BaseComponents, .. added], Name: name);

    [Fact]
    public void A_pack_member_with_a_preload_needs_the_boss_switch_and_an_unknown_layout_stays_out()
    {
        Poe2Monsters.Variety[] all =
        [
            Variety("Plain"), Variety("Wolf", Preload), Variety("AxeThrower", "StateMachine", "Transitionable", Preload),
            Variety("Dagger", Preload, "Transitionable"), Variety("Unknown", "NPC"), Variety("UnknownPreload", Preload, "NPC"),
        ];
        Poe2MonsterPacks.Pack pack = new("Mixed", 1, 1, [(all[0].Id, 1)], Additional: [.. all.Skip(1).Select(v => (v.Id, 1))]);
        var members = Poe2MonsterPacks.Place([pack], (_, _) => true, 400, 400, 1, [], new Random(1));

        var (off, on, notes) = Both(members, all.ToDictionary(v => v.Id), 2, []);

        int packs = Poe2MonsterPacks.MinimumPacks;
        Assert.Equal(all.Length * packs, members.Count);
        Assert.Equal(packs, off.Count);
        Assert.All(off, m => Assert.Equal(all[0].Id, m.VarietyId));
        Assert.Equal(5 * packs, notes.Count);
        Assert.Equal(4 * packs, on.Count);
        Assert.DoesNotContain(on, m => m.VarietyId.Contains("Unknown", StringComparison.Ordinal));
        // No bytes for the Preload; on 1.0 it has a place in the component list, so what follows it moves by one.
        int built = Poe2Build.Is100 ? 1 : 0;
        MonsterObjectPoe2 Of(int i) => on.First(m => m.VarietyId == all[i].Id).Object;
        Assert.Equal((12, 13), (Of(2).ComponentIndex("StateMachine"), Of(2).ComponentIndex("Transitionable")));
        Assert.Equal(12 + built, Of(3).ComponentIndex("Transitionable"));
        if (Poe2Build.Is100) Assert.Equal(12, Of(1).ComponentIndex(Preload));
    }

    /// <summary>The client's own "Tile hash" lines at seed 1 (client 1.0.1, 2026-12-26). Ogham Village has the one
    /// pre-unique room of Act 1: its Count's Decree hung in the air while the server placed the room by another rule.</summary>
    [LocalWorldTheory]
    [InlineData("G1_town", 892597717u)]
    [InlineData("G1_2", 13315637u)]
    [InlineData("G1_3", 366492431u)]
    [InlineData("G1_4", 326038131u)]
    [InlineData("G1_13_2", 285288087u)]
    public void The_generated_level_is_the_clients(string id, uint tileHash)
    {
        var level = bundles.Generate(id, 1);
        Assert.Equal(tileHash, level.TileHash);
        if (id != "G1_13_2") return;
        var glyph = Assert.Single(level.Objects, o => o.Type.EndsWith("/VillageGlyph1", StringComparison.Ordinal));
        Assert.Equal((1117, 1597), (glyph.X, glyph.Y));
    }

    /// <summary>One area's packs, the same members for both runs. The output is the table of Agents/docs/poe2-1.0.md.</summary>
    [LocalWorldTheory]
    [InlineData("G1_2")]
    [InlineData("G1_6")]
    [InlineData("G1_12")]
    [InlineData("G1_13_1")]
    [InlineData("G1_13_2")]
    [InlineData("G1_14")]
    public void Only_members_with_a_preload_change_with_the_switch(string id)
    {
        string stage = Path.GetFullPath(Environment.GetEnvironmentVariable("LE2_STAGE")!);
        var varieties = Poe2Monsters.Load(Path.Combine(stage, Poe2Monsters.DefaultPath));
        var levels = Poe2Monsters.LoadLevels(Path.Combine(stage, Poe2Monsters.DefaultLevelsPath));
        var packs = Poe2MonsterPacks.Load(Path.Combine(stage, Poe2MonsterPacks.DefaultPath))[id];
        var level = bundles.Generate(id, 1);
        var packOf = new List<int>();
        var rows = new List<Poe2MonsterPacks.Pack>();
        var members = Poe2MonsterPacks.Place(packs, InstanceSessionPoe2.Walkable(level.Walk, level.Width, level.Height), level.Width,
            level.Height, level.Walk.Count(c => c >= 1), [], new Random(100), packOf, rows);
        var (off, on, _) = Both(members, varieties, Poe2Areas.ById(id)!.Level, levels);

        bool HasPreload(string variety) => varieties[variety].Components.Contains(Preload);
        Assert.Equal(members.Count, on.Count);
        Assert.Equal(members.Where(m => !HasPreload(m.Type)).Select(m => (m.Type, m.X, m.Y)), off.Select(m => (m.VarietyId, m.Object.GridX, m.Object.GridY)));
        var lost = members.Select((m, i) => (m.Type, Pack: packOf[i])).Where(m => HasPreload(m.Type)).ToList();
        var hit = lost.Select(m => m.Pack).Distinct().ToList();
        int gone = hit.Count(p => packOf.Zip(members).Where(x => x.First == p).All(x => HasPreload(x.Second.Type)));
        output.WriteLine($"{id}: {members.Count} members in {rows.Count} packs; off {off.Count}, on {on.Count}; {hit.Count} packs short, {gone} of them empty");
        foreach (var g in lost.GroupBy(m => m.Type))
        {
            var o = on.First(m => m.VarietyId == g.Key).Object;
            output.WriteLine($"  {g.Key.Split('/')[^1]} x{g.Count()}: Preload {o.ComponentIndex(Preload)}, StateMachine {o.ComponentIndex("StateMachine")}, Transitionable {o.ComponentIndex("Transitionable")}");
        }
    }
}
