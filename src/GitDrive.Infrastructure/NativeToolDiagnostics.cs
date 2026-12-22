using System.Diagnostics;
using GitDrive.Application;

namespace GitDrive.Infrastructure;

public sealed record NativeToolVersion(string Tool, string Executable, string Version);
public sealed record NativeToolReport(bool Success, bool Bundled, IReadOnlyList<NativeToolVersion> Tools,
    string CredentialManagerVersion, bool ProviderHelpers, bool ShellToolResolution, bool LocalSynchronization);

public static class NativeToolDiagnostics
{
    /// <summary>Offline package check. Never reads a saved profile or contacts a remote host.</summary>
    public static async Task<NativeToolReport> RunAsync(string reportDirectory, CancellationToken cancellationToken = default)
    {
        if (!NativeTools.HasBundle()) throw new IOException("This check requires a complete bundled Windows package.");
        var root = Path.Combine(Path.GetFullPath(reportDirectory), "native-tool-check-" + Guid.NewGuid().ToString("N"));
        SafeFileSystem.RejectReparsePoints(root);
        Directory.CreateDirectory(root);
        var tools = new List<NativeToolVersion>();
        foreach (var tool in new[] { "git", "gh", "glab" })
        {
            var version = await RunAsync(tool, ["--version"], root, cancellationToken);
            tools.Add(new(tool, NativeTools.Executable(tool), version.Split('\n')[0].Trim()));
        }
        var manager = await RunAsync("git", ["credential-manager", "--version"], root, cancellationToken);
        foreach (var tool in new[] { "gh", "glab" })
        {
            await RunAsync(tool, ["auth", "git-credential", "--help"], root, cancellationToken);
            // Exercise the same shell/PATH resolution used by Git credential helpers, without reading credentials.
            await RunAsync("git", ["-c", "alias.gitdrive-tool-probe=!" + tool + " --version", "gitdrive-tool-probe"], root, cancellationToken);
        }
        var remote = Path.Combine(root, "remote.git");
        await RunAsync("git", ["init", "--bare", "--initial-branch=gitdrive", remote], root, cancellationToken);
        using var a = new SyncSession(new(remote, "gitdrive", Path.Combine(root, "a-files")), Path.Combine(root, "a-state"), true);
        using var b = new SyncSession(new(remote, "gitdrive", Path.Combine(root, "b-files")), Path.Combine(root, "b-state"), true);
        await File.WriteAllTextAsync(Path.Combine(root, "a-files", "probe.txt"), "bundled Git round trip", cancellationToken);
        await a.Engine.SyncAsync(cancellationToken);
        await b.Engine.SyncAsync(cancellationToken);
        if (await File.ReadAllTextAsync(Path.Combine(root, "b-files", "probe.txt"), cancellationToken) != "bundled Git round trip") throw new IOException("Bundled Git download failed.");
        await File.WriteAllTextAsync(Path.Combine(root, "b-files", "probe.txt"), "remote update", cancellationToken);
        await b.Engine.SyncAsync(cancellationToken);
        await a.Engine.SyncAsync(cancellationToken);
        if (await File.ReadAllTextAsync(Path.Combine(root, "a-files", "probe.txt"), cancellationToken) != "remote update") throw new IOException("Bundled Git update failed.");
        File.Delete(Path.Combine(root, "a-files", "probe.txt"));
        foreach (var device in new[] { a, b })
        {
            try { await device.Engine.SyncAsync(cancellationToken); throw new IOException("Missing safety review."); }
            catch (ReviewRequiredException ex) { await device.Engine.SyncAsync(cancellationToken, ex.Review.Id); }
        }
        if (File.Exists(Path.Combine(root, "b-files", "probe.txt"))) throw new IOException("Bundled Git deletion failed.");
        await a.Recovery.OpenAsync(cancellationToken);
        var deleted = (await a.Recovery.DeletedAsync(DateTimeOffset.Now.AddDays(-30), cancellationToken)).Single();
        var preview = await a.Recovery.PrepareAsync(deleted.Source, deleted.Path, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, "b-files", "new.txt"), "keep", cancellationToken);
        await b.Engine.SyncAsync(cancellationToken);
        try
        {
            await a.Recovery.ApplyAsync(preview.Id, cancellationToken);
            throw new InvalidOperationException("Stale recovery approval was accepted.");
        }
        catch (IOException ex) when (ex.Message.Contains("branch changed", StringComparison.Ordinal)) { }
        await a.Recovery.OpenAsync(cancellationToken);
        var fresh = await a.Recovery.PrepareAsync(deleted.Source, deleted.Path, cancellationToken);
        await a.Recovery.ApplyAsync(fresh.Id, cancellationToken);
        await b.Engine.SyncAsync(cancellationToken);
        if (await File.ReadAllTextAsync(Path.Combine(root, "b-files", "probe.txt"), cancellationToken) != "remote update" ||
            await File.ReadAllTextAsync(Path.Combine(root, "b-files", "new.txt"), cancellationToken) != "keep")
            throw new IOException("Bundled Git recovery failed.");
        await b.Storage.SetMonthlyAsync(true, cancellationToken);
        var verified = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using (var worker = new SyncWorker(b.Engine, Path.Combine(root, "b-files"), TimeSpan.FromMinutes(10), b.Storage))
        {
            worker.StatusChanged += status =>
            {
                if (status.IsError) verified.TrySetException(new IOException(status.Message));
                if (status.Result is not null) verified.TrySetResult();
            };
            worker.Start();
            await verified.Task.WaitAsync(TimeSpan.FromSeconds(90), cancellationToken);
        }
        if ((await b.Storage.SettingsAsync(cancellationToken)).LastCheck is not { Files: 2, LocalChanges: 0, MetadataChanges: 0 })
            throw new IOException("Bundled scheduled storage verification failed.");
        return new(true, true, tools, manager.Trim(), true, true, true);
    }

    private static async Task<string> RunAsync(string tool, string[] arguments, string root, CancellationToken cancellationToken)
    {
        var start = NativeTools.StartInfo(tool);
        start.WorkingDirectory = root;
        start.RedirectStandardOutput = start.RedirectStandardError = true;
        if (tool is "gh" or "glab") ProviderCli.ConfigureEnvironment(start, root, tool == "gh" ? "github" : "gitlab");
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new IOException("Could not start bundled " + tool);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
        var error = process.StandardError.ReadToEndAsync(deadline.Token);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
            var text = await output;
            await error;
            if (process.ExitCode != 0) throw new IOException("Bundled " + tool + " probe failed: " + string.Join(' ', arguments));
            return text;
        }
        finally
        {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(CancellationToken.None); }
        }
    }
}
