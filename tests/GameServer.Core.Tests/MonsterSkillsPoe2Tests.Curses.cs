using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

// BOSS-06: a monster's timed curse on the player (InstanceSessionPoe2.MonsterCurses.cs), with the Gemling Mage's
// Elemental Weakness: 1.0 s cast (its contact at 0.6), 1.5 s delay, 26 units, 8 s, -30 % to the elemental resistances.
public partial class MonsterSkillsPoe2Tests
{
    const string MageId = "Metadata/Monsters/TheLieutenantMage/TheLieutenantMage_";
    const uint CurseSkill = 0x102;
    const double Contact = 0.6, Lands = Contact + 1.5, Lasts = 8, Step = 0.05;

    // scripts/re/poe2/monster_skills.py's rows (build 27491293), each monster with its curse alone.
    const string CurseJson = """
    {"monsters": [
     {"id":"Metadata/Monsters/TheLieutenantMage/TheLieutenantMage_","name":"Gemling Mage","skills":[
      {"effect":1981,"id":"VoidMageElementalWeakness","active":"elemental_weakness","castMs":1000,"levels":[[1,34666,42791]],"types":["Spell","Area","Duration","Totemable","Multicastable","Fire","Cold","Lightning","Triggerable","Cascadable","AppliesCurse","AreaSpell","UsableWhileMoving","Unleashable"],"animation":"SpellNovaEpic","cooldownMs":8000,"stats":{"curse_delay_duration_ms":1500,"base_skill_effect_duration":8000,"active_skill_base_area_of_effect_radius":26,"base_skill_buff_all_elements_resistance_%_to_apply":-30,"spell_maximum_action_distance_+%":-30},"flags":["base_deal_no_damage"],"artVariation":4,"role":"move"}]},
     {"id":"Metadata/Monsters/PitifulFabrications/Canopy/PitifulFabrication02","name":"Ribrattle","skills":[
      {"effect":8955,"id":"AzmeriFabricationDespair","active":"despair","castMs":1000,"levels":[[1,42000,50250]],"types":["Spell","Area","Duration","Totemable","Multicastable","Triggerable","Chaos","Cascadable","AppliesCurse","AreaSpell","UsableWhileMoving","Unleashable"],"stats":{"base_chaos_damage_resistance_%":-30,"active_skill_area_of_effect_radius_+%_final":100},"flags":["base_deal_no_damage","curse_apply_as_aura","infinite_skill_effect_duration"],"artVariation":2,"role":"move"}]},
     {"id":"Metadata/Monsters/SerpentClanMonster/SerpentClanCaster","name":"Serpent Shaman","tags":["caster"],"skills":[
      {"effect":8530,"id":"SerpentClanCurse","active":"vulnerability","castMs":1500,"levels":[[1,40979,48792]],"types":["Spell","Area","Duration","Totemable","Multicastable","Physical","Triggerable","Cascadable","AppliesCurse","AreaSpell","UsableWhileMoving","Unleashable"],"animation":"SpellBuff","cooldownMs":6000,"stats":{"base_skill_effect_duration":4000,"physical_damage_taken_+%":30,"receive_bleeding_chance_%_when_hit_by_attack":20,"hex_remove_at_effect_variance":600,"active_skill_area_of_effect_radius_+%_final":9},"artVariation":4,"role":"move"}]}
    ]}
    """;

    static readonly Poe2MonsterSkills Cursers = Poe2MonsterSkills.Parse(CurseJson);

    // BuffDefinitions row 87 as buffs.py writes it.
    static readonly Poe2Buffs CurseBuffs = new([new("curse_elemental_weakness", 87, false, 71, 1, true, ["elemental_resistance_%_from_curse"], "CurseDebuff", 0)]);

    // A curser with its kit and no attack of its own, so that only its curse does anything.
    static Poe2Monster Curser(string id, int x)
    {
        var m = Monster(id, x);
        return m with { Attack = null, Ranged = null, Kit = Poe2MonsterSkills.Build(Cursers.Find(id), m) };
    }

    static InstanceSessionPoe2 Cursed(bool kits, params Poe2Monster[] monsters)
    {
        var session = InWorld(kits, monsters);
        (session.Buffs, session.CombatRules) = (CurseBuffs, true);
        return session;
    }

    // Ticks until the i-th monster starts its curse; when.
    static double CastAt(InstanceSessionPoe2 session, double from = 0, uint monster = First, uint skill = CurseSkill)
    {
        for (double t = from; t < from + 20; t += Step)
            if (session.Tick(t).Any(m => IsAction(m, monster, skill))) return t;
        throw new Xunit.Sdk.XunitException("the curse was not cast");
    }

