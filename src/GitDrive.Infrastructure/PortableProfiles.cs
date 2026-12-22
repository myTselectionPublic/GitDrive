using System.Text.Json;
using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public sealed record DriveProfile(Guid Id, string Name, SyncProfile? Connection = null, bool Startup = false, bool AwaitingReview = false, SyncProfile? Draft = null);
public sealed record ProfileList(DriveProfile[] Profiles, bool SeparateIcons = false, int Version = 1);

// The desktop dispatcher owns mutations. Each worker receives an immutable connection snapshot.
public sealed class PortableProfiles : IDisposable
{
    private readonly FileStream lease;
    private readonly string file;
    public string Root { get; }
    public string Data => Path.Combine(Root, "GitDriveData");
    public ProfileList List { get; private set; } = new([]);
    public string State(Guid id) => Path.Combine(Data, "profiles", id.ToString("N"));
    public string DefaultFolder(Guid id) => Path.Combine(Root, "Files", id.ToString("N")[..8]);
    public DriveProfile Get(Guid id) => List.Profiles.Single(p => p.Id == id);

    // The PortableApps installer replaces App on upgrade. Keep every generated file under Data.
    public static string ProfileRoot(string application)
    {
        var bin = new DirectoryInfo(application);
        if (!File.Exists(Path.Combine(bin.FullName, "GitDrive.PortableApps"))) return bin.FullName;
        if (bin.Name != "GitDrive" || bin.Parent?.Name != "App" || bin.Parent.Parent is not { } package ||
            !File.Exists(Path.Combine(package.FullName, "GitDrivePortable.exe")) ||
            !File.Exists(Path.Combine(bin.Parent.FullName, "AppInfo", "appinfo.ini")))
            throw new IOException("Incomplete GitDrive Portable package. Reinstall the complete package before starting.");
        return Path.Combine(package.FullName, "Data");
    }

    private readonly string packageRoot;
    public PortableProfiles(string root, string? packageDirectory = null)
    {
        Root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        packageRoot = packageDirectory ?? Root;
        file = Path.Combine(Root, "profiles.json");
        var gate = Path.Combine(Data, "profiles.lock");
        SafeFileSystem.RejectReparsePoints(gate);
        Directory.CreateDirectory(Data);
        lease = new(gate, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            SafeFileSystem.RejectReparsePoints(file);
            if (!File.Exists(file))
            {
                SafeFileSystem.RejectReparsePoints(Path.Combine(Data, "profiles"));
                if (Directory.Exists(Path.Combine(Data, "profiles")) && Directory.EnumerateDirectories(Path.Combine(Data, "profiles"))
                    .Any(p => !File.Exists(Path.Combine(p, "settings.json"))))
                    throw new IOException("Missing profiles.json. Restore the matching profile list before using this package.");
                Save(List);
                return;
            }
            if (new FileInfo(file).Length > 8_000_000) throw new InvalidDataException("Profile list too large.");
            var stored = JsonSerializer.Deserialize<ProfileList>(File.ReadAllBytes(file), JsonFiles.Options);
            if (stored is not { Version: 1, Profiles: not null }) throw new InvalidDataException("Unknown profile list format.");
            var profiles = stored.Profiles.Select(p =>
            {
                if (p.Connection is not { } c) return p;
                var path = Path.GetFullPath(c.Folder, Root);
                if (!Path.IsPathFullyQualified(c.Folder) && !InsideFiles(Root, path))
                    throw new IOException("Relative profile folders must be inside Files beside GitDrive.");
                string Absolute(string folder)
                {
                    var absolute = Path.GetFullPath(folder, Root);
                    if (!Path.IsPathFullyQualified(folder) && !InsideFiles(Root, absolute))
                        throw new IOException("Relative backup folder outside Files.");
                    return absolute;
                }
                return p with { Connection = c with { Folder = path,
                    Sources = c.Sources?.Select(s => s with { Folder = Absolute(s.Folder) }).ToArray() } };
            }).ToArray();
            List = stored with { Profiles = profiles };
            Check(List);
        }
        catch { lease.Dispose(); throw; }
    }

