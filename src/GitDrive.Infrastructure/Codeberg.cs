using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;

namespace GitDrive.Infrastructure;

public static class Codeberg
{
    private const string Origin = "https://codeberg.org";
    private const string Credential = "protocol=https\nhost=codeberg.org\nusername=oauth2\n\n";
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { MaxResponseContentBufferSize = 1_000_000, Timeout = TimeSpan.FromSeconds(60) };

    public static bool Supports(string remote) => Uri.TryCreate(remote, UriKind.Absolute, out var uri)
        && uri.Scheme == "https" && uri.Host == "codeberg.org" && uri.IsDefaultPort && uri.UserInfo.Length == 0;

    // Forgejo's built-in public Git Credential Manager client. GCM owns PKCE and refresh credentials.
    internal static void Configure(ProcessStartInfo start, string directory)
    {
        foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("GCM_", StringComparison.OrdinalIgnoreCase)).ToArray())
            start.Environment.Remove(key);
        var profile = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory)).ToUpperInvariant();
        start.Environment["GCM_NAMESPACE"] = "GitDrive-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(profile)))[..24];
        start.Environment["GCM_INTERACTIVE"] = "never";
        if (OperatingSystem.IsWindows()) start.Environment["GCM_CREDENTIAL_STORE"] = "wincred";
        foreach (var setting in new[] {
            "provider=generic", "username=oauth2", "oauthClientId=e90ee53c-94e2-48ac-9358-a874fb9e0662",
            "oauthAuthorizeEndpoint=/login/oauth/authorize", "oauthTokenEndpoint=/login/oauth/access_token",
            "oauthRedirectUri=http://127.0.0.1/" })
        {
            start.ArgumentList.Insert(0, $"credential.{Origin}.{setting}");
            start.ArgumentList.Insert(0, "-c");
        }
    }

    internal static async Task<string> CredentialAsync(string directory, bool interactive, bool erase, CancellationToken token)
    {
        var root = Path.Combine(Path.GetFullPath(directory), "provider-auth", "codeberg");
        SafeFileSystem.RejectReparsePoints(root);
        Directory.CreateDirectory(root);
        var start = new ProcessStartInfo(NativeTools.Executable("git"))
        {
            WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        ProviderCli.ConfigureGitCredentials(start, directory, "codeberg", Origin);
        start.Environment["GIT_CEILING_DIRECTORIES"] = Path.GetDirectoryName(root)!;
        if (interactive) start.Environment["GCM_INTERACTIVE"] = "always";
        start.ArgumentList.Add("credential-manager");
        start.ArgumentList.Add(erase ? "erase" : "get");
        using var process = Process.Start(start) ?? throw new IOException("Unable to start Git Credential Manager.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromMinutes(interactive ? 10 : 1));
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token);
            await process.StandardInput.WriteAsync(Credential.AsMemory(), timeout.Token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token);
            await errors;
            var response = await output;
            if (process.ExitCode == 0 && erase) return "";
            if (process.ExitCode == 0)
                foreach (var line in response.Split('\n'))
                    if (line.StartsWith("password=", StringComparison.Ordinal) && line.TrimEnd().Length > 9)
                        return line[9..].TrimEnd();
            throw new IOException("Codeberg authorization failed. Sign in again with Git Credential Manager.");
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        { throw new IOException("Codeberg authorization timed out."); }
        finally { if (!process.HasExited) process.Kill(true); }
    }

    internal static Task<ProviderCommandResult> RequestAsync(string directory, string? body, bool interactive, CancellationToken token) =>
        SendAsync(Client, erase => CredentialAsync(directory, interactive && !erase, erase, token), body, interactive, token);

    internal static Task<ProviderCommandResult> UsageAsync(string directory, string slug, CancellationToken token) =>
        SendAsync(Client, erase => CredentialAsync(directory, false, erase, token), null, false, token, "/api/v1/repos/" + slug);

    internal static async Task<ProviderCommandResult> SendAsync(HttpClient client, Func<bool, Task<string>> credential,
        string? body, bool interactive, CancellationToken token, string? readPath = null)
    {
        // Only the account read may be repeated after an expired credential. Never replay a creation.
        for (var attempt = 0; ; attempt++)
        {
            var access = await credential(false);
            using var request = new HttpRequestMessage(body is null ? HttpMethod.Get : HttpMethod.Post,
                Origin + (readPath ?? (body is null ? "/api/v1/user" : "/api/v1/user/repos")));
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
            request.Headers.UserAgent.ParseAdd("GitDrive/1");
            if (body is not null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            try
            {
                using var response = await client.SendAsync(request, token);
                if (response.StatusCode == HttpStatusCode.Unauthorized && interactive && body is null && attempt == 0)
                {
                    await credential(true);
                    continue;
                }
                if (response.StatusCode != (body is null ? HttpStatusCode.OK : HttpStatusCode.Created)) return new(1, "");
                return new(0, await response.Content.ReadAsStringAsync(token));
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException && !token.IsCancellationRequested)
            { return new(1, ""); }
        }
    }
}
