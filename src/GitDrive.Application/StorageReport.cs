using GitDrive.Core;

namespace GitDrive.Application;

public sealed record FolderUsage(string Folder, int Files, long Bytes);
public sealed record DuplicateGroup(Fingerprint Content, string[] Paths)
{
    public long ExtraBytes => checked(Content.Length * (Paths.Length - 1));
}

public sealed record StorageReport(int Files, long LocalBytes, FolderUsage[] Folders, DuplicateGroup[] Duplicates,
    long SnapshotBytes, long ArchiveSavings, long RepositoryBytes, long GitObjects, long StagingBytes, long BackupBytes)
{
    public long ExtraBytes => Duplicates.Sum(g => g.ExtraBytes);

    public static StorageReport Measure(IReadOnlyDictionary<string, Fingerprint> local, Manifest baseline,
        long repositoryBytes, long gitObjects, long stagingBytes, long backupBytes)
    {
        baseline.Validate();
        var folders = local.GroupBy(p => p.Key.Contains('/') ? p.Key[..(p.Key.IndexOf('/') + 1)] : "(root files)")
            .Select(g => new FolderUsage(g.Key, g.Count(), g.Sum(p => p.Value.Length)))
            .OrderByDescending(f => f.Bytes).ThenBy(f => f.Folder, StringComparer.Ordinal).ToArray();
        var duplicates = local.GroupBy(p => p.Value).Where(g => g.Count() > 1)
            .Select(g => new DuplicateGroup(g.Key, g.Select(p => p.Key).Order(StringComparer.Ordinal).ToArray()))
            .OrderByDescending(g => g.ExtraBytes).ThenBy(g => g.Paths[0], StringComparer.Ordinal).ToArray();
        // One archive per unique original, even when several paths reference it.
        var archives = baseline.Files.Values.Where(f => f.Encoding == "gzip").DistinctBy(f => f.Sha256).ToArray();
        var compressed = archives.Sum(f => f.Parts.Sum(p => p.Length));
        var payload = baseline.Files.Values.Where(f => f.Encoding == "raw").Sum(f => f.Length) + compressed;
        return new(local.Count, folders.Sum(f => f.Bytes), folders, duplicates, payload,
            archives.Sum(f => f.Length) - compressed, repositoryBytes, gitObjects, stagingBytes, backupBytes);
    }
}

public sealed record IntegrityReport(DateTimeOffset CheckedAt, string Commit, int Files, int Archives, int Parts,
    int LocalChanges, int MetadataChanges, string[] Details);

public sealed record IntegritySettings(bool Monthly = false, IntegrityReport? LastCheck = null)
{
    public bool Due(DateTimeOffset now) => Monthly && (LastCheck is null || LastCheck.CheckedAt.AddMonths(1) <= now);
}
