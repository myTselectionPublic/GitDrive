using GitDrive.Application;

namespace GitDrive.Infrastructure;

/// <summary>Watcher events are hints. Periodic complete scans repair missed/overflowed events.</summary>
public sealed class SyncWorker : IAsyncDisposable
{
    private readonly SyncEngine engine;
    private readonly TimeSpan interval;
    private readonly StorageInspector? storage;
    private readonly List<FileSystemWatcher> watchers = [];
    private readonly SemaphoreSlim wake = new(0, 1);
    private readonly CancellationTokenSource stop = new();
    private readonly CancellationTokenSource idle = new();
    private readonly SemaphoreSlim urgent = new(0, 1);
    private volatile bool suspended;
    private volatile bool offline;
    private int forceFull = 1;
    public TimeSpan? VerifyInterval { get; init; }
    private int requested;
    public TransferQueue? Queue { get; init; }
    public Func<string?>? Restriction { get; init; }
    public string? ScheduleFile { get; init; }
    public bool AtLaunch { get; init; }
    public bool DriveReturned { get; init; }
    private long groupTicks;
    public void PauseGroupUntil(DateTimeOffset? end)
    {
        Interlocked.Exchange(ref groupTicks, end?.UtcTicks ?? 0);
        NotifyChange();
    }
    private long pauseTicks;
    public void PauseUntil(DateTimeOffset? end)
    {
        Interlocked.Exchange(ref pauseTicks, end?.UtcTicks ?? 0);
        NotifyChange();
    }
    private sealed record ScheduleState(DateTimeOffset LastRun);
    private string? Blocked(RunRules rules)
    {
        if (Interlocked.Read(ref groupTicks) > DateTimeOffset.UtcNow.UtcTicks)
            return "All profiles paused · resume from All profiles";
        var ticks = Interlocked.Read(ref pauseTicks);
        if (ticks > DateTimeOffset.UtcNow.UtcTicks)
            return $"Paused until {new DateTimeOffset(ticks, TimeSpan.Zero).LocalDateTime:g}";
        if (rules.Quiet(DateTime.Now)) return $"Quiet hours until {rules.QuietTo}";
        return Restriction?.Invoke();
    }
    private Task? loop;
    private TaskCompletionSource<Guid?>? decision;
    public void Review(Guid? approval) => Volatile.Read(ref decision)?.TrySetResult(approval);
    public SyncMonitor Monitor => engine.Monitor;
    public event Action<SyncStatus>? StatusChanged;

    public SyncWorker(SyncEngine engine, string root, TimeSpan interval, StorageInspector? storage = null, BackupFolder[]? sources = null)
    {
        this.engine = engine;
        this.interval = interval;
        this.storage = storage;
        if (engine.Policy.Timing != SyncTiming.Automatic) return;
        Watch(root, "");
        foreach (var source in sources ?? []) Watch(source.Folder, source.Alias + "/");
    }

    private void Watch(string root, string prefix)
    {
        var watcher = new FileSystemWatcher(root) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
        watchers.Add(watcher);
        void Changed(object sender, FileSystemEventArgs e)
        {
            engine.Invalidate(e.Name is null ? null : prefix + e.Name);
            Signal(wake);
        }
        watcher.Changed += Changed;
        watcher.Created += Changed;
        watcher.Deleted += Changed;
        watcher.Renamed += (_, e) =>
        {
            if (e.OldName == null || e.Name == null || !File.Exists(e.FullPath)) { NotifyChange(); return; }
            engine.Invalidate(prefix + e.OldName);
            engine.Invalidate(prefix + e.Name);
            Signal(wake);
        };
        watcher.Error += (_, _) => NotifyChange();
    }

    public void Start()
    {
        if (loop is not null) throw new InvalidOperationException("Worker already started.");
        foreach (var watcher in watchers) watcher.EnableRaisingEvents = true;
        loop = Task.Run(RunAsync);
    }

    private static void Signal(SemaphoreSlim semaphore)
    {
        try { semaphore.Release(); }
        catch (SemaphoreFullException) { }
        catch (ObjectDisposedException) { }
    }

    public void RequestSync()
    {
        Interlocked.Exchange(ref requested, 1);
        NotifyChange();
    }

    private void NotifyChange()
    {
        Interlocked.Exchange(ref forceFull, 1);
        engine.Invalidate();
        Signal(wake);
        Signal(urgent);
    }

