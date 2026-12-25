using System.Buffers.Binary;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Accounts;
using GameServer.Core.World;
using Xunit.Abstractions;

namespace GameServer.Core.Tests;

/// <summary>The monsters' life bars as the 1.0.1 client draws them, frame by frame (live 2026-12-25: "drain still visibly
/// applied in chunks"): whole points of life over the maximum, with no easing, so an update that disagrees with the client's
/// own drain by a hair shows as a point back or forth.</summary>
public class LifeBarStepsPoe2Tests(ITestOutputHelper output)
{
    const double ServerFrame = 0.033;

    // One monster's bar. The life pool: an int and the fraction kept apart (+0x38, +0x30); 0x1cf writes both (0x1421f6b40); the
    // frame applies the messages and then the drain (0x14252e190, 0x1421f85a0), whose whole points come off the int, not past 1
    // (0x1421f7b30). The bars draw the int over the maximum (0x1421f9890).
    sealed class Bar(uint id, int points, double framesPerSecond)
    {
        readonly int maximum = points;
        public int Current = points;
        float fraction;
        int rate;
        double frame;
        readonly List<(double At, byte[] Message)> coming = [];
        readonly Random latency = new(7);
        public int Updates, Rises, Largest;         // 0x1cf; rises of the bar; its largest fall in a frame, in points
        public double Share(int points) => 100.0 * points / maximum;
        public int Rate => rate;

        public void Until(double now, IEnumerable<byte[]> sent)
        {
            double arrives = now + 0.001 + 0.004 * latency.NextDouble();
            coming.AddRange(sent.Select(m => (arrives, m)));
            for (; frame < now + ServerFrame; frame += 1 / framesPerSecond)
            {
                int before = Current;
                foreach (var (_, m) in coming.Where(c => c.At <= frame)) Apply(m);
                coming.RemoveAll(c => c.At <= frame);
                if (rate > 0 && Current > 0)
                {
                    fraction -= (float)(rate / 60.0 / framesPerSecond);
                    int whole = (int)fraction;
                    (Current, fraction) = (Current + whole, fraction - whole);
                    if (Current < 1) (Current, fraction) = (1, 0);
                }
                if (Current > before) Rises++;
                if (Current > 0) Largest = Math.Max(Largest, before - Current);
            }
        }

