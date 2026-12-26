using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public class MinionMasteryPoe2Tests
{
    [Fact]
    public void Mastery_selects_the_same_row_for_the_actor_and_minion_without_changing_the_item()
    {
        var skill = new Poe2Gems.Gem("minion", 500, "Skeleton", 10, 20, 30, 1, Poe2Gems.SkillKind, 1, 0, 0, 100,
            new(10, "Skeleton", 10, null, null),
            [new(1, 400, [500], new(0, 0, [], MinionLevel: 3)), new(2, 401, [501], new(0, 0, [], MinionLevel: 6))])
            { SkillData = new(500, "Skeleton", ["Minion"], [], false) };
        var mastery = new Poe2Gems.Gem("mastery", 4322, "Mastery", 11, 21, 31, 1, Poe2Gems.SupportKind, 1, 0, 0, 100,
            new(11, "Mastery", 11, null, null), [new(1, 402, [502])])
            { SupportData = new(4322, "Mastery", "Mastery", 5, 0, ["Minion"], [], ["SingleLevelSkill"], false, false,
                [new(1, 100, new Dictionary<string, int> { ["supported_minion_skill_gem_level_+"] = 1 })]) };
        Assert.Equal(6, InstanceGemsPoe2.SupportedCombat(skill, 1, [(mastery, 1)])!.MinionLevel);
        Assert.Equal(401u, InstanceGemsPoe2.Skill(skill, 1, 0, null, [(mastery, 1)])!.EffectsPerLevelRow);
        Assert.Equal(400u, InstanceGemsPoe2.Skill(skill, 1, 1)!.EffectsPerLevelRow);
        Assert.Equal(3, skill.At(1)!.Combat!.MinionLevel);
        var refused = skill with { SkillData = new(500, "Skeleton", ["Minion", "SingleLevelSkill"], [], false) };
        Assert.Equal(3, InstanceGemsPoe2.SupportedCombat(refused, 1, [(mastery, 1)])!.MinionLevel);
    }
}
