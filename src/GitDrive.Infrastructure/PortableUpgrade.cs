using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

// Stages and backups are siblings on the application volume. Never swap a catalog or a visible folder.
public static class PortableUpgrade
{
    private static readonly string[] Names = ["tools", "tools.sha256.json", "site", "docs", "CHANGELOG.md", "LICENSE.txt",
        "DOTNET-LICENSE.txt", "DOTNET-ThirdPartyNotices.txt", "README.md", "THIRD-PARTY-NOTICES.md", "GitDrive.Desktop.exe"];
    private static string Area(string root) => Path.Combine(root, "GitDriveData", "updates");
    private static string Fresh(string root, string prefix)
    {
        var path = Path.Combine(Area(root), prefix + Guid.NewGuid().ToString("N"));
        SafeFileSystem.RejectReparsePoints(path);
        Directory.CreateDirectory(path);
        return path;
    }

    public static string Stage(string root, Stream archive)
    {
        using var zip = new ZipArchive(archive, ZipArchiveMode.Read, true);
        long total = 0;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (zip.Entries.Count > 60000) throw new InvalidDataException("Too many archive entries.");
        foreach (var entry in zip.Entries)
        {
            var name = entry.FullName.TrimEnd('/');
            var first = name.Split('/')[0];
            if (!Names.Contains(first, StringComparer.Ordinal) || !seen.Add(name) ||
                (first is not ("docs" or "site" or "tools") && first != name) ||
                (total = checked(total + entry.Length)) > 2_500_000_000)
                throw new InvalidDataException("Unexpected application archive layout.");
            PathRules.Validate(name);
        }
        if (new DriveInfo(Path.GetPathRoot(root)!).AvailableFreeSpace < total + 32_000_000L)
            throw new IOException("Free space for the extracted application and try again.");
        var stage = Fresh(root, "stage-");
        try
        {
            foreach (var entry in zip.Entries)
            {
                var path = PathRules.Resolve(stage, entry.FullName.TrimEnd('/'));
                SafeFileSystem.RejectReparsePoints(path);
                if (entry.FullName.EndsWith('/')) { Directory.CreateDirectory(path); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                entry.ExtractToFile(path);
            }
            ValidateBundle(stage);
            if (File.Exists(Path.Combine(stage, "tools.sha256.json"))) AuditTools(stage);
            return stage;
        }
        catch { DiscardStage(root, stage); throw; }
    }

    private static void ValidateBundle(string folder)
    {
        foreach (var name in new[] { "git", "gh", "glab" }) NativeTools.Executable(name, folder);
        if (!Directory.Exists(Path.Combine(folder, "tools")) || !File.Exists(Path.Combine(folder, "GitDrive.Desktop.exe")))
            throw new InvalidDataException("GitDrive bundled tools are incomplete. Reinstall the complete package.");
    }

    // Only discard the private stage created by this operation. Never follow links.
    public static void DiscardStage(string root, string stage)
    {
        if (!string.Equals(Path.GetDirectoryName(stage), Area(root), StringComparison.OrdinalIgnoreCase) ||
            !Path.GetFileName(stage).StartsWith("stage-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(Path.GetFileName(stage)[6..], "N", out _))
            throw new IOException("Unexpected staging folder.");
        Drop(stage);
    }

    public static Backup ReviewBackup(string root, string folder)
    {
        var leaf = Path.GetFileName(folder);
        if (!string.Equals(Path.GetDirectoryName(folder), Area(root), StringComparison.OrdinalIgnoreCase) ||
            !leaf.StartsWith("previous-", StringComparison.Ordinal) || !Guid.TryParseExact(leaf[9..], "N", out _))
            throw new IOException("Choose a previous-version folder inside this installation's updates directory.");
        var file = Path.Combine(folder, "rollback.json");
        SafeFileSystem.RejectReparsePoints(file);
        if (!File.Exists(file) || !File.Exists(Path.Combine(folder, "GitDrive.Desktop.exe")) ||
            Directory.EnumerateFileSystemEntries(folder).Any(p => Path.GetFileName(p) != "rollback.json" && !Names.Contains(Path.GetFileName(p))))
            throw new IOException("Incomplete backup or unrelated files. Review the folder manually.");
        var backup = JsonSerializer.Deserialize<Backup>(File.ReadAllText(file));
        if (backup == null || backup.Digest != Seal(folder)) throw new IOException("Backup contents changed. No files removed.");
        return backup;
    }

    public static void RemoveBackup(string root, string folder, Backup reviewed)
    {
        if (ReviewBackup(root, folder) != reviewed) throw new IOException("Backup changed. Review again.");
        Drop(folder);
    }

    private static void Drop(string path)
    {
        SafeFileSystem.RejectReparsePoints(path);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new IOException("Unexpected link.");
        if (!Directory.Exists(path)) File.Delete(path);
        else
        {
            foreach (var child in Directory.EnumerateFileSystemEntries(path)) Drop(child);
            Directory.Delete(path);
        }
    }

    public static string AuditTools(string root)
    {
        ValidateBundle(root);
        var inventory = Path.Combine(root, "tools.sha256.json");
        SafeFileSystem.RejectReparsePoints(inventory);
        var tools = Path.Combine(root, "tools");
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(tools, "toolchain.json")));
        var versions = string.Join(" · ", manifest.RootElement.GetProperty("components").EnumerateArray()
            .Select(c => c.GetProperty("id").GetString() + " " + c.GetProperty("version").GetString()));
        if (!File.Exists(inventory)) return versions + ". No checksum inventory in this version.";
        using var list = JsonDocument.Parse(File.ReadAllText(inventory));
        var count = 0;
        foreach (var item in list.RootElement.EnumerateArray())
        {
            var name = item.GetProperty("path").GetString()!;
            var path = PathRules.Resolve(tools, name);
            SafeFileSystem.RejectReparsePoints(path);
            using var stream = File.OpenRead(path);
            if (Convert.ToHexString(SHA256.HashData(stream)) != item.GetProperty("sha256").GetString())
                throw new IOException("Damaged tool file: " + name);
            count++;
        }
        if (count < 4) throw new InvalidDataException("Incomplete tool inventory.");
        return versions + $" · {count} tool files checked";
    }

    public static string Seal(string folder)
    {
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Walk(string path)
        {
            SafeFileSystem.RejectReparsePoints(path);
            if (Directory.Exists(path))
            {
                foreach (var child in Directory.EnumerateFileSystemEntries(path).Order(StringComparer.Ordinal)) Walk(child);
                return;
            }
            if (!File.Exists(path)) return;
            digest.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(folder, path) + "\0"));
            using var file = File.OpenRead(path);
            digest.AppendData(SHA256.HashData(file));
        }
        foreach (var name in Names) Walk(Path.Combine(folder, name));
        return Convert.ToHexStringLower(digest.GetHashAndReset());
    }

    public static string Swap(string root, string incoming, string expected, string currentVersion,
        IEnumerable<string> sources, Action<string>? afterMove = null)
    {
        static bool Inside(string path, string parent)
        {
            var relative = Path.GetRelativePath(parent, path);
            return !Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
        }
        SafeFileSystem.RejectReparsePoints(root);
        var leaf = Path.GetFileName(incoming);
        if (!((leaf.StartsWith("stage-", StringComparison.Ordinal) && Guid.TryParseExact(leaf[6..], "N", out _)) ||
              (leaf.StartsWith("previous-", StringComparison.Ordinal) && Guid.TryParseExact(leaf[9..], "N", out _))))
            throw new IOException("Unknown application staging directory.");
        if (!string.Equals(Path.GetDirectoryName(incoming), Area(root), StringComparison.OrdinalIgnoreCase) ||
            File.Exists(Path.Combine(root, "GitDrive.PortableApps")) || !File.Exists(Path.Combine(root, "GitDrive.Desktop.exe")))
            throw new IOException("Application layout changed.");
        foreach (var source in sources)
            foreach (var name in Names)
                if (Inside(source, Path.Combine(root, name)) || Inside(Path.Combine(root, name), source))
                    throw new IOException("Move the sync source outside the program files before updating.");
        ValidateBundle(incoming);
        if (Seal(incoming) != expected) throw new IOException("Prepared files changed. Check the release again.");
        var backup = Fresh(root, "previous-");
        var old = Seal(root);
        File.WriteAllText(Path.Combine(backup, "pending.txt"), "Interrupted upgrade. Check program files in this folder and in the application root. Preserve Files and GitDriveData.");

        var steps = new Stack<(string From, string To)>();
        static void Move(string from, string to)
        {
            if (Directory.Exists(from)) Directory.Move(from, to);
            else File.Move(from, to);
        }
        try
        {
            foreach (var name in Names)
            {
                var current = Path.Combine(root, name);
                var prior = Path.Combine(backup, name);
                var next = Path.Combine(incoming, name);
                if (File.Exists(current) || Directory.Exists(current))
                {
                    Move(current, prior);
                    steps.Push((prior, current));
                }
                if (File.Exists(next) || Directory.Exists(next))
                {
                    Move(next, current);
                    steps.Push((current, next));
                }
                afterMove?.Invoke(name);
            }
            if (Seal(root) != expected || Seal(backup) != old) throw new IOException("Update verification failed.");
            File.WriteAllText(Path.Combine(backup, "rollback.json"), JsonSerializer.Serialize(new Backup(currentVersion, old)));
            File.Delete(Path.Combine(backup, "pending.txt"));
            return backup;
        }
        catch
        {
            while (steps.TryPop(out var step)) Move(step.From, step.To);
            File.Delete(Path.Combine(backup, "pending.txt"));
            throw;
        }
    }

    public sealed record Backup(string Version, string Digest);
    public static (string Path, Backup Record)? Previous(string root)
    {
        var area = Area(root);
        SafeFileSystem.RejectReparsePoints(area);
        if (!Directory.Exists(area)) return null;
        foreach (var dir in Directory.EnumerateDirectories(area, "previous-*").OrderByDescending(Directory.GetCreationTimeUtc))
        {
            if (!Guid.TryParseExact(Path.GetFileName(dir)[9..], "N", out _)) continue;
            if (File.Exists(Path.Combine(dir, "pending.txt"))) continue;
            var file = Path.Combine(dir, "rollback.json");
            SafeFileSystem.RejectReparsePoints(file);
            if (!File.Exists(file) || !File.Exists(Path.Combine(dir, "GitDrive.Desktop.exe"))) continue;
            var record = JsonSerializer.Deserialize<Backup>(File.ReadAllText(file)) ?? throw new IOException("Invalid backup record.");
            return (dir, record);
        }
        return null;
    }
}
