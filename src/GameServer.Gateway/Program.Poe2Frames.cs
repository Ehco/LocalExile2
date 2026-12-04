using System.Diagnostics;
using System.Net.Sockets;
using GameServer.Core.Protocol.Instance;

// The lockstep frames of a PoE2 connection when Game_POE2_PRECISE_FRAMES is on (the default; Agents/docs/poe2-hit-latency.md):
// frames as long as the time they cover (Poe2FrameClock), the beat's tick every 33 ms as before, the client's answers in
// a frame of their own at once, and the player's due work (InstanceSessionPoe2.PlayerDueAt, Game_POE2_PLAYER_DUE) at its
// time instead of at the next beat.
partial class Program
{
    // One connection's frames: the clock once they run (null before: the answers then go as they always did), and the
    // read loop's nudge that a use may have made player work due before the frame loop's next wake.
    sealed class Poe2Frames
    {
        private volatile Poe2FrameClock? _clock;
        public Poe2FrameClock? Clock { get => _clock; set => _clock = value; }
        public readonly SemaphoreSlim Wake = new(0, 1);

        public void Poke()
        {
            if (Clock is null || Wake.CurrentCount > 0) return;
            try { Wake.Release(); } catch (SemaphoreFullException) { }
        }
    }

    // A frame clock message goes out without a log line (one 0x2f4, sometimes a 0x2f5 either side, every frame).
    static (byte[] Message, string? Log) Poe2FrameLog(byte[] message) =>
        (message, (message[0] << 8 | message[1]) is InstanceProtocolPoe2.FrameEndId or InstanceProtocolPoe2.FrameLengthId
            ? null : DescribePoe2(message));

    // The frame loop: wakes at the next beat or at the player's next due work, whichever comes first (or when the read
    // loop nudges it, to look again). On the beat: the session's tick, then the frame's end. Before it, for due work: the
    // player's work alone (DueTick), framed so the client reads it at once (Poe2FrameClock.Flush).
    static async Task RunPoe2PreciseFrames(Func<Func<IEnumerable<(byte[] Message, string? Log)>>, Task> sendBatch,
        InstanceSessionPoe2 session, Stopwatch clock, Poe2Frames frames, CancellationToken stop)
    {
        // The waits are timer waits; the Gateway asked Windows for 1 ms timers at startup (RunPoe2Gateway, timeBeginPeriod), so
        // a wait for due work 3 ms away ends about then, not at the next 15.6 ms system tick.
        double beat = InstanceSessionPoe2.FrameMs / 1000.0;
        double start = clock.Elapsed.TotalSeconds;
        var frameClock = new Poe2FrameClock(start);
        frames.Clock = frameClock;
        double nextBeat = start + beat, ranDue = double.NegativeInfinity;
        bool due = InstanceSessionPoe2.PlayerDueDefault;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                double now = clock.Elapsed.TotalSeconds, wake = nextBeat;
                // Work due at or before the last due run that is still there is not the player's to run alone (a stun
                // holds the hold): it waits for the beat rather than spinning.
                if (due && session.PlayerDueAt(now) is double at && at > ranDue) wake = Math.Min(wake, at);
                if (wake - now > 0.0005)
                {
                    await frames.Wake.WaitAsync(TimeSpan.FromSeconds(wake - now), stop);
                    continue;   // woken or timed out: look again at the clock and the due work
                }
                // A session bug in one frame must not stop the frames: the client would freeze with no close and nothing
                // in the log. Log it and keep ticking; a dead socket still ends the loop below.
                try
                {
                    if (now >= nextBeat - 0.0005)
                    {
                        var sent = session.Tick(now);
                        await sendBatch(() => [.. sent.Select(m => (m, (string?)DescribePoe2(m))),
                            .. frameClock.End(clock.Elapsed.TotalSeconds).Select(Poe2FrameLog)]);
                        nextBeat += beat;
                        if (nextBeat <= now) nextBeat = now + beat;   // a stall: no burst of beats to catch up
                        ranDue = now;
                    }
                    else
                    {
                        var sent = session.DueTick(now);
                        ranDue = now;
                        if (sent.Count > 0) await sendBatch(() => frameClock.Flush(clock.Elapsed.TotalSeconds, sent).Select(Poe2FrameLog));
                    }
                }
                catch (Exception e) when (e is not (IOException or ObjectDisposedException or OperationCanceledException or SocketException))
                {
                    Console.WriteLine($"[gateway] frame tick: {e.GetType().Name}: {e.Message}");
                    nextBeat = Math.Max(nextBeat, now + beat);
                    ranDue = now;
                }
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException or SocketException) { }
    }
}
