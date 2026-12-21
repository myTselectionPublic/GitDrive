using System.Diagnostics;
using System.Text.RegularExpressions;
using GitDrive.Application;
using GitDrive.Core;

namespace GitDrive.Infrastructure;

/// <summary>Git CLI adapter. Every destructive Git operation is confined to an owned, private cache.</summary>
public sealed class GitRepository(string root, string remoteUrl, string branch, string? gitUsername = null) : ISyncRepository
{
    private bool initialized;
    private static readonly Regex ObjectPath = new(@"^objects/([0-9a-f]{2})/([0-9a-f]{64})/part-[0-9]{6}\.bin$", RegexOptions.CultureInvariant);

    private async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (initialized) return;
        if (string.IsNullOrWhiteSpace(remoteUrl) || remoteUrl.StartsWith('-') || remoteUrl.Contains('\n') || remoteUrl.Contains('\r'))
            throw new ArgumentException("Invalid repository address.");
        if (string.IsNullOrWhiteSpace(branch) || branch.StartsWith('-')) throw new ArgumentException("Invalid branch.");
        SafeFileSystem.RejectReparsePoints(root);
        var ownerPath = root + ".owner";
        var identity = $"gitdrive-cache-v1\n{remoteUrl}\n{branch}\n";
        if (File.Exists(ownerPath))
        {
            SafeFileSystem.RejectReparsePoints(ownerPath);
            if (await File.ReadAllTextAsync(ownerPath, cancellationToken) != identity)
                throw new IOException("This cache belongs to another repository or branch. Use a new profile.");
        }
        else
        {
            if (Directory.Exists(root) && Directory.EnumerateFileSystemEntries(root).Any())
                throw new IOException("Refusing to use a nonempty directory as a private Git cache.");
            Directory.CreateDirectory(root);
            await File.WriteAllTextAsync(ownerPath, identity, cancellationToken);
        }
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(root)!, "disabled-hooks"));
        await RunAsync(["check-ref-format", "--branch", branch], cancellationToken);
        if (!Directory.Exists(Path.Combine(root, ".git")))
            await RunAsync(["init", "--initial-branch", branch], cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, ".git", "info", "attributes"), "* -text -filter -ident -eol -working-tree-encoding\n", cancellationToken);
        await RunAsync(["config", "user.name", "GitDrive"], cancellationToken);
        await RunAsync(["config", "user.email", "gitdrive@localhost"], cancellationToken);
        if (!string.IsNullOrEmpty(gitUsername))
            await RunAsync(["config", "--local", "credential.username", gitUsername], cancellationToken);
        else
        {
            var cleared = await RunAsync(["config", "--local", "--unset-all", "credential.username"], cancellationToken, allowFailure: true);
            if (cleared.Code is not (0 or 5)) throw new IOException("Could not reset the private cache's Git account selection.");
        }
        var existing = await RunAsync(["remote", "get-url", "origin"], cancellationToken, allowFailure: true);
        await RunAsync(existing.Code == 0 ? ["remote", "set-url", "origin", remoteUrl] : ["remote", "add", "origin", remoteUrl], cancellationToken);
        initialized = true;
    }

    public async Task<Manifest> RefreshAsync(CancellationToken cancellationToken)
    {
        await InitializeAsync(cancellationToken);
        var exists = await RunAsync(["ls-remote", "--heads", "origin", $"refs/heads/{branch}"], cancellationToken);
        if (string.IsNullOrWhiteSpace(exists.Output))
        {
            // Discard only private unpublished Git metadata. The visible folder remains authoritative.
            await RunAsync(["symbolic-ref", "HEAD", $"refs/heads/{branch}"], cancellationToken);
            await RunAsync(["update-ref", "-d", $"refs/heads/{branch}"], cancellationToken);
            await RunAsync(["read-tree", "--empty"], cancellationToken);
            return new();
        }
        await RunAsync(["fetch", "--no-tags", "origin", $"refs/heads/{branch}"], cancellationToken);
        var tree = await RunAsync(["ls-tree", "-r", "-z", "FETCH_HEAD"], cancellationToken);
        ValidateTree(tree.Output);
        await RunAsync(["reset", "--hard", "FETCH_HEAD"], cancellationToken);
        var manifest = await JsonFiles.ReadAsync<Manifest>(Path.Combine(root, "manifest.json"), cancellationToken);
        manifest.Validate();
        return manifest;
    }

    private static void ValidateTree(string tree)
    {
        var entries = tree.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        if (entries.Length > 400_000) throw new InvalidDataException("The repository tree is too large.");
        var foundManifest = false;
        foreach (var entry in entries)
        {
            var tab = entry.IndexOf('\t');
            if (tab < 0 || !entry.StartsWith("100644 blob ", StringComparison.Ordinal))
                throw new InvalidDataException("Only regular GitDrive files are permitted in the storage branch.");
            var path = entry[(tab + 1)..];
            if (path == "manifest.json") { foundManifest = true; continue; }
            var match = ObjectPath.Match(path);
            if (!match.Success || !match.Groups[2].Value.StartsWith(match.Groups[1].Value, StringComparison.Ordinal))
                throw new InvalidDataException("Use an empty repository/branch or an existing GitDrive storage branch. Source repositories are not storage folders.");
        }
        if (!foundManifest) throw new InvalidDataException("This branch is not a GitDrive storage branch. Choose an empty branch.");
    }

    public async Task<bool> PublishAsync(Manifest manifest, CancellationToken cancellationToken)
    {
        manifest.Validate();
        await JsonFiles.WriteAsync(Path.Combine(root, "manifest.json"), manifest, cancellationToken);
        var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var objects = Path.Combine(root, "objects");
        Directory.CreateDirectory(objects);
        foreach (var entry in manifest.Files.Values)
            for (var i = 0; i < entry.Parts.Count; i++)
                keep.Add(ObjectStore.PartPath(Path.Combine(objects, entry.Sha256[..2], entry.Sha256), i));
        foreach (var file in Directory.EnumerateFiles(objects, "*", SearchOption.AllDirectories))
        {
            SafeFileSystem.RejectReparsePoints(file);
            if (!keep.Contains(file)) File.Delete(file);
        }
        foreach (var file in keep)
        {
            SafeFileSystem.RejectReparsePoints(file);
            if (!File.Exists(file)) throw new InvalidDataException("A required archive part is missing.");
        }
        await RunAsync(["add", "--all", "--", "."], cancellationToken);
        var indexTree = await RunAsync(["write-tree"], cancellationToken);
        ValidateTree((await RunAsync(["ls-tree", "-r", "-z", indexTree.Output.Trim()], cancellationToken)).Output);
        var difference = await RunAsync(["diff", "--cached", "--quiet"], cancellationToken, allowFailure: true);
        if (difference.Code == 0) return true;
        if (difference.Code != 1) throw new IOException("Could not inspect staged Git changes.");
        await RunAsync(["commit", "-m", $"GitDrive: synchronize {manifest.Files.Count} file(s)"], cancellationToken);
        var pushed = await RunAsync(["push", "--porcelain", "origin", $"HEAD:refs/heads/{branch}"], cancellationToken, allowFailure: true);
        if (pushed.Code == 0) return true;
        var detail = pushed.Output + pushed.Error;
        if (detail.Contains("[rejected]", StringComparison.OrdinalIgnoreCase) &&
            (detail.Contains("fetch first", StringComparison.OrdinalIgnoreCase) || detail.Contains("non-fast-forward", StringComparison.OrdinalIgnoreCase))) return false;
        throw new IOException(GitErrorMessages.Describe("push", remoteUrl, gitUsername, pushed.Error));
    }

    private async Task<(int Code, string Output, string Error)> RunAsync(string[] arguments, CancellationToken cancellationToken, bool allowFailure = false)
    {
        var start = new ProcessStartInfo("git")
        {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        var hooks = Path.Combine(Path.GetDirectoryName(root)!, "disabled-hooks");
        foreach (var argument in new[] { "-c", $"core.hooksPath={hooks}", "-c", "core.autocrlf=false", "-c", "commit.gpgsign=false", "-c", "core.fsmonitor=false", "-c", "gc.auto=0", "-c", "protocol.ext.allow=never" }.Concat(arguments))
            start.ArgumentList.Add(argument);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GCM_INTERACTIVE"] = "never";
        using var process = new Process { StartInfo = start };
        try { process.Start(); }
        catch (System.ComponentModel.Win32Exception exception) { throw new IOException("Install Git for Windows and sign in to your repository using Git Credential Manager first.", exception); }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(2));
        var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
        var error = process.StandardError.ReadToEndAsync(deadline.Token);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
            var result = (Code: process.ExitCode, Output: await output, Error: await error);
            if (!allowFailure && result.Code != 0) throw new IOException(GitErrorMessages.Describe(arguments[0], remoteUrl, gitUsername, result.Error));
            return result;
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            try { await Task.WhenAll(output, error); } catch (OperationCanceledException) { }
            cancellationToken.ThrowIfCancellationRequested();
            throw new IOException($"Git {arguments[0]} timed out. Check network connectivity and authentication.");
        }
    }

}
