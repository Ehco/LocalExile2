using GameServer.Core.Accounts;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>A support's projectile speed on an attack's projectiles: they fly that much faster or slower, and nothing else
/// of the attack changes.</summary>
public class AttackSkillsPoe2TestsProjectileSpeed
{
    const uint GemId = InstanceGemsPoe2.FirstGemSkillId, SkillSlots = 63, Player = InstanceSessionPoe2.DefaultPlayerId;
    const int Life = 100_000, Faster = 4001, Slower = 4002, Stopped = 4003;
    const double Speed = InstanceSessionPoe2.ProjectileCellsPerSecond, Tick = 0.001;
    static readonly byte[] Release = Convert.FromHexString("01AC00");
    static readonly Poe2Classes.Row Warrior = Poe2Classes.Of(CharacterClass.Warrior);
    static readonly Poe2Items.ItemType Bow =
        new("Metadata/Items/Weapons/Bow", 1, "Bow", 1, 2, 3, 1, 1, [], Weapon: new(10, 10, 800, 120, 500), Wieldable: Poe2Items.BowWieldable);

    static Poe2Supports.Support Support(int row, string stat, int value) =>
        new(row, $"Test {row}", $"Test{row}Player", 1, 1, ["Projectile"], [], [], false, false, [new(1, 100, new Dictionary<string, int> { [stat] = value })]);
    static readonly Poe2Supports Supports = new([Support(Faster, "base_projectile_speed_+%", 40),
        Support(Slower, "support_test_projectile_speed_+%_final", -50), Support(Stopped, "base_projectile_speed_+%", -100)], []);

