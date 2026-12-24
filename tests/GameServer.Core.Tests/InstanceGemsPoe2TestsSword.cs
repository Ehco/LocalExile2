using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>SKILL-05: a channelled gem and Echo of Kalandra's copy when a ring that gave the gem's strength comes off.</summary>
[Collection(nameof(Poe2Uniques))]
public class InstanceGemsPoe2TestsSword : IDisposable
{
    const uint Ring1 = 7, AttackId = InstanceGemsPoe2.FirstGemSkillId;

    static readonly Poe2Items.ItemType Blade = new("Metadata/Items/Weapons/TwoHandWeapons/TwoHandSwords/FourTwoHandSwordUnique3",
        2019, "Primordial Blade", 168880640, 2, 4, 90, 4959, ["Base", "LocalStats", "Mods", "AttributeRequirements", "Wieldable", "Weapon", "Quality", "Sockets"],
        ItemClass: 15, Stance: 6, Weapon: new(64, 119, 800, 16, 700), Attack: new(280, 240), Wieldable: 8, ClassName: "Two Hand Sword");
    static readonly Poe2Items.ItemType Ring = new("Metadata/Items/Rings/FourRing1", 2583, "Iron Ring", 3693964635, 1, 1, 1, 36880,
        ["Base", "LocalStats", "Mods", "Sockets"]);
    static readonly Poe2Uniques.Unique Echo = new("Echo of Kalandra", 2584912558, Blade.Id, 54589, "Sword", 90, new(84, 84, 0), "weapon", null, false,
        [new("UniqueGrantsReflection1", 61743, [new("dummy_stat_display_nothing", 1, 1)], Implicit: true)]);

    static readonly Poe2Gems.Gem Reflection = new("Metadata/Items/Gems/SkillGemReflection", 5916, "Reflection", 1251456464, 1488, 1490, 4,
        Poe2Gems.SkillKind, 1, 0, 0, 0, new(9957, "ReflectionPlayer", 318648693, "reflection", "Reflection", Minion: true, CastMs: 1000, Types: ["Spell", "AttackInPlace"]),
        [new(20, 29661, [60203], new(0, 0, [new(0, 0)], MinionLevel: 40))], Weapons: [3, 8]);
    // Level 14 asks for character level 58, and 50 % of each for 57 strength and 57 dexterity.
    static readonly Poe2Gems.Gem Perforate = new("Metadata/Items/Gems/SkillGemPerforate", 5359, "Perforate", 1269817526, 1195, 1181, 4,
        Poe2Gems.SkillKind, 15, 50, 50, 0, new(9489, "PerforatePlayer", 3762652290, "perforate", "Perforate", CastMs: 1000, Types: ["Attack", "Melee", "Area", "Strike"]),
        [new(14, 20734, [26469], new(0, 0, [new(500, 0)], Mana: 1, AttackSpeed: 30))], Weapons: [3, 8]) { RequiredLevels = [(14, 58)] };
    static readonly string[] CycloneTypes = ["Attack", "Melee", "Area", "Movement", "Channel", "UsableWhileMoving"];
    static readonly Poe2Gems.Gem Cyclone = Perforate with
    {
        Effect = new(9490, "CyclonePlayer", 1234568, "cyclone", "Cyclone", CastMs: 1000, Types: CycloneTypes), SkillTypes = CycloneTypes,
        Levels = [new(14, 20740, [26475], new(0, 0, [new(0, 24, Flags: Poe2Gems.HitFlags.Area)], Mana: 1, AttackSpeed: 230))],
    };

    readonly Poe2Uniques _previous = Poe2Uniques.Current;
    public InstanceGemsPoe2TestsSword() => Poe2Uniques.Current = new([Echo]);
    public void Dispose() => Poe2Uniques.Current = _previous;