        void Apply(byte[] m)
        {
            var life = InstanceCombatPoe2.LifeUpdate(id, 0).AsSpan(0, 14);
            var drain = InstanceCombatPoe2.StatsUpdate(id, [(InstanceSessionPoe2.LifeLostPerMinuteNonlethal, 0)]).AsSpan()[..^1];
            if (m.AsSpan().StartsWith(life))
            {
                Current = Compact(m.AsSpan(15));
                fraction = BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(m.Length - 10)));
                Updates++;
            }
            else if (m.AsSpan().StartsWith(drain)) rate = Compact(m.AsSpan(drain.Length));
        }

        static int Compact(ReadOnlySpan<byte> b) => b[0] < 0x80 ? b[0] : b[0] < 0xc0 ? (b[0] & 0x3f) << 8 | b[1]
            : b[0] < 0xe0 ? (b[0] & 0x1f) << 16 | b[1] << 8 | b[2] : throw new InvalidDataException();
    }

    static InstanceSessionPoe2 Session(int perMinute, int life, int toughness = 0)
    {
        var gem = ContagionPoe2Tests.Contagion(perMinute);
        var table = new Poe2Gems([gem], []);
        int[] gems = [Poe2Gems.Encode(gem.Row, 1, 0)];
        var skills = Poe2StartingSkills.For(Poe2Classes.Of(CharacterClass.Witch));
        var player = new PlayerObjectPoe2(GridX: 200, GridY: 200, Life: 58, Mana: 48,
            Skills: [.. skills, .. InstanceGemsPoe2.Skills(table, gems, InstanceGemsPoe2.HandOf(skills))]);
        const string type = "Metadata/Monsters/Zombies/CourtGuardZombieUnarmed";
        var s = new InstanceSessionPoe2(player, random: new Random(1), gems: gems, gemTable: table,
            monsters: [new Poe2Monster(type, 1736, 2, new MonsterObjectPoe2(240, 200, (uint)life, MonsterObjectPoe2.BaseComponents),
                new Poe2Monsters.Variety(type, 1736, [], ObjectSize: 3))])
        {
            MapRun = toughness == 0 ? null : new Poe2Waystones.MapRun(1, 1, MonsterPotency: toughness),
        };
        s.Handle(Convert.FromHexString("009A003533F5D53A64F181"), 0);
        return s;
    }

    static IEnumerable<byte[]> Cast(InstanceSessionPoe2 s, double now) =>
        [.. s.Handle(ContagionPoe2Tests.CastAt(40, 0), now), .. s.Handle(InstanceCombatPoe2Tests.Release, now)];

    Bar Play(InstanceSessionPoe2 s, int maximum, double framesPerSecond, string what, double seconds = 8)
    {
        var bar = new Bar(s.MonsterId(0), maximum, framesPerSecond);
        bar.Until(0, Cast(s, 0));
        for (double t = ServerFrame; t < seconds; t += ServerFrame) bar.Until(t, s.Tick(t));
        output.WriteLine($"{what}, {framesPerSecond} fps: largest step {bar.Largest} of {maximum} = {bar.Share(bar.Largest):0.##}% of the bar, {bar.Rises} rises, {bar.Updates} life updates, server {s.MonsterLife(0)}, bar {bar.Current}");
        return bar;
    }

    public static TheoryData<int, int, double> Fights()
    {
        var all = new TheoryData<int, int, double>();
        foreach (double fps in new[] { 60.0, 144.0, 240.0 })
            foreach (var (perMinute, life) in new[] { (117, 13), (117, 30), (312, 40), (437, 100), (1200, 200), (2411, 1000), (24011, 5000) })
                all.Add(perMinute, life, fps);
        return all;
    }

    [Theory, MemberData(nameof(Fights))]
    public void The_bar_falls_point_by_point_and_never_goes_back_up(int perMinute, int life, double framesPerSecond)
    {
        var s = Session(perMinute, life);
        var bar = Play(s, life, framesPerSecond, $"{perMinute / 60.0:0.##} a second on {life}");
        Assert.Equal(0, bar.Rises);
        // Two server frames of it at the most (where it begins or ends), and never less than a point.
        Assert.InRange(bar.Largest, 1, (int)Math.Ceiling(perMinute / 60.0 * ServerFrame * 2));
        Assert.InRange(bar.Updates, 1, 4);
        Assert.InRange(s.MonsterLife(0), life - perMinute / 12.0 - 1e-6, life - perMinute / 12.0 + 1);
        Assert.InRange(bar.Current - s.MonsterLife(0), -1, 0);
        Assert.Equal(0, bar.Rate);
    }

    [Theory]
    [InlineData(20)]
    [InlineData(300)]
    public void A_kill_is_the_servers_at_its_time(int life)
    {
        var s = Session(60 * life / 2, life);     // two seconds of it
        var bar = new Bar(s.MonsterId(0), life, 144);
        bar.Until(0, Cast(s, 0));
        double began = 0, died = 0;
        for (double t = ServerFrame; t < 5; t += ServerFrame)
        {
            bar.Until(t, s.Tick(t));
            if (began == 0 && s.MonsterSpellDot(0) > 0) began = t;
            if (died == 0 && s.MonsterLife(0) == 0) died = t;
            Assert.Equal(died != 0, bar.Current == 0);
        }
        Assert.InRange(died - began, 2 - ServerFrame, 2 + 2 * ServerFrame);
        Assert.Equal(0, bar.Rises);
    }

    [Fact]
    public void A_hit_in_the_middle_is_told_with_what_the_drain_has_done()
    {
        var s = Session(300, 100);
        var bar = new Bar(s.MonsterId(0), 100, 144);
        bar.Until(0, Cast(s, 0));
        for (double t = ServerFrame; t < 8; t += ServerFrame)
        {
            var sent = s.Tick(t).ToList();
            if (t is > 3 and < 3 + ServerFrame) sent.AddRange(s.DamageMonsterQuietly(0, 20, t));
            bar.Until(t, sent);
            Assert.InRange(bar.Current - s.MonsterLife(0), -2, 1);
        }
        Assert.Equal(100 - 20 - 25, s.MonsterLife(0));
        Assert.Equal(55, bar.Current);
        Assert.Equal(0, bar.Rises);
    }

    [Fact]
    public void What_the_monster_takes_less_of_adds_up_to_the_rate()
    {
        // 5 a second, a point each quarter second: rounded one by one, none of it was taken off.
        const int toughness = 50;
        var s = Session(300, 100, toughness: toughness);
        var bar = Play(s, 100, 144, $"5 a second at Toughness {toughness} on 100");
        double taken = 25 * Poe2MonsterEffectiveness.DamageTaken(toughness);
        Assert.InRange(100 - s.MonsterLife(0), (int)taken, (int)Math.Ceiling(taken));
        Assert.Equal(0, bar.Rises);
        Assert.InRange(bar.Updates, 1, 4);
    }
}
