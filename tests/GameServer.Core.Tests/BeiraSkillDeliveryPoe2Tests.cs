using System.Buffers.Binary;
using GameServer.Core.Accounts;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>How Beira's skills reach the client (live 2026-12-01, her second fight: no wolves rising, no ice shards):
/// her wolf summon wakes one wolf at each contact of raise_freeze_01, which rises (ChangeToStance4, the "raising" beam)
/// and is revived at her revive wave (ChangeToStance2); her ice shards' hit names the volley's detached clone.</summary>
public class BeiraSkillDeliveryPoe2Tests
{
    static readonly byte[] AreaGenerated = Convert.FromHexString("009A003533F5D53A64F181");
    static readonly IReadOnlyList<GrantedSkillPoe2> WarriorSkills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Warrior));
    static readonly Poe2Monsters.LevelStats Level2 = new(2, 20, 10, 10, 0, 0, 0);
    const string Beira = Act1BossScripts.Beira;
    const string Wolf = Act1BossScripts.BeiraWolf;
    const uint BossId = 0x1001;

    // Her melee, the wolf summon and the ice shards as bosses.py writes them (HagBossIceShard's flags from its stat set).
    const string Json = """
        {"bosses": [
         {"id":"Metadata/Monsters/Hags/UrchinHagBoss","row":237,"name":"Beira of the Rotten Pack","areas":[{"area":"G1_2","level":2}],
          "killFlag":"G1_2UrchinHagBossKilled","bar":true,
          "skills":[
           {"effect":1198,"id":"MeleeAtAnimationSpeedUnique","active":"melee","castMs":1000,"levels":[[1,500,600]]},
           {"effect":6225,"id":"GTCarrionCroneWolfSummon","active":"geometry_trigger","castMs":1000,"levels":[[1,510,610]],"animation":"RaiseSpectre","cooldownMs":25000},
           {"effect":6968,"id":"HagBossIceShard","active":"monster_projectile_spell","castMs":1000,"levels":[[1,520,620]],"animation":"Puncture","cooldownMs":6500,
            "stats":{"monster_projectile_variation":1006,"base_number_of_projectiles":13},
            "flags":["base_is_projectile","projectile_uses_contact_position","distribute_projectiles_over_contact_points"]}
          ]}
        ]}
        """;

    static readonly Poe2Bosses Table = Poe2Bosses.Parse(Json);
    static readonly string[] BossStates = ["boss_life_bar", "disable_life_bar", "first_aggro", "dead", "intro", "raising_wolves"];
    static readonly string[] WolfStates = ["raising"];

    // Carrion_Crone.ao's raise_freeze_01 (contacts, stop_beams, revive_wave) and charged_cleave_01 (its first contact);
    // WolfZombie.act's stance5 (the wolves' creation stance: ChangeToStance4 = raise_01) and WolfZombie.ao's clips.
    static readonly Poe2AnimationClips Clips = new(
        new Dictionary<string, Poe2AnimationClips.Variety>
        {
            [Beira] = new(["Metadata/Monsters/Hags/Carrion_Crone.ao"], false, true,
                new Dictionary<string, Poe2AnimationClips.Key>
                {
                    ["RaiseSpectre"] = new([new Poe2AnimationClips.Entry("raise_freeze_01")]),
                    ["Puncture"] = new([new Poe2AnimationClips.Entry("charged_cleave_01")]),
                }, Stance: "stance2"),
            [Wolf] = new(["Metadata/Monsters/Wolves/WolfZombie.ao"], false, true,
                new Dictionary<string, Poe2AnimationClips.Key>
                {
                    ["ChangeToStance4"] = new([new Poe2AnimationClips.Entry("raise_01")]),
                }, Stance: "stance5"),
        },
        new Dictionary<string, Poe2AnimationClips.Rig>
        {
            ["Metadata/Monsters/Hags/Carrion_Crone.ao"] = new("Art/Models/MONSTERS/Hags/rig.amd", new()
            {
                ["raise_freeze_01"] = new(4200, new()
                {
                    ["contact"] = [400, 500, 600, 700, 800], ["stop_tracking"] = [828], ["stop_beams"] = [2424], ["revive_wave"] = [3634],
                }),
                ["charged_cleave_01"] = new(2000, new() { ["contact"] = [1210, 1219, 1228] }),
            }),
            ["Metadata/Monsters/Wolves/WolfZombie.ao"] = new(null, new()
            {
                ["raise_01"] = new(2500),
                ["revive_01"] = new(3000),
            }),
        },
        []);

    static Poe2Monster Monster(string id, ushort row, string[] states, int x, uint life, bool dormant = false)
    {
        var v = new Poe2Monsters.Variety(id, row, [.. MonsterObjectPoe2.BaseComponents, "StateMachine"], SharedStates: states,
            AttackSpeed: 1500, MaximumAttackDistance: 6, MovementSpeed: 30, ObjectSize: 3, MaxAgroRange: 60, AttackEffect: 1,
            AttackLevels: [[1, 500, 600]]);
        var attack = Poe2Monsters.AttackOf(v, Level2);
        IReadOnlyList<GrantedSkillPoe2> skills = Table.Find(id) is { } boss ? Poe2Bosses.SkillsFor(boss, 2, attack) : [Poe2Monsters.Skill(attack!)];
        return new Poe2Monster(id, row, 2, new MonsterObjectPoe2(x, 200, life, v.Components, SharedStates: states, Skills: skills),
            v, Level2, attack) { Dormant = dormant };
    }

    static InstanceSessionPoe2 InWorld(BossMovePoe2 move, int wolves = 0)
    {
        var monsters = new List<Poe2Monster> { Monster(Beira, 237, BossStates, 215, 1000) };
        for (int n = 0; n < wolves; n++) monsters.Add(Monster(Wolf, 386, WolfStates, 215, 50, dormant: true));
        var session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 50000, Skills: WarriorSkills),
            monsters: monsters, random: new Random(1)) { BossTable = Table, AnimationClips = Clips };
        session.OverrideBoss(Beira, new BossScriptPoe2 { Phases = [new BossPhasePoe2("one") { Moves = [move] }] });
        session.Handle(AreaGenerated, -InstanceSessionPoe2.ArrivalSeconds);
        return session;
    }

    static List<(double T, byte[] M)> Run(InstanceSessionPoe2 s, double from, double to, double step = 0.01)
    {
        var sent = new List<(double, byte[])>();
        for (double t = from; t <= to + 1e-9; t += step) foreach (var m in s.Tick(t)) sent.Add((t, m));
        return sent;
    }

    static BossMovePoe2 MoveOf(int phase, string effect) =>
        Act1BossScripts.BeiraScript.Phases[phase].Moves.First(m => m.Effect == effect);

    static bool Is(byte[] m, ushort id) => BinaryPrimitives.ReadUInt16BigEndian(m) == id;
    static uint ObjectOf(byte[] m) => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2));
    // A 0x1c8's skill id and sequence: the trailing u32, u16, u8.
    static uint SkillOf(byte[] m) => BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(m.Length - 7));
    static ushort SequenceOf(byte[] m) => BinaryPrimitives.ReadUInt16BigEndian(m.AsSpan(m.Length - 3));

    [Fact]
    public void Her_wolf_summon_raises_one_wolf_at_each_contact_and_revives_them_at_her_revive_wave()
    {
        var session = InWorld(MoveOf(1, "GTCarrionCroneWolfSummon"), wolves: 6);
        var sent = Run(session, 0, 12);
        uint summon = Table.Find(Beira)!.SkillId("GTCarrionCroneWolfSummon")!.Value;
        var (start, _) = sent.First(x => Is(x.M, 0x1c8) && ObjectOf(x.M) == BossId && SkillOf(x.M) == summon);

        // Five wolves (the clip's five contacts), one at each contact 400..800 ms; the sixth stays back.
        var created = sent.Where(x => Is(x.M, InstanceProtocolPoe2.CreateObjectId) && ObjectOf(x.M) > BossId).ToList();
        Assert.Equal(5, created.Count);
        Assert.Equal([0.4, 0.5, 0.6, 0.7, 0.8], created.Select(x => Math.Round(x.T - start, 2)));
        Assert.True(session.IsDormant(6));

        uint stance4 = BossBasicActionsPoe2.SkillId("ChangeToStance4")!.Value, stance2 = BossBasicActionsPoe2.SkillId("ChangeToStance2")!.Value;
        uint emerge = BossBasicActionsPoe2.SkillId("Emerge")!.Value;
        foreach (var (t, m) in created)
        {
            uint wolf = ObjectOf(m);
            // It rises at once with the beam on (raising 1, sent by the server: flag 2) ...
            Assert.Contains(sent, x => x.T == t && Is(x.M, InstanceSkillsPoe2.ActionStartedId) && ObjectOf(x.M) == wolf && SkillOf(x.M) == stance4);
            Assert.Contains(sent, x => x.T == t && Is(x.M, 0x2f9) && ObjectOf(x.M) == wolf && x.M[^2] == 1 && x.M[^1] == 2);
            // ... the beam ends at her stop_beams (2.424 s), it revives at her revive_wave (3.634 s) ...
            var off = sent.Single(x => Is(x.M, 0x2f9) && ObjectOf(x.M) == wolf && x.M[^2] == 0);
            Assert.Equal(2.43, Math.Round(off.T - start, 2), 1);
            var revive = sent.Single(x => Is(x.M, InstanceSkillsPoe2.ActionStartedId) && ObjectOf(x.M) == wolf && SkillOf(x.M) == stance2);
            Assert.Equal(3.64, Math.Round(revive.T - start, 2), 1);
            // ... and plays no Emerge (stance5 has none of its own: the top-level summon_01 rune is another summon's).
            Assert.DoesNotContain(sent, x => Is(x.M, InstanceSkillsPoe2.ActionStartedId) && ObjectOf(x.M) == wolf && SkillOf(x.M) == emerge);
        }
    }

    [Fact]
    public void A_risen_wolf_waits_for_its_revive_before_it_fights()
    {
        var session = InWorld(MoveOf(1, "GTCarrionCroneWolfSummon"), wolves: 5);
        var sent = Run(session, 0, 12);
        uint summon = Table.Find(Beira)!.SkillId("GTCarrionCroneWolfSummon")!.Value;
        double start = sent.First(x => Is(x.M, 0x1c8) && ObjectOf(x.M) == BossId && SkillOf(x.M) == summon).T;
        uint stance4 = BossBasicActionsPoe2.SkillId("ChangeToStance4")!.Value, stance2 = BossBasicActionsPoe2.SkillId("ChangeToStance2")!.Value;
        // Nothing but its rise and revive before revive_wave + revive_01 (3.634 + 3.0 s).
        Assert.DoesNotContain(sent, x => Is(x.M, InstanceSkillsPoe2.ActionStartedId) && ObjectOf(x.M) > BossId
            && SkillOf(x.M) != stance4 && SkillOf(x.M) != stance2 && x.T < start + 3.634 + 3.0 - 0.02);
    }

    [Fact]
    public void Her_ice_shards_hit_names_the_volleys_detached_clone()
    {
        var session = InWorld(MoveOf(0, "HagBossIceShard"));
        var sent = Run(session, 0, 4);
        uint shards = Table.Find(Beira)!.SkillId("HagBossIceShard")!.Value;
        var action = sent.First(x => Is(x.M, 0x1c8) && ObjectOf(x.M) == BossId && SkillOf(x.M) == shards);
        var hit = sent.First(x => Is(x.M, InstanceSkillsPoe2.ActionHitId) && ObjectOf(x.M) == BossId && x.T > action.T);
        // charged_cleave_01's first contact (1210 ms) releases the volley.
        Assert.Equal(1.21, Math.Round(hit.T - action.T, 2), 1);
        // Kind 0x31: applied now, with the action's sequence and the first detached clone (index 2).
        Assert.Equal(0x31, hit.M[15]);
        Assert.Equal(SequenceOf(action.M), BinaryPrimitives.ReadUInt16BigEndian(hit.M.AsSpan(16)));
        Assert.Equal(InstanceSkillsPoe2.FirstDetachedClone, hit.M[18]);
    }
}
