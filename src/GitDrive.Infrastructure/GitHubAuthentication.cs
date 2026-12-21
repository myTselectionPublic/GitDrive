using System.Diagnostics;
using System.Text.RegularExpressions;

namespace GitDrive.Infrastructure;

/// <summary>Explicit, user-initiated browser login. Tokens remain with Git Credential Manager.</summary>
public sealed class GitHubAuthentication
{
    public static bool IsSupportedRemote(string remote) => Uri.TryCreate(remote, UriKind.Absolute, out var uri) &&
        uri.Scheme == "https" && uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) && uri.IsDefaultPort;

    public static void ValidateUsername(string username)
    {
        if (!Regex.IsMatch(username, @"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,37}[A-Za-z0-9])?\z"))
            throw new ArgumentException("Enter the GitHub account username (up to 39 letters, digits or hyphens), not an email, password or token.");
    }

    public async Task SignInAsync(string username, CancellationToken cancellationToken = default)
    {
        ValidateUsername(username);
        var start = new ProcessStartInfo(NativeTools.Executable("git"))
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var argument in new[] { "credential-manager", "github", "login", "--username", username, "--browser", "--force" })
            start.ArgumentList.Add(argument);
        NativeTools.ConfigureEnvironment(start);
        start.Environment["GCM_INTERACTIVE"] = "always";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        using var process = new Process { StartInfo = start };
        try { process.Start(); }
        catch (System.ComponentModel.Win32Exception exception)
        { throw new IOException("Git could not start. Extract the complete GitDrive package, including its bundled Git and Credential Manager.", exception); }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(5));
        var output = process.StandardOutput.ReadToEndAsync(deadline.Token);
        var error = process.StandardError.ReadToEndAsync(deadline.Token);
        try
        {
            await process.WaitForExitAsync(deadline.Token);
            await Task.WhenAll(output, error); // Never display or persist authentication subprocess output.
            if (process.ExitCode != 0)
                throw new IOException("GitHub sign-in failed or was cancelled. Confirm the account in your browser and that Git Credential Manager is installed, then try again.");
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            try { await Task.WhenAll(output, error); } catch (OperationCanceledException) { }
            cancellationToken.ThrowIfCancellationRequested();
            throw new IOException("GitHub sign-in timed out. Choose Sign in to GitHub to try again.");
        }
    }
}
