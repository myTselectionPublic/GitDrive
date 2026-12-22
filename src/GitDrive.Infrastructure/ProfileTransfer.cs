using System.Text.Json;

namespace GitDrive.Infrastructure;

public sealed partial class PortableProfiles
{
    private readonly Func<string, string?>? volume;
    public string PackageRoot => packageRoot;
    public string BackupDirectory => Path.Combine(Data, "settings-backups");

    public string ResolvePath(string value)
    {
        if (Path.IsPathFullyQualified(value)) return Path.GetFullPath(value);
        var anchor = Root;
        var suffix = value;
        foreach (var (token, path) in new[] { ("%APPDIR%", Root), ("%DRIVE%", Path.GetPathRoot(Root)!),
                     ("%USERPROFILE%", Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) })
        {
            if (!value.StartsWith(token + "/", StringComparison.OrdinalIgnoreCase) &&
                !value.StartsWith(token + "\\", StringComparison.OrdinalIgnoreCase)) continue;
            anchor = path;
            suffix = value[(token.Length + 1)..];
            break;
        }
        if (Path.IsPathRooted(suffix) || suffix.Replace('\\','/').Split('/').Contains(".."))
            throw new IOException("Use a folder below the selected base.");
        var result = Path.GetFullPath(suffix, anchor);
        if ((Path.GetPathRoot(anchor) != anchor && !Within(result, anchor)) || (anchor == Root && !InsideFiles(Root, result)))
            throw new IOException("Use Files/Name, %APPDIR%/Files/Name, %DRIVE%/Name or %USERPROFILE%/Name.");
        return result;
    }

    private string? IdentifyPath(string path) => InsideFiles(Root, path) ? null : volume?.Invoke(path);
    public SyncProfile Identify(SyncProfile c) => c with
    {
        Volume = c.Volume ?? IdentifyPath(c.Folder),
        Sources = c.Sources?.Select(s => s with { Volume = s.Volume ?? IdentifyPath(s.Folder) }).ToArray()
    };

    private string Locate(string path, string? id)
    {
        var full = ResolvePath(path);
        if (id == null || volume == null || volume(full) == id) return full;
        var matches = DriveInfo.GetDrives().Where(d => (d.DriveType is DriveType.Fixed or DriveType.Removable) &&
            volume(d.Name) == id).ToArray();
        return matches.Length == 1 ? Path.Combine(matches[0].Name, Path.GetRelativePath(Path.GetPathRoot(full)!, full)) : full;
    }

    public SyncProfile Locate(SyncProfile c) => c with
    {
        Folder = Locate(c.Location ?? c.Folder, c.Volume),
        Sources = c.Sources?.Select(s => s with { Folder = Locate(s.Folder, s.Volume) }).ToArray()
    };

    public void EnsureAvailable(SyncProfile c, bool allowNew = false)
    {
        void Verify(string path, string? id, bool create)
        {
            if ((id != null && volume?.Invoke(path) != id) || (!create && !Directory.Exists(path)))
                throw new DirectoryNotFoundException($"Waiting for the original drive or folder: {path}");
            SafeFileSystem.RejectReparsePoints(path);
        }
        Verify(c.Folder, c.Volume, allowNew);
        foreach (var s in c.Sources ?? []) Verify(s.Folder, s.Volume, false);
    }

    private ProfileList Expand(ProfileList catalog) => catalog with
    {
        Profiles = catalog.Profiles.Select(p => p.Connection is { } c ? p with { Connection = Locate(c) } : p).ToArray()
    };

    private ProfileList Pack(ProfileList catalog)
    {
        string Portable(string path) => InsideFiles(Root, path) ? Path.GetRelativePath(Root, path) : path;
        return catalog with { Profiles = catalog.Profiles.Select(p => p.Connection is { } c
            ? p with { Connection = c with { Folder = Portable(c.Folder),
                Sources = c.Sources?.Select(s => s with { Folder = Portable(s.Folder) }).ToArray() } } : p).ToArray() };
    }

    public void Personalize(Guid id, bool disabled, string symbol, string color) =>
        Replace(Get(id) with { Disabled = disabled, Symbol = symbol, Color = color });

    public void Backup(string destination, Guid? id = null)
    {
        var selected = id.HasValue ? List with { Profiles = [Get(id.Value)] } : List;
        var preferences = Path.Combine(Data, "dashboard.json");
        if (!id.HasValue && File.Exists(preferences))
        {
            SafeFileSystem.RejectReparsePoints(preferences);
            var view = JsonSerializer.Deserialize<DashboardSettings>(File.ReadAllText(preferences), JsonFiles.Options)?.Validate();
            selected = selected with { Appearance = view is null ? null : view with
                { PausedUntil = null, Selected = null, Left = null, Top = null, CheckOnLaunch = false, RemindAfter = null, Skipped = null } };
        }
        foreach (var profile in selected.Profiles)
        {
            profile.Connection?.Validate(Data, offline: true);
            if (profile.Draft is { } draft) (draft with { Folder = DefaultFolder(profile.Id) }).Validate(Data, offline: true);
        }
        SafeFileSystem.RejectReparsePoints(destination);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
        var temp = destination + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, Pack(selected), JsonFiles.Options);
                stream.Flush(true);
            }
            File.Move(temp, destination);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    public string BackupNow()
    {
        var path = Path.Combine(BackupDirectory, $"profiles-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.json");
        Backup(path);
        return path;
    }

    public DriveProfile[] ImportSettings(string source, bool restore)
    {
        SafeFileSystem.RejectReparsePoints(source);
        if (new FileInfo(source).Length > 8_000_000) throw new IOException("Profile file too large.");
        var stored = JsonSerializer.Deserialize<ProfileList>(File.ReadAllBytes(source), JsonFiles.Options);
        if (stored is not { Version: 1, Profiles.Length: > 0 and <= 200 }) throw new IOException("Invalid or empty profile file.");
        var view = restore ? stored.Appearance?.Validate() : null;
        var incoming = Expand(stored with { Appearance = null });
        Check(incoming);
        var profiles = restore ? new List<DriveProfile>() : List.Profiles.ToList();
        var result = new List<DriveProfile>();
        foreach (var item in incoming.Profiles)
        {
            item.Connection?.Validate(Data, offline: true);
            if (item.Draft is { } draft) (draft with { Folder = DefaultFolder(item.Id) }).Validate(Data, offline: true);
            var name = item.Name;
            for (var n = 2; profiles.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)); n++)
                name = item.Name[..Math.Min(32, item.Name.Length)] + " " + n;
            var imported = item with { Id = restore ? item.Id : Guid.NewGuid(), Name = name,
                AwaitingReview = item.Connection != null, Startup = false };
            if (restore && item.Connection is { } c && File.Exists(Path.Combine(State(item.Id), "binding.json")))
                ProfileIdentity.Verify(c, State(item.Id));
            profiles.Add(imported);
            result.Add(imported);
        }
        var next = (restore ? incoming : List) with { Profiles = profiles.ToArray() };
        Check(next);
        BackupNow();
        Save(next);
        if (view != null)
            Task.Run(() => JsonFiles.WriteAsync(Path.Combine(Data, "dashboard.json"), view with
                { CheckOnLaunch = false, PausedUntil = DateTimeOffset.MaxValue, Selected = null, Left = null, Top = null,
                  RemindAfter = null, Skipped = null })).GetAwaiter().GetResult();
        return result.ToArray();
    }
}
