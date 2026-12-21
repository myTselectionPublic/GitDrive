using System.Text.RegularExpressions;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public static class RepositoryLayout
{
    public const string ReadableManifest = ".gitdrive/manifest.json";
    public const string RecoveryGuide = ".gitdrive/RECOVERY.md";
    public const string RecoveryScript = ".gitdrive/restore.ps1";
    private static readonly Regex ArchivePart = new(@"^\.gitdrive/archives/[0-9a-f]{64}/content\.gitdrive\.gz\.[0-9]{6}$", RegexOptions.CultureInvariant);

    public static string PartPath(FileEntry entry, int index)
    {
        if (!Manifest.IsHash(entry.Sha256) || index is < 0 or >= 100_000) throw new InvalidDataException("Invalid part identifier.");
        return $".gitdrive/archives/{entry.Sha256}/content.gitdrive.gz.{index + 1:D6}";
    }

    public static int ValidateTree(string tree)
    {
        var entries = tree.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        if (entries.Length > 400_000) throw new InvalidDataException("The repository tree is too large.");
        var paths = new List<string>();
        foreach (var entry in entries)
        {
            var tab = entry.IndexOf('\t');
            if (tab < 0 || !entry.StartsWith("100644 blob ", StringComparison.Ordinal))
                throw new InvalidDataException("Only regular files are permitted in a GitDrive storage branch.");
            paths.Add(entry[(tab + 1)..]);
        }
        if (!paths.Contains(ReadableManifest, StringComparer.Ordinal))
            throw new InvalidDataException("Use an empty branch or an existing GitDrive storage branch. No GitDrive manifest was found.");
        foreach (var path in paths)
        {
            if (path.StartsWith(".gitdrive/", StringComparison.Ordinal))
            {
                if (path is not (ReadableManifest or RecoveryGuide or RecoveryScript) && !ArchivePart.IsMatch(path))
                    throw new InvalidDataException("Unexpected file in the reserved .gitdrive namespace.");
            }
            else
            {
                PathRules.Validate(path);
                if (path.Split('/')[0].Equals(StorageFormat.MetadataDirectory, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Case-colliding .gitdrive metadata path.");
            }
        }
        return StorageFormat.Version;
    }

    public static IReadOnlyList<string> EnumerateFiles(string root)
    {
        SafeFileSystem.RejectReparsePoints(root);
        var result = new List<string>();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var directory))
            foreach (var path in Directory.EnumerateFileSystemEntries(directory))
            {
                if (directory == root && Path.GetFileName(path).Equals(".git", StringComparison.OrdinalIgnoreCase)) continue;
                SafeFileSystem.RejectReparsePoints(path);
                if (Directory.Exists(path)) pending.Push(path);
                else result.Add(Path.GetRelativePath(root, path).Replace('\\', '/'));
            }
        return result;
    }

    public static void RemoveEmptyDirectories(string root)
    {
        var directories = new List<string>();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out var parent))
            foreach (var directory in Directory.EnumerateDirectories(parent))
            {
                if (parent == root && Path.GetFileName(directory).Equals(".git", StringComparison.OrdinalIgnoreCase)) continue;
                SafeFileSystem.RejectReparsePoints(directory);
                directories.Add(directory);
                pending.Push(directory);
            }
        foreach (var directory in directories.OrderByDescending(path => path.Length))
            if (!Directory.EnumerateFileSystemEntries(directory).Any()) Directory.Delete(directory);
    }
}
