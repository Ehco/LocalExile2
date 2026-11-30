using GameServer.Core.World;
using Xunit;

namespace GameServer.Core.Tests;

public class MonsterPacksPoe2Tests
{
    static readonly IReadOnlyList<Poe2MonsterPacks.Pack> Wolves =
        [new("G1-rottenwolf", 2, 4, [("Metadata/Monsters/Wolves/RottenWolf1_", 1)])];

    // An open 400 × 400 area, with a wall at x 200.
    static bool Open(int x, int y) => x is >= 0 and < 400 && y is >= 0 and < 400 && x != 200;

    [Fact]
    public void Packs_spread_over_open_ground_away_from_the_arrival_with_their_members_together()
    {
        var placed = Poe2MonsterPacks.Place(Wolves, Open, 400, 400, 159_600, [(50, 50)], new Random(3));

        Assert.InRange(placed.Count, 2 * Poe2MonsterPacks.MinimumPacks, 4 * 13);
        Assert.All(placed, o =>
        {
            Assert.Equal("Metadata/Monsters/Wolves/RottenWolf1_", o.Type);
            Assert.True(Open(o.X, o.Y) && Open(o.X + 1, o.Y) && Open(o.X - 1, o.Y), $"({o.X}, {o.Y}) against the wall");
            Assert.True(Math.Pow(o.X - 50, 2) + Math.Pow(o.Y - 50, 2) >= Math.Pow(Poe2MonsterPacks.ClearOfArrival - Poe2MonsterPacks.PackRadius - 1, 2));
        });
        Assert.Equal(placed.Count, placed.Select(o => (o.X, o.Y)).Distinct().Count());
    }

    const string Imp = "Metadata/Monsters/Urchins/MeleeUrchin1", Hag = "Metadata/Monsters/Hags/UrchinHag1",
        Werewolf = "Metadata/Monsters/Werewolves/WerewolfPack1", Prowler = "Metadata/Monsters/Werewolves/WerewolfProwler1";

    // G1-urchinshag (Clearfell): 1-4 imps, a Vile Hag leading 75 % of them, one more Hag in every pack.
    static readonly Poe2MonsterPacks.Pack Imps = new("G1-urchinshag", 1, 4, [(Imp, 50)], 1,
        new(75, 1, [Hag]), [(Hag, 1)]);

    [Fact]
    public void A_pack_has_its_leader_at_its_chance_and_its_additional_members()
    {
        int led = 0;
        for (int seed = 0; seed < 1000; seed++)
        {
            var m = Poe2MonsterPacks.Members(Imps, new Random(seed));
            Assert.InRange(m.Count(v => v == Imp), 1, 4);
            int hags = m.Count(v => v == Hag);
            Assert.InRange(hags, 1, 2);
            if (hags == 2) led++;
        }
        Assert.InRange(led, 700, 800);
        Poe2MonsterPacks.Extras = false;
        try { Assert.All(Enumerable.Range(0, 50), seed => Assert.DoesNotContain(Hag, Poe2MonsterPacks.Members(Imps, new Random(seed)))); }
        finally { Poe2MonsterPacks.Extras = true; }
    }

    [Fact]
    public void Rows_are_picked_by_their_weight_in_the_area_and_reported()
    {
        // The Grelwood's werewolf pack weighs 15, the lone prowler 10.
        var packs = new List<Poe2MonsterPacks.Pack>
        {
            new("G1-werewolfpack", 2, 5, [(Werewolf, 100)], 15, null, [(Prowler, 1)]),
            new("G1-werewolfprowler", 1, 1, [(Prowler, 100)], 10, new(25, 1, [Prowler]), [(Prowler, 1)], Upgrade: false),
        };
        var rows = new List<Poe2MonsterPacks.Pack>();
        var packOf = new List<int>();
        for (int seed = 0; seed < 30; seed++)
            Poe2MonsterPacks.Place(packs, Open, 400, 400, 159_600, [], new Random(seed), packOf, rows);
        double share = rows.Count(r => r.Id == "G1-werewolfpack") / (double)rows.Count;
        Assert.InRange(share, 0.52, 0.68);                                // 15 / 25
        Assert.Contains(rows, r => !r.Upgrade);
    }

    [Fact]
    public void Old_pack_files_load_with_the_defaults()
    {
        string path = Path.Combine(Path.GetTempPath(), $"monster-packs-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """
            {"G1_2":[{"id":"a","min":1,"max":4,"entries":[["X",1]]},
              {"id":"b","min":1,"max":4,"entries":[["Y",1]],"weight":3,"upgrade":false,
               "leader":{"chance":75,"count":1,"varieties":["Z"]},"additional":[["Z",1]]}]}
            """);
        try
        {
            var packs = Poe2MonsterPacks.Load(path)["G1_2"];
            Assert.Equal((1, true, null), (packs[0].Weight, packs[0].Upgrade, packs[0].Leader));
            Assert.Equal((3, false), (packs[1].Weight, packs[1].Upgrade));
            Assert.Equal(new[] { "Z" }, packs[1].Leader!.Varieties);
            Assert.Equal([("Z", 1)], packs[1].Additional!);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void No_packs_without_any()
    {
        Assert.Empty(Poe2MonsterPacks.Place([], Open, 400, 400, 159_600, [], new Random(3)));
    }
}
