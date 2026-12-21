using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>PoE2 monsters that wait hidden and emerge near the player, and the aggro step of the Transitionable
/// (PORTING-POE2.md, wave 80).</summary>
public class MonsterEmergePoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    const uint First = 0x1001;
    const string Larva = "Metadata/Monsters/HuhuGrub/HuhuGrubLarvaeEmerge1", Ranged = "Metadata/Monsters/HuhuGrub/HuhuGrubLarvaeRanged1",
        Drowned = "Metadata/Monsters/Zombies/Lumberjack/LumberingDrownedUnarmed";

    // monster-emerge.json's entries for the Mud Burrow's larvae and a Clearfell drowned (scripts/re/poe2/monster_emerge.py).
    static readonly Poe2MonsterEmerge.Entry LarvaEntry = new("Emerge", 16641, 0x101, Hidden: true, Via: "transitionable",
        Clip: "mobile_emerge_01_roof", EmergeMs: 567);
    static readonly Poe2MonsterEmerge.Entry RangedEntry = new("Emerge", 16641, 0x101, Hidden: false, Via: "state", State: "multistage",
        Clip: "mobile_burrow_01_emerge", EmergeMs: 276);
    static readonly Poe2MonsterEmerge.Entry AggroEntry = new(Via: "aggro", OnTransition: true);

    static readonly string[] WithTransitionable = [.. MonsterObjectPoe2.BaseComponents, "Transitionable"];
    static readonly string[] WithStateMachine = [.. MonsterObjectPoe2.BaseComponents, "StateMachine"];

    static Poe2Monster Monster(string id, int x, string[] components, Poe2MonsterEmerge.Entry? entry, IReadOnlyList<string>? states = null)
    {
        var variety = new Poe2Monsters.Variety(id, 260, components, states?.ToArray(), AttackSpeed: 1000, MaximumAttackDistance: 4,
            MovementSpeed: 7, MaxAgroRange: 40);
        var attack = new Poe2Monsters.Attack(5, 5, 1000, 4, 21391, 26777);
        return new Poe2Monster(id, 260, 3, new MonsterObjectPoe2(x, 200, 20, components, SharedStates: states), variety, null, attack)
        {
            Emerge = entry,
        };
    }

    // The player at (200, 200); the monsters act from time 0.
    static InstanceSessionPoe2 InWorld(params Poe2Monster[] monsters)
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: WarriorSkills),
            monsters: monsters, random: new Random(1));
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    [Fact]
    public void A_hidden_monster_far_away_waits_out_of_reach()
    {
        var session = InWorld(Monster(Larva, 260, WithTransitionable, LarvaEntry));

        Assert.Empty(session.Tick(0));
        Assert.Empty(session.Tick(5));
        Assert.True(session.IsWaitingToEmerge(0));
        Assert.Equal(0, session.MonsterLife(0));      // nothing can hit it, and it is not a corpse
    }

    [Fact]
    public void A_boss_created_hidden_rises_once_when_its_fight_starts_and_an_immobile_one_does_not_walk()
    {
        // MudBurrowerHeadBoss.ot: create_untransitioned DisableRendering, on_transition EnableRendering, Emerge3, immobile.
        string[] components = [.. MonsterObjectPoe2.BaseComponents, "StateMachine", "Transitionable"];
        var entry = new Poe2MonsterEmerge.Entry("Emerge3", 9114, 9114, Hidden: true, Via: "transitionable", EmergeMs: 1173);
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: [Monster(Act1BossScripts.Devourer, 235, components, entry, ["boss_life_bar", "first_aggro", "dead"])], random: new Random(1));
        session.OverrideBoss(Act1BossScripts.Devourer, Act1BossScripts.DevourerScript);
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);

        var sent = new List<byte[]>();
        for (double t = 0; t < 8; t += 0.1) sent.AddRange(session.Tick(t));

        Assert.True(session.BossFighting(0));
        var rise = InstanceSkillsPoe2.ActionStarted(First, 235, 200, 235, 200, 0x2000239A, InstanceSessionPoe2.MonsterActionFlags);
        var step = InstanceProgressionPoe2.ComponentUpdate(First, 13, [2]);
        Assert.Single(sent, m => m.SequenceEqual(rise));
        Assert.Single(sent, m => m.SequenceEqual(step));
        Assert.DoesNotContain(sent, m => m[0] == 0x00 && m[1] == 0x64);
    }

    [Fact]
    public void Its_creation_blob_keeps_the_waiting_state()
    {
        var larva = Monster(Larva, 210, WithTransitionable, LarvaEntry);
        var session = InWorld(larva);

        var create = session.EnterWorld().Single(m => m[0] == 0x02 && m[1] == 0xf7 && m.AsSpan(2, 4).SequenceEqual(new byte[] { 0, 0, 0x10, 0x01 }));

        // Transitionable 1, the last component before the tasks byte: create_untransitioned hides it.
        Assert.Equal(new byte[] { 1, 0 }, create[^2..]);
    }

    [Fact]
    public void Near_the_player_it_starts_its_emerge_action_and_steps_its_transitionable()
    {
        var session = InWorld(Monster(Larva, 215, WithTransitionable, LarvaEntry));

        var rise = session.Tick(0);

        Assert.Equal([
            InstanceSkillsPoe2.ActionStarted(First, 215, 200, 215, 200, 0x20004101, InstanceSessionPoe2.MonsterActionFlags),
            InstanceProgressionPoe2.ComponentUpdate(First, 12, [2]),
        ], rise);
        Assert.Equal("01C8", Convert.ToHexString(rise[0], 0, 2));
        Assert.True(session.HasEmerged(0));
        Assert.Equal(20, session.MonsterLife(0));
    }

    [Fact]
    public void It_fights_only_once_its_clip_has_played()
    {
        var session = InWorld(Monster(Larva, 203, WithTransitionable, LarvaEntry));
        session.Tick(0);                                       // rises: busy for max(1 s, 0.567 + 0.3 s)

        Assert.Empty(session.Tick(0.5));
        Assert.Empty(session.Tick(0.99));
        var swing = session.Tick(1.0);
        Assert.Equal(InstanceSkillsPoe2.ActionStarted(First, 203, 200, 200, 200, ActorSkillsPoe2.FirstSkillId,
            InstanceSessionPoe2.MonsterActionFlags, InstanceSessionPoe2.DefaultPlayerId, InstanceSessionPoe2.ActionSequence(1)),
            MonsterAiPoe2Tests.SwingAtPlayer(swing));
    }

    [Fact]
    public void It_does_not_rise_before_the_monsters_act()
    {
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Skills: WarriorSkills),
            monsters: [Monster(Larva, 210, WithTransitionable, LarvaEntry)], random: new Random(1));
        session.Handle(AreaGenerated, 0);

        Assert.Empty(session.Tick(1));
        Assert.Equal(2, session.Tick(InstanceSessionPoe2.ArrivalSeconds).Count);
    }

    [Fact]
    public void A_lurking_monster_waits_visible_and_hittable_and_rises_with_its_state_set()
    {
        var session = InWorld(Monster(Ranged, 260, WithStateMachine, RangedEntry, ["multistage", "generic1"]),
            Monster(Ranged, 210, WithStateMachine, RangedEntry, ["multistage", "generic1"]));

        Assert.Equal(20, session.MonsterLife(0));             // waiting, but a target
        var rise = session.Tick(1);                           // the second one is near

        var states = new MonsterObjectPoe2(0, 0, 20, WithStateMachine, SharedStates: ["multistage", "generic1"])
            .WithState("multistage", 1).StateMachineData();
        Assert.Equal([
            InstanceSkillsPoe2.ActionStarted(First + 1, 210, 200, 210, 200, 0x20004101, InstanceSessionPoe2.MonsterActionFlags),
            InstanceProgressionPoe2.ComponentUpdate(First + 1, 12, states),
        ], rise);
        Assert.True(session.IsWaitingToEmerge(0));
        Assert.True(session.HasEmerged(1));
    }

    [Fact]
    public void An_aggro_variety_steps_its_transitionable_when_it_aggroes()
    {
        var session = InWorld(Monster(Drowned, 230, WithTransitionable, AggroEntry));

        var first = session.Tick(0);

        Assert.Contains(InstanceProgressionPoe2.ComponentUpdate(First, 12, [2]), first);
        Assert.Contains(first, m => m[0] == 0x00 && m[1] == 0x64);   // and chases
        Assert.False(session.IsWaitingToEmerge(0));
        Assert.DoesNotContain(session.Tick(1), m => m[0] == 0x02 && m[1] == 0xf9);   // once
    }

    [Fact]
    public void Monsters_without_an_entry_are_as_before()
    {
        var session = InWorld(Monster(Larva, 215, WithTransitionable, null));

        Assert.DoesNotContain(session.Tick(0), m => m.AsSpan(0, 2).SequenceEqual(new byte[] { 0x02, 0xf9 }));
        Assert.False(session.IsWaitingToEmerge(0));
        Assert.Equal(20, session.MonsterLife(0));
    }

    [Fact]
    public void The_table_loads_and_marks_the_varieties()
    {
        string path = Path.Combine(Path.GetTempPath(), $"monster-emerge-{Guid.NewGuid():n}.json");
        File.WriteAllText(path, """
            {
             "Metadata/Monsters/HuhuGrub/HuhuGrubLarvaeEmerge1": {"action": "Emerge", "hash16": 16641, "skillId": 257, "hidden": true,
              "via": "transitionable", "onTransition": false, "clip": "mobile_emerge_01_roof", "emergeMs": 567},
             "Metadata/Monsters/Zombies/Lumberjack/LumberingDrownedUnarmed": {"via": "aggro", "onTransition": true}
            }
            """);
        try
        {
            var table = Poe2MonsterEmerge.Load(path);
            Assert.Equal(2, table.Count);
            Assert.Equal(LarvaEntry, table.Find(Larva.ToUpperInvariant()));
            Assert.True(table.Find(Larva)!.Emerges);
            Assert.False(table.Find(Drowned)!.Emerges);
            Assert.Equal(1.0, table.Find(Larva)!.RiseSeconds);
            Assert.Equal(0x20004101u, table.Find(Larva)!.ActionId);   // HASH16 with bit 29, not the table's 0x101
            Assert.Equal(3.62, new Poe2MonsterEmerge.Entry("Emerge", 16641, 0x101, EmergeMs: 3320).RiseSeconds, 3);

            var marked = table.Apply([Monster(Larva, 1, WithTransitionable, null), Monster("Metadata/Monsters/Other", 2, WithTransitionable, null)]);
            Assert.Equal(LarvaEntry, marked[0].Emerge);
            Assert.Null(marked[1].Emerge);
            Assert.Equal(0, Poe2MonsterEmerge.Load(path + ".missing").Count);
        }
        finally { File.Delete(path); }
    }
}
