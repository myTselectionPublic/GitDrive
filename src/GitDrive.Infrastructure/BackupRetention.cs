using GitDrive.Core;

namespace GitDrive.Infrastructure;

public sealed record BackupPolicy(int Days = 0, int Keep = 0, int Megabytes = 0, Guid[]? Protected = null);
public sealed record BackupItem(Guid Id, DateTimeOffset Created, long Bytes, bool Protected, bool Remove = false)
{
    public override string ToString() =>
        $"{(Remove ? "Remove" : Protected ? "Protected" : "Keep")}    {Created.LocalDateTime:g}    {Bytes:N0} bytes    {Id:N}";
}

public sealed class BackupRetention(string data)
{
    private sealed record Catalog(DateTimeOffset Created, Dictionary<string, Fingerprint> Files);
    private string Settings => Path.Combine(data, "backup-retention.json");
    private string Record(Guid id) => Path.Combine(data, "backup-catalog", id.ToString("N") + ".json");
    private string Folder(Guid id) => Path.Combine(data, "recovery-backups", id.ToString("N"));

    internal static async Task RegisterAsync(string directory, string[] paths, IReadOnlyDictionary<string, Fingerprint> expected, CancellationToken token)
    {
        if (Directory.GetParent(directory) is not { Name: "recovery-backups", Parent: { } state }) return;
        var id = Guid.ParseExact(Path.GetFileName(directory), "N");
        var entry = new Catalog(DateTimeOffset.UtcNow, paths.ToDictionary(p => p, p => expected[p]));
        await JsonFiles.WriteAsync(new BackupRetention(state.FullName).Record(id), entry, token);
    }

    public async Task<BackupPolicy> LoadAsync(CancellationToken token) =>
        File.Exists(Settings) ? await JsonFiles.ReadAsync<BackupPolicy>(Settings, token) : new();

    public Task SaveAsync(BackupPolicy policy, CancellationToken token)
    {
        if (policy.Days is not (0 or 7 or 30 or 90 or 365) || policy.Keep < 0 || policy.Megabytes < 0)
            throw new ArgumentException("Choose a retention period and use nonnegative whole numbers.");
        return JsonFiles.WriteAsync(Settings, policy, token);
    }

    public async Task<BackupItem[]> PreviewAsync(CancellationToken token)
    {
        var policy = await LoadAsync(token);
        var items = new List<BackupItem>();
        var root = Path.Combine(data, "recovery-backups");
        SafeFileSystem.RejectReparsePoints(root);
        if (!Directory.Exists(root)) return [];
        foreach (var dir in Directory.EnumerateDirectories(root))
        {
            token.ThrowIfCancellationRequested();
            SafeFileSystem.RejectReparsePoints(dir);
            if (!Guid.TryParseExact(Path.GetFileName(dir), "N", out var id) || !File.Exists(Record(id))) continue;
            var record = await JsonFiles.ReadAsync<Catalog>(Record(id), token);
            items.Add(new(id, record.Created, record.Files.Values.Sum(f => f.Length), policy.Protected?.Contains(id) == true));
        }
        var sorted = items.OrderByDescending(x => x.Created).ThenBy(x => x.Id).ToArray();
        long total = sorted.Where(x => x.Protected).Sum(x => x.Bytes);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-policy.Days);
        var over = false;
        for (int i = 0; i < sorted.Length; i++)
        {
            var item = sorted[i];
            if (item.Protected) continue;
            over |= policy.Megabytes > 0 && total + item.Bytes > policy.Megabytes * 1_000_000L;
            if (over || policy.Days > 0 && item.Created < cutoff || policy.Keep > 0 && i >= policy.Keep)
                sorted[i] = item with { Remove = true };
            else total += item.Bytes;
        }
        return sorted;
    }

    // Only delete files in reviewed operations. A changed or unrecognized file blocks cleanup.
    public async Task CleanAsync(BackupItem[] reviewed, CancellationToken token)
    {
        var leasePath = Path.Combine(data, "sync.lock");
        SafeFileSystem.RejectReparsePoints(leasePath);
        using var lease = new FileStream(leasePath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        if (ProfileDiagnostics.Pending(data) || File.Exists(Path.Combine(data, "operation.json")) ||
            File.Exists(Path.Combine(data, "reinitialize.json")))
            throw new IOException("Resolve pending sync or maintenance before cleaning backups.");
        var current = await PreviewAsync(token);
        if (!current.SequenceEqual(reviewed)) throw new IOException("Backup list changed. Preview again.");
        foreach (var item in current.Where(x => x.Remove))
        {
            var root = Folder(item.Id);
            var catalog = await JsonFiles.ReadAsync<Catalog>(Record(item.Id), token);
            var actual = await new LocalWorkspace(root).ScanAsync(token);
            if (actual.Count != catalog.Files.Count || actual.Any(p => catalog.Files.GetValueOrDefault(p.Key) != p.Value))
                throw new IOException("Backup contents changed. Check recovery-backups.");
            foreach (var (relative, hash) in actual)
            {
                var file = PathRules.Resolve(root, relative);
                SafeFileSystem.RejectReparsePoints(file);
                using (var guard = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                {
                    if (await Hashing.FileAsync(file, token) != hash) throw new IOException("Backup changed during cleanup.");
                    File.Delete(file);
                }
                for (var dir = Path.GetDirectoryName(file)!; dir != root && !Directory.EnumerateFileSystemEntries(dir).Any(); dir = Path.GetDirectoryName(dir)!)
                    Directory.Delete(dir);
            }
            Directory.Delete(root);
            File.Delete(Record(item.Id));
        }
    }
}
