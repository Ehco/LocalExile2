using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The inventory of skill dispatch routes (<see cref="SkillDispatchPoe2"/>) on a made-up catalog, and each route
/// against what a session does with the same gem.</summary>
public class SkillEnginePoe2TestsRoutes
{
    const uint GemId = InstanceGemsPoe2.FirstGemSkillId;
    const int Life = 100_000;
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);

    // 100 damage a swing, 13 cells of reach.
    static readonly Poe2Items.ItemType Club = new("Metadata/Items/Weapons/TestClub", 1, "Test", 1, 2, 3, 1, 1, [],
        Weapon: new(100, 100, 800, 13, 500), Wieldable: 5);

    static Poe2Gems.Gem Gem(int row, string id, string[] types, bool minion = false, bool damage = false, int multiplier = 0,
        string kind = Poe2Gems.SkillKind, string? name = null, string? active = null, int minLevel = 1, bool rows = true) =>
        new($"Metadata/Items/Gems/{id}", row, name ?? id, (uint)row, row, row, 1, kind, minLevel, 100, 0, 0,
            new Poe2Gems.Effect(row, id, (uint)row, active, id, Minion: minion, CastMs: 500, Types: types,
                Sets: [new Poe2Gems.StatSet(id, [], new Dictionary<string, int> { ["active_skill_base_area_of_effect_radius"] = 20 })]),
            [new Poe2Gems.Level(1, 1, rows ? [2] : [], new Poe2Gems.Combat(0, 0, [new(multiplier, 0)],
                Sets: [new Poe2Gems.LevelSet(0, new Dictionary<string, int>(),
                    damage ? new Dictionary<string, (int, int)> { ["cold"] = (7, 7) } : [], new Dictionary<string, int>(), multiplier)]))],
            SkillTypes: types);

    // One gem per route, and the entries that must not count as failures.
    static readonly Poe2Gems.Gem
        Cry = Gem(701, "SeismicCryPlayer", ["Warcry", "Area"]),
        Nova = Gem(702, "IceNovaPlayer", ["Spell", "Area", "Nova", "Damage"], damage: true),
        ByActiveSkill = Gem(703, "RenamedNovaPlayer", ["Spell", "Area", "Nova"], damage: true, active: "IceNovaPlayer"),
        OtherSpell = Gem(704, "MadeUpSpellPlayer", ["Spell", "Area", "Nova", "Damage"], damage: true),
        OtherChannel = Gem(705, "MadeUpChannelPlayer", ["Spell", "Area", "Channel", "Damage"], damage: true),
        Spiders = Gem(706, "UnearthPlayer", ["Spell", "Minion"], minion: true),
        Totem = Gem(707, "MadeUpTotemPlayer", ["SummonsTotem", "Duration"], minion: true, minLevel: 7),
        Strike = Gem(708, "MadeUpStrikePlayer", ["Attack", "Melee", "MeleeSingleTarget"], multiplier: 20_000),
        Buff = Gem(709, "MadeUpBuffPlayer", ["Buff", "Spell", "Duration"], minLevel: 9),
        Triggered = Gem(710, "MadeUpTriggeredPlayer", ["Spell", "Triggered"]),
        Persistent = Gem(711, "MadeUpAuraPlayer", ["Buff", "Persistent", "HasReservation"], kind: Poe2Gems.SpiritKind),
        Placeholder = Gem(712, "MadeUpFuturePlayer", ["Buff"], name: "[DNT] Future"),
        NoRows = Gem(713, "MadeUpEmptyPlayer", ["Spell"], rows: false),
        TriggeredNova = Gem(714, "MadeUpTriggeredNovaPlayer", ["Spell", "Nova", "Area", "InbuiltTrigger", "Damage"], damage: true);

    static readonly Poe2Gems.Gem[] Catalog =
        [Cry, Nova, ByActiveSkill, OtherSpell, OtherChannel, Spiders, Totem, Strike, Buff, Triggered, Persistent, Placeholder, NoRows, TriggeredNova];

    static SkillDispatchPoe2 Find(string id) => SkillDispatchPoe2.Inventory(Catalog).Single(s => s.EffectId == id);

    [Theory]
    [InlineData("SeismicCryPlayer", SkillRoutePoe2.Kind, "Warcry")]
    [InlineData("IceNovaPlayer", SkillRoutePoe2.Behaviour, "IceNovaPlayer")]
    [InlineData("RenamedNovaPlayer", SkillRoutePoe2.Behaviour, "IceNovaPlayer")]
    [InlineData("MadeUpSpellPlayer", SkillRoutePoe2.GeneralSpell, "Nova")]
    [InlineData("MadeUpChannelPlayer", SkillRoutePoe2.GeneralChannel, "Channel")]
    [InlineData("UnearthPlayer", SkillRoutePoe2.Behaviour, "UnearthPlayer")]
    [InlineData("MadeUpTotemPlayer", SkillRoutePoe2.Minion, null)]
    [InlineData("MadeUpStrikePlayer", SkillRoutePoe2.Attack, "Strike")]
    [InlineData("MadeUpBuffPlayer", SkillRoutePoe2.WeaponSwing, null)]
    [InlineData("MadeUpEmptyPlayer", SkillRoutePoe2.NoSkill, null)]
    [InlineData("MadeUpTriggeredNovaPlayer", SkillRoutePoe2.WeaponSwing, null)]
    public void Each_skill_has_the_route_its_data_gives(string id, SkillRoutePoe2 route, string? detail) =>
        Assert.Equal((route, detail), (Find(id).Route, Find(id).Detail));

    [Fact]
    public void Only_a_used_released_skill_on_another_skills_path_is_unsupported()
    {
        var all = SkillDispatchPoe2.Inventory(Catalog);

        Assert.Equal(["MadeUpBuffPlayer", "MadeUpTotemPlayer"], all.Where(s => s.Unsupported).Select(s => s.EffectId));
        Assert.Equal(("Triggered", "InbuiltTrigger", "Persistent"),
            (Find("MadeUpTriggeredPlayer").NotCastBy, Find("MadeUpTriggeredNovaPlayer").NotCastBy, Find("MadeUpAuraPlayer").NotCastBy));
        Assert.True(Find("MadeUpFuturePlayer") is { Placeholder: true, Route: SkillRoutePoe2.WeaponSwing, NotCastBy: null });
        Assert.Equal((7, 9), (Find("MadeUpTotemPlayer").MinLevel, Find("MadeUpBuffPlayer").MinLevel));
    }

    [Fact]
    public void Fallbacks_are_told_from_the_paths_made_for_a_skill()
    {
        Assert.Equal(["MadeUpAuraPlayer", "MadeUpBuffPlayer", "MadeUpChannelPlayer", "MadeUpFuturePlayer", "MadeUpSpellPlayer",
                "MadeUpTotemPlayer", "MadeUpTriggeredNovaPlayer", "MadeUpTriggeredPlayer"],
            SkillDispatchPoe2.Inventory(Catalog).Where(s => s.Fallback).Select(s => s.EffectId));
    }

    [Fact]
    public void Every_skill_is_listed_once_and_supports_are_not()
    {
        var twice = Buff with { Row = 720, MinLevel = 3 };
        var support = Gem(721, "MadeUpSupport", ["Attack"], kind: Poe2Gems.SupportKind);

        var all = SkillDispatchPoe2.Inventory([.. Catalog, twice, support]);

        Assert.Equal(Catalog.Select(g => g.Effect.Id).Order(StringComparer.Ordinal), all.Select(s => s.EffectId));
        Assert.Equal((2, 3), all.Where(s => s.EffectId == "MadeUpBuffPlayer").Select(s => (s.Gems, s.MinLevel)).Single());
        Assert.Equal(Catalog.Length + 1, all.Sum(s => s.Gems));
    }

    // ---- The same gems in a session ----------------------------------------------------------------------------------

    static Poe2Monster Zombie(int x, int life = Life) => new("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
        new MonsterObjectPoe2(x, 200, (uint)life, MonsterObjectPoe2.BaseComponents));

    // The gem used once at the ground two cells away, with a monster there and a corpse behind it: the life the monster loses
    // and the most minions out. It ends before a use still held could land again.
    static (int Lost, int Minions, bool Answered) Use(Poe2Gems.Gem gem)
    {
        int[] gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        var table = new Poe2Gems([gem], []);
        var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(Warrior, Club), Poe2StartingSkills.WeaponSetOneSource);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 5800, Mana: 4800, ClassRow: 6,
                Skills: [.. Poe2StartingSkills.For(Warrior), .. InstanceGemsPoe2.Skills(table, gems, hand)]),
            monsters: [Zombie(202), Zombie(204, 0)], random: new Random(1), gems: gems, gemTable: table, minion: Zombie(0, 50))
        { AilmentRandom = new Random(1) };
        session.Handle(AreaGenerated, 0);
        bool answered = session.Handle(Convert.FromHexString("01A500" + GemId.ToString("X8") + "0400FF00" + 2.ToString("X8") + 0.ToString("X8")), 0).Count > 0;
        int minions = 0;
        for (double t = 0; t <= 0.7; t += 0.033) { session.Tick(t); minions = Math.Max(minions, session.MinionIds.Count); }
        return (Life - session.MonsterLife(0), minions, answered);
    }

    [Fact]
    public void A_session_takes_the_same_routes()
    {
        Assert.Equal((0, 0, true), Use(Cry));                        // no hit
        Assert.Equal((7, 0, true), Use(Nova));                       // the spell's own damage, not the club's
        Assert.Equal((7, 0, true), Use(ByActiveSkill));
        Assert.Equal((7, 0, true), Use(OtherSpell));
        Assert.True(Use(OtherChannel) is { Lost: > 0 and < 100, Minions: 0 });
        Assert.True(Use(Spiders) is { Lost: 0, Minions: > 0 });
        Assert.Equal((300, 0, true), Use(Strike));                   // the club's 100 with the skill's multiplier
        Assert.Equal((0, 0, false), Use(NoRows));                    // nothing to use
    }

    [Fact]
    public void An_unsupported_skill_swings_the_weapon_or_raises_unearths_minion()
    {
        Assert.Equal((100, 0, true), Use(Buff));
        Assert.True(Use(Totem) is { Lost: 0, Minions: > 0 });
    }
}
