namespace GitDrive.Infrastructure;

public sealed partial class GitRepository
{
    internal async Task<bool> ProbeAsync(CancellationToken token)
    {
        await InitializeAsync(token);
        await RunAsync(["rev-parse", "--git-dir"], token);
        var refs = await RunAsync(["ls-remote", "--heads", "origin", $"refs/heads/{branch}"], token);
        return refs.Output.Length > 0;
    }
}

public static class ProfileDiagnostics
{
    private static readonly string[] Markers = ["restore.json", "reset.json"];
    public static bool Pending(string data) => Markers.Any(f => File.Exists(Path.Combine(data, f)));

    private static FileStream Lock(string data)
    {
        var path = Path.Combine(data, "sync.lock");
        SafeFileSystem.RejectReparsePoints(path);
        return new(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public static void Acknowledge(SyncProfile profile, string data)
    {
        using var lease = Lock(data);
        ProfileIdentity.Verify(profile, data);
        foreach (var name in Markers)
        {
            var path = Path.Combine(data, name);
            SafeFileSystem.RejectReparsePoints(path);
            if (File.Exists(path)) File.Move(path, path + ".reviewed-" + Guid.NewGuid().ToString("N"));
        }
    }

    // Only fixed descriptions may enter this report. Never include Git output, paths or account data.
    public static async Task<string> RunAsync(SyncProfile profile, string data, CancellationToken token, bool localTest = false)
    {
        var report = new List<string>();
        void Check(string title, Action run, string failure)
        {
            try { run(); report.Add(title + "    ✓  OK"); }
            catch (Exception) { report.Add(title + "    •  " + failure); }
        }
        report.Add(System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()
            ? "Network    ✓  Interface available" : "Network    •  Check your network connection");
        Check("Bundled tools", () =>
        {
            if (!NativeTools.HasBundle()) throw new IOException();
            foreach (var tool in new[] { "git", "gh", "glab" }) _ = NativeTools.Executable(tool);
        }, "Check the tools directory or extract a complete package");
        Check("Local read and write", () =>
        {
            foreach (var root in profile.Roots())
            {
                SafeFileSystem.RejectReparsePoints(root);
                _ = Directory.EnumerateFileSystemEntries(root).FirstOrDefault();
            }
            var probe = Path.Combine(profile.Folder, Core.PathRules.TemporaryPrefix + Guid.NewGuid().ToString("N"));
            using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            stream.WriteByte(1);
        }, "Reconnect folders and check permissions");
        Check("Disk space", () => new SyncJournal(data, profile.Folder).CheckSpace([]), "Check free space on both drives");
        foreach (var (name, label) in new[] { ("operation.json", "Sync"), ("restore.json", "Restore"), ("reset.json", "History removal"), ("reinitialize.json", "Re-initialization") })
            if (File.Exists(Path.Combine(data, name))) report.Add(label + "    •  Pending or interrupted");
        if (!Pending(data)) report.Add("Restore and history removal    ✓  No review pending");
        using var lease = Lock(data);
        ProfileIdentity.Verify(profile, data);
        if (!localTest) profile.Validate(data, offline: true);
        var rootPath = Path.Combine(data, "repository");
        var owner = rootPath + ".owner";
        try
        {
            SafeFileSystem.RejectReparsePoints(owner);
            SafeFileSystem.RejectReparsePoints(Path.Combine(rootPath, ".git"));
            if (File.ReadAllText(owner) != $"gitdrive-cache-v1\n{profile.RemoteUrl}\n{profile.Branch}\n" ||
                !File.Exists(Path.Combine(rootPath, ".git", "HEAD"))) throw new IOException();
            report.Add("Cache    ✓  Owner and Git directory match");
        }
        catch (Exception)
        {
            report.Add("Cache    •  Missing or mismatched. Check binding before re-initializing");
            return string.Join(Environment.NewLine, report);
        }
        try
        {
            var git = new GitRepository(rootPath, profile.RemoteUrl, profile.Branch, profile.GitUsername, credentialProvider: profile.CredentialProvider)
                { ProfileLease = lease, Limits = profile.Policy?.Rules };
            var exists = await git.ProbeAsync(token);
            report.Add("Repository    ✓  Reachable");
            report.Add("Authentication    ✓  Read allowed (may be anonymous)");
            report.Add(exists ? "Branch    ✓  Found" : "Branch    •  Missing or empty. Check the branch name");
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            report.Add("Repository access    •  Check the URL, network and account permissions. Sign in again if required");
            report.Add("Authentication and branch    •  Unconfirmed");
        }
        return string.Join(Environment.NewLine, report);
    }
}
