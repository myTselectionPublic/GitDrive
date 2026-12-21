using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;

namespace GitDrive.Infrastructure;

public sealed record ProviderCommandResult(int ExitCode, string Output);

public interface IProviderCommandRunner
{
    Task<ProviderCommandResult> RunAsync(string provider, IReadOnlyList<string> arguments, string? input,
        bool signingIn, Action<string>? authenticationLine, CancellationToken cancellationToken);
}

/// <summary>Official provider tools own OAuth and OS credential storage. No raw diagnostics are logged.</summary>
public sealed class ProviderCli(string dataDirectory) : IProviderCommandRunner
{
    public static string Tool(string provider) => provider switch
    {
        "github" => "gh", "gitlab" => "glab", _ => throw new ArgumentException("Unsupported provider for this operation.")
    };
    public static string Host(string provider) => provider switch
    {
        "github" => "github.com", "gitlab" => "gitlab.com", "codeberg" => "codeberg.org", _ => throw new ArgumentException("Unsupported provider for this operation.")
    };
    public static string DownloadUrl(string provider) => provider switch
    {
        "github" => "https://cli.github.com/", "gitlab" => "https://docs.gitlab.com/cli/installation/", _ => throw new ArgumentException("Unsupported provider for this operation.")
    };

    public static string ConfigurationDirectory(string dataDirectory, string provider) =>
        Path.Combine(Path.GetFullPath(dataDirectory), "provider-auth", Tool(provider));