    static Poe2Gems.Gem GemOf(Poe2Supports.Support s) => new("Metadata/Items/Gems/SupportGem" + s.Row, s.Row, s.Name, (uint)(0x50000000 + s.Row),
        s.Row, s.Row, 1, Poe2Gems.SupportKind, 1, 0, 0, 0, new Poe2Gems.Effect(s.Row, s.Effect, (uint)s.Row, null, null),
        [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0, [new(0, 0)]))], GemType: 1);

    static Poe2Gems.Gem Attack(string[] types, int projectiles = 1, int radius = 0, int chains = 0, params Poe2Gems.StatSet[] sets) =>
        new("Metadata/Items/Gems/Shot", 700, "Shot", 700, 700, 700, 1, Poe2Gems.SkillKind, 1, 0, 0, 0,
            new Poe2Gems.Effect(700, "TestShot", 700, "test_shot", "Shot", Types: types, Sets: sets.Length > 0 ? sets : null),
            [new Poe2Gems.Level(1, 1, [1], new Poe2Gems.Combat(0, 0,
                [new(0, radius, Projectiles: projectiles, Chains: chains, Flags: Poe2Gems.HitFlags.Projectile)]))], SkillTypes: types);
    static readonly string[] Arrow = ["Attack", "Projectile", "RangedAttack"];

    sealed class Range
    {
        public readonly InstanceSessionPoe2 Session;
        public readonly List<double> Starts = [];
        public readonly List<(double At, int Monster, int Damage)> Hits = [];
        readonly int _count;
        double _now;

        public Range(Poe2Gems.Gem gem, int[] supports, Func<int, int, bool>? walkable, params (int X, int Y)[] monsters)
        {
            _count = monsters.Length;
            var table = Poe2Gems.WithSupports(new([gem, .. Supports.Supports.Select(GemOf)], []), Supports);
            int[] gems = [Poe2Gems.Encode(700, 1, 0), .. supports.Select((row, k) => Poe2Gems.EncodeSupport(row, 1, 0, k))];
            var hand = new InstanceGemsPoe2.Hand(Poe2StartingSkills.MainHandStats(Warrior, Bow), Poe2StartingSkills.WeaponSetOneSource);
            Session = new InstanceSessionPoe2(new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48, ClassRow: 6,
                    Skills: [new(Poe2StartingSkills.PunchId, 0, 0, hand.Stats), .. InstanceGemsPoe2.Skills(table, gems, hand)]), walkable: walkable,
                monsters: [.. monsters.Select(m => new Poe2Monster("Metadata/Monsters/Zombies/CourtGuardZombieUnarmed", 1736, 2,
                    new MonsterObjectPoe2(m.X, m.Y, Life, MonsterObjectPoe2.BaseComponents)))],
                random: new Random(1), gems: gems, gemTable: table);
            Session.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        }

        public Range Shoot(int x = 50, bool hold = false)
        {
            Note(Session.Handle(Convert.FromHexString("01A500" + GemId.ToString("X8") + "0400FF00" + x.ToString("X8") + "00000000"), _now), []);
            if (!hold) Session.Handle(Release, _now);
            return this;
        }

        public Range To(double end, double step = Tick)
        {
            while (_now < end - 1e-9)
            {
                _now = Math.Round(Math.Min(end, _now + step), 6);
                int[] before = [.. Enumerable.Range(0, _count).Select(Session.MonsterLife)];
                Note(Session.Tick(_now), before);
            }
            return this;
        }

        void Note(IEnumerable<byte[]> sent, int[] before)
        {
            foreach (var m in sent)
                if (m[0] == 0x01 && m[1] == 0xc8 && System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) == Player) Starts.Add(_now);
            for (int i = 0; i < before.Length; i++)
                if (Session.MonsterLife(i) < before[i]) Hits.Add((_now, i, before[i] - Session.MonsterLife(i)));
        }

        // The support in the gem's first socket: out onto the cursor, or in from there.
        public void Socket(bool place)
        {
            string at = SkillSlots.ToString("X8") + Session.SkillSlots.Single().Id.ToString("X8") + "00000000";
            string message = place == Poe2Build.Is100 ? "003900" + at + "FF0000" : "003800" + at + "00FF0000";
            Assert.NotEmpty(Session.Handle(Convert.FromHexString(message), _now));
        }
    }

    // How long the shot's flight takes to the first monster when nothing changes its speed, and when it leaves.
    static (double Released, double Flight) Plain(Poe2Gems.Gem gem, params (int X, int Y)[] monsters)
    {
        double plain = Assert.Single(new Range(gem, [], null, monsters).Shoot().To(3).Hits).At;
        double half = Assert.Single(new Range(gem, [Slower], null, monsters).Shoot().To(3).Hits).At;
        Assert.InRange(half - plain, 44 / Speed, 50 / Speed + 2 * Tick);    // fifty cells, to the monster's edge
        return (2 * plain - half, half - plain);
    }

    [Theory]
    [InlineData(1.4, Faster)]
    [InlineData(0.5, Slower)]
    [InlineData(0.7, Faster, Slower)]                           // 1.4 × 0.5
    public void The_flight_takes_its_time_over_the_support_s_speed(double speed, params int[] supports)
    {
        var gem = Attack(Arrow);
        var (released, flight) = Plain(gem, (250, 200));
        var hit = Assert.Single(new Range(gem, supports, null, (250, 200)).Shoot().To(3).Hits);
        Assert.Equal((released + flight / speed, 10), (hit.At, hit.Damage), (x, y) => Math.Abs(x.Item1 - y.Item1) < 0.003 && x.Item2 == y.Item2);
    }

    [Fact]
    public void Taking_the_support_out_gives_the_next_shot_its_own_speed_again()
    {
        var gem = Attack(Arrow);
        var (released, flight) = Plain(gem, (250, 200));
        var range = new Range(gem, [Slower], null, (250, 200));
        range.Shoot().To(released + flight / 2);
        range.Socket(place: false);                             // the shot in the air keeps its speed
        range.To(2);
        Assert.Equal(released + 2 * flight, Assert.Single(range.Hits).At, 0.003);
        range.Shoot().To(4);
        Assert.Equal(2 + released + flight, range.Hits[^1].At, 0.003);
        range.Socket(place: true);
        range.Shoot().To(6);
        Assert.Equal(4 + released + 2 * flight, range.Hits[^1].At, 0.003);
        Assert.Equal(3, range.Hits.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public void The_attack_s_rate_its_projectiles_and_their_damage_stay(int projectiles)
    {
        var gem = Attack(Arrow, projectiles);
        var ranges = new[] { new int[0], [Faster], [Slower] }.Select(s =>
        {
            var range = new Range(gem, s, null, (203, 200)).Shoot(x: 3, hold: true).To(4, 0.01);
            range.Session.Handle(Release, 4);
            return range.To(6, 0.01);
        }).ToList();
        Assert.True(ranges[0].Starts.Count >= 5);
        foreach (var range in ranges)
        {
            Assert.Equal(ranges[0].Starts, range.Starts);
            Assert.Equal(ranges[0].Starts.Count * projectiles * 10, Life - range.Session.MonsterLife(0));
        }
    }

    [Theory]
    [InlineData(Tick)]
    [InlineData(0.5)]                                           // the whole flight in one tick
    public void A_faster_shot_still_stops_at_a_wall(double step)
    {
        Func<int, int, bool> wall = (x, _) => x != 230;
        var range = new Range(Attack(Arrow), [Faster], wall, (250, 200)).Shoot().To(3, step);
        Assert.Empty(range.Hits);
        Assert.Single(new Range(Attack(Arrow), [Faster], null, (250, 200)).Shoot().To(3, step).Hits);
    }

    [Fact]
    public void A_chain_flies_on_at_the_same_speed()
    {
        var gem = Attack(Arrow, chains: 1);
        double Between(params int[] supports)
        {
            var hits = new Range(gem, supports, null, (230, 200), (230, 225)).Shoot().To(3).Hits;
            Assert.Equal([0, 1], hits.Select(h => h.Monster));
            return hits[1].At - hits[0].At;
        }
        double plain = Between();
        Assert.Equal(plain / 1.4, Between(Faster), 0.0025);
        Assert.Equal(plain * 2, Between(Slower), 0.0025);
    }

    [Fact]
    public void A_shot_that_lands_at_the_ground_and_the_shards_of_one_take_it_too()
    {
        var salvo = Attack([.. Arrow, "Area", "ProjectileNoCollision", "GroundTargetedProjectile"], radius: 12);
        var (_, flight) = Plain(salvo, (250, 200));
        Assert.Equal(50 / Speed, flight, 0.0025);

        // Shards from the monster struck to one behind it.
        var shot = Attack(Arrow, sets: [new("TestShot", ["base_is_projectile"], new Dictionary<string, int>()),
            new("IceShotShardPlayer", [], new Dictionary<string, int> { ["base_number_of_projectiles"] = 1, ["projectile_spread_radius"] = 400 })]);
        double Behind(params int[] supports)
        {
            var hits = new Range(shot, supports, null, (230, 200), (255, 200)).Shoot().To(3).Hits;
            Assert.Equal([0, 1], hits.Select(h => h.Monster));
            return hits[1].At - hits[0].At;
        }
        double plain = Behind();
        Assert.InRange(plain, 15 / Speed, 25 / Speed + Tick);
        Assert.Equal(plain * 2, Behind(Slower), 0.0025);
    }

    [Fact]
    public void With_no_speed_left_it_crawls_and_still_ends()
    {
        foreach (var gem in new[] { Attack(Arrow), Attack([.. Arrow, "Area", "ProjectileNoCollision", "GroundTargetedProjectile"], radius: 12) })
        {
            var range = new Range(gem, [Stopped], null, (250, 200)).Shoot().To(5, 0.05);
            Assert.Empty(range.Hits);
            Assert.InRange(Assert.Single(range.To(20, 0.05).Hits).At, 44 / Speed * 100, 50 / Speed * 100 + 1);
        }
    }
}
