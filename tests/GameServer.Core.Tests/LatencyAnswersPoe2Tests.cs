using System.Buffers.Binary;
using GameServer.Core.Protocol.Instance;
using GameServer.Core.Protocol.Login;

namespace GameServer.Core.Tests;

/// <summary>The answers to the client's latency ticks (Poe2LatencyAnswers), against a model of what the 1.0.1 client does
/// with them. The table is a test one: the client's own is not in the repository.</summary>
public class LatencyAnswersPoe2Tests
{
    private static readonly byte[] Key = [.. Enumerable.Range(0, 64).Select(i => (byte)(i * 7 + 3))];
    private static readonly byte[] Mask = [.. Enumerable.Range(0, 64).Select(i => (byte)(i * 29 + 11))];

    // The client's first tick: its writer 0x14217ba50 puts the first four encrypted zeros in bits 14–31, then 0–13.
    private static readonly byte[] Tick = FirstTick(Mask, 0, 0, 0, 0);

    private static byte[] FirstTick(byte[] mask, params byte[] channel)
    {
        new ConnectionCiphers(Poe2LatencyAnswers.CarrierKey(Key, mask), isClient: true).Send.Process(channel);
        uint carrier = 0;
        for (int i = 0; i < 32; i++) carrier |= (uint)(channel[i / 8] >> i % 8 & 1) << (i + 14) % 32;
        return new LoginWriter().U16(Poe2LatencyAnswers.TickId).U8(0).U32(carrier).ToArray();
    }

    /// <summary>A wrong key would stop the client ("HNC Protocol Violated"): the first tick tells, and nothing is sent.</summary>
    [Fact]
    public void A_client_that_keys_the_channel_otherwise_gets_no_answer()
    {
        byte[] other = [.. Mask];
        other[35] ^= 1;   // the nonce of what the client sends
        foreach (byte[] tick in new[] { FirstTick(other, 0, 0, 0, 0), FirstTick(Mask, 0, 0xdd, 0, 1), FirstTick(Mask, 0, 0, 7, 0), Tick[..5] })
        {
            var answers = new Poe2LatencyAnswers(Key, Mask);
            Assert.Null(answers.Answer(tick));
            Assert.True(answers.Refused);
            Assert.Null(answers.Answer(Tick));
        }
        Assert.NotNull(new Poe2LatencyAnswers(Key, Mask).Answer(FirstTick(Mask, 0, 0xdd, 5, 1)));   // a packet may start
        Assert.NotNull(new Poe2LatencyAnswers(Key, Mask).Answer(FirstTick(Mask, 0, 0, 0, 0xda)));
    }

    /// <summary>The client's network update 0x14251c750, its 0x22 case 0x14251dc94 and the side channel 0x142609660.</summary>
    private sealed class Client
    {
        private readonly Salsa20 _receive = new ConnectionCiphers(Poe2LatencyAnswers.CarrierKey(Key, Mask), isClient: true).Receive;
        private readonly List<long> _ticks = [];   // +0x23b0
        private long _latest, _sample;             // +0x23c8, +0x23d0
        private int _bits;
        private byte _byte;
        private const int Frame = 33;

        public long Shown { get; private set; }    // +0x23e0
        public int Waiting => _ticks.Count;

        public void Update(long now, bool tick)
        {
            _sample = _ticks.Count == 0 ? 0 : now - _ticks[0];
            if (_sample > Shown + 2 * Frame) Shown = _sample;
            if (!tick) return;
            _ticks.Add(now);
            _latest = now;
        }

