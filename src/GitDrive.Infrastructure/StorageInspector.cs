using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

/// <summary>Runs under the profile lease with the worker stopped or between passes on its own loop.</summary>
public sealed partial class StorageInspector
{
    private readonly string directory;
    private readonly LocalWorkspace workspace;
    private readonly GitRepository repository;
    private readonly ObjectStore content;
    private readonly JsonSyncState state;
    private readonly SyncFilter filter;
    private string SettingsPath => Path.Combine(directory, "integrity.json");

    internal StorageInspector(string directory, LocalWorkspace workspace, GitRepository repository, ObjectStore content,
        JsonSyncState state, SyncFilter filter)
    {
        this.directory = directory;
        this.workspace = workspace;
        this.repository = repository;
        this.content = content;
        this.state = state;
        this.filter = filter;
    }

    internal void CheckReserve() => VolumeBudget.History(directory);
    public string ResolveSource(string relative) => workspace.ResolveSource(relative);

    public async Task<StorageReport> MeasureAsync(CancellationToken token)
    {
        var local = await workspace.ScanAsync(token);
        var baseline = filter.Included(await state.LoadAsync(token));
        var checkout = Path.Combine(directory, "repository");
        var gitObjects = Path.Combine(checkout, ".git", "objects");
        var objects = 0L;
        var repo = Size(checkout, token, file =>
        {
            if (file.FullName.StartsWith(gitObjects + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                objects = checked(objects + file.Length);
        });
        return StorageReport.Measure(local, baseline, repo, objects, Size(Path.Combine(directory, "staging"), token),
            Size(Path.Combine(directory, "maintenance-backups"), token) + Size(Path.Combine(directory, "recovery-backups"), token));
    }

    private static long Size(string root, CancellationToken token, Action<FileInfo>? inspect = null)
    {
        SafeFileSystem.RejectReparsePoints(root);
        if (!Directory.Exists(root)) return 0;
        var pending = new Stack<DirectoryInfo>();
        pending.Push(new(root));
        long bytes = 0;
        while (pending.TryPop(out var dir))
        {
            token.ThrowIfCancellationRequested();
            SafeFileSystem.RejectReparsePoints(dir.FullName);
            foreach (var item in dir.EnumerateFileSystemInfos())
            {
                token.ThrowIfCancellationRequested();
                if (item.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("A link blocks storage measurement.");
                if (item is DirectoryInfo sub) pending.Push(sub);
                else if (item is FileInfo file)
                {
                    bytes = checked(bytes + file.Length);
                    inspect?.Invoke(file);
                }
            }
        }
        return bytes;
    }

    public async Task<IntegritySettings> SettingsAsync(CancellationToken token)
    {
        SafeFileSystem.RejectReparsePoints(SettingsPath);
        return File.Exists(SettingsPath) ? await JsonFiles.ReadAsync<IntegritySettings>(SettingsPath, token) : new();
    }

    public async Task SetMonthlyAsync(bool enabled, CancellationToken token)
    {
        var settings = await SettingsAsync(token);
        await JsonFiles.WriteAsync(SettingsPath, settings with { Monthly = enabled }, token);
    }

    public async Task<IntegrityReport> VerifyAsync(CancellationToken token, IProgress<string>? progress = null)
    {
        VolumeBudget.History(directory);
        var settings = await SettingsAsync(token);
        progress?.Report("Fetching the storage branch and checking Git objects…");
        var current = await repository.RefreshAsync(token);
        if (current.IsUninitialized) throw new UninitializedStorageException();
        await repository.VerifyObjectsAsync(token);
        var declared = repository.Encryption != null ? current : await JsonFiles.ReadAsync<Manifest>(Path.Combine(directory, "repository", RepositoryLayout.ReadableManifest), token);
        declared.Validate();
        var archives = current.Files.Where(p => p.Value.Encoding == "gzip").DistinctBy(p => p.Value.Sha256).ToArray();
        var parts = 0;
        foreach (var (name, entry) in archives)
        {
            progress?.Report("Verifying archive for " + name);
            try
            {
                if (repository.Encryption == null) await content.VerifyArchiveAsync(entry, token);
                else
                {
                    var path = Path.Combine(directory,"staging","verify-"+Guid.NewGuid().ToString("N"));
                    try { await content.RestoreAsync(entry,path,token); }
                    finally { if (File.Exists(path)) File.Delete(path); }
                }
            }
            catch (InvalidDataException ex) { throw new InvalidDataException($"Archive check failed for {name}. {ex.Message}", ex); }
            parts += entry.Parts.Count;
        }
        progress?.Report("Comparing local files with the last successful sync…");
        var local = await workspace.ScanAsync(token);
        var baseline = filter.Included(await state.LoadAsync(token));
        var details = new List<string>();
        int Differences(Manifest reference, IReadOnlyDictionary<string, Fingerprint> actual, string label)
        {
            var count = 0;
            foreach (var path in reference.Files.Keys.Union(actual.Keys, StringComparer.Ordinal))
            {
                token.ThrowIfCancellationRequested();
                var expected = reference.Files.GetValueOrDefault(path)?.Fingerprint;
                var found = actual.GetValueOrDefault(path);
                if (expected == found) continue;
                count++;
                if (details.Count < 100)
                    details.Add($"{label} · {(expected is null ? "Added" : found is null ? "Missing" : "Changed")} · {path}");
            }
            return count;
        }
        var report = new IntegrityReport(DateTimeOffset.UtcNow, repository.Head!, current.Files.Count, archives.Length, parts,
            Differences(baseline, local, "Local"),
            Differences(declared, current.Files.ToDictionary(p => p.Key, p => p.Value.Fingerprint), "Branch"), details.ToArray());
        await JsonFiles.WriteAsync(SettingsPath, settings with { LastCheck = report }, token);
        return report;
    }
}

internal sealed class UninitializedStorageException() : IOException("Complete an initial sync before verifying storage.") { }
