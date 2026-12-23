using System.Text.RegularExpressions;
using System.Text.Json;
using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public sealed record BackupFolder(string Alias, string Folder, string? Volume = null);

public sealed record SyncProfile(string RemoteUrl, string Branch, string Folder, int PollSeconds = 60, string? GitUsername = null, string? CredentialProvider = null, SafetyOptions? Safety = null, SyncPolicy? Policy = null, BackupFolder[]? Sources = null, string? Location = null, string? Volume = null, bool TrustedBare = false, PerformanceOptions? Performance = null, string? EncryptionKey = null, string? DeviceKeys = null)
{
    public IEnumerable<string> Roots() => (Sources ?? []).Select(s => s.Folder).Prepend(Folder);

    internal void CheckSources(string dataDirectory, bool offline = false)
    {
        _ = new SyncFilter(Safety ?? new(), Policy);
        if (Sources is not { Length: > 0 }) return;
        if (Policy?.Mode != SyncMode.Backup) throw new ArgumentException("Remove additional folders before leaving Backup only.");
        var aliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var roots = new List<string> { Path.TrimEndingDirectorySeparator(Path.GetFullPath(Folder)), Path.GetFullPath(dataDirectory) };
        foreach (var source in Sources)
        {
            PathRules.Validate(source.Alias);
            if (source.Alias.Equals(StorageFormat.MetadataDirectory, StringComparison.OrdinalIgnoreCase) || source.Alias.Contains('/') || !aliases.Add(source.Alias))
                throw new ArgumentException("Use a unique single folder name for each backup.");
            var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source.Folder));
            if (!Path.IsPathFullyQualified(source.Folder) || path.StartsWith(@"\", StringComparison.Ordinal) ||
                path == Path.GetPathRoot(path) || roots.Any(r => Nested(path, r) || Nested(r, path)))
                throw new ArgumentException("Choose separate local backup folders outside application data.");
            roots.Add(path);
            if (offline) continue;
            SafeFileSystem.RejectReparsePoints(path);
            if (!Directory.Exists(path)) throw new DirectoryNotFoundException($"Backup folder unavailable: {path}");
        }
    }

    public void Validate(string dataDirectory, bool offline = false)
    {
        if (EncryptionKey == null && DeviceKeys != null) throw new IOException("Missing profile encryption key.");
        Performance?.Validate();
        CheckSources(dataDirectory, offline);
        if (Policy?.Rules is { } limits && (limits.UploadKiB != 0 || limits.DownloadKiB != 0) &&
            !RemoteUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Transfer limits require a direct HTTPS repository. Set both to zero for SSH.");
        var httpsOrSsh = Uri.TryCreate(RemoteUrl, UriKind.Absolute, out var uri) &&
            uri.Scheme is "https" or "ssh" && !string.IsNullOrEmpty(uri.Host) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) &&
            (uri.Scheme == "ssh" ? !Uri.UnescapeDataString(uri.UserInfo).Contains(':') : string.IsNullOrEmpty(uri.UserInfo));
        var scp = Regex.IsMatch(RemoteUrl, @"^[a-zA-Z0-9._-]+@[a-zA-Z0-9.-]+:[a-zA-Z0-9_./-]+$");
        if (TrustedBare)
        {
            if (!Path.IsPathFullyQualified(RemoteUrl) || RemoteUrl.Replace('/', '\\').StartsWith(@"\\?") ||
                RemoteUrl.Replace('/', '\\').StartsWith(@"\\.") || RemoteUrl.Any(char.IsControl) ||
                !string.IsNullOrEmpty(GitUsername) || CredentialProvider != null)
                throw new ArgumentException("Choose a trusted, existing bare Git repository.");
            var bare = Path.TrimEndingDirectorySeparator(Path.GetFullPath(RemoteUrl));
            if (bare != RemoteUrl || bare == Path.GetPathRoot(bare) ||
                Roots().Append(dataDirectory).Select(r => Path.TrimEndingDirectorySeparator(Path.GetFullPath(r)))
                    .Any(r => Nested(r, bare) || Nested(bare, r)))
                throw new ArgumentException("Keep the bare repository separate from application data and visible files.");
            if (!offline) CheckBare(bare);
        }
        else if ((!httpsOrSsh && !scp) || RemoteUrl.Any(char.IsControl)) throw new ArgumentException("Enter an HTTPS or SSH Git URL without embedded passwords or tokens.");
        if (CredentialProvider is not null && (!httpsOrSsh || uri!.Scheme != "https" || !uri.IsDefaultPort || uri.Host != ProviderCli.Host(CredentialProvider)))
            throw new ArgumentException("The selected browser account must use its matching HTTPS provider host.");
        if (!string.IsNullOrEmpty(GitUsername) && !Regex.IsMatch(GitUsername, @"\A[A-Za-z0-9][A-Za-z0-9._@-]{0,253}\z"))
            throw new ArgumentException("Enter a Git account username, rather than a password or token.");
        if (GitHubAuthentication.IsSupportedRemote(RemoteUrl) && !string.IsNullOrEmpty(GitUsername))
            GitHubAuthentication.ValidateUsername(GitUsername);
        if (string.IsNullOrWhiteSpace(Branch) || Branch.StartsWith('-') || Branch.Any(char.IsControl)) throw new ArgumentException("Enter a valid Git branch name.");
        if (PollSeconds is < 30 or > 3600) throw new ArgumentException("The poll interval must be between 30 and 3600 seconds.");
        if (!Path.IsPathFullyQualified(Folder)) throw new ArgumentException("Choose an absolute local folder path.");
        var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Folder));
        var data = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataDirectory));
        if (folder.StartsWith("\\\\", StringComparison.Ordinal) || Path.GetPathRoot(folder) == folder)
            throw new ArgumentException("Choose a folder on a local disk, rather than a drive root or network share.");
        if (Nested(folder, data) || Nested(data, folder)) throw new ArgumentException("The sync folder and application data folder must be separate, without either containing the other.");
        if (!offline) SafeFileSystem.RejectReparsePoints(folder);
        SafeFileSystem.RejectReparsePoints(data);
    }

    internal static void CheckBare(string path)
    {
        foreach (var child in new[] { "HEAD", "config", "refs", "objects" })
            SafeFileSystem.RejectReparsePoints(Path.Combine(path, child));
        if (!File.Exists(Path.Combine(path, "HEAD")) || !Directory.Exists(Path.Combine(path, "objects")) ||
            !Directory.Exists(Path.Combine(path, "refs")) || Directory.Exists(Path.Combine(path, ".git")) ||
            !File.ReadLines(Path.Combine(path, "config")).Any(l => Regex.IsMatch(l, @"^\s*bare\s*=\s*true\s*$", RegexOptions.IgnoreCase)))
            throw new IOException("The trusted bare Git repository is unavailable or invalid.");
    }

    private static bool Nested(string path, string parent) => path.Equals(parent, StringComparison.OrdinalIgnoreCase) || path.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}

