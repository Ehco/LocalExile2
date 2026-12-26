using System.Buffers.Binary;
using GameServer.Core.Protocol;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.World;

namespace GameServer.Core.Tests;

/// <summary>The monsters' life bars under damage over time fall smoothly (live 2026-12-25: "contagion removes enemies hp in
/// chunks instead of decay"): the client drains them at the rate it is sent, and the server's updates agree with it.</summary>
public class LifeDrainPoe2Tests
{
    const double Frame = 0.033;
    static readonly byte[] Pause = Convert.FromHexString("01FF0001"), Resume = Convert.FromHexString("01FF0000");

    // The client's life pools as far as they matter here (1.0.1: 0x1cf's store 0x1421f6b40, the frame 0x1421f85a0, its clamp
    // at 1 0x1421f7c2a): what is received is applied, then the frame's drain.
    sealed class Client
    {
        public readonly Dictionary<uint, double> Life = [];
        public readonly Dictionary<uint, int> Rate = [];
        public int Rates;

        public Client(InstanceSessionPoe2 s, int monsters)
        {
            for (int i = 0; i < monsters; i++) (Life[s.MonsterId(i)], Rate[s.MonsterId(i)]) = (s.MonsterLife(i), 0);
        }

        public void Frame(IEnumerable<byte[]> messages, double dt)
        {
            foreach (var m in messages)
            {
                uint id = m.Length > 15 ? BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(2)) : 0;
                if (!Rate.ContainsKey(id)) continue;
                var life = InstanceCombatPoe2.LifeUpdate(id, 0).AsSpan(0, 14);
                var rate = InstanceCombatPoe2.StatsUpdate(id, [(InstanceSessionPoe2.LifeLostPerMinuteNonlethal, 0)]).AsSpan()[..^1];
                if (m.AsSpan().StartsWith(life))
                    Life[id] = Compact(m.AsSpan(15)) + BitConverter.UInt32BitsToSingle(BinaryPrimitives.ReadUInt32BigEndian(m.AsSpan(m.Length - 10)));
                else if (m.AsSpan().StartsWith(rate))
                    (Rate[id], Rates) = (Compact(m.AsSpan(rate.Length)), Rates + 1);
            }
            foreach (var (id, rate) in Rate)
                if (rate > 0 && Life[id] > 0) Life[id] = Math.Max(1, Life[id] - rate / 60.0 * dt);
        }

