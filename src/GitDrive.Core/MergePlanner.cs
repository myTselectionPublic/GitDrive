namespace GitDrive.Core;

public sealed record PlannedFile(string SourcePath, Fingerprint Fingerprint, FileEntry? RemoteEntry);
public sealed record FileConflict(string Path, string? Copy, Fingerprint? Local, Fingerprint? Remote);
public sealed record MergePlan(SortedDictionary<string, PlannedFile> Files, int Conflicts)
{
    public List<FileConflict> Reviews { get; init; } = [];
}

/// <summary>Three-way reconciliation. An edit always survives a simultaneous edit or deletion.</summary>
public static class MergePlanner
{
    public static MergePlan Plan(Manifest baseline, IReadOnlyDictionary<string, Fingerprint> local, Manifest remote)
    {
        baseline.Validate();
        remote.Validate();
        var paths = baseline.Files.Keys.Concat(local.Keys).Concat(remote.Files.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        var occupied = new HashSet<string>(paths, StringComparer.OrdinalIgnoreCase);
        var files = new SortedDictionary<string, PlannedFile>(StringComparer.Ordinal);
        var conflicts = new List<FileConflict>();
        foreach (var path in paths)
        {
            var b = baseline.Files.GetValueOrDefault(path)?.Fingerprint;
            var l = local.GetValueOrDefault(path);
            var rEntry = remote.Files.GetValueOrDefault(path);
            var r = rEntry?.Fingerprint;
            if (l == r || l == b)
            {
                if (rEntry is not null) files[path] = new(path, r!, rEntry);
            }
            else if (r == b)
            {
                if (l is not null) files[path] = new(path, l, null);
            }
            else
            {
                string? copy = null;
                if (rEntry is not null) files[path] = new(path, r!, rEntry);
                if (l is not null)
                {
                    var target = r is null ? path : ConflictPath(path, l, occupied, local, remote);
                    files[target] = new(path, l, null);
                    if (target != path) copy = target;
                }
                conflicts.Add(new(path, copy, l, r));
            }
        }
        // Validate names and file/directory conflicts before any publication or local mutation.
        var structure = new Manifest { Version = remote.Version };
        foreach (var (path, value) in files)
            structure.Files[path] = new(value.Fingerprint.Sha256, 0, "raw", [new(0, value.Fingerprint.Sha256)]);
        structure.Validate();
        return new(files, conflicts.Count) { Reviews = conflicts };
    }

    private static string ConflictPath(string path, Fingerprint localFile, HashSet<string> occupied,
        IReadOnlyDictionary<string, Fingerprint> local, Manifest remote)
    {
        var slash = path.LastIndexOf('/');
        var directory = slash < 0 ? "" : path[..(slash + 1)];
        var name = path[(slash + 1)..];
        var extension = Path.GetExtension(name);
        if (extension.Length > 40) extension = "";
        var stem = extension.Length == 0 ? name : name[..^extension.Length];
        if (stem.Length > 120) stem = stem[..120];
        for (var i = 0; ; i++)
        {
            var suffix = i == 0 ? "" : $" {i}";
            var candidate = $"{directory}{stem} (GitDrive conflict {localFile.Sha256[..12]}{suffix}){extension}";
            if (occupied.Add(candidate) || local.GetValueOrDefault(candidate) == localFile || remote.Files.GetValueOrDefault(candidate)?.Fingerprint == localFile)
                return candidate;
        }
    }
}
