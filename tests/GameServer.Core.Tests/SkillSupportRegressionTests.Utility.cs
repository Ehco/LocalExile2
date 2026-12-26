using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

public partial class SkillSupportRegressionTests
{
    static InstanceSessionPoe2 Multi(Poe2Gems.Gem[] gems, Poe2Gems.Gem[]? supports = null, Poe2Monster[]? monsters = null,
        int mana = 1000)
    {
        var table = new Poe2Gems([.. gems, .. supports ?? []], []) { Triggers = SyntheticTriggers() };
        var saved = gems.Select((g, k) => Poe2Gems.Encode(g.Row, 1, k)).ToList();
        if (supports is not null) saved.AddRange(supports.Select((g, k) => Poe2Gems.EncodeSupport(g.Row, 1, 0, k)));
        var witch = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
        var player = new PlayerObjectPoe2(200, 200, Life: 1000, Mana: (uint)mana, ClassRow: 1,
            Skills: [.. witch, .. InstanceGemsPoe2.Skills(table, saved, InstanceGemsPoe2.HandOf(witch))]);
        var s = new InstanceSessionPoe2(player, random: new Random(1), gems: saved, gemTable: table, monsters: monsters ?? []);
        s.Handle(Ready, 0);
        s.OverrideSkill("test_skill", new SkillBehaviourPoe2((_, _) => []) { Held = false });
        return s;
    }

    static Poe2Gems.Gem Utility(int row, string effect, string key, string[] types, int ms, int mana,
        int cooldown, Dictionary<string, int>? stats = null, Dictionary<string, int>? level = null) =>
        new("Metadata/Items/Gems/" + effect, row, effect, (uint)row, row, row, 3, Poe2Gems.SkillKind, 1, 0, 0, 100,
            new(row, effect, (uint)row, key, effect, CastMs: ms, Types: types, Sets: [new(effect, [], stats ?? [])]),
            [new(1, (uint)(22000 + row), [(uint)(10000 + row)], new(0, 0, [], mana, CooldownMs: cooldown, Uses: 1,
                Sets: [new(0, level ?? [], new Dictionary<string,(int,int)>(), new Dictionary<string,int>())]))], SkillTypes: types);

    [Fact]
    public void A_unique_corpse_must_not_grant_profanity()
    {
        var target = Target(201, 0);
        var s = Multi([Nova("chaos")], [Support(4701, Profanity(true))],
            [Target(), target with { Object = target.Object with { Rarity = MonsterRarity.Unique } }, Target(202, 0)]);
        Cast(s);
        Assert.Equal(105, 10000 - s.MonsterLife(0));
    }

    [Fact]
    public void A_body_already_queued_for_detonation_is_not_consumed_by_a_support()
    {
        var dd = Utility(495, "DetonateDeadPlayer", "detonate_dead", ["Spell"], 500, 5, 0);
        var s = Multi([Nova("chaos"), dd], [Support(4700, Profanity(false))], [Target(), Target(206, 0)]);
        Assert.NotEmpty(s.Handle(Use(Id + 1), 0));
        Assert.Equal(995, s.PlayerMana);
        var removal = InstanceProtocolPoe2.RemoveObject(0x1002);
        var nova = s.Handle(Use(), 0.05);
        Assert.NotEmpty(nova);
        Assert.DoesNotContain(nova, msg => msg.SequenceEqual(removal));
        var messages = s.Tick(0.6);
        Assert.Contains(messages, msg => msg.SequenceEqual(removal));
    }
}
