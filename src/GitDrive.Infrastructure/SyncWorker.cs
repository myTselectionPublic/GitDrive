using GitDrive.Application;

namespace GitDrive.Infrastructure;

/// <summary>Watcher events are hints. Periodic complete scans repair missed/overflowed events.</summary>
public sealed class SyncWorker : IAsyncDisposable
{
    private readonly SyncEngine engine;
    private readonly TimeSpan interval;
    private readonly StorageInspector? storage;
    private readonly FileSystemWatcher watcher;
    private readonly SemaphoreSlim wake = new(0, 1);
    private readonly CancellationTokenSource stop = new();
    private readonly CancellationTokenSource idle = new();
    private Task? loop;
    private TaskCompletionSource<Guid?>? decision;
    public void Review(Guid? approval) => Volatile.Read(ref decision)?.TrySetResult(approval);
    public SyncMonitor Monitor => engine.Monitor;
    public event Action<SyncStatus>? StatusChanged;

    public SyncWorker(SyncEngine engine, string root, TimeSpan interval, StorageInspector? storage = null)
    {
        this.engine = engine;
        this.interval = interval;
        this.storage = storage;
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
            while (!idle.IsCancellationRequested)
            {
                Monitor.Reset();
                StatusChanged?.Invoke(new("Synchronizing…"));
                try
                {
                    if (storage is not null && (await storage.SettingsAsync(stop.Token)).Due(DateTimeOffset.UtcNow))
                    {
                        StatusChanged?.Invoke(new("Checking storage integrity…"));
                        try
                        {
                            var report = await storage.VerifyAsync(stop.Token);
                            StatusChanged?.Invoke(new($"Storage checked · {report.Files} files · {report.LocalChanges} local and {report.MetadataChanges} branch differences"));
                        }
                        catch (UninitializedStorageException)
                        {
                            StatusChanged?.Invoke(new("Storage check deferred until after initial sync."));
                        }
                    }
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
                    approval = await wait.Task.WaitAsync(idle.Token);
                    Volatile.Write(ref decision, null);
                    continue;
                }
                catch (Exception exception)
                {
                    failures = Math.Min(failures + 1, 6);
                    var retry = TimeSpan.FromSeconds(Math.Min(300, 5 * Math.Pow(2, failures)));
                    var offline = !System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable() ||
                        new[] { "could not resolve", "network is unreachable", "failed to connect", "could not connect" }
                            .Any(part => exception.Message.Contains(part, StringComparison.OrdinalIgnoreCase));
                    Monitor.Report(new(""));
                    StatusChanged?.Invoke(new(exception.Message, IsError: true, RetryAt: DateTimeOffset.UtcNow + retry, Offline: offline));
                    await Task.Delay(retry, idle.Token);
                    continue;
                }
                // Bound automatic push frequency and back off errors even during event storms.
                await Task.Delay(TimeSpan.FromSeconds(10), idle.Token);
                await wake.WaitAsync(interval, idle.Token);
                await Task.Delay(TimeSpan.FromSeconds(2), idle.Token);
            }
        }
        catch (OperationCanceledException) when (idle.IsCancellationRequested) { }
    }

    // Stop taking new passes without interrupting Git or local materialization.
    // Review waits must end immediately because the user is opening a modal dialog.
    public async Task FinishCurrentPassAsync(CancellationToken shutdown)
    {
        await idle.CancelAsync();
        if (loop is null) return;
        try { await loop.WaitAsync(shutdown); }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested) { }
    }

    public async ValueTask DisposeAsync()
    {
        watcher.EnableRaisingEvents = false;
        watcher.Dispose();
        await idle.CancelAsync();
        await stop.CancelAsync();
        if (loop is not null) await loop;
        wake.Dispose();
        idle.Dispose();
        stop.Dispose();
    }
}
