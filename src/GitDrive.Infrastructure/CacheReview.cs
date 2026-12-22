using System.Security.Cryptography;
using System.Text;

namespace GitDrive.Infrastructure;

public sealed record CleanupItem(string Key, string Label, long Bytes, string Signature)
{
    public override string ToString() => $"{Label}    {Bytes/1e6:N2} MB";
}

public sealed partial class StorageInspector
{
    private FileStream LockHistory()
    {
        var path = Path.Combine(directory, "history", "sync.lock");
        SafeFileSystem.RejectReparsePoints(path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    private void CheckOwner(string folder)
    {
        var path = Path.Combine(folder, "repository.owner");
        SafeFileSystem.RejectReparsePoints(path);
        if (!File.Exists(path) || File.ReadAllText(path) != $"gitdrive-cache-v1\n{Profile.RemoteUrl}\n{Profile.Branch}\n")
            throw new IOException("Cache owner mismatch. Leave these files in place.");
    }

    private IEnumerable<string> Targets(string key)
    {
        if (key == "spools") return SpoolCleanup.Review(Path.Combine(directory, "staging"));
        if (key == "hash-cache.json")
        {
            var file = Path.Combine(directory, key);
            if (!File.Exists(file)) throw new IOException("Hash cache unavailable.");
            return [file];
        }
        var browser = Path.Combine(directory, "history");
        if (key == "index" || key == "history")
        {
            CheckOwner(browser);
            return (key == "index" ? new[] { "index" } : ["index", "staging", "repository", "repository.owner"])
                .Select(p => Path.Combine(browser, p)).Where(Path.Exists);
        }
        if (!Guid.TryParseExact(key, "N", out _)) throw new IOException("Unknown cleanup target.");
        var backup = Path.Combine(directory, "maintenance-backups", key);
        CheckOwner(backup);
        return [backup];
    }

    private CleanupItem Inspect(string key, string label, CancellationToken token)
    {
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0;
        void Note(FileInfo item)
        {
            total = checked(total + item.Length);
            digest.AppendData(Encoding.UTF8.GetBytes($"{item.FullName}\0{item.Length}\0{item.LastWriteTimeUtc.Ticks}\0"));
        }
        foreach (var target in Targets(key))
        {
            SafeFileSystem.RejectReparsePoints(target);
            if (File.Exists(target)) Note(new(target));
            else Size(target, token, Note);
        }
        return new(key, label, total, Convert.ToHexString(digest.GetHashAndReset()));
    }

    public CleanupItem[] Review(CancellationToken token)
    {
        ProfileIdentity.Verify(Profile, directory);
        using var history = LockHistory();
        var result = new List<CleanupItem>();
        if (Targets("spools").Any()) result.Add(Inspect("spools", "Abandoned temporary files", token));
        if (File.Exists(Path.Combine(directory, "hash-cache.json")))
            result.Add(Inspect("hash-cache.json", "File hashes · rebuilt by sync", token));
        if (File.Exists(Path.Combine(directory, "history", "repository.owner")))
        {
            result.Add(Inspect("history", "Offline history including indexes and staging", token));
            if (Directory.Exists(Path.Combine(directory, "history", "index")))
                result.Add(Inspect("index", "History indexes only · rebuilt on browsing", token));
        }
        var backups = Path.Combine(directory, "maintenance-backups");
        SafeFileSystem.RejectReparsePoints(backups);
        if (Directory.Exists(backups))
            foreach (var backup in Directory.EnumerateDirectories(backups))
            {
                var id = Path.GetFileName(backup);
                if (Guid.TryParseExact(id, "N", out _) && File.Exists(Path.Combine(backup, "repository.owner")))
                    result.Add(Inspect(id, $"Maintenance backup · {Directory.GetCreationTime(backup):g} · {id}", token));
            }
        return result.ToArray();
    }

    public void Clean(CleanupItem reviewed, CancellationToken token)
    {
        if (repository.ProfileLease?.CanWrite != true || PendingOperations.Length > 0)
            throw new IOException("Finish interrupted operations before cleaning up.");
        using var history = LockHistory();
        ProfileIdentity.Verify(Profile, directory);
        if (Inspect(reviewed.Key, reviewed.Label, token) != reviewed)
            throw new IOException("Files changed since review. Refresh the list.");
        if (reviewed.Key == "spools")
        {
            SpoolCleanup.Sweep(Path.Combine(directory, "staging"));
            return;
        }
        foreach (var target in Targets(reviewed.Key).ToArray())
        {
            SafeFileSystem.RejectReparsePoints(target);
            if (File.Exists(target)) File.Delete(target);
            else RemoveTree(target);
        }
    }

    internal static void RemoveTree(string root)
    {
        // Never follow directory links or use recursive deletion on an unchecked path.
        var stack = new Stack<(string Path, bool Visited)>();
        stack.Push((root, false));
        while (stack.TryPop(out var item))
        {
            SafeFileSystem.RejectReparsePoints(item.Path);
            if (item.Visited) { Directory.Delete(item.Path); continue; }
            stack.Push((item.Path, true));
            foreach (var path in Directory.EnumerateFileSystemEntries(item.Path))
            {
                SafeFileSystem.RejectReparsePoints(path);
                var attr = File.GetAttributes(path);
                if ((attr & FileAttributes.ReparsePoint) != 0) throw new IOException("Linked cache entry.");
                if ((attr & FileAttributes.Directory) != 0) stack.Push((path, false));
                else
                {
                    if ((attr & FileAttributes.ReadOnly) != 0) File.SetAttributes(path, attr & ~FileAttributes.ReadOnly);
                    File.Delete(path);
                }
            }
        }
    }
}
