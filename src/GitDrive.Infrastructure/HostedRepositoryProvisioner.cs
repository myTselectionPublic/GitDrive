using System.Text.Json;
using System.Text.RegularExpressions;
using GitDrive.Application;

namespace GitDrive.Infrastructure;

public sealed class HostedRepositoryProvisioner(IProviderCommandRunner commands) : IRepositoryProvisioner
{
    public async Task<HostedAccount> SignInAsync(string provider, IProgress<BrowserSignInPrompt>? progress, CancellationToken cancellationToken)
    {
        var host = ProviderCli.Host(provider);
        if (provider == "codeberg") return await CurrentAccountAsync(provider, cancellationToken, true);
        var helper = await commands.RunAsync(provider, ["auth", "git-credential", "--help"], null, false, null, cancellationToken);
        if (helper.ExitCode != 0) throw new IOException("Update the provider CLI: this flow requires its Git credential helper so the browser account can also synchronize files.");
        string[] arguments = provider == "github"
            ? ["auth", "login", "--hostname", host, "--web", "--git-protocol", "https", "--skip-ssh-key"]
            : ["auth", "login", "--hostname", host, "--web", "--git-protocol", "https", "--api-protocol", "https", "--use-keyring"];
        var result = await commands.RunAsync(provider, arguments, null, true, line =>
        {
            if (provider != "github" || !line.Contains("one-time code", StringComparison.OrdinalIgnoreCase)) return;
            var code = Regex.Match(line, @"\b[A-Z0-9]{4}-[A-Z0-9]{4}\b");
            if (code.Success) progress?.Report(new("https://github.com/login/device", code.Value));
        }, cancellationToken);
        if (result.ExitCode != 0) throw new IOException("Browser sign-in failed or was cancelled. Confirm authorization in your browser and check that the latest provider CLI is installed.");
        return await CurrentAccountAsync(provider, cancellationToken);
    }

    public static void ValidateName(string name)
    {
        // Portable subset accepted by all hosts, with no owner/path/option syntax.
        if (!Regex.IsMatch(name, @"\A[A-Za-z0-9](?:[A-Za-z0-9-]{0,61}[A-Za-z0-9])?\z"))
            throw new ArgumentException("Use 1–63 letters, digits or hyphens; start and end with a letter or digit.");
    }

    private async Task<HostedAccount> CurrentAccountAsync(string provider, CancellationToken cancellationToken, bool interactive = false)
    {
        var result = await commands.RunAsync(provider, ["api", "--hostname", ProviderCli.Host(provider), "user"], null, interactive, null, cancellationToken);
        if (result.ExitCode != 0) throw new IOException("Could not verify the signed-in account. Sign in again before creating a repository.");
        try
        {
            using var json = JsonDocument.Parse(result.Output);
            var username = json.RootElement.GetProperty(provider != "gitlab" ? "login" : "username").GetString()!;
            var id = json.RootElement.GetProperty("id").GetInt64();
            if (id <= 0 || !Regex.IsMatch(username ?? "", @"\A[A-Za-z0-9][A-Za-z0-9_.-]{0,254}\z")) throw new JsonException();
            return new(provider, username!, id);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        { throw new IOException("The provider returned an invalid account response."); }
    }

    public async Task<CreatedRepository> CreateAsync(HostedAccount account, RepositoryCreationRequest request, CancellationToken cancellationToken)
    {
        ValidateName(request.Name);
        var current = await CurrentAccountAsync(account.Provider, cancellationToken);
        if (current != account) throw new IOException("The signed-in account changed. Sign in and review the account again.");
        var usesCloneUrl = account.Provider != "gitlab";
        var body = usesCloneUrl
            ? JsonSerializer.Serialize(new { name = request.Name, @private = request.IsPrivate, auto_init = false })
            : JsonSerializer.Serialize(new { name = request.Name, path = request.Name, visibility = request.IsPrivate ? "private" : "public", initialize_with_readme = false });
        // One POST only: never retry uncertain creation or silently adopt an existing repository.
        var result = await commands.RunAsync(account.Provider,
            ["api", "--hostname", ProviderCli.Host(account.Provider), usesCloneUrl ? "user/repos" : "projects", "--method", "POST", "--header", "Content-Type: application/json", "--input", "-"],
            body, false, null, cancellationToken);
        if (result.ExitCode != 0) throw new IOException("Repository creation was not confirmed. The name may be taken, your account may lack permission, or the request may have been interrupted. Check your account in the browser before retrying. No existing repository was connected.");
        try
        {
            using var json = JsonDocument.Parse(result.Output);
            var root = json.RootElement;
            var expected = $"https://{ProviderCli.Host(account.Provider)}/{account.Username}/{request.Name}.git";
            var actual = root.GetProperty(usesCloneUrl ? "clone_url" : "http_url_to_repo").GetString();
            var visibility = usesCloneUrl ? root.GetProperty("private").GetBoolean() ? "private" : "public" : root.GetProperty("visibility").GetString();
            var isPrivate = visibility == "private";
            var ownerId = usesCloneUrl ? root.GetProperty("owner").GetProperty("id").GetInt64()
                : root.GetProperty("namespace").GetProperty("path").GetString() == account.Username && root.GetProperty("namespace").GetProperty("kind").GetString() == "user" ? account.Id : -1;
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase) || isPrivate != request.IsPrivate || ownerId != account.Id)
                throw new JsonException();
            if (visibility != (request.IsPrivate ? "private" : "public")) throw new JsonException();
            return new(actual!, account, isPrivate);
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        { throw new IOException("A repository may have been created, but its owner, URL or visibility could not be verified. Check it in your browser. GitDrive did not connect or upload files."); }
    }
}
