using System.Buffers.Binary;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;
using Xunit;

namespace GameServer.Core.Tests;

/// <summary>Unearth through the skill engine: what the client draws its cone from, the cone's own hit and the corpses it uses
/// (1.0.1, live 2026-12-25).</summary>
public class UnearthPoe2Tests
{
    const uint First = InstanceGemsPoe2.FirstGemSkillId;

    static ushort Id(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m);

    // A click at the ground: the key is let go at once, so there is one cast.
    static List<byte[]> Click(InstanceSessionPoe2 s, int dx, int dy, double now) =>
        [.. s.Handle(Convert.FromHexString("01A500" + First.ToString("X8") + "0400FF00" + dx.ToString("X8") + dy.ToString("X8")), now),
            .. s.Handle(InstanceCombatPoe2Tests.Release, now)];

    static List<byte[]> Run(InstanceSessionPoe2 s, double from, double to)
    {
        var sent = new List<byte[]>();
        for (double t = from; t <= to; t += 0.033) sent.AddRange(s.Tick(t));
        return sent;
    }

    // Unearth as gems.json has it on 1.0.1, its damage made visible.
    static Poe2Gems.Gem Unearth(int castMs = 950)
    {
        var g = SpellsPoe2Tests.SpellGem("UnearthPlayer", ["Spell", "Physical", "Duration", "Area", "Minion", "Hit"], castMs,
            [new("UnearthPlayer", ["is_area_damage"], new()
            {
                ["unearth_base_cone_speed_multiplier"] = 50, ["active_skill_base_area_of_effect_radius"] = 60, ["bone_cone_angle"] = 40,
            }, new() { ["spell_minimum_base_physical_damage"] = 40, ["spell_maximum_base_physical_damage"] = 60 })]);
        return g with { Effect = g.Effect with { Minion = true } };
    }

    [Fact]
    public void Unearth_hits_the_monsters_in_its_cone_once()
    {
        // In the cone near and far, beside it, behind the player and past its 55 cells.
        var s = SpellsPoe2Tests.InWorld(Unearth(), 1000, (215, 200), (245, 210), (230, 230), (180, 200), (265, 200));
        Click(s, 30, 0, 0);
        Run(s, 0.033, 3);
        Assert.InRange(1000 - s.MonsterLife(0), 40, 60);
        Assert.InRange(1000 - s.MonsterLife(1), 40, 60);
        Assert.Equal([1000, 1000, 1000], new[] { 2, 3, 4 }.Select(s.MonsterLife));
    }

    [Fact]
    public void Unearths_action_starts_where_the_player_stands()
    {
        var s = SpellsPoe2Tests.InWorld(Unearth(), 1000, (215, 200));
        Assert.Contains(InstanceSkillsPoe2.ActionStarted(s.PlayerId, 200, 200, 260, 200, First, 0x0400 | InstanceSkillsPoe2.InPlaceFlag),
            Click(s, 60, 0, 0));
    }

    [Fact]
    public void Unearths_record_carries_what_the_client_draws_its_cone_from()
    {
        var stats = InstanceGemsPoe2.Skill(Unearth(), 1, 0)!.RecordStats ?? [];
        (uint, int)[] cone = [(0x42b6, 60), (0x42b7, 60), (0x461f, 40), (0x471b, 50)];
        if (Poe2Build.Is101) Assert.All(cone, c => Assert.Contains(c, stats));
        else Assert.All(cone, c => Assert.DoesNotContain(c, stats));
    }

    [Fact]
    public void A_held_unearth_is_cast_again_when_its_action_ends()
    {
        var s = SpellsPoe2Tests.InWorld(Unearth(), 1000, (215, 200));
        s.Handle(Convert.FromHexString("01A500" + First.ToString("X8") + "0400FF00" + 30.ToString("X8") + "00000000"), 0);
        Run(s, 0.033, 1.8);
        Assert.InRange(1000 - s.MonsterLife(0), 80, 120);       // two casts of 0.95 s, each 40-60
    }

    [Fact]
    public void Unearth_uses_up_every_corpse_its_cone_reaches()
    {
        // Twelve monsters its hit kills in the cone, one past the raise's own 50 cells but within the hit's 55; at most as many
        // constructs as the limit.
        var gem = Unearth();
        int[] gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        var table = new Poe2Gems([gem], []);
        const string zombie = "Metadata/Monsters/Zombies/CourtGuardZombieUnarmed";
        var crawler = new Poe2Monsters.Variety(Poe2Monsters.UnearthMinion, 1706, [.. MonsterObjectPoe2.BaseComponents], AttackSpeed: 1000,
            MaximumAttackDistance: 6, MovementSpeed: 30, MaxAgroRange: 40);
        var s = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 200, Skills: [.. InstanceGemsPoe2.Skills(table, gems)]),
            monsters: [.. Enumerable.Range(0, 11).Select(i => 212 + 3 * i).Append(253).Select(x => new Poe2Monster(zombie, 1736, 2,
                new MonsterObjectPoe2(x, 200, 1, MonsterObjectPoe2.BaseComponents), new Poe2Monsters.Variety(zombie, 1736, [], ObjectSize: 3)))],
            random: new Random(1), gems: gems, gemTable: table,
            minion: new Poe2Monster(crawler.Id, 1706, 2, new MonsterObjectPoe2(0, 0, 40, MonsterObjectPoe2.BaseComponents,
                Skills: [new(ActorSkillsPoe2.FirstSkillId, 21391, 26777)]), crawler, null, new Poe2Monsters.Attack(1, 1, 1000, 6, 21391, 26777)));
        s.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);

        Click(s, 30, 0, 0);
        var sent = Run(s, 0.033, 3);

        var removed = sent.Where(m => Id(m) == InstanceProtocolPoe2.RemoveObjectId).Select(m => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2))).ToHashSet();
        Assert.All(Enumerable.Range(0, 12), i => Assert.Contains(s.MonsterId(i), removed));
        Assert.Equal(InstanceSessionPoe2.MinionLimit, sent.Count(m => Id(m) == InstanceProtocolPoe2.CreateObjectId));
    }
}