        static int Compact(ReadOnlySpan<byte> b) =>
            b[0] < 0x80 ? b[0] : b[0] < 0xc0 ? (b[0] & 0x3f) << 8 | b[1] : (b[0] & 0x1f) << 16 | b[1] << 8 | b[2];
    }

    static InstanceSessionPoe2 Infectable(int perSecond, int life, params (int X, int Y)[] at) =>
        SpellsPoe2Tests.InWorld(ContagionPoe2Tests.Contagion(60 * perSecond), life, at);

    static List<byte[]> Cast(InstanceSessionPoe2 s, double now) =>
        [.. s.Handle(ContagionPoe2Tests.CastAt(40, 0), now), .. s.Handle(InstanceCombatPoe2Tests.Release, now)];

    [Theory]
    [InlineData(40, 1000, false)]
    [InlineData(7, 1000, false)]
    [InlineData(400, 3000, false)]
    [InlineData(40, 1000, true)]        // with a minute's pause in the middle
    public void The_bar_falls_evenly_under_Contagion_and_agrees_with_the_server(int perSecond, int full, bool pause)
    {
        var s = Infectable(perSecond, full, (240, 200));
        uint id = s.MonsterId(0);
        var client = new Client(s, 1);
        client.Frame(Cast(s, 0), 0);
        double most = 0, back = 0, apart = 0, passed = 0;
        for (double t = Frame; t < 8; t += Frame)
        {
            if (pause && passed == 0 && t > 3)
            {
                s.Handle(Pause, t);
                for (double p = Frame; p < 60; p += Frame) Assert.Empty(s.Tick(t + p));     // the client's frames are 0 long: its bar stands
                Assert.Equal(perSecond * 60, client.Rate[id]);
                s.Handle(Resume, t + (passed = 60));
            }
            double before = client.Life[id];
            client.Frame(s.Tick(t + passed), Frame);
            most = Math.Max(most, before - client.Life[id]);
            back = Math.Max(back, client.Life[id] - before);
            apart = Math.Max(apart, Math.Abs(client.Life[id] - s.MonsterLife(0)));
        }
        Assert.InRange(most, perSecond * Frame, perSecond * Frame * 2 + 0.1);       // two frames' at the most, not a quarter of a second's
        Assert.InRange(back, 0, perSecond * Frame + 0.1);                           // the frame it ends in
        Assert.InRange(apart, 0, perSecond * (InstanceSessionPoe2.DotTickSeconds + 2 * Frame) + 1);
        Assert.Equal(full - perSecond * 5, s.MonsterLife(0));
        Assert.Equal(s.MonsterLife(0), client.Life[id], 3);
        Assert.Equal(2, client.Rates);                      // on, and off again
        Assert.Equal(0, client.Rate[id]);
        Assert.Equal(0, s.MonsterLifeDrain(0));
    }

    [Fact]
    public void The_death_comes_from_the_server_at_its_time()
    {
        var s = Infectable(40, 100, (240, 200));
        uint id = s.MonsterId(0);
        var client = new Client(s, 1);
        client.Frame(Cast(s, 0), 0);
        double began = 0, died = 0;
        for (double t = Frame; t < 6; t += Frame)
        {
            client.Frame(s.Tick(t), Frame);
            if (began == 0 && s.MonsterSpellDot(0) > 0) began = t;
            if (died == 0 && s.MonsterLife(0) == 0) died = t;
            if (died == 0) Assert.True(client.Life[id] >= 1); else Assert.Equal(0, client.Life[id]);
        }
        Assert.InRange(died - began, 2.5 - Frame, 2.5 + 2 * Frame);     // 100 at 40 a second
        Assert.Equal(0, client.Rate[id]);
    }

    // Live 2026-12-26: "there is small delay between death and bar reaching 0hp": up to a tick of the damage, a quarter second.
    [Theory]
    [InlineData(40, 100)]
    [InlineData(40, 103)]
    [InlineData(37, 91)]
    [InlineData(400, 333)]
    [InlineData(7, 20)]
    public void The_death_comes_when_the_clients_bar_is_empty(int perSecond, int full)
    {
        var s = Infectable(perSecond, full, (240, 200));
        uint id = s.MonsterId(0);
        var client = new Client(s, 1);
        client.Frame(Cast(s, 0), 0);
        double stood = 0, before = 0;
        for (double t = Frame; t < 6 && client.Life[id] > 0; t += Frame)
        {
            before = client.Life[id];
            client.Frame(s.Tick(t), Frame);
            if (client.Life[id] == 1) stood += Frame;
        }
        Assert.Equal((0, 0.0), (s.MonsterLife(0), client.Life[id]));
        Assert.InRange(stood, 0, 1.0 / perSecond + 2 * Frame);      // its last point, which only the server takes, and the frames
        Assert.InRange(before, 1, 1 + 2 * perSecond * Frame);       // and not before it is empty
    }

    [Fact]
    public void A_hit_during_the_damage_over_time_brings_the_death_nearer()
    {
        var s = Infectable(40, 100, (240, 200));
        double began = 0, died = 0;
        Cast(s, 0);
        for (double t = Frame; t < 6 && died == 0; t += Frame)
        {
            s.Tick(t);
            if (began == 0 && s.MonsterSpellDot(0) > 0) s.DamageMonsterQuietly(0, 67, began = t).ToList();
            if (s.MonsterLife(0) == 0) died = t;
        }
        Assert.InRange(died - began, 33 / 40.0 - Frame, 33 / 40.0 + 2 * Frame);     // the damage's next tick is at 1 s
    }

    [Fact]
    public void A_Contagion_that_spreads_sends_each_new_one_its_rate_once()
    {
        // 0 dies after 0.75 s and gives it, doubled, to the forty round it.
        const int others = 40;
        (int X, int Y)[] at = [(240, 200), .. Enumerable.Range(0, others).Select(i => (236 + i % 8, 196 + i / 8))];
        var s = ContagionPoe2Tests.Both(ContagionPoe2Tests.Contagion(60 * 40), ContagionPoe2Tests.Unearth(),
            [30, .. Enumerable.Repeat(1000, others)], at);
        var client = new Client(s, at.Length);
        client.Frame(Cast(s, 0), 0);
        for (double t = Frame; t < 9; t += Frame)
        {
            client.Frame(s.Tick(t), Frame);
            for (int i = 1; i < at.Length; i++)
            {
                int rate = client.Rate[s.MonsterId(i)];
                Assert.Equal(s.MonsterLifeDrain(i), rate);
                Assert.True(rate == 0 || rate == 2 * 40 * 60 && s.MonsterSpellDot(i) == 80);
            }
        }
        Assert.Equal(0, s.MonsterLife(0));
        Assert.All(Enumerable.Range(1, others), i => Assert.True(s.MonsterLife(i) < 700));
        Assert.Equal(2 * at.Length, client.Rates);
        Assert.All(client.Rate.Values, r => Assert.Equal(0, r));
        for (int i = 0; i < at.Length; i++) Assert.Equal(s.MonsterLife(i), client.Life[s.MonsterId(i)], 3);
    }

    [Fact]
    public void A_ground_drains_what_stands_in_it_without_a_message_a_tick()
    {
        // 7 a second: 1.75 a tick, its debuff ended and laid again each time.
        var s = GroundEffectsPoe2Tests.Player(false, (205, 200));
        var client = new Client(s, 1);
        client.Frame(s.LayGround(new GroundSpecPoe2("IgnitedGround", 0, (200, 200), 10, 4, Hostile: false, PerSecond: 7, Key: "test"), 0), 0);
        for (double t = Frame; t < 6; t += Frame)
        {
            double before = client.Life[s.MonsterId(0)];
            client.Frame(s.Tick(t), Frame);
            Assert.InRange(before - client.Life[s.MonsterId(0)], -7 * Frame - 1, 7 * 2 * Frame + 0.1);
        }
        Assert.InRange(1000 - s.MonsterLife(0), 7 * 3.75 - 1, 7 * 4.25);
        Assert.Equal(2, client.Rates);
    }

    [Fact]
    public void What_one_leaves_below_a_point_the_next_one_deals()
    {
        // 1.95 a second for 5 s, as at level 1: 9.75, four times.
        var s = SpellsPoe2Tests.InWorld(ContagionPoe2Tests.Contagion(117), 1000, (240, 200));
        double t = 0;
        for (int n = 0; n < 4; n++)
        {
            Cast(s, t);
            for (int k = 0; k < 220; k++) s.Tick(t += Frame);
        }
        Assert.Equal(1000 - 39, s.MonsterLife(0));
    }

    [Fact]
    public void The_rate_is_the_clients_stat()
    {
        Assert.Equal(Poe2Build.Is101 ? 0x4d7fu : Poe2Build.Is100 ? 0x4d7du : 0, InstanceSessionPoe2.LifeLostPerMinuteNonlethal);
        Assert.Equal(InstanceCombatPoe2.LifeUpdate(7, 300, 0, 1), InstanceCombatPoe2.LifeUpdate(7, 300, 0, 1, 0));
    }
}