public sealed class SyncSession : IDisposable
{
    public Func<bool>? ConservePower { set => workspace.ConservePower = value; }
    public ScanReport? LastScan => workspace.LastScan;
    public long ReusedParts => StorageContent.Reused;
    private readonly ObjectStore StorageContent;
    private readonly FileStream lease;
    private readonly LocalWorkspace workspace;
    public ConflictLog Conflicts { get; }
    public Task<string?> ResolveAsync(FileConflict conflict, ConflictChoice choice, CancellationToken token = default) =>
        Engine.Policy.Mode != SyncMode.TwoWay ? throw new InvalidOperationException("Resolving conflicts requires two-way sync.") :
        Conflicts.ResolveAsync(workspace, conflict, choice, token);
    public SyncEngine Engine { get; }
    public Recovery Recovery { get; }
    public StorageInspector Storage { get; }

    public SyncSession(SyncProfile profile, string dataDirectory, bool allowLocalRemoteForTests = false, bool reviewSpools = false, AgeIdentity? identity = null)
    {
        AgeIdentity.Require(profile, identity);
        if (!allowLocalRemoteForTests) profile.Validate(dataDirectory);
        else profile.CheckSources(dataDirectory);
        dataDirectory = Path.GetFullPath(dataDirectory);
        SafeFileSystem.RejectReparsePoints(dataDirectory);
        Directory.CreateDirectory(dataDirectory);
        lease = new(Path.Combine(dataDirectory, "sync.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            ProfileIdentity.Bind(profile, dataDirectory);
            ProfileMaintenance.RecoverMoves(dataDirectory);
            if (ProfileDiagnostics.Pending(dataDirectory))
                throw new IOException("Restore or history removal may have stopped mid-operation. Check the branch, folder and backups in Options → Diagnostics before resuming.");
            var repositoryRoot = Path.Combine(dataDirectory, "repository");
            var options = profile.Safety ?? new SafetyOptions();
            var policy = profile.Policy ?? new();
            var filter = new SyncFilter(options, policy);
            var monitor = new SyncMonitor();
            Conflicts = new(dataDirectory);
            workspace = new LocalWorkspace(profile.Folder, createIfMissing: !File.Exists(Path.Combine(dataDirectory, "baseline.json")), filter: filter)
                { Performance = profile.Performance ?? new(), AllowDeferral = policy.Mode == SyncMode.TwoWay, Sources = profile.Sources ?? [], PreserveExtras = policy.Mode == SyncMode.Download,
                  Cache = new HashCache(Path.Combine(dataDirectory, "hash-cache.json")), Monitor = monitor, BackupRoot = Path.Combine(dataDirectory, "recovery-backups") };
            if (!reviewSpools) SpoolCleanup.Sweep(Path.Combine(dataDirectory, "staging"));
            var content = StorageContent = new ObjectStore(repositoryRoot, identity == null ? Path.Combine(dataDirectory, "staging") : (vaultSpool = new VaultSpool(dataDirectory)).Root) { Monitor = monitor, Performance = profile.Performance ?? new() };
            var repository = new GitRepository(repositoryRoot, profile.RemoteUrl, profile.Branch, profile.GitUsername, content, profile.CredentialProvider) { Encryption = identity, Monitor = monitor, ProfileLease = lease, Limits = policy.Rules };
            var state = new JsonSyncState(Path.Combine(dataDirectory, "baseline.json"), profile.Sources);
            Storage = new(dataDirectory, workspace, repository, content, state, filter) { Profile = profile };
            Recovery = new(repository, content, workspace, state, filter) { Journal = new SyncJournal(dataDirectory, profile.Folder, "restore.json"), AllowRestore = policy.Mode == SyncMode.TwoWay };
            Engine = new(repository, content, workspace, state, filter, new SyncSafety(options, profile.Folder, dataDirectory)
                { Monitor = monitor, Policy = policy, Resolve = workspace.ResolveSource })
                { Policy = policy, Monitor = monitor, ConflictLog = Conflicts, Journal = new SyncJournal(dataDirectory, profile.Folder), MaintenanceJournal = new SyncJournal(dataDirectory, profile.Folder, "reset.json") };
        }
        catch { lease.Dispose(); throw; }
    }

    private readonly VaultSpool? vaultSpool;
    public void Dispose()
    {
        try { vaultSpool?.Dispose(); }
        finally { lease.Dispose(); }
    }

}

internal static class ProfileIdentity
{
    public static void Bind(SyncProfile profile, string dataDirectory)
    {
        var path = Path.Combine(dataDirectory, "binding.json");
        var binding = Expected(profile, dataDirectory);
        if (File.Exists(path))
        {
            SafeFileSystem.RejectReparsePoints(path);
            var existing = JsonSerializer.Deserialize<Binding>(File.ReadAllText(path), JsonFiles.Options);
            if (profile.Volume != null && existing != binding && existing == Expected(profile with { Volume = null }, dataDirectory))
            {
                JsonFiles.WriteAsync(path, binding).GetAwaiter().GetResult();
                return;
            }
            if (existing != binding) throw new IOException("This profile is bound to another folder or repository. Add a new profile in Options.");
        }
        else File.WriteAllText(path, JsonSerializer.Serialize(binding, JsonFiles.Options));
    }
    private static Binding Expected(SyncProfile profile, string dataDirectory)
    {
        var folder = Path.GetFullPath(profile.Folder);
        var state = new DirectoryInfo(dataDirectory);
        if (Guid.TryParseExact(state.Name, "N", out _) && state.Parent?.Name == "profiles" &&
            state.Parent.Parent?.Name == "GitDriveData" && state.Parent.Parent.Parent is { } root &&
            PortableProfiles.InsideFiles(root.FullName, folder))
            folder = Path.GetRelativePath(root.FullName, folder);
        if (Path.IsPathFullyQualified(folder) && profile.Volume != null)
            folder = profile.Volume + "/" + Path.GetRelativePath(Path.GetPathRoot(folder)!, folder);
        return new(profile.RemoteUrl, profile.Branch, folder, profile.EncryptionKey, profile.DeviceKeys);
    }

    public static void Verify(SyncProfile profile, string dataDirectory)
    {
        var path = Path.Combine(dataDirectory, "binding.json");
        SafeFileSystem.RejectReparsePoints(path);
        if (JsonSerializer.Deserialize<Binding>(File.ReadAllText(path), JsonFiles.Options) != Expected(profile, dataDirectory))
            throw new IOException("The original profile binding does not match its settings.");
    }

    private sealed record Binding(string Remote, string Branch, string Folder, string? EncryptionKey = null, string? DeviceKeys = null);
}
