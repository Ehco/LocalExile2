using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

[Collection(nameof(Poe2Uniques))]
public class ReflectionPoe2Tests : IDisposable
{
    const uint Grant = Poe2StartingSkills.WeaponGrantedSkillId;
    static readonly byte[] Cast = Convert.FromHexString("01A500000001050400FF000000001400000000");
    static readonly byte[] Swap = Convert.FromHexString("00FE0001");

    static readonly Poe2Items.ItemType Blade = new("Metadata/Items/Weapons/TwoHandWeapons/TwoHandSwords/FourTwoHandSwordUnique3",
        2019, "Primordial Blade", 168880640, 2, 4, 90, 4959,
        ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Weapon", "Quality", "Sockets"],
        ItemClass: 15, Stance: 6, Weapon: new(64, 119, 800, 16, 700), Attack: new(280, 240), Wieldable: 8, ClassName: "Two Hand Sword",
        Implicits: [new("SwordImplicitBejewelledDummyStat1", 28411, [new("dummy_display_stat_bejewelled_base", 1, 1)])], RuneSockets: 2);

    static readonly Poe2Uniques.Unique Echo = new("Echo of Kalandra", 2584912558, Blade.Id, 54589, "Sword", 90,
        new(84, 84, 0), "weapon", null, false,
        [new("UniqueGrantsReflection1", 61743, [new("dummy_stat_display_nothing", 1, 1)], Implicit: true),
         new("SwordImplicitBejewelledDummyStat1", 28411, [new("dummy_display_stat_bejewelled_base", 1, 1)], Implicit: true),
         new("IterExsiliumSwordSkillGemLevel", 50460, [new("sword_skill_gem_level_+", 5, 10)]),
         new("UniqueLocalIncreasedPhysicalDamagePercent12", 8337, [new("local_physical_damage_+%", 150, 200)])]);

    static readonly Poe2Gems.Gem Reflection = new("Metadata/Items/Gems/SkillGemReflection", 5916, "Reflection", 1251456464,
        1488, 1490, 4, Poe2Gems.SkillKind, 1, 0, 0, 0, new(9957, "ReflectionPlayer", 318648693, "reflection", "Reflection",
            Minion: true, CastMs: 1000, Types: ["Spell", "AttackInPlace"]),
        [new(20, 29661, [60203], new(0, 0, [new(0, 0)], MinionLevel: 40))], Weapons: [3, 8]);

    static readonly Poe2Gems.Gem Perforate = new("Metadata/Items/Gems/SkillGemPerforate", 5359, "Perforate", 1269817526,
        1195, 1181, 4, Poe2Gems.SkillKind, 15, 50, 50, 0, new(9489, "PerforatePlayer", 3762652290, "perforate", "Perforate",
            CastMs: 1000, Types: ["Attack", "Melee", "Area", "Strike"]),
        [new(14, 20734, [26469, 26509, 26549, 26589, 26629, 26669], new(0, 0, [new(500, 0)], Mana: 18, AttackSpeed: 30)),
         new(19, 20739, [26474, 26514, 26554, 26594, 26634, 26674], new(0, 0, [new(3400, 0)], Mana: 27, AttackSpeed: 30))],
        Weapons: [3, 8]);

    static readonly string[] CycloneTypes = ["Attack", "Melee", "Area", "Movement", "Channel", "UsableWhileMoving"];
    static readonly Poe2Gems.Gem Cyclone = new("Metadata/Items/Gems/SkillGemCyclone", 5360, "Cyclone", 1234567,
        1196, 1182, 4, Poe2Gems.SkillKind, 15, 50, 50, 0, new(9490, "CyclonePlayer", 1234568, "cyclone", "Cyclone",
            CastMs: 1000, Types: CycloneTypes, Sets: [new("CyclonePlayer",
                ["is_area_damage", "attack_speed_modifiers_apply_to_over_time_cost", "channel_start_lock_cancelling_scales_with_attack_speed"],
                new Dictionary<string, int> { ["channel_start_lock_cancelling_of_attack_time_%"] = 230 })]),
        [new(14, 20740, [26475], new(0, 0, [new(0, 24, Flags: Poe2Gems.HitFlags.Area)], AttackSpeed: 230) { ManaPerMinute = 1817 }),
         new(19, 20745, [26480], new(0, 0, [new(0, 24, Flags: Poe2Gems.HitFlags.Area)], AttackSpeed: 230) { ManaPerMinute = 2737 })],
        SkillTypes: CycloneTypes, Weapons: [3, 8]);

    // A strike and a two-hit attack with the clips of Engage (one contact) and Bloodied Blade (two), and Cyclone's: the
    // lengths, bands and contacts of player-clips.json (build 27491293). No released sword attack has two hits in gems.json: that gem is ours.
    static readonly string[] StrikeTypes = ["Attack", "Melee", "MeleeSingleTarget", "Area", "Strike"];
    static Poe2Gems.Gem SwordAttack(string effect, int attackSpeed, Poe2Gems.Hit[] hits, Poe2Gems.StatSet[]? sets = null) => Perforate with
    {
        Effect = Perforate.Effect with { Id = effect, Types = StrikeTypes, Sets = sets }, SkillTypes = StrikeTypes,
        Levels = [.. Perforate.Levels.Select(l => l with
        {
            Combat = l.Combat! with
            {
                Hits = hits, AttackSpeed = attackSpeed,
                Sets = sets is null ? null : [new(0, new Dictionary<string, int>(), new Dictionary<string, (int, int)>(), new Dictionary<string, int>())],
            },
        })],
    };

    static readonly Poe2Gems.Gem OneHit = SwordAttack("EngagePlayer", 10, [new(0, 0)]);
    static readonly Poe2Gems.Gem TwoHits = SwordAttack("TwoHitPlayer", -10, [new(0, 0), new(-5000, 0)]);

