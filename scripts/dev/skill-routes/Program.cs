using System.Text.Json;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

// Which path of the session answers each skill gem (SkillDispatchPoe2), from the local extract; nothing is played.
//   dotnet run --project scripts/dev/skill-routes -- [GEMS_JSON] [--level N] [--supports] [--json]
// The output lists ids and names of the local extract: keep it out of the repository.
string path = Poe2Gems.DefaultPath;
int level = 1;
bool json = false, supports = false;
for (int i = 0; i < args.Length; i++)
{
    if (args[i] == "--json") json = true;
    else if (args[i] == "--supports") supports = true;
    else if (args[i] == "--level" && i + 1 < args.Length && int.TryParse(args[i + 1], out level) && level > 0) i++;
    else if (args[i].StartsWith('-')) { Console.Error.WriteLine("skill-routes [GEMS_JSON] [--level N] [--supports] [--json]"); return 2; }
    else path = args[i];
}
var table = Poe2Gems.Load(path);
if (table.Count == 0) { Console.Error.WriteLine($"No gems in {path}: run scripts/re/poe2/gems.py first."); return 1; }
if (supports)
{
    var report = SupportCoveragePoe2.Inventory(table.Gems, level);
    if (report.Pairs == 0)
    {
        Console.Error.WriteLine("No pairs to check. Generate supports.json next to gems.json with scripts/re/poe2/supports.py.");
        return 1;
    }
    if (json)
    {
        Console.WriteLine(JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        return 0;
    }
    Console.WriteLine($"{report.Skills} non-support gems x {report.Supports.Count} supports at requested level {level}");
    Console.WriteLine($"Skipped for incomplete data: {report.SkippedSkills} skills, {report.SkippedSupports.Count} supports");
    Console.WriteLine($"{report.Pairs} pairs, {report.Accepted} accepted, {report.Refused} refused");
    Console.WriteLine($"{report.PairsWithUnmappedStats} accepted pairs with unmapped stats, {report.DistinctUnmappedStats} distinct stats");
    foreach (var support in report.Supports.Where(s => s.PairsWithUnmappedStats > 0))
        Console.WriteLine($"{support.Row} {support.Name} (level {support.Level}, {support.PairsWithUnmappedStats}/{support.Accepted}): "
            + string.Join(", ", support.UnmappedStats));
    return 0;
}
var all = SkillDispatchPoe2.Inventory(table.Gems, level);
if (json)
{
    Console.WriteLine(JsonSerializer.Serialize(all.Select(s => new { s.EffectId, s.Name, Route = s.Route.ToString(), s.Detail, s.NotCastBy, s.MinLevel, s.Gems, s.Fallback, s.Placeholder, s.Unsupported }),
        new JsonSerializerOptions { WriteIndented = true }));
    return 0;
}
Console.WriteLine($"{all.Count} skills of {all.Sum(s => s.Gems)} gems at gem level {level}");
Console.WriteLine("Unsupported skills have their gem's level requirement after them (1 also for what an ascendancy or a unique grants).");
Console.WriteLine($"{"route",-16}{"used",6}{"not used",10}{"placeholder",13}");
foreach (var route in Enum.GetValues<SkillRoutePoe2>())
{
    var of = all.Where(s => s.Route == route).ToList();
    Console.WriteLine($"{route,-16}{of.Count(s => !s.Placeholder && s.NotCastBy is null),6}{of.Count(s => !s.Placeholder && s.NotCastBy is not null),10}{of.Count(s => s.Placeholder),13}"
        + (of.Any(s => s.Fallback) ? $"  ({of.Count(s => s.Fallback)} by a fallback, {of.Count(s => s.Unsupported)} unsupported)" : ""));
}
foreach (var group in all.Where(s => !s.Placeholder).GroupBy(s => (s.Route, Detail: s.Route == SkillRoutePoe2.Behaviour ? null : s.Detail, s.NotCastBy, s.Unsupported)).OrderBy(g => g.Key.Route).ThenBy(g => g.Key.NotCastBy).ThenBy(g => g.Key.Detail))
{
    var (route, detail, notCast, unsupported) = group.Key;
    Console.WriteLine($"\n{route}{(detail is null ? "" : $" {detail}")}{(notCast is null ? "" : $", not used by the player ({notCast})")}{(unsupported ? ", UNSUPPORTED" : "")}: {group.Count()}");
    Console.WriteLine("  " + string.Join(", ", unsupported
        ? group.OrderBy(s => s.MinLevel).Select(s => $"{s.EffectId} ({s.MinLevel})") : group.Select(s => s.EffectId)));
}
return 0;