    public static void ConfigureEnvironment(ProcessStartInfo start, string dataDirectory, string provider)
    {
        SafeFileSystem.RejectReparsePoints(Path.Combine(Path.GetFullPath(dataDirectory), "provider-auth", "gitconfig"));
        // Ambient tokens/debug settings must not override the account chosen in this profile.
        foreach (var key in start.Environment.Keys.ToArray())
            if (key.StartsWith("GH_", StringComparison.OrdinalIgnoreCase) || key.StartsWith("GITHUB_", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("GLAB_", StringComparison.OrdinalIgnoreCase) || key.StartsWith("GITLAB_", StringComparison.OrdinalIgnoreCase) ||
                key.StartsWith("GIT_TRACE", StringComparison.OrdinalIgnoreCase) || key.StartsWith("GIT_CONFIG_", StringComparison.OrdinalIgnoreCase) ||
                new[] { "OAUTH_TOKEN", "CI_JOB_TOKEN", "CI", "DEBUG", "BROWSER" }.Contains(key, StringComparer.OrdinalIgnoreCase)) start.Environment.Remove(key);
        start.Environment["GH_CONFIG_DIR"] = ConfigurationDirectory(dataDirectory, "github");
        start.Environment["GLAB_CONFIG_DIR"] = ConfigurationDirectory(dataDirectory, "gitlab");
        start.Environment["GH_HOST"] = "github.com";
        start.Environment["GITLAB_HOST"] = "gitlab.com";
        start.Environment["GIT_CONFIG_GLOBAL"] = Path.Combine(Path.GetFullPath(dataDirectory), "provider-auth", "gitconfig");
        start.Environment["GH_PROMPT_DISABLED"] = "1";
        start.Environment["GLAB_CHECK_UPDATE"] = "false";
        start.Environment["NO_COLOR"] = "1";
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GCM_INTERACTIVE"] = "never";
        _ = Host(provider);
        NativeTools.ConfigureEnvironment(start);
    }

    public static void ConfigureGitCredentials(ProcessStartInfo start, string dataDirectory, string provider, string remoteUrl)
    {
        var host = Host(provider);
        if (!Uri.TryCreate(remoteUrl, UriKind.Absolute, out var remote) || remote.Scheme != "https" || remote.Host != host || !remote.IsDefaultPort || remote.UserInfo.Length != 0)
            throw new IOException("Browser credentials cannot be used with this remote.");
        CheckCredentialFiles(dataDirectory, provider);
        ConfigureEnvironment(start, dataDirectory, provider);
        // Reset the helper list for this host only; never modify the user's global Git config.
        if (provider == "codeberg") Codeberg.Configure(start, dataDirectory);
        var helper = provider == "codeberg" ? "manager" : $"!{Tool(provider)} auth git-credential";
        start.ArgumentList.Insert(0, $"credential.https://{host}.helper={helper}");
        start.ArgumentList.Insert(0, "-c");
        start.ArgumentList.Insert(0, $"credential.https://{host}.helper=");
        start.ArgumentList.Insert(0, "-c");
    }

    public static void CheckCredentialFiles(string dataDirectory, string provider)
    {
        if (provider == "codeberg") return; // GCM has no CLI YAML.
        var directory = ConfigurationDirectory(dataDirectory, provider);
        SafeFileSystem.RejectReparsePoints(directory);
        if (!Directory.Exists(directory)) return;
        foreach (var name in new[] { "hosts.yml", "config.yml" })
        {
            var path = Path.Combine(directory, name);
            SafeFileSystem.RejectReparsePoints(path);
            if (!File.Exists(path)) continue;
            // Both tools can fall back to plaintext if their OS keyring fails. Refuse that fallback.
            if (new FileInfo(path).Length > 1_000_000) throw new IOException("The provider configuration is too large.");
            var secrets = Regex.Matches(File.ReadAllText(path), @"(?im)^[ \t]*(?:oauth_token|token|refresh_token|oauth_refresh_token|job_token):[ \t]*([^\r\n]*)$");
            if (!secrets.Any(match => match.Groups[1].Value.Trim().Trim('\'', '"') is not ("" or "null" or "~"))) continue;
            File.Delete(path); // Only this profile's known CLI config, never the user's global CLI files.
            throw new IOException("The provider tool could not use the Windows credential store. Its plaintext fallback was removed. Repair Windows Credential Manager and sign in again.");
        }
    }

    public async Task<ProviderCommandResult> RunAsync(string provider, IReadOnlyList<string> arguments, string? input,
        bool signingIn, Action<string>? authenticationLine, CancellationToken cancellationToken)
    {
        if (provider == "codeberg")
            return await Codeberg.RequestAsync(dataDirectory, input, signingIn, cancellationToken);
        var directory = ConfigurationDirectory(dataDirectory, provider);
        SafeFileSystem.RejectReparsePoints(directory);
        Directory.CreateDirectory(directory);
        CheckCredentialFiles(dataDirectory, provider);
        var start = new ProcessStartInfo(NativeTools.Executable(Tool(provider)))
        {
            WorkingDirectory = directory, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        ConfigureEnvironment(start, dataDirectory, provider);
        using var process = new Process { StartInfo = start };
        try { process.Start(); }
        catch (System.ComponentModel.Win32Exception)
        { throw new IOException($"The {Tool(provider)} tool could not start. Extract the complete GitDrive Windows package, including its tools folder. Unbundled source builds require the official provider CLI on PATH."); }
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(signingIn ? TimeSpan.FromMinutes(10) : TimeSpan.FromMinutes(2));
        var output = ReadAsync(process.StandardOutput, signingIn, authenticationLine, deadline.Token);
        var error = ReadAsync(process.StandardError, signingIn, authenticationLine, deadline.Token);
        try
        {
            if (input is not null) await process.StandardInput.WriteAsync(input.AsMemory(), deadline.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(deadline.Token);
            var result = await output;
            await error;
            return new(process.ExitCode, result);
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            try { await Task.WhenAll(output, error); } catch (OperationCanceledException) { }
            cancellationToken.ThrowIfCancellationRequested();
            throw new IOException("The provider operation timed out. Check the repository in your browser before retrying creation; it may already exist.");
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync(CancellationToken.None);
            }
            CheckCredentialFiles(dataDirectory, provider);
        }
    }

    private static async Task<string> ReadAsync(StreamReader reader, bool signingIn, Action<string>? lineHandler, CancellationToken cancellationToken)
    {
        var text = new StringBuilder();
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (signingIn) lineHandler?.Invoke(line); // Caller extracts only a one-time device code, never raw output.
            else if (text.Length + line.Length < 1_000_000) text.AppendLine(line);
            else throw new IOException("The provider response was too large.");
        }
        return text.ToString();
    }
}