    public void SetConnectivity(bool available)
    {
        var returned = offline && available;
        offline = !available;
        if (returned && engine.Policy.Timing != SyncTiming.Manual && engine.Policy.Rules?.OnReconnect == true)
            Interlocked.Exchange(ref requested, 1);
        NotifyChange();
    }

    public void SetSuspended(bool value)
    {
        suspended = value;
        NotifyChange();
    }

    private async Task RunAsync()
    {
        var timing = engine.Policy.Timing;
        var automatic = timing == SyncTiming.Automatic;
        var period = TimeSpan.FromMinutes(engine.Policy.IntervalMinutes);
        var rules = engine.Policy.Rules ?? new RunRules();
        var manual = timing == SyncTiming.Manual;
        var calendar = timing == SyncTiming.Calendar;
        var events = timing == SyncTiming.Events;
        var scheduled = calendar || timing == SyncTiming.Interval;
        var now = DateTime.Now;
        var next = calendar ? rules.Next(now) : now + period;
        if (!manual && (AtLaunch && rules.AtStartup || DriveReturned && rules.OnDrive)) Interlocked.Exchange(ref requested, 1);
        if (scheduled && ScheduleFile != null && rules.CatchUp)
        {
            try
            {
                if (File.Exists(ScheduleFile))
                {
                    var last = (await JsonFiles.ReadAsync<ScheduleState>(ScheduleFile, stop.Token)).LastRun.LocalDateTime;
                    if (last < now) next = calendar ? rules.Next(last) : last + period;
                }
                else await JsonFiles.WriteAsync(ScheduleFile, new ScheduleState(DateTimeOffset.Now), stop.Token);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or UnauthorizedAccessException)
            {
                StatusChanged?.Invoke(new("Cannot read the last scheduled run. Using the next slot.", Category: "Waiting"));
            }
        }
        var held = false;
        string? waiting = null;
        var failures = 0;
        Guid? approval = null;
        var lastFull = System.Diagnostics.Stopwatch.StartNew();
        var recovering = engine.Journal?.Interrupted == true;
        try
        {
            while (!idle.IsCancellationRequested)
            {
                while (urgent.Wait(0)) { }
                Monitor.Reset();
                if (offline || suspended)
                {
                    held = true;
                    waiting = null;
                    StatusChanged?.Invoke(new(suspended ? "Waiting for resume" : "Offline • waiting for network",
                        IsError: !suspended, Offline: !suspended));
                    await urgent.WaitAsync(idle.Token);
                    continue;
                }
                var reasonToWait = Blocked(rules);
                if (reasonToWait != null)
                {
                    held = true;
                    if (waiting != reasonToWait) StatusChanged?.Invoke(new(reasonToWait, Category: "Waiting"));
                    waiting = reasonToWait;
                    await urgent.WaitAsync(TimeSpan.FromSeconds(10), idle.Token);
                    continue;
                }
                now = DateTime.Now;
                if (held && !rules.CatchUp && next <= now) next = calendar ? rules.Next(now) : now + period;
                held = false;
                if (!automatic && Volatile.Read(ref requested) == 0 && (manual || events || now < next))
                {
                    var message = events ? "Waiting for a sync trigger" : manual ? "Manual only · use Sync now" : $"Scheduled · next sync at {next:g}";
                    if (waiting != message && failures == 0) StatusChanged?.Invoke(new(message, Category: "Waiting"));
                    waiting = message;
                    await urgent.WaitAsync(manual || events ? TimeSpan.FromMinutes(1) :
                        TimeSpan.FromSeconds(Math.Clamp((next - now).TotalSeconds, 0.1, 60)), idle.Token);
                    continue;
                }
                waiting = null;
                using var queueWait = CancellationTokenSource.CreateLinkedTokenSource(idle.Token, stop.Token);
                if (Queue != null) StatusChanged?.Invoke(new("Waiting for sync slot", Category: "Waiting"));
                var slot = Queue == null ? null : await Queue.EnterAsync(rules.Priority, queueWait.Token);
                if (idle.IsCancellationRequested || offline || suspended || Blocked(rules) != null)
                {
                    slot?.Dispose();
                    continue;
                }
                Interlocked.Exchange(ref requested, 0);
                if (scheduled) next = calendar ? rules.Next(DateTime.Now) : DateTime.Now + period;
                if (recovering)
                {
                    StatusChanged?.Invoke(new("Recovering interrupted sync with a fresh scan", Category: "Recovery"));
                    recovering = false;
                }
                StatusChanged?.Invoke(new("Synchronizing…"));
                try
                {
                    storage?.CheckReserve();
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
                    var full = !automatic || Interlocked.Exchange(ref forceFull, 0) != 0 || lastFull.Elapsed >= (VerifyInterval ?? interval) || failures != 0;
                    var result = await engine.SyncAsync(stop.Token, once, incremental: !full);
                    if (ScheduleFile != null && scheduled)
                        await JsonFiles.WriteAsync(ScheduleFile, new ScheduleState(DateTimeOffset.Now), stop.Token);
                    if (storage != null && await storage.BudgetNoticeAsync(stop.Token) is string warning)
                        StatusChanged?.Invoke(new(warning, Category: "Budget"));
                    if (full) lastFull.Restart();
                    failures = 0;
                    StatusChanged?.Invoke(new(result.Conflicts > 0 ? $"Synced · {result.Conflicts} conflict(s) preserved" : "Everything is up to date", Result: result));
                }
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { break; }
                catch (ReviewRequiredException exception)
                {
                    slot?.Dispose();
                    slot = null;
                    var wait = new TaskCompletionSource<Guid?>(TaskCreationOptions.RunContinuationsAsynchronously);
                    Volatile.Write(ref decision, wait);
                    StatusChanged?.Invoke(new(exception.Message, true, Review: exception.Review));
                    approval = await wait.Task.WaitAsync(idle.Token);
                    Volatile.Write(ref decision, null);
                    Interlocked.Exchange(ref requested, 1);
                    continue;
                }
                catch (Exception exception)
                {
                    slot?.Dispose();
                    slot = null;
                    failures = Math.Min(failures + 1, 6);
                    var retry = TimeSpan.FromSeconds(Math.Min(Math.Max(300, rules.RetrySeconds), rules.RetrySeconds * Math.Pow(2, failures - 1)));
                    var disconnected = offline ||
                        new[] { "could not resolve", "network is unreachable", "failed to connect", "could not connect" }
                            .Any(part => exception.Message.Contains(part, StringComparison.OrdinalIgnoreCase));
                    Monitor.Report(new(""));
                    var issues = exception switch
                    {
                        DeferredFilesException files => files.Issues,
                        FileIssueException file => new[] { file },
                        _ => null
                    };
                    var locked = exception is DeferredFilesException || SafeFileSystem.SharingError(exception);
                    var reason = locked ? "File busy or inaccessible. Close other editors or check permissions. " : "";
                    StatusChanged?.Invoke(new(reason + exception.Message, IsError: true, RetryAt: !manual ? DateTimeOffset.UtcNow + retry : null,
                        Offline: disconnected, Category: exception is SpaceException || (exception.HResult & 65535) is 112 or 39 ? "LowSpace" : locked ? "Locked" : null, Issues: issues));
                    if (!manual)
                    {
                        await urgent.WaitAsync(retry, idle.Token);
                        Interlocked.Exchange(ref requested, 1);
                    }
                    continue;
                }
                finally { slot?.Dispose(); }
                if (!automatic) continue;
                // Bound automatic push frequency and back off errors even during event storms.
                await Task.Delay(TimeSpan.FromSeconds(10), idle.Token);
                await wake.WaitAsync(interval, idle.Token);
                await Task.Delay(TimeSpan.FromSeconds(2), idle.Token);
            }
        }
        catch (OperationCanceledException) when (idle.IsCancellationRequested) { }
    }

    // Do one full manual pass after closing admission. Never approve a pending review.
    public async Task FinalPassAsync(CancellationToken token)
    {
        await FinishCurrentPassAsync(token);
        token.ThrowIfCancellationRequested();
        var rules = engine.Policy.Rules ?? new RunRules();
        void Check()
        {
            if (offline || suspended) throw new IOException("Network or device unavailable.");
            if (Blocked(rules) is string reason) throw new IOException(reason);
            if (Volatile.Read(ref decision) != null) throw new IOException("Changes need review.");
        }
        Check();
        using var slot = Queue == null ? null : await Queue.EnterAsync(rules.Priority, token);
        Check();
        if (storage != null && (await storage.SettingsAsync(token)).Due(DateTimeOffset.UtcNow))
        {
            try { await storage.VerifyAsync(token); }
            catch (UninitializedStorageException) { }
        }
        await engine.SyncAsync(token);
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
        foreach (var watcher in watchers) watcher.Dispose();
        await idle.CancelAsync();
        await stop.CancelAsync();
        if (loop is not null) await loop;
        urgent.Dispose();
        wake.Dispose();
        idle.Dispose();
        stop.Dispose();
    }
}
