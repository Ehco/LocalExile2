namespace GameServer.Core.Protocol.Instance;

/// <summary>
/// The client's pause (C→S 0x1ff: while it loads an area, the Esc menu; not in towns, where it never asks).
///
/// The session runs on a game clock that stands still during a pause, as the client's world does: its frame step (1.0.1
/// 0x14252e190) advances the objects by 0 while the pause state (S→C 0x1fe, world +0x8c0) is set, so its walks, animations and
/// buff times wait too, and nothing has to be sent again afterwards. The callers' clock (the Gateway's, seconds since the
/// session began) becomes the game's once, where they come in: <see cref="Handle"/>, <see cref="Tick"/>,
/// <see cref="DueTick"/> and <see cref="PlayerDueAt"/>, which also turns its answer back. Every other time in the session, and
/// every other method that takes one, is the game's: a timer needs nothing of its own for a pause.
/// </summary>
public sealed partial class InstanceSessionPoe2
{
    private double? _pausedAt;          // the caller's time a pause began, null when none is on
    private double _pausedSeconds;      // the pauses so far: the caller's clock less the game's

    /// <summary>The game time at <paramref name="now"/> on the caller's clock: less the pauses so far, and standing at its last
    /// value during one.</summary>
    public double GameTime(double now)
    {
        lock (_lock) return _pausedAt is null ? now - _pausedSeconds : observationTime;
    }

    // Before the request's own time is taken: the game stops, or goes on from where it stood.
    private void SetPaused(bool paused, double now)
    {
        if (paused == (_pausedAt is not null)) return;
        if (paused) (observationTime, _pausedAt) = (GameTime(now), now);
        else (_pausedSeconds, _pausedAt) = (now - observationTime, null);
    }
}