        public void Read(byte[] pong, long now)
        {
            Assert.Equal(10, pong.Length);
            Assert.Equal(Poe2LatencyAnswers.PongId, BinaryPrimitives.ReadUInt16BigEndian(pong));
            int delay = BinaryPrimitives.ReadUInt16BigEndian(pong.AsSpan(2)), index = BinaryPrimitives.ReadUInt16BigEndian(pong.AsSpan(4));
            uint carrier = BinaryPrimitives.ReadUInt32BigEndian(pong.AsSpan(6));
            for (int i = 0; i < 32; i++) Feed(carrier >> (i + 9) % 32 & 1);
            long sent = _latest;
            if (index < _ticks.Count) { sent = _ticks[index]; _ticks.RemoveRange(0, index + 1); }
            else _ticks.Clear();
            Shown = Math.Min(Math.Max(Shown, _sample - delay), now - sent - delay);
        }

        private void Feed(uint bit)
        {
            _byte |= (byte)(bit << _bits);
            if (++_bits < 8) return;
            Span<byte> read = [_byte];
            _receive.Process(read);
            Assert.Equal(0, read[0]);   // anything but idle here: "HNC Protocol Violated", or a packet that never comes
            (_byte, _bits) = (0, 0);
        }
    }

    [Fact]
    public void An_answered_client_shows_one_round_trip_and_an_unanswered_one_climbs()
    {
        var answers = new Poe2LatencyAnswers(Key, Mask);
        Client answered = new(), unanswered = new();
        for (long now = 1000; now < 61_000; now += 10)
        {
            bool tick = now % 100 == 0;
            if (now % 100 == 20 && now > 1000) answered.Read(answers.Answer(Tick)!, now);
            answered.Update(now, tick);
            unanswered.Update(now, tick);
            Assert.InRange(answered.Shown, 0, 20);
        }
        Assert.InRange(answered.Shown, 1, 20);
        Assert.True(unanswered.Shown > 59_000);
    }

    [Fact]
    public void Ticks_nobody_answered_do_not_stay_the_oldest()
    {
        var answers = new Poe2LatencyAnswers(Key, Mask);
        var client = new Client();
        for (int i = 0; i < 5; i++) client.Update(i * 100, tick: true);      // on the way in: no answers yet
        client.Read(answers.Answer(Tick)!, 410);
        Assert.Equal((0, 10L), (client.Waiting, client.Shown));

        client.Update(500, tick: true);
        client.Read(answers.Answer(Tick)!, 505);
        client.Update(600, tick: true);                                      // lost in a read that was not framed
        answers.TicksLost();
        client.Update(700, tick: true);
        client.Read(answers.Answer(Tick)!, 705);
        Assert.Equal(0, client.Waiting);
        client.Update(800, tick: true);
        client.Update(900, tick: true);
        client.Read(answers.Answer(Tick)!, 905);                                  // one entry a tick from then on
        Assert.Equal(1, client.Waiting);
    }

    [Fact]
    public void The_ids_are_0x21_and_0x22_on_the_1_0_1_wire()
    {
        Assert.Equal(0x21, Poe2WireIds.Client101.ToWire(Poe2LatencyAnswers.TickId));
        Assert.Equal(0x22, Poe2WireIds.Client101.ToWire(Poe2LatencyAnswers.PongId));
        byte[] tick = [0x00, 0x21, 0x00, 1, 2, 3, 4];
        Assert.True(Poe2LatencyAnswers.IsTick(Assert.Single(InstanceSessionPoe2.Split(tick, out int rest, Poe2WireIds.Client101))));
        Assert.Equal(tick.Length, rest);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"HncMask":"zz"}""")]
    [InlineData("""{"HncMask":7}""")]
    [InlineData("""{"HncMask":"000102030405060708090A0B0C0D0E0F101112131415161718191A1B1C1D1E1F202122232425262728292A2B2C2D2E2F303132333435363738393A3B3C3D3E3F"}""")]
    public void A_missing_or_wrong_table_is_never_used(string? text)
    {
        string path = Path.Combine(Path.GetTempPath(), $"client-constants-{Guid.NewGuid():N}.json");
        try
        {
            if (text is not null) File.WriteAllText(path, text);
            Assert.Null(Poe2LatencyAnswers.LoadMask(path));
        }
        finally { File.Delete(path); }
    }
}