    // Witch of level 58 with 47 strength and 57 dexterity, and 10 strength on the ring.
    static InstanceSessionPoe2 Enter(Poe2Gems.Gem gem)
    {
        var table = new Poe2Gems([Reflection, gem], []);
        int[] gems = [Poe2Gems.Encode(gem.Row, 14, 0)];
        const ushort node = 0x0f60;
        var passives = new Poe2Passives(new Dictionary<ushort, Poe2Passives.Node> { [node] = new(node, "n", "n", [("base_strength", 0, 40), ("base_dexterity", 0, 50)]) });
        var player = new PlayerObjectPoe2(200, 200, 5000, Mana: 500, ClassRow: 1, Experience: 5700, Skills: InstanceGemsPoe2.Skills(table, gems));
        var session = new InstanceSessionPoe2(player, random: new Random(1), gems: gems, gemTable: table,
            monsters: [new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2, new MonsterObjectPoe2(214, 200, 1000000, MonsterObjectPoe2.BaseComponents))],
            levelStarts: [.. Enumerable.Range(0, 100).Select(i => (uint)i * 100)], passiveNodes: passives, passives: [Poe2Passives.Encode(node, 0)],
            itemTypes: new Dictionary<string, Poe2Items.ItemType> { [Blade.Id] = Blade, [Ring.Id] = Ring },
            mods: new Poe2ModTable([new("Strength1", 200, "Strength", Poe2ModTable.Suffix, 1, 0, ["Strength"], [new Poe2ModTable.ModStat("additional_strength", 1, 50)], [("ring", 1)])]),
            items: [new SavedItem(3, 0, 0, Blade.Hash, 1, ItemLevel: 90) { Rarity = (byte)ItemRarity.Unique, Name = [2584912558u], Implicits = [new(61743, [1])], Mods = [] },
                new SavedItem(Ring1, 0, 0, Ring.Hash, 1, Rarity: 1, Mods: [new SavedMod(200, [10])])]);
        session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        Assert.Equal((58, 57, 57), (session.Level, session.Sheet.Strength, session.Sheet.Dexterity));
        return session;
    }

    static void TakeOffRing(InstanceSessionPoe2 s, double now) => Assert.NotEmpty(s.Handle(Convert.FromHexString("003900" + Ring1.ToString("X8")
        + s.Worn[Poe2Equipment.Ring1Row].Single().Id.ToString("X8") + "00000000" + "FF0000"), now));

    static void PutOnRing(InstanceSessionPoe2 s, double now) =>
        Assert.NotEmpty(s.Handle(Convert.FromHexString("003800" + Ring1.ToString("X8") + "0000000000000000" + "00FF0000"), now));

    static bool Is(byte[] m, ushort id, Func<uint, bool> actor) =>
        m.Length >= 6 && BinaryPrimitives.ReadUInt16BigEndian(m) == id && actor(BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)));

    static readonly byte[] Use = Convert.FromHexString($"01A500{AttackId:X8}0400FF000000000E00000000");

    [Fact]
    public void A_channel_ends_once_when_the_ring_comes_off()
    {
        var session = Enter(Cyclone);
        bool Finished(byte[] m) => Is(m, InstanceSkillsPoe2.FinishChannelId, id => id == session.PlayerId);
        Assert.Contains(session.Handle(Use, 1), m => Is(m, InstanceSkillsPoe2.ActionStartedId, id => id == session.PlayerId));
        double t = 1;
        while (t < 3) Assert.DoesNotContain(session.Tick(t += 0.05), Finished);
        int life = session.MonsterLife(0);
        Assert.True(life < 1000000, "it hits while it is held");

        TakeOffRing(session, t);
        var sent = new List<byte[]>();
        while (t < 6) sent.AddRange(session.Tick(t += 0.05));

        Assert.Single(sent, Finished);
        int mana = session.PlayerMana;
        life = session.MonsterLife(0);
        while (t < 8) Assert.DoesNotContain(session.Tick(t += 0.05), Finished);
        Assert.Equal(life, session.MonsterLife(0));
        Assert.True(session.PlayerMana >= mana);
        Assert.DoesNotContain(session.Handle(Convert.FromHexString("01AC00"), t), Finished);
        Assert.Empty(session.Handle(Use, t + 0.1));
    }

    [Fact]
    public void The_copy_does_not_use_a_gem_its_owner_cannot()
    {
        var session = Enter(Perforate);
        bool Copied(byte[] m) => Is(m, InstanceSkillsPoe2.ActionStartedId, id => id != session.PlayerId && id != session.MonsterId(0));
        session.Handle(Convert.FromHexString("01A500000001050400FF000000001400000000"), 1);
        double t = 1;
        int Swings(double seconds)
        {
            int n = 0;
            for (double end = t + seconds; t < end;) n += session.Tick(t += 0.05).Count(Copied);
            return n;
        }
        Assert.True(Swings(8) > 1, "the copy uses the gem");

        TakeOffRing(session, t);
        Assert.Equal(0, Swings(4));
        PutOnRing(session, t);
        Assert.True(Swings(4) > 0, "and again with the ring");
    }
}
