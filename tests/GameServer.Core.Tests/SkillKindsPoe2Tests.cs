using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit;

namespace GameServer.Core.Tests;

// Wave 64: the minion skills beyond Unearth, curses and marks, offerings, persistent skills and Spirit, warcries
// (InstanceSessionPoe2.MinionSkills.cs, .Curses.cs, .Buffs.cs; Poe2SkillKinds).
public class SkillKindsPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    const string Zombie = "Metadata/Monsters/Zombies/PlayerSummoned/PlayerSummonedZombie_";
    const string Warrior = "Metadata/Monsters/Skeletons/PlayerSummoned/SkeletonWarriorPlayerSummoned";
    const string Arsonist = "Metadata/Monsters/Skeletons/PlayerSummoned/SkeletonArsonistPlayerSummoned";
    static readonly uint Slot0 = InstanceGemsPoe2.FirstGemSkillId, Slot1 = InstanceGemsPoe2.FirstGemSkillId + 1;

    static Poe2Monster Monster(string id, ushort row, int x, uint life, int damage = 5, int reach = 6, int y = 200, byte level = 2)
    {
        var variety = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 1000,
            MaximumAttackDistance: reach, MovementSpeed: 30, MaxAgroRange: 40);
        var attack = new Poe2Monsters.Attack(damage, damage, 1000, reach, 21391, 26777);
        return new Poe2Monster(variety.Id, row, level, new MonsterObjectPoe2(x, y, life, MonsterObjectPoe2.BaseComponents,
            Skills: [new(ActorSkillsPoe2.FirstSkillId, 21391, 26777)]), variety, null, attack);
    }

    static Poe2Monster? MinionOf(string variety, byte level) => variety switch
    {
        Zombie => Monster(Zombie, 1661, 0, 70, damage: 7) with { Level = level },
        Warrior => Monster(Warrior, 1653, 0, 88, damage: 6) with { Level = level },
        Arsonist => Monster(Arsonist, 1659, 0, 55, damage: 9, reach: 80) with { Level = level },
        _ => null,
    };

    static Poe2Gems.Gem Gem(int row, string effect, Poe2Gems.Combat combat, bool minion = false) =>
        new($"Metadata/Items/Gem/{effect}", row, effect, (uint)row, row, row, 3, Poe2Gems.SkillKind, 1, 0, 0, 100,
            new Poe2Gems.Effect(row, effect, (uint)row, effect, effect, Minion: minion), [new Poe2Gems.Level(1, 1, [1], combat)]);

    static readonly Poe2Gems.Gem RaiseZombie = Gem(494, "RaiseZombiePlayer", new(0, 0, [], Mana: 10, MinionLevel: 3, MinionLimit: 2, DurationMs: 20000));
    static readonly Poe2Gems.Gem Warriors = Gem(4289, "SummonSkeletalWarriorsPlayer", new Poe2Gems.Combat(0, 0, [], MinionLevel: 2)
    {
        Spirit = 60,
        Stats = new Dictionary<string, int> { ["minion_base_resummon_time_ms"] = 12000, ["skill_desired_initial_amount"] = 2, ["first_X_minions_have_0_base_spirit_reservation"] = 2 },
    }, minion: true);
    static readonly Poe2Gems.Gem Arsonists = Gem(514, "SummonSkeletalArsonistsPlayer", new Poe2Gems.Combat(0, 0, [], MinionLevel: 2)
    {
        Spirit = 90, Stats = new Dictionary<string, int> { ["minion_base_resummon_time_ms"] = 12000 },
    }, minion: true);
    static readonly Poe2Gems.Gem Enfeeble = Gem(503, "EnfeeblePlayer", new Poe2Gems.Combat(0, 0, [], Mana: 41)
    {
        Stats = new Dictionary<string, int> { ["curse_delay_duration_ms"] = 1500, ["base_skill_effect_duration"] = 6000,
            ["active_skill_base_area_of_effect_radius"] = 15, ["base_skill_buff_damage_+%_final_to_apply"] = -20,
            ["skill_curses_cannot_apply_to_targets_above_level"] = 20 },
    });
    static readonly Poe2Gems.Gem TemporalChains = Gem(502, "TemporalChainsPlayer", new Poe2Gems.Combat(0, 0, [], Mana: 41)
    {
        Stats = new Dictionary<string, int> { ["curse_delay_duration_ms"] = 1500, ["base_skill_effect_duration"] = 6000,
            ["active_skill_base_area_of_effect_radius"] = 15, ["base_skill_debuff_action_speed_+%_final_to_inflict"] = -40 },
    });
    static readonly Poe2Gems.Gem Flammability = Gem(530, "FlammabilityPlayer", new Poe2Gems.Combat(0, 0, [], Mana: 41)
    {
        Stats = new Dictionary<string, int> { ["base_skill_effect_duration"] = 6000, ["active_skill_base_area_of_effect_radius"] = 15,
            ["base_skill_buff_fire_damage_resistance_%_to_apply"] = -23 },
    });
    static readonly Poe2Gems.Gem BoneOffering = Gem(541, "BoneOfferingPlayer", new Poe2Gems.Combat(0, 0, [], Mana: 25)
    {
        Stats = new Dictionary<string, int> { ["base_skill_effect_duration"] = 8000, ["bone_offering_damage_taken_+%_final"] = -15 },
    }, minion: true);
    static readonly Poe2Gems.Gem HeraldOfAsh = Gem(542, "HeraldOfAshPlayer", new Poe2Gems.Combat(0, 0, [])
    {
        Spirit = 30,
        Stats = new Dictionary<string, int> { ["base_skill_effect_duration"] = 3000, ["active_skill_base_area_of_effect_radius"] = 12, ["herald_of_ash_overkill_threshold_%"] = 20 },
    });
    static readonly Poe2Gems.Gem InfernalCry = Gem(546, "InfernalCryPlayer", new Poe2Gems.Combat(0, 0, [], Mana: 19)
    {
        Stats = new Dictionary<string, int> { ["active_skill_base_area_of_effect_radius"] = 40, ["warcry_empowers_per_X_monster_power"] = 10,
            ["warcry_empowers_per_X_monster_power_mp_cap"] = 50, ["infernal_cry_exerted_attack_all_damage_%_to_gain_as_fire_%"] = 30 },
    });
    static readonly Poe2Gems.Gem DetonateDead = Gem(495, "DetonateDeadPlayer", new Poe2Gems.Combat(0, 0, [], Mana: 9)
    {
        BaseMinimum = 20, BaseMaximum = 20,
        Stats = new Dictionary<string, int> { ["active_skill_base_area_of_effect_radius"] = 26, ["explosion_delay_ms"] = 400,
            ["corpse_explosion_monster_life_permillage_physical"] = 50 },
    });

    // SKILL-12: a sceptre in weapon set I (Weapon1 is inventory id 3) and nothing in set II: the swap takes its 100 Spirit.
    static readonly Poe2Items.ItemType Sceptre = new("Metadata/Items/Weapons/OneHandWeapons/Sceptres/FourSceptre1", 2217,
        "Rattling Sceptre", 0x44444444, 2, 3, 1, 103, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Quality", "Spirit", "Wieldable", "Sockets"],
        ItemClass: 32, ClassName: "Sceptre", Stance: 13, Wieldable: 13, Spirit: 100);
    static readonly Poe2Gems.Uncut UncutTwo = new("Metadata/Items/Gems/SkillGemUncut2", 4903, "Uncut Skill Gem (Level 2)", 0x55555555, 2, Poe2Gems.SkillKind);
    static readonly IReadOnlyDictionary<string, Poe2Items.ItemType> ItemTypes = new[] { Sceptre,
        new Poe2Items.ItemType(UncutTwo.Id, UncutTwo.Row, UncutTwo.Name, UncutTwo.Hash, 1, 1, 1, 16301, ["Base", "Usable", "Stack"], 1) }.ToDictionary(t => t.Id);
    static readonly SavedItem WornSceptre = new(3, 0, 0, Sceptre.Hash, 1);
    static readonly byte[] SetOne = Convert.FromHexString("00FE0000"), SetTwo = Convert.FromHexString("00FE0001");

    static InstanceSessionPoe2 Session(Poe2Gems.Gem[] socketed, Poe2Monster[] monsters, int spirit = 0, uint life = 58,
        Func<uint, string, int, byte[]?>? buff = null, IReadOnlyList<SavedItem>? items = null)
    {
        var table = new Poe2Gems(socketed, [UncutTwo]).WithTags(new Dictionary<int, IReadOnlyList<int>> { [495] = [11, 4, 0] });
        int[] gems = [.. socketed.Select((g, slot) => Poe2Gems.Encode(g.Row, 1, slot))];
        var session = new InstanceSessionPoe2(
            new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: life, Mana: 200, Skills: [.. InstanceGemsPoe2.Skills(table, gems)],
                Stats: spirit > 0 ? [(InstanceSessionPoe2.BaseSpiritKey, spirit)] : null),
            monsters: monsters, gems: gems, gemTable: table, random: new Random(1),
            itemTypes: items is null ? null : ItemTypes, items: items)
        { MinionOf = MinionOf, BuffMessage = buff };
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static byte[] Use(uint skill, int x, int y) =>
        Convert.FromHexString("01A500" + skill.ToString("X8") + "0400FF00" + x.ToString("X8") + y.ToString("X8"));

    static ushort Id(byte[] m) => (ushort)(m[0] << 8 | m[1]);

    [Fact]
    public void Raise_Zombie_raises_a_zombie_of_its_gems_level_from_the_corpse_near_the_aim()
    {
        var session = Session([RaiseZombie], [Monster("Metadata/Monsters/Corpse", 1736, 208, 0)]);

        var cast = session.Handle(Use(Slot0, 8, 0), 0);
        int mana = session.PlayerMana;
        var raised = session.Tick(0.5);

        Assert.Equal(InstanceSkillsPoe2.ActionStartedId, Id(cast[0]));
        Assert.Equal(190, mana);                                                           // its 10 mana
        Assert.Contains(InstanceProtocolPoe2.RemoveObject(session.MonsterId(0)), raised);
        uint zombie = session.MinionIds.Single();
        Assert.Equal(Zombie, session.MinionVariety(zombie));
        Assert.Equal(3, session.MinionLevel(zombie));
        Assert.Equal(70, session.MinionLife(zombie));
    }

    [Fact]
    public void Raise_Zombie_without_a_corpse_raises_nothing_and_costs_nothing()
    {
        var session = Session([RaiseZombie], [Monster("Metadata/Monsters/Live", 1735, 260, 30)]);

        session.Handle(Use(Slot0, 8, 0), 0);
        session.Tick(0.5);

        Assert.Empty(session.MinionIds);
        Assert.Equal(200, session.PlayerMana);
    }

    [Fact]
    public void The_minion_types_are_registered_on_entering_at_the_gems_minion_level()
    {
        var table = new Poe2Gems([RaiseZombie, Warriors], []);
        int[] gems = [Poe2Gems.Encode(494, 1, 0), Poe2Gems.Encode(4289, 1, 1)];
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: [.. InstanceGemsPoe2.Skills(table, gems)]),
            monsters: [Monster("Metadata/Monsters/Live", 1735, 260, 30)], gems: gems, gemTable: table) { MinionOf = MinionOf };

        var entered = session.Handle(AreaGenerated, 0);

        Assert.Contains(InstanceProtocolPoe2.MonsterTypes([(1735, 2), (1661, 3), (1653, 2)]), entered);
    }

    [Fact]
    public void Skeletal_Warriors_come_out_with_no_Spirit_and_come_back_after_their_resummon_time()
    {
        var session = Session([Warriors], [Monster("Metadata/Monsters/Live", 1735, 300, 30)]);

        session.Tick(0.1);
        session.Tick(0.7);

        Assert.Equal(2, session.MinionsOf(Slot0).Count);                                   // skill_desired_initial_amount
        Assert.Equal(0, session.SpiritReserved);                                           // the first two are free
        Assert.Equal([Slot0], session.ActivePersistent);
    }

    [Fact]
    public void A_persistent_skill_needs_the_Spirit_it_reserves()
    {
        var none = Session([Arsonists], [Monster("Metadata/Monsters/Live", 1735, 300, 30)]);
        none.Tick(0.1);
        none.Tick(0.5);
        Assert.Empty(none.MinionIds);

        var session = Session([Arsonists, HeraldOfAsh], [Monster("Metadata/Monsters/Live", 1735, 300, 30)], spirit: 100);
        var sent = session.Tick(0.1).Concat(session.Tick(0.5)).ToList();

        Assert.Equal([Slot0], session.ActivePersistent);                                    // 90; the herald's 30 does not fit
        Assert.Equal(90, session.SpiritReserved);
        Assert.Single(session.MinionsOf(Slot0));
        Assert.Contains(InstanceCombatPoe2.StatsUpdate(session.PlayerId,
            InstanceSessionPoe2.SpiritStats(100, 90)), sent);
    }

    // The client reads spirit_reservation as a skill's own cost, and a skill without it has the player's: with it on the
    // player the dodge roll cost Spirit and did not roll. The player's total is spirit_reserved.
    [Fact]
    public void The_players_reserved_spirit_is_not_a_cost_of_its_skills()
    {
        var stats = InstanceSessionPoe2.SpiritStats(200, 60);
        Assert.Equal((InstanceSessionPoe2.SpiritKey, 200), stats[0]);
        Assert.DoesNotContain(stats, s => s.Key == Poe2Build.Stat(0x3dfd));
        Assert.Equal(Poe2Build.Is101 ? [(0x6f77u, 60)] : [], stats.Skip(1));
    }

    [Fact]
    public void A_persistent_minion_killed_comes_back_after_its_resummon_time()
    {
        // A strong zombie next to where the warriors appear.
        var session = Session([Warriors], [Monster("Metadata/Monsters/Live", 1735, 203, 5000, damage: 100)], life: 5000);
        var first = session.Tick(0.1).Concat(session.Tick(0.7)).ToList();
        Assert.Equal(2, session.MinionsOf(Slot0).Count);
        double died = -1;
        var later = new List<(double At, byte[] Message)>();
        for (int i = 1; i <= 500; i++)
        {
            double t = 0.7 + i * 0.05;
            foreach (var m in session.Tick(t)) later.Add((t, m));
            if (died < 0 && session.MinionsOf(Slot0).Count < 2) died = t;
        }

        Assert.True(died > 0, "the zombie killed a warrior");
        var creates = later.Where(m => Id(m.Message) == InstanceProtocolPoe2.CreateObjectId).ToList();
        Assert.NotEmpty(creates);                                                           // summoned again
        Assert.True(creates[0].At >= died + 12 - 0.06, $"after 12 s: died {died}, back at {creates[0].At}");
    }

    [Fact]
    public void A_Skeletal_Arsonist_attacks_from_range()
    {
        var session = Session([Arsonists], [Monster("Metadata/Monsters/Live", 1735, 225, 1000, damage: 1)], spirit: 90);
        session.Tick(0.1);
        session.Tick(0.5);
        uint arsonist = session.MinionsOf(Slot0).Single();

        var sent = Enumerable.Range(11, 60).SelectMany(i => session.Tick(i * 0.05)).ToList();

        Assert.Contains(sent, m => Id(m) == InstanceSkillsPoe2.ActionHitId && (uint)(m[2] << 24 | m[3] << 16 | m[4] << 8 | m[5]) == arsonist);
        Assert.True(session.MonsterLife(0) < 1000);
    }

    [Fact]
    public void Enfeeble_lands_after_its_delay_on_the_monsters_in_its_area_and_weakens_their_hits()
    {
        var shown = new List<(uint Id, string Buff, int Ms)>();
        var session = Session([Enfeeble], [Monster("Metadata/Monsters/Near", 1735, 204, 100, damage: 10),
            // Far: out of the 15-unit area (13.8 cells, AreaCells) even after walking toward the player for the delay.
            Monster("Metadata/Monsters/Far", 1735, 300, 100, damage: 10)], life: 1000,
            buff: (id, buff, ms) => { shown.Add((id, buff, ms)); return [0xff]; });

        session.Handle(Use(Slot0, 4, 0), 0);
        session.Tick(1.0);
        Assert.Empty(session.MonsterDebuffs(0, 1.0));
        session.Tick(1.6);

        Assert.Equal(["EnfeeblePlayer"], session.MonsterDebuffs(0, 1.6));
        Assert.Empty(session.MonsterDebuffs(1, 1.6));
        var (shownOn, shownBuff, shownMs) = shown.Single();
        Assert.Equal((session.MonsterId(0), "curse_enfeeble"), (shownOn, shownBuff));
        Assert.InRange(shownMs, 5800, 6000);                                                // the 6 s left from its landing
        Assert.Equal(0.8, session.MonsterDamageMore(0, 2), 3);
        Assert.Empty(session.MonsterDebuffs(0, 7.6));                                      // its 6 s
    }

    // Without a test delegate the curse goes through K0's buff engine (ApplyBuff): kept on the monster, sent when
    // data/poe2/buffs.json has its row.
    [Fact]
    public void A_curse_is_kept_as_the_engines_buff_on_the_monster()
    {
        var session = Session([Enfeeble], [Monster("Metadata/Monsters/Near", 1735, 204, 100)]);

        session.Handle(Use(Slot0, 4, 0), 0);
        session.Tick(1.6);

        Assert.Single(session.BuffsOn(session.MonsterId(0)));
    }

    [Fact]
    public void Temporal_Chains_slows_and_a_new_curse_replaces_it()
    {
        var session = Session([TemporalChains, Enfeeble], [Monster("Metadata/Monsters/Near", 1735, 204, 100)]);

        session.Handle(Use(Slot0, 4, 0), 0);
        session.Tick(1.6);
        Assert.Equal(0.6, session.MonsterActionSpeed(0, 1.6), 3);
        session.Handle(Use(Slot1, 4, 0), 2);
        session.Tick(3.6);

        Assert.Equal(["EnfeeblePlayer"], session.MonsterDebuffs(0, 3.6));                   // one curse per monster
        Assert.Equal(1, session.MonsterActionSpeed(0, 3.6), 3);
    }

    [Fact]
    public void Flammability_makes_fire_hits_deal_more()
    {
        var session = Session([Flammability, DetonateDead],
            [Monster("Metadata/Monsters/Near", 1735, 204, 1000), Monster("Metadata/Monsters/Corpse", 1736, 205, 0)]);

        session.Handle(Use(Slot0, 4, 0), 0);
        session.Tick(0.1);
        Assert.Equal(1.23, session.MonsterTakenMore(0, Poe2SkillKinds.Element.Fire, 0.2), 3);
        Assert.Equal(1, session.MonsterTakenMore(0, Poe2SkillKinds.Element.Cold, 0.2), 3);

        session.Handle(Use(Slot1, 5, 0), 1);
        session.Tick(1.5);

        // Detonate Dead: 20 fire, and the corpse's 5 % (no life: 0) → 20 × 1.23.
        Assert.Equal(1000 - 25, session.MonsterLife(0));
    }

    [Fact]
    public void Bone_Offering_impales_a_skeleton_and_shields_the_other_minions()
    {
        var session = Session([Warriors, BoneOffering], [Monster("Metadata/Monsters/Live", 1735, 300, 30)]);
        session.Tick(0.1);
        session.Tick(0.7);
        var before = session.MinionsOf(Slot0);

        session.Handle(Use(Slot1, 0, 0), 1);

        Assert.Single(session.MinionsOf(Slot0));                                            // one impaled
        Assert.Equal(175, session.PlayerMana);
    }

    [Fact]
    public void Herald_of_Ash_burns_round_a_kill_with_enough_overkill()
    {
        var session = Session([HeraldOfAsh, DetonateDead],
            [Monster("Metadata/Monsters/Weak", 1735, 204, 4), Monster("Metadata/Monsters/Next", 1735, 205, 1000),
             Monster("Metadata/Monsters/Corpse", 1736, 204, 0, y: 201)], spirit: 30);
        session.Tick(0.1);
        Assert.Equal(30, session.SpiritReserved);

        session.Handle(Use(Slot1, 4, 0), 1);
        session.Tick(1.5);                                                                  // 20 on a 4-life monster: 16 overkill
        Assert.Equal(0, session.MonsterLife(0));
        int after = session.MonsterLife(1);
        for (int i = 1; i <= 8; i++) session.Tick(1.5 + i * 0.5);

        Assert.Equal(after - 8, session.MonsterLife(1));                                    // half the overkill over 3 s
    }

    [Fact]
    public void Infernal_Cry_taunts_and_empowers_the_next_attack()
    {
        var session = Session([InfernalCry], [Monster("Metadata/Monsters/Near", 1735, 203, 100)]);

        session.Handle(Use(Slot0, 0, 0), 0);

        Assert.Equal(1, session.EmpoweredAttacks);
        Assert.Equal(181, session.PlayerMana);
    }

    // Skeletal Arsonists (90) in the first slot and Herald of Ash (30) in the second, on a sceptre's 100 Spirit and `own`
    // that stays: both on by 0.8 s.
    static InstanceSessionPoe2 BothOn(int own, Poe2Monster[]? monsters = null, List<string>? hidden = null, uint life = 58)
    {
        var session = Session([Arsonists, HeraldOfAsh], monsters ?? [Monster("Metadata/Monsters/Live", 1735, 300, 30)],
            life: life, buff: (_, _, _) => [0xff], items: [WornSceptre]);
        session.BonusSpirit = own;
        session.BuffRemovedMessage = (_, buff) => { hidden?.Add(buff); return [0xfe]; };
        session.Tick(0.1);
        session.Tick(0.6);
        session.Tick(0.8);
        Assert.Equal([Slot0, Slot1], session.ActivePersistent);
        Assert.Equal(120, session.SpiritReserved);
        Assert.Single(session.MinionsOf(Slot0));
        return session;
    }

    static byte[] Spirit(InstanceSessionPoe2 session, int maximum, int reserved) => InstanceCombatPoe2.StatsUpdate(session.PlayerId,
        InstanceSessionPoe2.SpiritStats(maximum, reserved));

    // SKILL-12: the skills keep their Spirit in slot order, each while its cost fits in what the lower slots leave.
    [Theory]
    [InlineData(20, false, false, 0)]
    [InlineData(30, false, true, 30)]
    [InlineData(89, false, true, 30)]
    [InlineData(90, true, false, 90)]
    [InlineData(119, true, false, 90)]
    [InlineData(120, true, true, 120)]
    public void Losing_a_sceptres_Spirit_keeps_only_the_skills_that_still_fit(int own, bool arsonists, bool herald, int reserved)
    {
        var hidden = new List<string>();
        var session = BothOn(own, hidden: hidden);
        uint arsonist = session.MinionsOf(Slot0).Single();

        session.Handle(SetTwo, 0.85);
        var sent = session.Tick(0.9);                                                       // the next frame, not the next check

        Assert.Equal(own, session.SpiritMaximum);
        Assert.Equal(new[] { Slot0, Slot1 }.Where((_, i) => i == 0 ? arsonists : herald), session.ActivePersistent);
        Assert.Equal(reserved, session.SpiritReserved);
        Assert.Equal(arsonists ? [arsonist] : [], session.MinionsOf(Slot0));
        Assert.Equal(herald ? [] : ["herald_of_ash"], hidden);
        if (reserved < 120) Assert.Contains(Spirit(session, own, reserved), sent);

        for (int i = 1; i <= 400; i++)
        {
            Assert.DoesNotContain(session.Tick(0.9 + i * 0.05), m => m.SequenceEqual(Spirit(session, own, reserved)));   // settled
            Assert.Equal(reserved, session.SpiritReserved);
            Assert.Equal(arsonists ? [arsonist] : [], session.MinionsOf(Slot0));
        }
    }

    [Fact]
    public void A_minion_waiting_to_come_back_stays_gone_without_its_Spirit()
    {
        // A zombie next to the player kills the arsonist: its resummon is due 12 s later, before the zombie has killed the
        // player (whose life the swap brings back to the sheet's).
        var session = BothOn(20, [Monster("Metadata/Monsters/Live", 1735, 203, 5000, damage: 1)], life: 50000);
        double t = 0.8;
        while (session.MinionsOf(Slot0).Count > 0 && t < 100) session.Tick(t += 0.05);
        Assert.Empty(session.MinionsOf(Slot0));
        Assert.Equal([Slot0, Slot1], session.ActivePersistent);

        session.Handle(SetTwo, t);

        for (int i = 1; i <= 260; i++)                                                      // 13 s
        {
            session.Tick(t + i * 0.05);
            Assert.Empty(session.MinionsOf(Slot0));
        }
        Assert.True(session.PlayerLife > 0, "a dead player's minions do not come back anyway");
        Assert.Equal(0, session.SpiritReserved);
    }

    [Fact]
    public void The_Spirit_coming_back_switches_each_skill_on_once_but_not_one_switched_off_by_hand()
    {
        var session = BothOn(20);
        session.Handle(Use(Slot1, 0, 0), 0.85);                                             // the herald off by hand
        Assert.Equal([Slot0], session.ActivePersistent);

        double t = 1;
        for (int round = 0; round < 3; round++)
        {
            session.Handle(SetTwo, t);
            for (int i = 1; i <= 30; i++) session.Tick(t += 0.05);
            Assert.Empty(session.ActivePersistent);
            Assert.Empty(session.MinionsOf(Slot0));
            session.Handle(SetOne, t);
            for (int i = 1; i <= 30; i++) session.Tick(t += 0.05);
            Assert.Equal([Slot0], session.ActivePersistent);
            Assert.Equal(90, session.SpiritReserved);
            Assert.Single(session.MinionsOf(Slot0));
        }

        session.Handle(Use(Slot1, 0, 0), t);                                                // and on again by hand
        Assert.Equal([Slot0, Slot1], session.ActivePersistent);
        Assert.Equal(120, session.SpiritReserved);
    }

    [Theory]
    [InlineData(20, true)]                                                                  // 90 + 30 still fit in 120
    [InlineData(19, false)]                                                                 // 119: the herald in the later slot goes
    public void A_gem_level_that_costs_more_Spirit_is_reserved_at_its_new_cost(int own, bool herald)
    {
        var combat = Arsonists.Levels[0].Combat!;
        var gem = Arsonists with { Levels = [new(1, 1, [1], combat with { Spirit = 60 }), new(2, 2, [2], combat with { MinionLevel = 7 })] };
        var session = Session([gem, HeraldOfAsh], [Monster("Metadata/Monsters/Live", 1735, 300, 30)],
            items: [WornSceptre, new SavedItem(1, 0, 0, UncutTwo.Hash, 1)]);
        session.BonusSpirit = own;
        session.Tick(0.1);
        session.Tick(0.6);
        Assert.Equal(90, session.SpiritReserved);

        var uncut = session.MainInventory.Single();
        Assert.NotEmpty(session.Handle(Convert.FromHexString("006000" + 1.ToString("X8") + uncut.Id.ToString("X8") + 63.ToString("X8")
            + session.SkillSlots.Single(s => s.X == 0).Id.ToString("X8") + "FF"), 0.7));
        session.Tick(1.2);

        Assert.Equal(herald ? [Slot0, Slot1] : [Slot0], session.ActivePersistent);
        Assert.Equal(herald ? 120 : 90, session.SpiritReserved);
        Assert.Equal(7, session.MinionLevel(Assert.Single(session.MinionsOf(Slot0))));
    }

    // SKILL-11: level 2 of the gem raises a level 7 arsonist, at the same Spirit cost as level 1.
    static InstanceSessionPoe2 ArsonistSession(int level, bool available, out IReadOnlyList<byte[]> entered)
    {
        var first = Arsonists.Levels[0];
        var gem = Arsonists with { Levels = [first, new(2, 2, [2], first.Combat! with { MinionLevel = 7 })] };
        var table = new Poe2Gems([Warriors, gem], [UncutTwo]);
        int[] gems = [Poe2Gems.Encode(Warriors.Row, 1, 0)];
        if (level > 0) gems = [.. gems, Poe2Gems.Encode(gem.Row, level, 1)];
        var session = new InstanceSessionPoe2(
            new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 200, Skills: [.. InstanceGemsPoe2.Skills(table, gems)],
                Stats: [(InstanceSessionPoe2.BaseSpiritKey, 100)]),
            gems: gems, gemTable: table, random: new Random(1), itemTypes: ItemTypes, items: [new SavedItem(1, 0, 0, UncutTwo.Hash, 1)])
        { MinionOf = (id, at) => !available && id == Arsonist && at == 7 ? null : MinionOf(id, at) };
        entered = session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        session.Tick(0.1);
        session.Tick(0.6);
        return session;
    }

    [Theory]
    [InlineData(0, true)]   // cut into an empty slot
    [InlineData(1, true)]   // upgrade a live summon
    [InlineData(1, false)]  // the old level exists but the new one does not
    public void A_mid_area_summon_cut_or_upgrade_matches_fresh_entry(int level, bool available)
    {
        var session = ArsonistSession(level, available, out var entered);
        var warriors = session.MinionsOf(Slot0);
        Assert.Equal(2, warriors.Count);
        if (level == 0) Assert.Empty(session.MinionsOf(Slot1));
        else Assert.Equal(2, session.MinionLevel(Assert.Single(session.MinionsOf(Slot1))));

        var uncut = session.MainInventory.Single();
        var request = level == 0 ? $"005F00{Arsonists.Row:X8}00000001{uncut.Id:X8}"
            : $"00600000000001{uncut.Id:X8}0000003F{session.SkillSlots.Single(s => s.X == 1).Id:X8}FF";
        Assert.NotEmpty(session.Handle(Convert.FromHexString(request), 0.7));
        Assert.Empty(session.MainInventory);
        session.Tick(1.2);
        session.Tick(1.8);

        var fresh = ArsonistSession(2, available, out _);
        var current = session.MinionsOf(Slot1);
        if (available)
        {
            var id = Assert.Single(current);
            Assert.Equal(Arsonist, session.MinionVariety(id));
            Assert.Equal(7, session.MinionLevel(id));
            Assert.Equal(fresh.MinionLevel(Assert.Single(fresh.MinionsOf(Slot1))), session.MinionLevel(id));
        }
        else
        {
            Assert.Empty(current);
            Assert.Empty(fresh.MinionsOf(Slot1));
            Assert.Equal(0, session.SpiritReserved);
        }
        if (available)
        {
            var types = level == 0 ? InstanceProtocolPoe2.MonsterTypes([(1653, 2), (1659, 7)])
                : InstanceProtocolPoe2.MonsterTypes([(1653, 2), (1659, 2), (1659, 7)]);
            Assert.Contains(types, entered);
        }
        Assert.Equal(fresh.SpiritReserved, session.SpiritReserved);
        session.Tick(15);  // past the old resummon delay
        Assert.Equal(current, session.MinionsOf(Slot1));
        Assert.Equal(warriors, session.MinionsOf(Slot0));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unearth_after_an_upgrade_never_substitutes_the_players_crawler(bool available)
    {
        var first = Gem(3951, "UnearthPlayer", new(0, 0, [], MinionLevel: 4), minion: true);
        var gem = first with { Levels = [first.Levels[0], new(2, 2, [2], new(0, 0, [], MinionLevel: 7))] };
        var table = new Poe2Gems([gem], [UncutTwo]);
        int[] gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        Poe2Monster Crawler(byte level) => Monster(Poe2Monsters.UnearthMinion, 1706, 0, level * 10u, level: level);
        var session = new InstanceSessionPoe2(
            new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 200, Skills: [.. InstanceGemsPoe2.Skills(table, gems)]),
            monsters: [Monster("Metadata/Monsters/Zombies/Corpse", 1736, 210, 0)],
            gems: gems, gemTable: table, random: new Random(1), itemTypes: ItemTypes, items: [new SavedItem(1, 0, 0, UncutTwo.Hash, 1)],
            minion: Crawler(2), minionAt: level => !available && level == 7 ? null : Crawler(level));
        var entered = session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        var uncut = session.MainInventory.Single();
        Assert.NotEmpty(session.Handle(Convert.FromHexString($"00600000000001{uncut.Id:X8}0000003F{session.SkillSlots.Single().Id:X8}FF"), 0.1));
        session.Handle(Use(Slot0, 10, 0), 0.7);
        session.Tick(1.3);
        if (available)
        {
            var id = Assert.Single(session.MinionIds);
            Assert.Equal(7, session.MinionLevel(id));
            Assert.Equal(70, session.MinionLife(id));
            Assert.Contains(InstanceProtocolPoe2.MonsterTypes([(1736, 2), (1706, 2), (1706, 4), (1706, 7)]), entered);
        }
        else Assert.Empty(session.MinionIds);
    }

    [Fact]
    public void An_upgrade_during_a_staggered_summon_replaces_only_its_own_slots_queue()
    {
        var first = Warriors.Levels[0];
        var gem = Warriors with { Levels = [first, new(2, 2, [2], first.Combat! with { MinionLevel = 7 })] };
        var session = Session([gem, gem], [], items: [new SavedItem(1, 0, 0, UncutTwo.Hash, 1)]);
        session.Tick(0.1);
        var kept = Assert.Single(session.MinionsOf(Slot0));
        var replaced = Assert.Single(session.MinionsOf(Slot1));

        var uncut = session.MainInventory.Single();
        var target = session.SkillSlots.Single(s => s.X == 1);
        Assert.NotEmpty(session.Handle(Convert.FromHexString($"00600000000001{uncut.Id:X8}0000003F{target.Id:X8}FF"), 0.2));
        session.Tick(0.41);  // the old second warrior would now be due
        Assert.DoesNotContain(replaced, session.MinionIds);
        var raised = Assert.Single(session.MinionsOf(Slot1));
        Assert.Equal(7, session.MinionLevel(raised));
        session.Tick(0.8);
        session.Tick(15);
        Assert.Contains(kept, session.MinionsOf(Slot0));
        Assert.Contains(raised, session.MinionsOf(Slot1));
        Assert.Equal(2, session.MinionsOf(Slot0).Count);
        Assert.Equal(2, session.MinionsOf(Slot1).Count);
        Assert.All(session.MinionsOf(Slot0), id => Assert.Equal(2, session.MinionLevel(id)));
        Assert.All(session.MinionsOf(Slot1), id => Assert.Equal(7, session.MinionLevel(id)));
    }

    [Fact]
    public void The_kinds_cover_the_witchs_act_one_kit()
    {
        Assert.Equal(Poe2SkillKinds.Kind.CorpseMinion, Poe2SkillKinds.Of("RaiseZombiePlayer")!.Kind);
        Assert.Equal(Poe2SkillKinds.Kind.PersistentMinion, Poe2SkillKinds.Of("SummonSkeletalArsonistsPlayer")!.Kind);
        Assert.Equal(Poe2SkillKinds.Kind.Offering, Poe2SkillKinds.Of("BoneOfferingPlayer")!.Kind);
        Assert.Equal(Poe2SkillKinds.Kind.Curse, Poe2SkillKinds.Of("EnfeeblePlayer")!.Kind);
        Assert.Equal(Poe2SkillKinds.Kind.Curse, Poe2SkillKinds.Of("VulnerabilityPlayer")!.Kind);
        Assert.Null(Poe2SkillKinds.Of("UnearthPlayer"));                                    // its own path
        Assert.Equal(60, InstanceSessionPoe2.Reservation(Poe2SkillKinds.Of("SummonSkeletalWarriorsPlayer")!,
            Warriors.Levels[0].Combat! with { Stats = new Dictionary<string, int> { ["skill_desired_initial_amount"] = 3, ["first_X_minions_have_0_base_spirit_reservation"] = 2 } }));
    }
}