    static (int Fire, int Cold, int Lightning, int Chaos) Resistances(InstanceSessionPoe2 session, double now) =>
        (session.PlayerResistance(Poe2DamageType.Fire, now), session.PlayerResistance(Poe2DamageType.Cold, now),
         session.PlayerResistance(Poe2DamageType.Lightning, now), session.PlayerResistance(Poe2DamageType.Chaos, now));

    static readonly (int, int, int, int) Baseline = (0, 0, 0, 0), Weakened = (-30, -30, -30, 0);

    static void Kill(InstanceSessionPoe2 session, double now, int monster = 0) => session.DamageMonsterQuietly(monster, 1000, now).ToList();

    [Fact]
    public void The_gemling_mages_curse_is_a_move_with_the_data_of_its_skill()
    {
        var move = Assert.Single(Curser(MageId, 215).Kit!.Moves);

        Assert.Equal((MonsterMoveKind.Curse, CurseSkill, 8.0, 1.0, Contact), (move.Kind, move.SkillId, move.CooldownSeconds, move.ActionSeconds, move.DelaySeconds));
        Assert.Equal(21, move.MaxCells);                                    // 30 cells less 30 %
        Assert.Equal(new MonsterCurse("curse_elemental_weakness", 1.5, InstanceSessionPoe2.AreaCells(26), 8, -30), move.Curse);
    }

    [Fact]
    public void A_curse_whose_data_leaves_its_time_or_radius_open_is_only_played()
    {
        const string ribrattle = "Metadata/Monsters/PitifulFabrications/Canopy/PitifulFabrication02", shaman = "Metadata/Monsters/SerpentClanMonster/SerpentClanCaster";
        foreach (var id in new[] { ribrattle, shaman })
        {
            var move = Assert.Single(Curser(id, 215).Kit!.Moves);
            Assert.Equal((MonsterMoveKind.Curse, 30.0, null), (move.Kind, move.MaxCells, move.Curse));
        }
        // Elemental Weakness itself without its duration or its radius.
        var mage = Cursers.Find(MageId)!.Skills[0];
        foreach (var stat in new[] { "base_skill_effect_duration", "active_skill_base_area_of_effect_radius", "base_skill_buff_all_elements_resistance_%_to_apply" })
            Assert.Null(Poe2MonsterSkills.CurseOf(mage with { Stats = mage.Stats!.Where(s => s.Key != stat).ToDictionary() }));

        var session = Cursed(true, Curser(ribrattle, 215));
        double cast = CastAt(session);
        var sent = Run(session, cast + 5, from: cast + Step);
        Assert.Equal(Baseline, Resistances(session, cast + 5));
        Assert.DoesNotContain(sent, s => s.Message.AsSpan(0, 2).SequenceEqual(InstanceBuffsPoe2.AddBuff(1, 1, 1).AsSpan(0, 2)));
    }

    [Fact]
    public void The_curse_lowers_the_elemental_resistances_from_its_landing_to_its_end()
    {
        var session = Cursed(true, Curser(MageId, 215));
        double cast = CastAt(session);

        Run(session, cast + Lands - Step, from: cast + Step);
        Assert.Equal(Baseline, Resistances(session, cast + Lands - Step));
        var landing = Run(session, cast + Lands + Step, from: cast + Lands);
        Assert.Equal(Weakened, Resistances(session, cast + Lands + Step));
        // The client gets the buff with its time and the resistance it takes, from the mage.
        var (on, instance) = Assert.Single(session.BuffInstancesShown);
        Assert.Equal(InstanceSessionPoe2.DefaultPlayerId, on);
        Assert.Contains(landing, s => s.Message.SequenceEqual(InstanceBuffsPoe2.AddBuff(on, instance, 87, First, seconds: 8, values: [-30], extra: 0)));

        Kill(session, cast + 3);                                             // no second cast
        Run(session, cast + Lands + Lasts - Step, from: cast + 3);
        Assert.Equal(Weakened, Resistances(session, cast + Lands + Lasts - Step));
        var end = Run(session, cast + Lands + Lasts + Step, from: cast + Lands + Lasts);
        Assert.Equal(Baseline, Resistances(session, cast + Lands + Lasts + Step));
        Assert.Null(session.PlayerCurse(cast + Lands + Lasts + Step));
        Assert.Contains(end, s => s.Message.SequenceEqual(InstanceBuffsPoe2.RemoveBuff(on, instance)));
        Assert.Empty(session.BuffInstancesShown);
    }

