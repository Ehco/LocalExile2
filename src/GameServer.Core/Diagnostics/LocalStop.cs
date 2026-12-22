namespace GameServer.Core.Diagnostics;

// Only the local Windows adapter can request a normal listener shutdown.
public sealed class LocalStop : IDisposable
{
    readonly EventWaitHandle signal;
    readonly RegisteredWaitHandle registration;
    public static LocalStop? Listen(CancellationTokenSource shutdown) =>
        OperatingSystem.IsWindows() ? new(shutdown) : null;

    LocalStop(CancellationTokenSource shutdown)
    {
        signal = new(false, EventResetMode.AutoReset, $@"Local\LocalExile2.Stop.{Environment.ProcessId}");
        registration = ThreadPool.RegisterWaitForSingleObject(signal, (_, _) =>
        {
            try { shutdown.Cancel(); } catch (ObjectDisposedException) { }
        }, null, Timeout.Infinite, true);
    }

    public void Dispose()
    {
        registration.Unregister(null);
        signal.Dispose();
    }
}