    private static bool Within(string path, string parent) =>
        Path.TrimEndingDirectorySeparator(path).Equals(Path.TrimEndingDirectorySeparator(parent), StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(Path.TrimEndingDirectorySeparator(parent) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    internal static bool InsideFiles(string root, string path) => Within(path, Path.Combine(root, "Files"));

    public void CheckFolder(Guid id, string folder)
    {
        if (!Path.IsPathFullyQualified(folder)) throw new IOException("Choose a full folder path.");
        var path = Path.GetFullPath(folder);
        if (Within(packageRoot, path) || (Within(path, packageRoot) && !InsideFiles(Root, path)))
            throw new IOException("Choose a folder inside the portable Files folder or outside the application directory.");
        foreach (var other in List.Profiles)
            if (other.Id != id && other.Connection is { } c && c.Roots().Any(r => Within(r, path) || Within(path, r)))
                throw new IOException($"Choose a separate folder. This one overlaps {other.Name}.");
    }

    private void Check(ProfileList catalog)
    {
        var ids = new HashSet<Guid>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in catalog.Profiles)
        {
            if (p.Id == Guid.Empty || !ids.Add(p.Id) || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 40 ||
                p.Name.Any(char.IsControl) || !names.Add(p.Name.Trim()))
                throw new IOException("Use a unique profile name of 1 to 40 characters.");
            if (p.Connection is { } c) foreach (var root in c.Roots()) CheckFolder(p.Id, root);
        }
    }

    private void Save(ProfileList next)
    {
        if (!lease.CanWrite) throw new ObjectDisposedException(nameof(PortableProfiles));
        Check(next);
        string Portable(string path) => InsideFiles(Root, path) ? Path.GetRelativePath(Root, path) : path;
        var disk = next with { Profiles = next.Profiles.Select(p =>
            p.Connection is { } c
                ? p with { Connection = c with { Folder = Portable(c.Folder), Sources = c.Sources?.Select(s => s with { Folder = Portable(s.Folder) }).ToArray() } } : p).ToArray() };
        SafeFileSystem.RejectReparsePoints(file);
        var temp = file + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(disk, JsonFiles.Options);
            if (bytes.Length > 8_000_000) throw new IOException("Profile list too large.");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(true);
            }
            // Windows can briefly retain the previous file during a rapid sequence
            // of saves. Retry only the atomic rename while the source still exists.
            for (var attempt = 0; ; attempt++)
            {
                SafeFileSystem.RejectReparsePoints(file);
                try { File.Move(temp, file, true); break; }
                catch (Exception ex) when (OperatingSystem.IsWindows() && attempt < 5 &&
                    ex is IOException or UnauthorizedAccessException &&
                    (ex.HResult & 0xffff) is 5 or 32 or 33 && File.Exists(temp))
                {
                    Thread.Sleep(20 << attempt);
                }
                catch (UnauthorizedAccessException ex)
                {
                    throw new IOException("Unable to replace profiles.json. Check the package permissions and close other editors.", ex);
                }
            }
            List = next;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public DriveProfile Add(string name, SyncProfile? template = null)
    {
        template?.Validate(Data);
        var p = new DriveProfile(Guid.NewGuid(), name.Trim(), Draft: template is null ? null : template with { Folder = "", Sources = null });
        Save(List with { Profiles = [.. List.Profiles, p] });
        return p;
    }

    private void Replace(DriveProfile p) =>
        Save(List with { Profiles = List.Profiles.Select(old => old.Id == p.Id ? p : old).ToArray() });

    public void Rename(Guid id, string name) => Replace(Get(id) with { Name = name.Trim() });
    public void Startup(Guid id, bool enabled) => Replace(Get(id) with { Startup = enabled });
    public void Icons(bool separate) => Save(List with { SeparateIcons = separate });
    public void Remove(Guid id) => Save(List with { Profiles = List.Profiles.Where(p => p.Id != id).ToArray() });

    public void Connect(Guid id, SyncProfile connection, bool start = false)
    {
        var p = Get(id);
        connection.Validate(Data);
        if (p.Connection is { } old && (old.RemoteUrl != connection.RemoteUrl || old.Branch != connection.Branch ||
            !string.Equals(old.Folder, connection.Folder, StringComparison.OrdinalIgnoreCase)))
            throw new IOException("Use a new profile for another folder, repository or branch.");
        var updated = p with { Connection = connection, Draft = null, AwaitingReview = p.AwaitingReview && !start };
        if (updated != p) Replace(updated);
    }

    public async Task<DriveProfile> ImportAsync(string source, string name)
    {
        source = Path.GetFullPath(source);
        var settings = Path.Combine(source, "settings.json");
        if (!File.Exists(settings)) throw new IOException("No settings.json found in the selected profile.");
        var gate = Path.Combine(source, "sync.lock");
        SafeFileSystem.RejectReparsePoints(gate);
        using var held = new FileStream(gate, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var connection = await JsonFiles.ReadAsync<SyncProfile>(settings);
        connection.Validate(source);
        connection.Validate(Data);
        if (!Directory.Exists(connection.Folder)) throw new IOException("Restore the original sync folder before importing.");
        ProfileIdentity.Verify(connection, source);
        var p = new DriveProfile(Guid.NewGuid(), name.Trim(), connection, AwaitingReview: true);
        CheckFolder(p.Id, connection.Folder);
        var target = State(p.Id);
        Check(List with { Profiles = [.. List.Profiles, p] });
        SafeFileSystem.RejectReparsePoints(target);
        Directory.CreateDirectory(target);
        ProfileIdentity.Bind(connection, target);
        var baseline = Path.Combine(source, "baseline.json");
        if (File.Exists(baseline))
        {
            var snapshot = await new JsonSyncState(baseline).LoadAsync(default);
            await new JsonSyncState(Path.Combine(target, "baseline.json")).SaveAsync(snapshot, default);
        }
        var integrity = Path.Combine(source, "integrity.json");
        if (File.Exists(integrity))
            await JsonFiles.WriteAsync(Path.Combine(target, "integrity.json"), await JsonFiles.ReadAsync<IntegritySettings>(integrity));
        Save(List with { Profiles = [.. List.Profiles, p] });
        return p;
    }

    public void Dispose() => lease.Dispose();
}
