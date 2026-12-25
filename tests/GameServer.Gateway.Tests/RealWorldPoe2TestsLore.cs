using System.Text.Json;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Gateway.Tests;

public sealed partial class RealWorldPoe2Tests
{
    // Lore objects the client could not build (no .ot), or that are marked unused and have no .ot of their own.
    static readonly string[] LoreWithoutType =
        ["Metadata/Monsters/GothicSentinels/GargoyleGlyphInterlude", "Metadata/NPC/Four_Act2/GrottoGlyph", "Metadata/NPC/Four_Act1/GraveyardGlyph"];

    /// <summary>Every lore object of the client's tables (an NPCTalk row of the category "Glyph" with a text) is served, can
    /// be clicked and shows its text, whatever area places it: a new build's additions are checked here.</summary>
    [LocalWorldFact]
    public void Every_lore_object_can_be_read()
    {
        using var manifest = OpenStage(out string stage);
        JsonElement[] Table(string name) => JsonDocument.Parse(File.ReadAllText(Path.Combine(stage, $"data/poe2/client-tables/{name}.json"))).RootElement.EnumerateArray().ToArray();
        var npcs = Table("NPCs");
        int glyph = Table("NPCTalkCategory").Single(c => c.GetProperty("Id").GetString() == "Glyph").GetProperty("_row").GetInt32();
        var lore = Table("NPCTalk")
            .Where(t => t.GetProperty("Category") is { ValueKind: JsonValueKind.Number } c && c.GetInt32() == glyph
                && t.GetProperty("NPCKey").ValueKind == JsonValueKind.Number && t.GetProperty("NPCTextAudioKeys").GetArrayLength() > 0)
            .Select(t => npcs[t.GetProperty("NPCKey").GetInt32()].GetProperty("Id").GetString()!).Distinct().Except(LoreWithoutType).ToList();
        Assert.True(lore.Count > 150, $"{lore.Count} lore objects");

        var notes = new List<string>();
        var types = Poe2ServerObjects.WithLater(Poe2ServerObjects.Load(Path.Combine(stage, Poe2ServerObjects.DefaultPath)),
            Poe2ServerObjects.LoadLater(Path.Combine(stage, Poe2ServerObjects.LaterPath)), liveLayoutsOnly: true, notes);
        var broken = new List<string>();
        foreach (string id in lore)
        {
            if (!types.TryGetValue(id, out var type)) { broken.Add($"{id}: not served {notes.FirstOrDefault(n => n.StartsWith(id + ":"))}"); continue; }
            var placed = Poe2ServerObjects.InArea([new(id, null, null, 1333, 1544, 0)], types, notes);
            if (placed.Count != 1) { broken.Add($"{id}: not written"); continue; }
            var fresh = placed[0].ForFlags(new HashSet<string>());
            var shut = fresh.StateDefaults.Where((s, i) => Poe2LoreObjects.Gates.Contains(s.Name) && fresh.SharedStates![i] == 0 && !fresh.StateRules.Any(r => r.State == s.Name));
            if (shut.Any()) broken.Add($"{id}: starts with {string.Join(", ", shut.Select(s => s.Name))} 0");
            if (type.Talks.Values.All(t => (t.Requires ?? []).Contains(NpcTalk.NeverSet))) continue;      // a sign: nothing to read
            // For a player with the flags its texts ask for.
            var flags = type.Talks.Values.Where(t => t.Voiced).Take(1).SelectMany(t => t.Requires ?? []).ToArray();
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 1330, GridY: 1544, Life: 58), walkSpeed: 10, serverObjects: placed, questFlags: flags);
            session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
            uint npc = session.ServerObjectId(0);
            session.Handle(Convert.FromHexString("01A5002000C2660400FF08" + npc.ToString("X8") + "000000D2000000C8"), 0);
            session.Handle(Convert.FromHexString("01AC00"), 0);
            var sent = session.Tick(1);
            if (!sent.Any(m => type.Talks.Values.Any(t => t.Voiced && m.AsSpan().SequenceEqual(InstanceNpcsPoe2.Talk(npc, (byte)t.Index))) || m.AsSpan().SequenceEqual(InstanceNpcsPoe2.Talk(npc))))
                broken.Add($"{id}: a click shows nothing");
        }
        output.WriteLine($"{lore.Count} lore objects, {broken.Count} broken");
        Assert.True(broken.Count == 0, string.Join("\n", broken));
    }
}
