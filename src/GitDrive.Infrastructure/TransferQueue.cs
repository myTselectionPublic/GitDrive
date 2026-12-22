namespace GitDrive.Infrastructure;

public sealed class TransferQueue
{
    private readonly List<Ticket> waiting = [];
    private int active;
    private int limit = 4;
    public int Limit
    {
        get { lock (waiting) return limit; }
        set
        {
            if (value is < 1 or > 32) throw new ArgumentOutOfRangeException(nameof(value));
            lock (waiting) { limit = value; Dispatch(); }
        }
    }

    private sealed class Ticket(TransferQueue queue, int priority) : IDisposable
    {
        internal readonly TaskCompletionSource Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal readonly int Priority = priority;
        public void Dispose()
        {
            lock (queue.waiting) { queue.active--; queue.Dispatch(); }
        }
    }

    private void Dispatch()
    {
        while (active < limit && waiting.Count > 0)
        {
            var next = waiting.MaxBy(t => t.Priority)!;
            waiting.Remove(next);
            active++;
            next.Ready.SetResult();
        }
    }

    public async Task<IDisposable> EnterAsync(int priority, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var ticket = new Ticket(this, priority);
        lock (waiting) { waiting.Add(ticket); Dispatch(); }
        using var registration = token.Register(() =>
        {
            lock (waiting)
                if (waiting.Remove(ticket)) ticket.Ready.TrySetCanceled(token);
        });
        await ticket.Ready.Task;
        return ticket;
    }
}
