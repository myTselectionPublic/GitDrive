using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

// Separate lease, checkout and spools. Never use the active worker's index for browsing.
public sealed class HistoryBrowser : IDisposable
{
    private readonly FileStream lease;
    private readonly GitRepository git;
    public Recovery Reader { get; }
    public bool Offline => git.CachedOnly;

    public HistoryBrowser(SyncProfile profile, string data, bool localTest = false, AgeIdentity? identity = null)
    {
        AgeIdentity.Require(profile, identity);
        if (!localTest) profile.Validate(data, offline: true);
        ProfileIdentity.Verify(profile, data);
        if (!StorageLimits.Read(data).HistoryEnabled)
            throw new IOException("Offline history is disabled. Enable it under Storage → Cache to browse snapshots.");
        var folder = Path.Combine(data, "history");
        var root = Path.Combine(folder, "repository");
        var file = Path.Combine(folder, "sync.lock");
        SafeFileSystem.RejectReparsePoints(file);
        Directory.CreateDirectory(folder);
        lease = new(file, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        try
        {
            var store = new ObjectStore(root, identity == null ? Path.Combine(folder, "staging") : (vaultSpool = new VaultSpool(folder)).Root);
            git = new GitRepository(root, profile.RemoteUrl, profile.Branch, profile.GitUsername, store, profile.CredentialProvider)
                { Encryption = identity, ProfileLease = lease, BrowserData = data, Limits = profile.Policy?.Rules };
            Reader = new(git, store, new LocalWorkspace(folder), new JsonSyncState(Path.Combine(folder, "unused.json")),
                new SyncFilter(profile.Safety ?? new(), profile.Policy)) { AllowRestore = false };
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

public sealed partial class GitRepository
{
    internal string? BrowserData { get; init; }
    internal bool CachedOnly { get; private set; }
    private string IndexRoot => Path.Combine(Path.GetDirectoryName(root)!, "index");

    private async Task<Manifest> RefreshBrowserAsync(CancellationToken token)
    {
        const string reference = "refs/gitdrive/browse";
        CachedOnly = false;
        VolumeBudget.History(BrowserData!);
        try
        {
            var remote = await RunAsync(["ls-remote", "--heads", "origin", $"refs/heads/{branch}"], token);
            if (remote.Output.Length == 0)
            {
                await RunAsync(["update-ref", "-d", reference], token);
                remoteHead = null;
                return new();
            }
            VolumeBudget.History(BrowserData!);
            await RunAsync(["fetch", "--no-tags", "--no-recurse-submodules", "origin", $"+refs/heads/{branch}:" + reference], token);
        }
        catch (IOException ex) when (ex is not SpaceException && !token.IsCancellationRequested)
        {
            CachedOnly = true;
        }
        var head = await RunAsync(["rev-parse", "--verify", reference], token, allowFailure: true);
        if (head.Code != 0) throw new IOException("Cannot refresh history and no cached snapshots are available. Check Diagnostics.");
        remoteHead = head.Output.Trim();
        return new();
    }

    private static async Task<T?> CachedAsync<T>(string path, CancellationToken token) where T : class
    {
        if (!File.Exists(path)) return null;
        try { return await JsonFiles.ReadAsync<T>(path, token); }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or InvalidDataException) { return null; }
    }

    // Only splice a suffix when the exact first parent is known. A rewritten branch starts a fresh chain.
    private async Task<IReadOnlyList<Revision>> CachedLogAsync(CancellationToken token)
    {
        var path = Path.Combine(IndexRoot, "log.json");
        var old = await CachedAsync<Revision[]>(path, token) ?? [];
        static bool Valid(string? id) => id?.Length is 40 or 64 && id.All(Uri.IsHexDigit);
        if (old.Any(r => !Valid(r?.Id) || r!.Author == null || r.Subject == null)) old = [];
        var result = new List<Revision>();
        var next = remoteHead;
        while (Valid(next))
        {
            var chunk = await RunAsync(["log", "--first-parent", "-128", "-z", "--encoding=UTF-8",
                "--format=%H%x00%ct%x00%an%x00%s%x00%P", next!, "--"], token);
            var fields = chunk.Output.Split('\0');
            if (fields.Length < 6 || (fields.Length - 1) % 5 != 0) throw new InvalidDataException("Invalid snapshot list.");
            for (int i = 0; i + 4 < fields.Length; i += 5)
            {
                if (fields[i] != next) throw new InvalidDataException("Unexpected first parent.");
                if (old.Length > 0 && next == old[0].Id)
                {
                    result.AddRange(old);
                    next = null;
                    break;
                }
                result.Add(new(fields[i], DateTimeOffset.FromUnixTimeSeconds(long.Parse(fields[i+1])), fields[i+3], fields[i+2]));
                next = fields[i+4].Split(' ')[0];
            }
        }
        history.UnionWith(result.Select(r => r.Id));
        if (result.Count > 0 && old.FirstOrDefault()?.Id != remoteHead)
            await JsonFiles.WriteAsync(path, result, token);
        return result;
    }
}
