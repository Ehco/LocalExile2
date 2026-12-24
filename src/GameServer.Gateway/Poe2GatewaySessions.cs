// Only the accept loop starts sessions, then stops accepting before it drains them. Handler continuations
// never change the list. A disconnect can leave the handler waiting for its save acknowledgements.
internal sealed class Poe2GatewaySessions(CancellationTokenSource shutdown, Action<string> report)
{
    readonly List<Task> _handlers = [];

    public void Run(Func<CancellationToken, Task> handle)
    {
        _handlers.RemoveAll(t => t.IsCompleted);
        _handlers.Add(Observe(handle));
    }

    async Task Observe(Func<CancellationToken, Task> handle)
    {
        try { await handle(shutdown.Token); }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
        catch (Exception ex) { report($"[gateway] session failed: {ex.GetType().Name}: {ex.Message}"); }
    }

    public async Task<bool> StopAsync(TimeSpan timeout)
    {
        // Also cancel on unexpected listener exit. Wait for every finally block on one shared deadline.
        // The shutdown token stops client I/O, while the save queues use their own timeouts.
        try
        {
            await Task.WhenAll(_handlers.Append(shutdown.CancelAsync())).WaitAsync(timeout);
            return true;
        }
        catch (TimeoutException)
        {
            report($"[gateway] shutdown timed out with {_handlers.Count(t => !t.IsCompleted)} session(s) pending. Saves may be incomplete.");
            return false;
        }
    }
}
