using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>Records of data/poe2/bosses-late.json without a move to pick, beside one with moves: only the latter is
/// registered, whatever their order, and the others play what bosses.json gives them.</summary>
public class BossesLateScriptsPoe2TestsUnusable
{
    const string Valid = "Metadata/Monsters/Test/Valid", NoSkills = "Metadata/Monsters/Test/NoSkills",
        Core = "Metadata/Monsters/Test/PlainActions", Triggered = "Metadata/Monsters/Test/TriggeredOnly";

    static string Skill(string effect, string active, string? animation, int cooldownMs = 0) =>
        $$"""{"effect":"{{effect}}","row":1,"skill":"{{active}}","animation":{{(animation is null ? "null" : $"\"{animation}\"")}},"clipMs":2000,"hitMs":900,"cooldownMs":{{cooldownMs}},"uses":0,"sets":[{"id":"{{effect}}","baseEffectiveness":1,"incrementalEffectiveness":0}]}""";

    static string Record(string id, string name, params string[] skills) =>
        $$"""{"id":"{{id}}","row":1,"name":"{{name}}","areas":[{"area":"Test","name":"Test","level":65,"kind":"map"}],"attackDistance":[5,16],"skills":[{{string.Join(",", skills)}}]}""";

    static readonly string ValidRecord = Record(Valid, "Valid", Skill("TestMelee", "melee", "Melee"), Skill("TestSlam", "geometry_attack", "Slam", 8000));
    static readonly string[] Unusable =
    [
        Record(NoSkills, "No skills"),
        $$"""{"id":"{{NoSkills}}List","row":1,"name":"No skill list","areas":[]}""",
        // The shape of the Core of the Blight on build 27491293: actions of its own with neither damage nor a cooldown.
        Record(Core, "Plain actions", Skill("TestSummonReinforcements", "empty_action_spell", "SpellNova"), Skill("TestSummonBoss", "empty_action_spell", "SpellAoe")),
        Record(Triggered, "Triggered only", Skill("TestTriggeredHit", "geometry_attack", null)),
    ];

    static BossRegistryPoe2 Registered(out int added, params string[] records)
    {
        var registry = new BossRegistryPoe2();
        added = InstanceSessionPoe2.RegisterLate(registry, Poe2BossesLate.Parse($"[{string.Join(",", records)}]"));
        return registry;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(4)]
    public void An_unusable_record_does_not_cost_the_valid_one_its_script(int before)
    {
        var registry = Registered(out int added, [.. Unusable.Take(before), ValidRecord, .. Unusable.Skip(before)]);
        Assert.Equal(1, added);
        Assert.Equal([Valid], registry.Keys);
        var phase = Assert.Single(registry.Find(Valid)!.Phases);
        Assert.Equal(["TestMelee", "TestSlam"], phase.Moves.Select(m => m.Effect));
    }

    [Fact]
    public void Unusable_records_alone_register_nothing()
    {
        var registry = Registered(out int added, Unusable);
        Assert.Equal((0, 0), (added, registry.Count));
    }

    [Fact]
    public void An_unusable_record_leaves_the_boss_to_the_moves_of_bosses_json()
    {
        var registry = Registered(out _, [.. Unusable, ValidRecord]);
        var table = Poe2Bosses.Parse($$"""
            {"bosses":[{"id":"{{Triggered}}","row":1,"name":"Triggered only","areas":[{"area":"Test","level":65}],"lifeMultiplier":100,"damageMultiplier":100,
              "skills":[{"effect":1,"id":"TestTriggeredHit","active":"geometry_attack","castMs":1000,"levels":[[1,1,1]]}]}]}
            """);
        var script = registry.Find(Triggered) ?? BossScriptPoe2.FromData(table.Find(Triggered)!);
        Assert.Equal("TestTriggeredHit", Assert.Single(Assert.Single(script.Phases).Moves).Effect);
    }
}