    [Fact]
    public void A_repeat_starts_the_time_again_and_does_not_add_up()
    {
        // Two mages, their first casts apart by their cooldowns' start.
        var session = Cursed(true, Curser(MageId, 215), Curser(MageId, 185));
        var casts = new double[2];
        double t = 0;
        for (; casts.Contains(0) && t < 10; t += Step)
            foreach (var m in session.Tick(t))
                for (int i = 0; i < 2; i++)
                    if (IsAction(m, First + (uint)i, CurseSkill)) { casts[i] = t; if (casts[1 - i] == 0) Assert.Equal(Baseline, Resistances(session, t)); }
        double first = casts.Min(), second = casts.Max();
        Assert.InRange(second - first, 0.2, Lasts - 0.2);
        Run(session, second + Lands + Step, from: t);
        Kill(session, second + Lands + Step, 0);
        Kill(session, second + Lands + Step, 1);

        Assert.Equal(Weakened, Resistances(session, second + Lands + Step));
        Assert.Single(session.BuffInstancesShown);
        Run(session, second + Lands + Lasts - Step, from: second + Lands + Step);
        Assert.Equal(Weakened, Resistances(session, second + Lands + Lasts - Step));     // the first would have ended
        Run(session, second + Lands + Lasts + Step, from: second + Lands + Lasts);
        Assert.Equal(Baseline, Resistances(session, second + Lands + Lasts + Step));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public void A_player_out_of_the_radius_when_it_lands_is_missed(int cellsPast, bool cursed)
    {
        // The last cell inside (26 units, 23.9 cells, and the areas' slack) and the first outside, while the curse is on its way.
        int cellsAway = (int)(InstanceSessionPoe2.AreaCells(26) + InstanceSessionPoe2.AreaSlack) + cellsPast;
        var session = Cursed(true, Curser(MageId, 215));
        double cast = CastAt(session);
        Run(session, cast + 1, from: cast + Step);
        session.Walk.Place(200, 200 + cellsAway, cast + 1);

        var sent = Run(session, cast + Lands + 1, from: cast + 1 + Step);

        Assert.Equal(cursed ? Weakened : Baseline, Resistances(session, cast + Lands + 1));
        Assert.Equal(cursed ? 1 : 0, session.BuffInstancesShown.Count);
    }

    [Theory]
    [InlineData("killed", 0.3, false)]
    [InlineData("stunned", 0.1, false)]
    [InlineData("frozen", 0.1, false)]
    [InlineData("killed", 1.0, true)]          // cast already: it lands without its caster (ours)
    [InlineData("stunned", 1.0, true)]
    [InlineData("frozen", 1.0, true)]
    public void A_cast_cut_off_before_its_contact_curses_nobody(string how, double after, bool cursed)
    {
        var session = Cursed(true, Curser(MageId, 215));
        session.StunRandom = new AlwaysZero();
        double cast = CastAt(session), cut = cast + after;
        for (double t = cast + Step; t < cut; t += Step) session.Tick(t);

        if (how == "killed") Kill(session, cut);
        else if (how == "stunned") session.DamageMonsterQuietly(0, 60, cut).ToList();
        // 0.3 s: thawed again before the contact would have come.
        else typeof(InstanceSessionPoe2).GetMethod("SpellFreeze", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(session, [0, cut + 0.3]);
        Assert.Equal((how == "stunned", how == "frozen"), (session.MonsterStunned(0, cut), session.IsMonsterFrozen(0, cut)));
        Run(session, cast + Lands + 0.5, from: cut + Step);

        Assert.Equal(cursed ? Weakened : Baseline, Resistances(session, cast + Lands + 0.5));
    }

    sealed class AlwaysZero : Random { public override double NextDouble() => 0; }

    [Fact]
    public void A_mage_out_of_its_curses_reach_does_not_cast_it()
    {
        // 22 cells off, one past its reach; made immobile, so that it does not come nearer.
        var mage = Curser(MageId, 222);
        var session = Cursed(true, mage with { Kit = mage.Kit! with { Immobile = true } });

        Assert.DoesNotContain(Run(session, 12), s => IsAction(s.Message, First, CurseSkill));
        Assert.Equal(Baseline, Resistances(session, 12));
    }

    [Fact]
    public void Without_the_monster_skills_option_nothing_is_cast_and_the_resistances_stay()
    {
        var session = Cursed(false, Curser(MageId, 215));

        for (double t = 0; t <= 15; t += Step)
        {
            Assert.DoesNotContain(session.Tick(t), m => IsAction(m, First, CurseSkill));
            Assert.Equal(Baseline, Resistances(session, t));
        }
        Assert.Empty(session.BuffInstancesShown);
    }

    [Fact]
    public void A_resurrection_and_another_area_end_the_curse()
    {
        var session = Cursed(true, Curser(MageId, 215));
        double cast = CastAt(session);
        Run(session, cast + 3, from: cast + Step);
        Assert.Equal(Weakened, Resistances(session, cast + 3));
        var (on, instance) = Assert.Single(session.BuffInstancesShown);

        typeof(InstanceSessionPoe2).GetField("_playerLife", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(session, 0);
        var revived = session.Handle(Convert.FromHexString("006C0000"), cast + 3.1);

        Assert.Equal(Baseline, Resistances(session, cast + 3.1));
        Assert.Contains(revived, m => m.SequenceEqual(InstanceBuffsPoe2.RemoveBuff(on, instance)));
        Assert.Equal(Baseline, Resistances(Cursed(true, Curser(MageId, 215)), 0));       // each area is a session of its own
    }

    [Fact]
    public void A_dead_player_is_not_cursed()
    {
        var session = Cursed(true, Curser(MageId, 215));
        double cast = CastAt(session);
        typeof(InstanceSessionPoe2).GetField("_playerLife", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.SetValue(session, 0);

        Run(session, cast + 4, from: cast + Step);

        Assert.Null(session.PlayerCurse(cast + 4));
        Assert.Empty(session.BuffInstancesShown);
    }

    [Fact]
    public void A_pause_stops_the_curses_time()
    {
        var session = Cursed(true, Curser(MageId, 215));
        double cast = CastAt(session), paused = cast + 4;
        Run(session, paused, from: cast + Step);
        Kill(session, paused);

        session.Handle(Convert.FromHexString("01FF0001"), paused);
        session.Handle(Convert.FromHexString("01FF0000"), paused + 20);

        double end = cast + Lands + Lasts + 20;
        Run(session, end - 0.1, from: paused + 20);
        Assert.Equal(Weakened, Resistances(session, session.GameTime(end - 0.1)));
        Run(session, end + 0.1, from: end - Step);
        Assert.Equal(Baseline, Resistances(session, session.GameTime(end + 0.1)));
    }

    [Theory]
    [InlineData(Poe2DamageType.Fire, true, 130)]
    [InlineData(Poe2DamageType.Fire, false, 130)]           // without the rules: the typed hits of the player's ailments
    [InlineData(Poe2DamageType.Chaos, true, 100)]
    [InlineData(Poe2DamageType.Chaos, false, 100)]
    [InlineData(Poe2DamageType.Physical, true, 100)]
    public void Another_monsters_elemental_hits_take_more_while_it_lasts(Poe2DamageType type, bool rules, int cursedHit)
    {
        // A zombie beside the player with hits of 100 of one type every second, its accuracy unknown (never evaded).
        const string zombieId = "Metadata/Monsters/Zombies/CourtGuardZombieUnarmed";
        var variety = new Poe2Monsters.Variety(zombieId, 1736, MonsterObjectPoe2.BaseComponents, AttackSpeed: 1000, MaximumAttackDistance: 7,
            MovementSpeed: 10, MaxAgroRange: 60, AttackEffect: 1195, AttackLevels: [[1, 21391, 26777]]);
        var zombie = new Poe2Monster(zombieId, 1736, 10, new MonsterObjectPoe2(205, 200, 100, MonsterObjectPoe2.BaseComponents), variety, null,
            new Poe2Monsters.Attack(100, 100, 1000, 7, 21391, 26777));
        var session = Cursed(true, Curser(MageId, 215), zombie);
        (session.CombatRules, session.PlayerAilments, session.StunMessages) = (rules, !rules, false);
        session.HitTypes = new Poe2HitTypes([], new Dictionary<string, Poe2HitTypes.VarietyHits>
        {
            [zombieId] = new(new Poe2HitTypes.Hit("hit", new Dictionary<Poe2DamageType, int> { [type] = 100 }, new Dictionary<string, int> { ["never_ignite"] = 1 }), null),
        });

        double cast = 0;
        var hits = new List<(double At, int Damage)>();
        for (double t = 0; t < 30 && (cast == 0 || t < cast + Lands + Lasts + 3); t += Step)
        {
            int before = session.PlayerLife;
            bool now = session.Tick(t).Any(m => IsAction(m, First, CurseSkill));
            if (now && cast == 0) cast = t;
            if (cast > 0 && t > cast + 3 && session.MonsterLife(0) > 0) Kill(session, t);
            if (session.PlayerLife < before) hits.Add((t, before - session.PlayerLife));
        }

        var during = hits.Where(h => h.At > cast + Lands + Step && h.At < cast + Lands + Lasts - Step).ToList();
        var outside = hits.Except(during).Where(h => h.At < cast + Lands - Step || h.At > cast + Lands + Lasts + Step).ToList();
        Assert.True(during.Count >= 5 && outside.Any(h => h.At < cast + Lands) && outside.Any(h => h.At > cast + Lands + Lasts), $"{hits.Count} hits, cast at {cast}");
        Assert.All(during, h => Assert.Equal(cursedHit, h.Damage));
        Assert.All(outside, h => Assert.Equal(100, h.Damage));
    }
}
