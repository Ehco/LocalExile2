using System.Text.RegularExpressions;
using GameServer.Core.Protocol.Instance;

namespace GameServer.Core.Tests;

/// <summary>
/// A safety net for the C→S side (PORTING-POE2.md, wave 108): every id the session can frame must be in the catalogue of
/// Agents/docs/poe2-client-messages.md with a status other than "Not handled", so a message is never framed (and then
/// silently answered with nothing) without its builder having been read and its handling written down. The ids the
/// split cannot frame stop it and are logged by the Gateway as "not framed"; this test covers the other side.
/// </summary>
public class ClientMessageCatalogPoe2Tests
{
    static string RepoRoot()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "GameServer.slnx"))) return d.FullName;
        throw new DirectoryNotFoundException("GameServer.slnx not found above " + AppContext.BaseDirectory);
    }

    // The catalogue's rows: | `code` | `wire` | name | layout | builder | live | status |.
    static Dictionary<ushort, string> CatalogueStatus()
    {
        string doc = File.ReadAllText(Path.Combine(RepoRoot(), "Agents", "docs", "poe2-client-messages.md"));
        int start = doc.IndexOf("## The catalogue", StringComparison.Ordinal);
        Assert.True(start >= 0, "poe2-client-messages.md has no \"## The catalogue\" section");
        int end = doc.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        var status = new Dictionary<ushort, string>();
        foreach (var line in doc[start..(end < 0 ? doc.Length : end)].Split('\n'))
        {
            var m = Regex.Match(line, @"^\| `0x([0-9a-f]+)` \| `0x[0-9a-f]+` \|");
            if (!m.Success) continue;
            var cells = line.Split('|');
            status[Convert.ToUInt16(m.Groups[1].Value, 16)] = cells[^2].Trim();
        }
        return status;
    }

    [Fact]
    public void Every_framed_id_is_catalogued_with_its_handling()
    {
        var status = CatalogueStatus();
        var missing = new List<string>();
        for (int id = 0; id <= ushort.MaxValue; id++)
        {
            if (!InstanceSessionPoe2.CanFrame((ushort)id)) continue;
            if (!status.TryGetValue((ushort)id, out var s))
                missing.Add($"0x{id:x}: framed, not in the catalogue");
            else if (s.StartsWith("Not handled", StringComparison.Ordinal))
                missing.Add($"0x{id:x}: framed, catalogued as \"{s}\"");
        }
        Assert.True(missing.Count == 0, "Framed client messages without a written handling (Agents/docs/poe2-client-messages.md):\n"
            + string.Join("\n", missing));
    }

    [Fact]
    public void Every_entry_of_the_framing_class_has_its_handling_in_the_catalogue()
    {
        var status = CatalogueStatus();
        foreach (var entry in Poe2ClientMessages.Framed)
        {
            Assert.True(status.TryGetValue(entry.Id, out var s), $"0x{entry.Id:x} {entry.Name} is not in the catalogue");
            Assert.False(s!.StartsWith("Not handled", StringComparison.Ordinal), $"0x{entry.Id:x} {entry.Name}: \"{s}\"");
        }
    }
}