    static readonly Poe2PlayerClips SwordClips = Poe2PlayerClips.Parse("""
        {
          "animations": {"SwordEngage": [1071, false], "BloodiedBlade": [1063, false], "Cyclone": [1029, false]},
          "effects": {"EngagePlayer": "SwordEngage", "TwoHitPlayer": "BloodiedBlade", "CyclonePlayer": "Cyclone"},
          "stances": [["Claw",false,null],["Dagger",false,null],["Wand",false,null],["OneHandSword",false,null],["Bow",false,null],
                      ["Staff",false,null],["TwoHandSword",false,3]],
          "classes": {"Metadata/Characters/Int/IntFour": "IntFour.act"},
          "characters": {"IntFour.act": {"TwoHandSword": {"SwordEngage": 0, "BloodiedBlade": 1, "Cyclone": 2} } },
          "chains": [
            [[{"clip": "engage_01", "min_duration": 0.84}, {"clip": "engage_02", "max_duration": 0.84, "min_duration": 0.65}]],
            [[{"clip": "blood_01", "min_duration": 1.0}, {"clip": "blood_02", "max_duration": 1.0, "min_duration": 0.85}]],
            [[{"clip": "cyclone_01", "min_duration": 0.17}]]
          ],
          "clips": {
            "engage_01": {"length": 1000, "contact": [578]}, "engage_02": {"length": 750, "contact": [578]},
            "blood_01": {"length": 1250, "contact": [335, 898]}, "blood_02": {"length": 1000, "contact": [335, 898]},
            "cyclone_01": {"length": 766, "contact": [239]}
          }
        }
        """);

    const uint AttackId = InstanceGemsPoe2.FirstGemSkillId;
    static readonly byte[] UseAttack = Convert.FromHexString($"01A500{AttackId:X8}0400FF000000000E00000000");
    static readonly byte[] ButtonUp = Convert.FromHexString("01AC00");
    static readonly byte[] KeyUp = Convert.FromHexString($"01AD00{AttackId:X8}00");

    readonly Poe2Uniques _previous = Poe2Uniques.Current;
    public ReflectionPoe2Tests() => Poe2Uniques.Current = new([Echo]);
    public void Dispose() => Poe2Uniques.Current = _previous;

