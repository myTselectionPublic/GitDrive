using System.Text.RegularExpressions;
using System.Text.Json;
using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

public sealed record SyncProfile(string RemoteUrl, string Branch, string Folder, int PollSeconds = 60, string? GitUsername = null, string? CredentialProvider = null, SafetyOptions? Safety = null)
{
    public void Validate(string dataDirectory)
    {
        Safety?.Patterns();
        var httpsOrSsh = Uri.TryCreate(RemoteUrl, UriKind.Absolute, out var uri) &&
            uri.Scheme is "https" or "ssh" && !string.IsNullOrEmpty(uri.Host) && string.IsNullOrEmpty(uri.Query) && string.IsNullOrEmpty(uri.Fragment) &&
            (uri.Scheme == "ssh" ? !Uri.UnescapeDataString(uri.UserInfo).Contains(':') : string.IsNullOrEmpty(uri.UserInfo));
        var scp = Regex.IsMatch(RemoteUrl, @"^[a-zA-Z0-9._-]+@[a-zA-Z0-9.-]+:[a-zA-Z0-9_./-]+$");
        if ((!httpsOrSsh && !scp) || RemoteUrl.Any(char.IsControl)) throw new ArgumentException("Enter an HTTPS or SSH Git URL without embedded passwords or tokens.");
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
        SafeFileSystem.RejectReparsePoints(folder);
        SafeFileSystem.RejectReparsePoints(data);
    }

    private static bool Nested(string path, string parent) => path.Equals(parent, StringComparison.OrdinalIgnoreCase) || path.StartsWith(parent + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
}

public sealed class SyncSession : IDisposable
{
    private readonly FileStream lease;
    private readonly LocalWorkspace workspace;
    public ConflictLog Conflicts { get; }
    public Task<string?> ResolveAsync(FileConflict conflict, ConflictChoice choice, CancellationToken token = default) =>
        Conflicts.ResolveAsync(workspace, conflict, choice, token);
    public SyncEngine Engine { get; }
    public Recovery Recovery { get; }
    public StorageInspector Storage { get; }

    public SyncSession(SyncProfile profile, string dataDirectory, bool allowLocalRemoteForTests = false)
    {
        if (!allowLocalRemoteForTests) profile.Validate(dataDirectory);
        dataDirectory = Path.GetFullPath(dataDirectory);
        SafeFileSystem.RejectReparsePoints(dataDirectory);
        Directory.CreateDirectory(dataDirectory);
        lease = new(Path.Combine(dataDirectory, "sync.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            ProfileIdentity.Bind(profile, dataDirectory);
            var repositoryRoot = Path.Combine(dataDirectory, "repository");
            var options = profile.Safety ?? new SafetyOptions();
            var filter = new SyncFilter(options);
            var monitor = new SyncMonitor();
            Conflicts = new(dataDirectory);
            workspace = new LocalWorkspace(profile.Folder, createIfMissing: !File.Exists(Path.Combine(dataDirectory, "baseline.json")), filter: filter)
                { Cache = new HashCache(Path.Combine(dataDirectory, "hash-cache.json")), Monitor = monitor, BackupRoot = Path.Combine(dataDirectory, "recovery-backups") };
            SpoolCleanup.Sweep(Path.Combine(dataDirectory, "staging"));
            var content = new ObjectStore(repositoryRoot, Path.Combine(dataDirectory, "staging")) { Monitor = monitor };
            var repository = new GitRepository(repositoryRoot, profile.RemoteUrl, profile.Branch, profile.GitUsername, content, profile.CredentialProvider) { Monitor = monitor, ProfileLease = lease };
            var state = new JsonSyncState(Path.Combine(dataDirectory, "baseline.json"));
            Storage = new(dataDirectory, workspace, repository, content, state, filter);
            Recovery = new(repository, content, workspace, state, filter);
            Engine = new(repository, content, workspace, state, filter, new SyncSafety(options, profile.Folder, dataDirectory)) { Monitor = monitor, ConflictLog = Conflicts, Journal = new SyncJournal(dataDirectory, profile.Folder) };
        }
        catch { lease.Dispose(); throw; }
    }

    public void Dispose() => lease.Dispose();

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
            if (existing != binding) throw new IOException("This profile is bound to another folder or repository. Start with a new --data-dir.");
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
        return new(profile.RemoteUrl, profile.Branch, folder);
    }

    public static void Verify(SyncProfile profile, string dataDirectory)
    {
        var path = Path.Combine(dataDirectory, "binding.json");
        SafeFileSystem.RejectReparsePoints(path);
        if (JsonSerializer.Deserialize<Binding>(File.ReadAllText(path), JsonFiles.Options) != Expected(profile, dataDirectory))
            throw new IOException("The original profile binding does not match its settings.");
    }

    private sealed record Binding(string Remote, string Branch, string Folder);
}
