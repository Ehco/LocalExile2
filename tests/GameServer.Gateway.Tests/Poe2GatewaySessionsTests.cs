using GameServer.Core.Protocol.Instance;

namespace GameServer.Gateway.Tests;

public class Poe2GatewaySessionsTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Stop_waits_for_disconnecting_and_connected_sessions_to_finish_saving(bool alreadyCancelled)
    {
        using var shutdown = new CancellationTokenSource();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var sessions = new Poe2GatewaySessions(shutdown, Assert.Fail);
        var first = new TaskCompletionSource<ControlResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource<ControlResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
        var closing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var released = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // This client has already disconnected, but its write is still in progress.
        var earlier = new Poe2InventorySaves(1, (_, ct) => first.Task.WaitAsync(ct), Assert.Fail);
        earlier.SaveProgress(10, 12);
        sessions.Run(_ => earlier.Drain());
        sessions.Run(_ => Task.CompletedTask);
        sessions.Run(async stop =>
        {
            var active = new Poe2InventorySaves(2, (_, ct) => second.Task.WaitAsync(ct), Assert.Fail);
            active.SaveProgress(20, 34);
            try { await Task.Delay(Timeout.Infinite, stop); }
            finally
            {
                closing.SetResult();
                Assert.True(await active.Drain());
                released.SetResult();
            }
        });

        if (alreadyCancelled) shutdown.Cancel();
        var drain = sessions.StopAsync(TimeSpan.FromSeconds(5));
        await closing.Task.WaitAsync(deadline.Token);
        Assert.False(drain.IsCompleted);
        second.SetResult(new() { Ok = true });
        await released.Task.WaitAsync(deadline.Token);
        Assert.False(drain.IsCompleted);
        first.SetResult(new() { Ok = true });
        Assert.True(await drain.WaitAsync(deadline.Token));
        Assert.True(await earlier.Drain());
    }

    [Fact]
    public async Task A_stalled_handler_reports_an_incomplete_shutdown_instead_of_waiting_forever()
    {
        using var shutdown = new CancellationTokenSource();
        var reports = new List<string>();
        var sessions = new Poe2GatewaySessions(shutdown, reports.Add);
        var stalled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        sessions.Run(_ => stalled.Task);
        try
        {
            Assert.False(await sessions.StopAsync(TimeSpan.Zero).WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.True(shutdown.IsCancellationRequested);
            Assert.Contains("Saves may be incomplete", Assert.Single(reports));
        }
        finally { stalled.TrySetResult(); }
    }
}
