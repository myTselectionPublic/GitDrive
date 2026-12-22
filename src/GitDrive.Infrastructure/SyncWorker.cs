using GitDrive.Application;

namespace GitDrive.Infrastructure;

/// <summary>Watcher events are hints. Periodic complete scans repair missed/overflowed events.</summary>
public sealed class SyncWorker : IAsyncDisposable
{
    private readonly SyncEngine engine;
    private readonly TimeSpan interval;
    private readonly FileSystemWatcher watcher;
    private readonly SemaphoreSlim wake = new(0, 1);
    private readonly CancellationTokenSource stop = new();
    private Task? loop;
    private TaskCompletionSource<Guid?>? decision;
    public void Review(Guid? approval) => Volatile.Read(ref decision)?.TrySetResult(approval);
    public event Action<SyncStatus>? StatusChanged;

    public SyncWorker(SyncEngine engine, string root, TimeSpan interval)
    {
        this.engine = engine;
        this.interval = interval;
        watcher = new(root) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
        watcher.Changed += (_, _) => RequestSync();
        watcher.Created += (_, _) => RequestSync();
        watcher.Deleted += (_, _) => RequestSync();
        watcher.Renamed += (_, _) => RequestSync();
        watcher.Error += (_, _) => RequestSync();
    }

    public void Start()
    {
        if (loop is not null) throw new InvalidOperationException("Worker already started.");
        watcher.EnableRaisingEvents = true;
        loop = Task.Run(RunAsync);
    }

    public void RequestSync()
    {
        try { wake.Release(); } catch (SemaphoreFullException) { }
    }

    private async Task RunAsync()
    {
        var failures = 0;
        Guid? approval = null;
        try
        {
            while (!stop.IsCancellationRequested)
            {
                StatusChanged?.Invoke(new("Synchronizing…"));
                try
                {
                    var once = approval;
                    approval = null;
                    var result = await engine.SyncAsync(stop.Token, once);
                    failures = 0;
                    StatusChanged?.Invoke(new(result.Conflicts > 0 ? $"Synced · {result.Conflicts} conflict(s) preserved" : "Everything is up to date", Result: result));
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
                catch (ReviewRequiredException exception)
                {
                    var wait = new TaskCompletionSource<Guid?>(TaskCreationOptions.RunContinuationsAsynchronously);
                    Volatile.Write(ref decision, wait);
                    StatusChanged?.Invoke(new(exception.Message, true, Review: exception.Review));
                    approval = await wait.Task.WaitAsync(stop.Token);
                    Volatile.Write(ref decision, null);
                    continue;
                }
                catch (Exception exception)
                {
                    failures = Math.Min(failures + 1, 6);
                    StatusChanged?.Invoke(new(exception.Message, IsError: true));
                }
                // Bound automatic push frequency and back off errors even during event storms.
                await Task.Delay(TimeSpan.FromSeconds(failures == 0 ? 10 : Math.Min(300, 5 * Math.Pow(2, failures))), stop.Token);
                await wake.WaitAsync(interval, stop.Token);
                await Task.Delay(TimeSpan.FromSeconds(2), stop.Token);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
    }

    public async ValueTask DisposeAsync()
    {
        watcher.EnableRaisingEvents = false;
        watcher.Dispose();
        await stop.CancelAsync();
        if (loop is not null) await loop;
        wake.Dispose();
        stop.Dispose();
    }
}