    static InstanceSessionPoe2 Enter(bool unique = true, bool attack = true, bool cyclone = false, Poe2Gems.Gem? copied = null,
        int targetX = 214, uint mana = 40, int life = 1000, Poe2Gems? table = null, int[]? gems = null,
        Func<int, int, bool>? walkable = null, bool boss = false)
    {
        var sword = new SavedItem(3, 0, 0, Blade.Hash, 1, ItemLevel: 90);
        if (unique) sword = sword with
        {
            Rarity = (byte)ItemRarity.Unique, Name = [2584912558u], Implicits = [new(28411, [1]), new(61743, [1])],
            Mods = [new(50460, [5]), new(8337, [150])],
        };
        var gem = copied ?? (cyclone ? Cyclone : Perforate);
        table ??= new Poe2Gems([Reflection, gem], []);
        gems ??= attack ? [Poe2Gems.Encode(gem.Row, 14, 0)] : [];
        var player = new PlayerObjectPoe2(200, 200, 58, Mana: mana, ClassRow: 1, Skills: InstanceGemsPoe2.Skills(table, gems));
        var target = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(targetX, 200, (uint)life, MonsterObjectPoe2.BaseComponents));
        var session = new InstanceSessionPoe2(player, monsters: [target], random: new Random(1), gems: gems, gemTable: table,
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Blade.Id] = Blade }, items: [sword], skillSlots: [(int)Grant], walkable: walkable);
        if (copied is not null) session.PlayerClips = SwordClips;
        if (boss) session.OverrideBoss(target.VarietyId, new BossScriptPoe2 { Phases = [new BossPhasePoe2("arena")] });
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return session;
    }

    static bool IsPacket(byte[] msg, ushort opcode, uint actor) => msg.Length >= 6 &&
        BinaryPrimitives.ReadUInt16BigEndian(msg) == opcode && BinaryPrimitives.ReadUInt32BigEndian(msg.AsSpan(2)) == actor;

    [Fact]
    public void Innate_supports_and_jewels_use_distinct_sockets_and_stay_with_the_item()
    {
        const uint ruby = 1074674360, support = 7654321;
        var gem = new Poe2Gems.Gem("Support", 4100, "Support", support, 3200, 3000, 1, Poe2Gems.SupportKind, 1, 0, 0, 0,
            new(1000, "Support", 42, null, null), [new(1, 500, [501]), new(2, 502, [503])]);
        var types = new Dictionary<string, Poe2Items.ItemType>
        {
            [Blade.Id] = Blade,
            ["Ruby"] = new("Ruby", 624, "Ruby", ruby, 1, 1, 20, 51176, ["Base", "LocalStats", "Mods"], ClassName: "Jewel"),
            [gem.Id] = new(gem.Id, gem.Row, gem.Name, gem.Hash, 1, 1, 1, 9450, ["Base", "SkillGem", "Quality"]),
        };
        InstanceSessionPoe2 Load(IEnumerable<SavedItem> items)
        {
            var session = new InstanceSessionPoe2(new PlayerObjectPoe2(200, 200, 58, Mana: 40, ClassRow: 1),
                itemTypes: types, items: items, gemTable: new([Reflection, gem], []));
            session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
            return session;
        }
        static byte[] Click(bool place, uint id, byte grant = 0, uint socket = 0) => Convert.FromHexString(
            place == Poe2Build.Is100
                ? $"00390000000003{id:X8}{socket:X8}{grant:X2}7F7F" : $"00380000000003{id:X8}{socket:X8}00{grant:X2}7F7F");
        var first = Load([new(3, 0, 0, Blade.Hash, 1, Rarity: 3, Name: [2584912558u], Craft: new(Sockets: [ruby, 0], Foresight: 7)),
            new(1, 0, 0, support, 1, GemExperience: 2)]);
        uint id = first.Weapon1.Single().Id;
        Assert.Empty(first.Handle(Click(false, id), 0));
        Assert.Null(first.Held);
        first.Handle(Convert.FromHexString("002A000000000100000001000000"), 0);
        Assert.Empty(first.Handle(Click(true, id, 1), 0));
        Assert.Empty(first.Handle(Click(true, id, 0, 5), 0));
        Assert.Equal(7u, first.Weapon1.Single().Item.Foresight);
        Assert.NotEmpty(first.Handle(Click(true, id), 0));
        Assert.Equal(0u, first.Weapon1.Single().Item.Foresight);                // a support is a change: Hinekora's Lock is gone
        Assert.Null(first.Held);
        Assert.Equal(502u, Assert.Single(first.PlayerSkills.Single(s => s.Id == Grant).Supports!).EffectsPerLevelRow);
        Assert.Empty(first.Gems);
        var next = Load(System.Text.Json.JsonSerializer.Deserialize<SavedItem[]>(System.Text.Json.JsonSerializer.Serialize(first.SavedItems))!);
        var sword = next.Weapon1.Single();
        Assert.Equal(ruby, sword.Item.Sockets[0].Gem!.TypeHash);
        Assert.Equal(support, sword.Item.InherentSkill!.Sockets[0].Gem!.TypeHash);
        Assert.Equal(502u, Assert.Single(next.PlayerSkills.Single(s => s.Id == Grant).Supports!).EffectsPerLevelRow);
        Assert.NotEmpty(next.Handle(Click(false, sword.Id), 0));
        Assert.Equal((support, 2), (next.Held!.Item.TypeHash, next.Held!.Item.GemExperience));
        Assert.Null(next.PlayerSkills.Single(s => s.Id == Grant).Supports);
        Assert.Equal(ruby, next.Weapon1.Single().Item.Sockets[0].Gem!.TypeHash);
    }

    static uint Summon(InstanceSessionPoe2 session)
    {
        var start = session.Handle(Cast, 0);
        Assert.Contains(start, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, session.PlayerId));
        session.Tick(0.99);
        Assert.Null(session.ReflectionId);
        var created = session.Tick(1.01);
        uint actor = Assert.IsType<uint>(session.ReflectionId);
        Assert.NotEqual(session.PlayerId, actor);
        Assert.NotEqual(session.MonsterId(0), actor);
        Assert.Contains(created, m => IsPacket(m, InstanceProtocolPoe2.CreateObjectId, actor));
        Assert.Contains(created, m => m.SequenceEqual(InstanceSkillsPoe2.WeaponRecords(actor, 16)));
        return actor;
    }

    [Fact]
    public void Fresh_Echo_drops_and_chance_orb_results_show_the_inherent_skill_as_soon_as_identified()
    {
        var gem = new Poe2Items.ItemType(Reflection.Id, Reflection.Row, Reflection.Name, Reflection.Hash, 1, 1, 1,
            44893, ["Base", "SkillGem", "Quality", "Sockets"]);
        var types = new Dictionary<string, Poe2Items.ItemType> { [Blade.Id] = Blade, [gem.Id] = gem };
        var uniques = new Poe2Uniques([Echo]);
        var pool = uniques.DropPool(types);
        var drop = Assert.IsType<Item>(pool.Create(Assert.Single(pool.Drops), 90, new Random(1)));
        Assert.False(drop.Identified);
        Assert.Equal((drop with { InherentSkill = null }).Wire(), drop.Wire());
        var identified = Assert.IsType<Item>(Poe2Currency.Identify(drop));
        var chanced = Assert.IsType<Item>(uniques.ChanceUnique(Blade, types, new Random(2), 90));
        foreach (var sword in new[] { identified, chanced })
        {
            Assert.True(sword.Identified);
            var nested = Assert.IsType<Item>(sword.InherentSkill);
            Assert.Equal((Reflection.Hash, gem.VisualIdentity, Reflection.ItemExperience(20)),
                (nested.TypeHash, nested.VisualIdentity, nested.GemExperience));
            Assert.Equal(5, nested.Sockets.Count);
            Assert.All(nested.Sockets, socket => Assert.Equal(new ItemSocket(Poe2Items.SupportSocketColour), socket));
            Assert.NotEqual(-1, sword.Wire().AsSpan().IndexOf(nested.Payload()));
        }
    }

    [Fact]
    public void Echo_grants_level_twenty_Reflection_without_any_slotted_gem()
    {
        var session = Enter(attack: false);
        Assert.Empty(session.Gems);
        Assert.Empty(session.SkillSlots);
        var grant = Assert.Single(session.PlayerSkills, skill => skill.Id == Grant);
        Assert.Equal((29661u, 60203u), (grant.EffectsPerLevelRow, grant.StatSetsPerLevelRow));
        Assert.True(grant.Minion);
        var nested = Assert.IsType<Item>(session.Weapon1.Single().Item.InherentSkill);
        Assert.Equal(Reflection.Hash, nested.TypeHash);
        Assert.Equal(Reflection.ItemExperience(20), nested.GemExperience);
        uint actor = Summon(session);
        Assert.DoesNotContain(session.Tick(1.35), m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, actor));
        Assert.Equal(1000, session.MonsterLife(0));
    }

    [Fact]
    public void Reflection_uses_the_equipped_Perforate_level_and_spends_the_owners_mana_at_swing_start()
    {
        var session = Enter();
        int mana = session.PlayerMana;
        uint actor = Summon(session);
        var swing = session.Tick(1.85);
        Assert.Contains(swing, m => m.SequenceEqual(InstanceSkillsPoe2.ActionStarted(actor, 209, 200, 214, 200,
            GameServer.Core.Protocol.Poe2Build.Is100 ? 0x86000000u : AttackId, 0x400, session.MonsterId(0))));
        Assert.Equal(mana - 27, session.PlayerMana);
        Assert.Equal(1000, session.MonsterLife(0));
        Assert.Contains(session.Tick(2.35), m => IsPacket(m, InstanceSkillsPoe2.ActionHitId, actor));
        // Perforate level 14 + 5 from Echo, 134% of the weapon's 160–298 at first contact.
        Assert.InRange(1000 - session.MonsterLife(0), 214, 399);
    }

    // Ticks every millisecond and gives when each of the actor's hits went out (ms after the start) and the damage it did.
    // Nothing is paid meanwhile: the mana only regenerates.
    static List<(int At, int Damage)> Contacts(InstanceSessionPoe2 session, uint actor, double start, int milliseconds, int from = 1)
    {
        var contacts = new List<(int, int)>();
        for (int ms = from; ms <= milliseconds; ms++)
        {
            int before = session.MonsterLife(0), mana = session.PlayerMana;
            var sent = session.Tick(start + ms / 1000.0);
            Assert.True(session.PlayerMana >= mana, $"{mana - session.PlayerMana} mana paid at {ms} ms");
            Assert.DoesNotContain(sent, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, actor));
            int hits = sent.Count(m => IsPacket(m, InstanceSkillsPoe2.ActionHitId, actor));
            Assert.InRange(hits, 0, 1);
            if (hits == 1) contacts.Add((ms, before - session.MonsterLife(0)));
        }
        return contacts;
    }

    // The copy's first swing: it starts with the tick at 1.85 and pays then.
    const double SwingAt = 1.85;
    static uint Swing(InstanceSessionPoe2 session, double? recastAt = null, int cost = 27)
    {
        uint actor = Summon(session);
        if (recastAt is { } recast) session.Handle(Cast, recast);
        int mana = session.PlayerMana;
        Assert.Single(session.Tick(SwingAt), m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, actor));
        Assert.Equal(mana - cost, session.PlayerMana);
        return actor;
    }

    // The 800 ms sword at +10% takes 727.3 ms: Engage's 750 ms clip has its contact at 578, so 560.5 ms. At -10% it takes
    // 888.9 ms: Bloodied Blade's 1000 ms clip has them at 335 and 898, so 297.8 and 798.2 ms. The owner's Cyclone strikes
    // at the middle of its 242.4 ms stroke, not at its clip's contact (75.6 ms), and so does the copy's.
    [Theory]
    [InlineData("strike", 27, 720, new[] { 561 })]
    [InlineData("two hits", 27, 880, new[] { 298, 799 })]
    [InlineData("cyclone", 11, 240, new[] { 122 })]
    public void Each_hit_of_the_copy_lands_at_the_contact_of_the_owners_own_attack_for_one_payment(string attack, int cost, int swing, int[] at)
    {
        var gem = attack switch { "strike" => OneHit, "two hits" => TwoHits, _ => Cyclone };
        var session = Enter(copied: gem, mana: 100);
        var copy = Contacts(session, Swing(session, cost: cost), SwingAt, swing);
        Assert.Equal(at, copy.Select(c => c.At));

        // The second hit does half of the first one's 160-298.
        Assert.InRange(copy[0].Damage, 160, 298);
        if (copy.Count == 2) Assert.InRange(copy[1].Damage, 80, 149);

        var own = Enter(copied: gem, targetX: 203, mana: 100);
        own.Handle(Convert.FromHexString($"01A500{AttackId:X8}0400FF08{own.MonsterId(0):X8}000000CB000000C8"), 0);
        own.Handle(ButtonUp, 0);
        Assert.Equal(at, Contacts(own, own.PlayerId, 0, swing).Select(c => c.At));
    }

    [Theory]
    [InlineData("dismissed")]
    [InlineData("replaced")]
    [InlineData("target dead")]
    [InlineData("target out of range")]
    public void The_copys_second_contact_checks_the_copy_and_its_target_again(string change)
    {
        var session = Enter(copied: TwoHits, mana: 100);
        // A second cast takes a second: this one's copy replaces the first 700 ms into its swing.
        uint actor = Swing(session, change == "replaced" ? SwingAt - 0.3 : null);
        Assert.Equal([298], Contacts(session, actor, SwingAt, 700).Select(c => c.At));

        double now = SwingAt + 0.7;
        if (change == "dismissed") session.Handle(Swap, now);
        else if (change == "replaced") Assert.NotEqual(actor, Assert.IsType<uint>(session.ReflectionId));
        else if (change == "target dead") Assert.NotEmpty(session.DamageMonsterQuietly(0, 10_000, now).ToList());
        else session.MonsterWalkOf(0).Place((260, 200), now);

        int life = session.MonsterLife(0);
        Assert.Empty(Contacts(session, actor, SwingAt, 880, from: 701));
        Assert.Equal(life, session.MonsterLife(0));
    }

    [Fact]
    public void The_copys_damage_is_the_hits_when_the_main_stat_set_deals_none()
    {
        // Sandblast: its first stat set deals no damage and its hit has the multiplier (-7500 at level 14).
        var sandblast = SwordAttack("EngagePlayer", 10, [new(-7500, 0)],
            [new("SandblastPlayer", ["base_deal_no_damage"], new Dictionary<string, int>())]);
        var session = Enter(copied: sandblast, mana: 100);
        var hit = Assert.Single(Contacts(session, Swing(session), SwingAt, 720));
        Assert.InRange(hit.Damage, 40, 75);
    }

    static void AssertSingleFinish(IEnumerable<byte[]> messages, uint actor)
    {
        var finish = Assert.Single(messages, m => IsPacket(m, InstanceSkillsPoe2.FinishChannelId, actor));
        Assert.Equal($"01CC{actor:X8}00000000000000FFFF00", Convert.ToHexString(finish));
    }

    [Fact]
    public void Tapping_Cyclone_finishes_once_even_if_the_key_release_also_arrives()
    {
        var session = Enter(cyclone: true);
        var start = session.Handle(UseAttack, 0);
        Assert.Single(start, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, session.PlayerId));
        Assert.DoesNotContain(start, m => IsPacket(m, InstanceSkillsPoe2.FinishChannelId, session.PlayerId));
        var released = session.Handle(ButtonUp, 0.01);
        Assert.Null(session.HeldSkillId);
        Assert.DoesNotContain(released.Concat(session.Tick(0.10)), m => IsPacket(m, InstanceSkillsPoe2.FinishChannelId, session.PlayerId));
        AssertSingleFinish(session.Tick(1), session.PlayerId);
        Assert.DoesNotContain(session.Handle(KeyUp, 1.01).Concat(session.Tick(2)),
            m => IsPacket(m, InstanceSkillsPoe2.FinishChannelId, session.PlayerId));
    }

    [Fact]
    public void Holding_Cyclone_repeats_without_restarting_and_only_its_own_key_ends_it()
    {
        var session = Enter(cyclone: true);
        int mana = session.PlayerMana;
        var start = session.Handle(UseAttack, 0);
        Assert.Equal(mana - 11, session.PlayerMana); // Level 14 + 5 from Echo: 2737 mana a minute for 242 ms.
        var otherKey = session.Handle(Convert.FromHexString($"01AD00{Grant:X8}00"), 0.1);
        var repeat = session.Tick(0.35);
        Assert.Equal(AttackId, session.HeldSkillId);
        Assert.True(session.PlayerMana < mana - 11);
        var held = start.Concat(otherKey).Concat(repeat);
        Assert.Single(held, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, session.PlayerId));
        Assert.DoesNotContain(held, m => IsPacket(m, InstanceSkillsPoe2.FinishChannelId, session.PlayerId));
        var released = session.Handle(KeyUp, 0.36);
        Assert.Null(session.HeldSkillId);
        var after = released.Concat(session.Handle(ButtonUp, 0.37)).Concat(session.Tick(1.36)).Concat(session.Tick(2));
        AssertSingleFinish(after, session.PlayerId);
        Assert.DoesNotContain(after, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, session.PlayerId));
    }

    // What a copy (or the player) does from one millisecond to another after SwingAt, every <step> ms: its action starts and
    // channel finishes, its hits, and the mana paid.
    static string Play(InstanceSessionPoe2 session, uint actor, int from, int to, int step = 1, double start = SwingAt)
    {
        var log = new List<string>();
        for (int ms = from; ms <= to; ms += step)
        {
            int mana = session.PlayerMana;
            var sent = session.Tick(start + ms / 1000.0);
            foreach (var m in sent)
                if (IsPacket(m, InstanceSkillsPoe2.FinishChannelId, actor)) log.Add($"{ms} finish");
                else if (IsPacket(m, InstanceSkillsPoe2.ActionStartedId, actor)) log.Add($"{ms} start");
                else if (IsPacket(m, InstanceSkillsPoe2.ActionHitId, actor)) log.Add($"{ms} hit");
            if (session.PlayerMana < mana) log.Add($"{ms} pay {mana - session.PlayerMana}");
        }
        return string.Join(", ", log);
    }

    [Fact]
    public void The_copy_does_not_start_a_channel_on_an_absent_boss_and_resumes_when_it_returns()
    {
        var session = Enter(cyclone: true, boss: true);
        uint actor = Summon(session);
        session.MakeUntargetable(0, 1, SwingAt);
        Assert.Empty(Play(session, actor, 0, 999));
        Assert.Contains("start", Play(session, actor, 1000, 1500));
    }

    [Fact]
    public void An_intermission_during_the_copys_swing_cancels_contact_and_ends_the_channel_after_its_minimum()
    {
        var session = Enter(cyclone: true, boss: true);
        uint actor = Summon(session);
        Assert.Equal("0 start, 0 pay 11", Play(session, actor, 0, 50));
        session.MakeUntargetable(0, 3, SwingAt + .05);
        Assert.Equal("243 pay 11, 485 pay 11, 728 finish", Play(session, actor, 51, 1300));
    }

    // The 800 ms sword at +230% makes a stroke of 242.4 ms, which costs 2737 / 60 * 0.2424 = 11.06 mana and strikes at its
    // middle. 230% of a stroke's time, 557.6 ms, is the least a channel lasts: its third stroke is the first that may be its last.
    [Fact]
    public void The_copys_Cyclone_is_one_channel_paid_and_striking_every_stroke_while_its_target_stays()
    {
        var session = Enter(cyclone: true, life: 100_000);
        uint actor = Summon(session);
        Assert.Equal("0 start, 0 pay 11, 122 hit, 243 pay 11, 364 hit, 485 pay 11, 607 hit, 728 pay 11, 849 hit, 970 pay 11, 1091 hit, 1213 pay 11",
            Play(session, actor, 0, 1300));
    }

    [Theory]
    [InlineData("dead", 300, "0 start, 0 pay 11, 122 hit, 243 pay 11", "485 pay 11, 728 finish")]
    [InlineData("gone", 300, "0 start, 0 pay 11, 122 hit, 243 pay 11", "485 pay 11, 728 finish")]
    [InlineData("out of reach", 300, "0 start, 0 pay 11, 122 hit, 243 pay 11", "485 pay 11, 728 finish")]
    [InlineData("behind the wall", 300, "0 start, 0 pay 11, 122 hit, 243 pay 11", "485 pay 11, 728 finish")]
    [InlineData("dead", 800, "0 start, 0 pay 11, 122 hit, 243 pay 11, 364 hit, 485 pay 11, 607 hit, 728 pay 11", "970 finish")]
    [InlineData("gone", 800, "0 start, 0 pay 11, 122 hit, 243 pay 11, 364 hit, 485 pay 11, 607 hit, 728 pay 11", "970 finish")]
    public void The_copys_Cyclone_ends_with_the_stroke_after_its_target_is_lost_but_not_before_its_minimum(string how, int at, string before, string after)
    {
        // A wall south of the line between the copy at 209, 200 and its target.
        var session = Enter(cyclone: true, life: 100_000, walkable: (x, y) => x != 212 || y is < 201 or > 206);
        uint actor = Summon(session);
        Assert.Equal(before, Play(session, actor, 0, at));
        double now = SwingAt + at / 1000.0;
        if (how == "dead") Assert.NotEmpty(session.DamageMonsterQuietly(0, 200_000, now).ToList());
        else session.MonsterWalkOf(0).Place(how switch { "gone" => (260, 200), "out of reach" => (235, 200), _ => (214, 204) }, now);
        int life = session.MonsterLife(0);
        // It walks to a target it still sees and starts again there.
        Assert.Equal(after, Play(session, actor, at + 1, how is "dead" or "gone" ? 2000 : 760));
        Assert.Equal(life, session.MonsterLife(0));
    }

    [Theory]
    [InlineData("swap", 100, "0 start, 0 pay 11")]
    [InlineData("swap", 300, "0 start, 0 pay 11, 122 hit, 243 pay 11")]
    [InlineData("recast", 300, "0 start, 0 pay 11, 122 hit, 243 pay 11")]
    public void Dismissing_the_copy_finishes_its_Cyclone_once_and_nothing_more_is_paid_or_struck(string how, int at, string before)
    {
        var session = Enter(cyclone: true, life: 100_000);
        uint actor = Summon(session);
        double now = SwingAt + at / 1000.0;
        // The second cast takes a second and its copy replaces this one.
        if (how == "recast") session.Handle(Cast, now - 0.9995);
        Assert.Equal(before, Play(session, actor, 0, at));
        int life = session.MonsterLife(0), mana = session.PlayerMana;
        var dismissed = how == "swap" ? session.Handle(Swap, now) : session.Tick(now + 0.001);
        AssertSingleFinish(dismissed, actor);
        Assert.NotEqual(actor, session.ReflectionId);
        // The next copy rises before it acts: 0.81 s with its entrance on 1.0, less on 0.5.5.
        Assert.Equal("", Play(session, actor, at + 2, at + (int)(1000 * InstanceSessionPoe2.MinionRiseSeconds) - 5));
        Assert.Equal(life, session.MonsterLife(0));
        Assert.True(session.PlayerMana >= mana);
    }

    [Fact]
    public void A_copy_with_another_attack_ends_its_Cyclone_after_the_minimum_and_uses_that()
    {
        var session = Enter(life: 100_000, table: new([Reflection, Cyclone, Perforate], []),
            gems: [Poe2Gems.Encode(Cyclone.Row, 14, 0), Poe2Gems.Encode(Perforate.Row, 14, 1)]);
        uint actor = Summon(session);
        Assert.Equal("0 start, 0 pay 11, 122 hit, 243 pay 11, 364 hit, 485 pay 11, 607 hit", Play(session, actor, 0, 727));
        var sent = session.Tick(SwingAt + 0.728);
        AssertSingleFinish(sent, actor);
        var next = Assert.Single(sent, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, actor));
        Assert.Equal(InstanceSkillsPoe2.ActionStarted(actor, 209, 200, 214, 200, GameServer.Core.Protocol.Poe2Build.Is100 ? 0x86010000u : AttackId + 1, 0x400, session.MonsterId(0)), next);
        Assert.True(sent.ToList().FindIndex(m => IsPacket(m, InstanceSkillsPoe2.FinishChannelId, actor)) < sent.ToList().IndexOf(next));
    }

    static Poe2Gems.Gem WithManaPerMinute(int mana) =>
        Cyclone with { Levels = [.. Cyclone.Levels.Select(l => l with { Combat = l.Combat! with { ManaPerMinute = mana } })] };

    [Fact]
    public void The_copys_Cyclone_ends_when_the_owner_cannot_pay_its_next_stroke()
    {
        // 26.3 mana a stroke of the character's 64: two of them.
        var session = Enter(life: 100_000, copied: WithManaPerMinute(6500));
        uint actor = Summon(session);
        Assert.Equal("0 start, 0 pay 26, 122 hit, 243 pay 26, 364 hit, 485 finish", Play(session, actor, 0, 1300));
    }

    // Frames of 33 ms find each stroke over late: the next one still starts where it ended. After a longer gap it starts
    // when it is found.
    [Fact]
    public void The_copys_strokes_keep_their_rate_between_frames()
    {
        var session = Enter(cyclone: true, life: 100_000);
        uint actor = Summon(session);
        Assert.Equal("0 start, 0 pay 11, 132 hit, 264 pay 11, 396 hit, 495 pay 11, 627 hit, 759 pay 11, 858 hit", Play(session, actor, 0, 930, step: 33));
        // The fourth stroke ends at 969.7: found at 1100, the next one strikes 121.2 ms later.
        Assert.Equal("1100 pay 11, 1222 hit", Play(session, actor, 1100, 1300));
    }

    static readonly Poe2Supports.Support RapidAttacks = new(4127, "Rapid Attacks I", "RapidAttacksIPlayer", 1, 1, ["Attack"], [], [], false, false,
        [new(1, 100, new Dictionary<string, int> { ["attack_speed_+%"] = 15 })]);
    static readonly Poe2Supports.Support Efficiency = new(4037, "Efficiency I", "EfficiencyIPlayer", 1, 1, [], [], [], false, false,
        [new(1, 100, new Dictionary<string, int> { ["support_inspiration_cost_+%_final"] = -30 })]);

    // Cyclone (or a variant of it) at level 14 in the first slot with this support in its first socket.
    static InstanceSessionPoe2 EnterSupported(Poe2Gems.Gem gem, Poe2Supports.Support data)
    {
        var support = new Poe2Gems.Gem("Metadata/Items/Gems/SupportGem", data.Row, data.Name, 7000, 227, 327, 1, Poe2Gems.SupportKind, 1, 100, 0, 0,
            new(627, data.Effect, 4127, null, null), [new(1, 23127, [29127], new(0, 0, [new(0, 0)]))], GemType: 1);
        return Enter(life: 100_000, gems: [Poe2Gems.Encode(gem.Row, 14, 0), Poe2Gems.EncodeSupport(support.Row, 1, 0, 0)],
            table: Poe2Gems.WithSupports(new([Reflection, gem, support], []), new([data], [new(gem.Row, gem.Effect.Id, CycloneTypes, [], false)])));
    }

    // 15% faster strokes (+279% as the client's whole percent) take 211.1 ms and the cost a minute rises by the same 15%:
    // 11.07 mana. Without the skill's flag the cost a minute stays: 9.6. Efficiency takes 30% off: 7.7.
    [Theory]
    [InlineData("speed", true, "0 start, 0 pay 11, 106 hit, 212 pay 11")]
    [InlineData("speed", false, "0 start, 0 pay 9, 106 hit, 212 pay 10")]
    [InlineData("efficiency", true, "0 start, 0 pay 7, 122 hit, 243 pay 8")]
    public void A_stroke_costs_the_same_at_any_attack_speed_and_less_with_a_cost_support(string with, bool scales, string expected)
    {
        var set = Cyclone.Effect.Sets![0];
        var flags = set.Flags.Where(f => scales || f != "attack_speed_modifiers_apply_to_over_time_cost").ToArray();
        var session = EnterSupported(Cyclone with { Effect = Cyclone.Effect with { Sets = [set with { Flags = flags }] } },
            with == "speed" ? RapidAttacks : Efficiency);
        Assert.Equal(expected, Play(session, Summon(session), 0, 243));
    }

    [Fact]
    public void Taking_a_support_out_finishes_the_copys_Cyclone_before_its_new_skill_record_and_starts_it_again()
    {
        // 7.6 mana a stroke with the support, 10.9 without: the new channel does not owe the old one's fraction.
        var session = EnterSupported(WithManaPerMinute(2699), Efficiency);
        uint actor = Summon(session);
        Assert.Equal("0 start, 0 pay 7, 122 hit", Play(session, actor, 0, 200));
        uint slot = session.SkillSlots.Single(s => s.Item.TypeHash == Cyclone.Hash).Id;
        session.Handle(Convert.FromHexString(Poe2Build.Is100 ? $"0038000000003F{slot:X8}0000000000FF0000" : $"0039000000003F{slot:X8}00000000FF0000"), SwingAt + 0.2);
        var skill = Assert.Single(session.PlayerSkills, s => s.Id == AttackId);
        Assert.Null(skill.Supports);
        int mana = session.PlayerMana;
        var sent = session.Tick(SwingAt + 0.243).ToList();
        AssertSingleFinish(sent, actor);
        Assert.Equal(mana - 10, session.PlayerMana);
        int finish = sent.FindIndex(m => IsPacket(m, InstanceSkillsPoe2.FinishChannelId, actor));
        int record = sent.FindIndex(m => m.SequenceEqual(InstanceGemsPoe2.ActorSkills(actor, [skill], [])));
        int start = sent.FindIndex(m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, actor));
        Assert.True(0 <= finish && finish < record && record < start, $"{finish} {record} {start}");
        Assert.Equal("365 hit, 486 pay 11", Play(session, actor, 244, 500));
    }

    // 2599 mana a minute is 10.5 a stroke: the half point goes to the next stroke of the same channel, not to the next channel.
    [Fact]
    public void The_owners_Cyclone_pays_each_stroke_and_carries_its_fractions_within_the_channel()
    {
        var session = Enter(life: 100_000, copied: WithManaPerMinute(2599));
        int mana = session.PlayerMana;
        session.Handle(UseAttack, 0);
        Assert.Equal(mana - 10, session.PlayerMana);
        Assert.Equal("122 hit, 243 pay 11, 364 hit, 485 pay 10", Play(session, session.PlayerId, 1, 500, start: 0));
        AssertSingleFinish(session.Handle(ButtonUp, 0.5), session.PlayerId);
        session.Tick(0.9);
        mana = session.PlayerMana;
        session.Handle(UseAttack, 1);
        Assert.Equal(mana - 10, session.PlayerMana);
    }

    [Fact]
    public void The_mana_a_minute_is_read_from_the_gem_table()
    {
        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, """
                {"skills": [{"id": "Cyclone", "row": 5360, "name": "Cyclone", "hash": 1, "skillGemsRow": 2, "gemEffectsRow": 3, "colour": 4,
                  "kind": "skill", "minLevel": 15, "strength": 50, "dexterity": 50, "intelligence": 0,
                  "effect": {"row": 579, "id": "CyclonePlayer", "hash": 4, "activeSkill": "cyclone", "skillName": "Cyclone"},
                  "levels": [[1, 20441, [25896], {"attackMs": 0, "reach": 0, "hits": [[0, 0]], "manaPerMinute": 438}],
                             [2, 20442, [25897], {"attackMs": 0, "reach": 0, "hits": [[0, 0]], "mana": 5}]]}], "uncut": []}
                """);
            var levels = Poe2Gems.Load(path).FindRow(5360)!.Levels;
            Assert.Equal([(438, 0), (0, 5)], levels.Select(l => (l.Combat!.ManaPerMinute, l.Combat.Mana)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Releasing_Perforate_does_not_send_a_channel_finish()
    {
        var session = Enter();
        var start = session.Handle(UseAttack, 0);
        Assert.Single(start, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, session.PlayerId));
        var released = session.Handle(ButtonUp, 0.01);
        Assert.DoesNotContain(start.Concat(released).Concat(session.Tick(1)),
            m => IsPacket(m, InstanceSkillsPoe2.FinishChannelId, session.PlayerId));
    }

    static void AssertStances(InstanceSessionPoe2 session, IEnumerable<byte[]> messages, string current, string one, string two)
    {
        var hands = Assert.Single(messages, m => IsPacket(m, InstanceSkillsPoe2.WeaponRecordsId, session.PlayerId));
        var reader = new LoginReader(hands.AsSpan(13));
        Assert.Equal(Poe2Build.Is100 ? (byte)1 : (byte)0, reader.U8());
        foreach (string stance in new[] { current, one, two })
        {
            reader.U16(); // Main and off hand types.
            Assert.Equal(Poe2Build.Is100 ? stance : "", reader.WStr());
        }
        Assert.False(reader.Short);
        Assert.Equal(hands.Length - 13, reader.Position);
    }

    [Fact]
    public void Removing_and_re_equipping_Echo_resets_the_stance_even_without_a_clip_table()
    {
        var session = Enter();
        session.PlayerClips = Poe2PlayerClips.Empty;
        var pick = Convert.FromHexString($"002A0000000003{session.Weapon1.Single().Id:X8}000000");
        AssertStances(session, session.Handle(pick, 0.1), "Unarmed", "Unarmed", "");
        var place = Convert.FromHexString("002C00000000030000000000000000000000");
        AssertStances(session, session.Handle(place, 0.2), "TwoHandSword", "TwoHandSword", "");
    }

    [Fact]
    public void Swapping_away_removes_the_copy_and_grant_and_cancels_pending_damage()
    {
        var session = Enter();
        uint actor = Summon(session);
        session.Tick(1.10);
        session.Tick(1.85);
        var changed = session.Handle(Swap, 1.90);
        AssertStances(session, changed, "Unarmed", "TwoHandSword", "Unarmed");
        Assert.Contains(changed, m => m.SequenceEqual(GameServer.Core.Protocol.Poe2Build.Is100
            ? StunPoe2.ActorAnimation(actor, .75f, 470) : InstanceProtocolPoe2.RemoveObject(actor)));
        Assert.Null(session.ReflectionId);
        Assert.DoesNotContain(session.PlayerSkills, s => s.Id == Grant);
        Assert.DoesNotContain(session.Tick(2.35), m => IsPacket(m, InstanceSkillsPoe2.ActionHitId, actor));
        Assert.Equal(1000, session.MonsterLife(0));
        var back = session.Handle(Convert.FromHexString("00FE0000"), 2.4);
        AssertStances(session, back, "TwoHandSword", "TwoHandSword", "");
        Assert.Single(session.PlayerSkills, s => s.Id == Grant);
        Assert.Null(session.ReflectionId);
    }

    [Fact]
    public void Recasting_replaces_the_previous_actor_only_after_the_next_cast_finishes()
    {
        var session = Enter(attack: false);
        uint first = Summon(session);
        session.Handle(Cast, 1.5);
        session.Tick(2.49);
        Assert.Equal(first, session.ReflectionId);
        var changed = session.Tick(2.51);
        uint second = Assert.IsType<uint>(session.ReflectionId);
        Assert.NotEqual(first, second);
        if (GameServer.Core.Protocol.Poe2Build.Is100)
        {
            Assert.Contains(changed, m => m.SequenceEqual(StunPoe2.ActorAnimation(first, .75f, 470)));
            Assert.DoesNotContain(changed, m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(first)));
            session.Tick(2.6);
            Assert.Contains(session.Tick(3.26), m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(first)));
            Assert.Equal(second, session.ReflectionId);
        }
        else Assert.Contains(changed, m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(first)));
        Assert.Single(changed, m => IsPacket(m, InstanceProtocolPoe2.CreateObjectId, second));
    }

    [Fact]
    public void Reflection_uses_its_own_entrance_without_any_foreign_buffs()
    {
        if (!GameServer.Core.Protocol.Poe2Build.Is100) return;
        var session = Enter();
        session.Buffs = new Poe2Buffs([new("spectre_buff", 79, true, 59, 0, false, [])]);
        session.Handle(Cast, 0);
        var created = session.Tick(1.01);
        uint actor = Assert.IsType<uint>(session.ReflectionId);
        var rise = session.Tick(1.10);
        Assert.Contains(rise, m => m.SequenceEqual(StunPoe2.ActorAnimation(actor, .75f, 468)));
        var before = session.Tick(1.80);
        Assert.DoesNotContain(before, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, actor));
        var after = session.Tick(1.82);
        Assert.Contains(after, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, actor));
        Assert.DoesNotContain(created.Concat(rise).Concat(before).Concat(after),
            m => IsPacket(m, InstanceBuffsPoe2.AddBuffId, actor));
        Assert.Empty(session.BuffInstancesShown);
    }

    [Fact]
    public void An_early_swap_cancels_the_pending_entrance_and_removes_the_double_once()
    {
        if (!GameServer.Core.Protocol.Poe2Build.Is100) return;
        var session = Enter();
        uint actor = Summon(session);
        var swap = session.Handle(Swap, 1.02);
        Assert.Contains(swap, m => m.SequenceEqual(StunPoe2.ActorAnimation(actor, .75f, 470)));
        Assert.Null(session.ReflectionId);
        var late = session.Tick(1.1).Concat(session.Tick(1.76)).ToArray();
        Assert.DoesNotContain(late, m => IsPacket(m, StunPoe2.ActorAnimationId, actor)
            || m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(actor)));
        Assert.Single(session.Tick(1.78).Concat(session.Tick(2.5)),
            m => m.SequenceEqual(InstanceProtocolPoe2.RemoveObject(actor)));
    }

    [Fact]
    public void A_swap_during_the_cast_prevents_a_late_spawn()
    {
        var session = Enter();
        session.Handle(Cast, 0);
        session.Handle(Swap, 0.5);
        session.Tick(1.01);
        Assert.Null(session.ReflectionId);
        Assert.DoesNotContain(session.PlayerSkills, s => s.Id == Grant);
    }

    [Fact]
    public void A_regular_Primordial_Blade_does_not_grant_Reflection()
    {
        var session = Enter(unique: false);
        Assert.Null(session.Weapon1.Single().Item.InherentSkill);
        Assert.DoesNotContain(session.PlayerSkills, skill => skill.Id == Grant);
        Assert.DoesNotContain(session.Handle(Cast, 0), m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, session.PlayerId));
        session.Tick(1.01);
        Assert.Null(session.ReflectionId);
    }
}
