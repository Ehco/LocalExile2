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
            CastMs: 1000, Types: CycloneTypes),
        [new(14, 20740, [26475], new(0, 0, [new(0, 24, Flags: Poe2Gems.HitFlags.Area)], Mana: 3, AttackSpeed: 230)),
         new(19, 20745, [26480], new(0, 0, [new(0, 24, Flags: Poe2Gems.HitFlags.Area)], Mana: 5, AttackSpeed: 230))],
        SkillTypes: CycloneTypes, Weapons: [3, 8]);

    const uint AttackId = InstanceGemsPoe2.FirstGemSkillId;
    static readonly byte[] UseAttack = Convert.FromHexString($"01A500{AttackId:X8}0400FF000000000E00000000");
    static readonly byte[] ButtonUp = Convert.FromHexString("01AC00");
    static readonly byte[] KeyUp = Convert.FromHexString($"01AD00{AttackId:X8}00");

    readonly Poe2Uniques _previous = Poe2Uniques.Current;
    public ReflectionPoe2Tests() => Poe2Uniques.Current = new([Echo]);
    public void Dispose() => Poe2Uniques.Current = _previous;

    static InstanceSessionPoe2 Enter(bool unique = true, bool attack = true, bool cyclone = false)
    {
        var sword = new SavedItem(3, 0, 0, Blade.Hash, 1, ItemLevel: 90);
        if (unique) sword = sword with
        {
            Rarity = (byte)ItemRarity.Unique, Name = [2584912558u], Implicits = [new(28411, [1]), new(61743, [1])],
            Mods = [new(50460, [5]), new(8337, [150])],
        };
        var gem = cyclone ? Cyclone : Perforate;
        var table = new Poe2Gems([Reflection, gem], []);
        int[] gems = attack ? [Poe2Gems.Encode(gem.Row, 14, 0)] : [];
        var player = new PlayerObjectPoe2(200, 200, 58, Mana: 40, ClassRow: 1, Skills: InstanceGemsPoe2.Skills(table, gems));
        var target = new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
            new MonsterObjectPoe2(214, 200, 1000, MonsterObjectPoe2.BaseComponents));
        var session = new InstanceSessionPoe2(player, monsters: [target], random: new Random(1), gems: gems, gemTable: table,
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Blade.Id] = Blade }, items: [sword], skillSlots: [(int)Grant]);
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
        var first = Load([new(3, 0, 0, Blade.Hash, 1, Rarity: 3, Name: [2584912558u], Craft: new(Sockets: [ruby, 0])),
            new(1, 0, 0, support, 1, GemExperience: 2)]);
        uint id = first.Weapon1.Single().Id;
        Assert.Empty(first.Handle(Click(false, id), 0));
        Assert.Null(first.Held);
        first.Handle(Convert.FromHexString("002A000000000100000001000000"), 0);
        Assert.Empty(first.Handle(Click(true, id, 1), 0));
        Assert.Empty(first.Handle(Click(true, id, 0, 5), 0));
        Assert.NotEmpty(first.Handle(Click(true, id), 0));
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
            Assert.All(nested.Sockets, socket => Assert.Equal(new ItemSocket(SocketColour.White), socket));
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
            InstanceGemsPoe2.FirstGemSkillId, 0x400, session.MonsterId(0))));
        Assert.Equal(mana - 27, session.PlayerMana);
        Assert.Equal(1000, session.MonsterLife(0));
        Assert.Contains(session.Tick(2.35), m => IsPacket(m, InstanceSkillsPoe2.ActionHitId, actor));
        // Perforate level 14 + 5 from Echo, 134% of the weapon's 160–298 at first contact.
        Assert.InRange(1000 - session.MonsterLife(0), 214, 399);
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
        Assert.Equal(mana - 5, session.PlayerMana); // Level 14 + 5 from Echo.
        var otherKey = session.Handle(Convert.FromHexString($"01AD00{Grant:X8}00"), 0.1);
        var repeat = session.Tick(0.35);
        Assert.Equal(AttackId, session.HeldSkillId);
        Assert.True(session.PlayerMana < mana - 5);
        var held = start.Concat(otherKey).Concat(repeat);
        Assert.Single(held, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, session.PlayerId));
        Assert.DoesNotContain(held, m => IsPacket(m, InstanceSkillsPoe2.FinishChannelId, session.PlayerId));
        var released = session.Handle(KeyUp, 0.36);
        Assert.Null(session.HeldSkillId);
        var after = released.Concat(session.Handle(ButtonUp, 0.37)).Concat(session.Tick(1.36)).Concat(session.Tick(2));
        AssertSingleFinish(after, session.PlayerId);
        Assert.DoesNotContain(after, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, session.PlayerId));
    }

    [Fact]
    public void Reflection_finishes_its_own_Cyclone_at_the_end_of_the_swing_without_player_input()
    {
        var session = Enter(cyclone: true);
        uint actor = Summon(session);
        var start = session.Tick(1.85);
        Assert.Single(start, m => IsPacket(m, InstanceSkillsPoe2.ActionStartedId, actor));
        // The 800 ms sword at +230% speed finishes in about 242 ms. Contact is halfway through.
        var contact = session.Tick(2.00);
        Assert.Contains(contact, m => IsPacket(m, InstanceSkillsPoe2.ActionHitId, actor));
        Assert.DoesNotContain(start.Concat(contact), m => IsPacket(m, InstanceSkillsPoe2.FinishChannelId, actor));
        var end = session.Tick(2.11).Concat(session.Tick(2.20));
        AssertSingleFinish(end, actor);
        Assert.DoesNotContain(end, m => IsPacket(m, InstanceSkillsPoe2.FinishChannelId, session.PlayerId));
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
