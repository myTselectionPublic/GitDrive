using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using GitDrive.Application;

namespace GitDrive.Infrastructure;

public sealed record RepositoryOwner(string Path, long Id, bool Personal = false)
{
    public override string ToString() => Path + (Personal ? " (personal)" : "");
}
public sealed record CatalogItem(string Name, string Remote, string Visibility, string Permission, string Activity, long? KiB)
{
    public override string ToString() => $"{Name}    ·    {Visibility}    ·    {Permission}" +
        (KiB.HasValue ? $"    ·    {KiB:N0} KiB" : "") + (Activity == "" ? "" : "    ·    " + Activity);
}

public sealed class RepositoryCatalog
{
    private readonly string data, kind, origin, username;
    private readonly IProviderCommandRunner commands;
    private readonly bool lab;
    public string? Provider { get; }
    public RepositoryOwner? Account { get; private set; }
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        { Timeout = TimeSpan.FromSeconds(45), MaxResponseContentBufferSize = 4_000_000 };

    public RepositoryCatalog(string directory, string service, string host, string user = "", IProviderCommandRunner? runner = null)
    {
        data = directory;
        kind = service;
        lab = service is "gitlab" or "gitlab-server";
        Provider = service is "github" or "gitlab" or "codeberg" ? service : null;
        if (Provider != null) host = "https://" + ProviderCli.Host(Provider);
        else if (service is not ("gitea" or "forgejo" or "gitlab-server") ||
            !Regex.IsMatch(user, @"\A[A-Za-z0-9][A-Za-z0-9._@-]{0,253}\z"))
            throw new ArgumentException("Enter the account name on your server.");
        if (!Uri.TryCreate(host, UriKind.Absolute, out var server) || server.Scheme != "https" ||
            server.UserInfo.Length != 0 || server.PathAndQuery != "/" || server.Fragment.Length != 0 ||
            host.Any(char.IsControl) || (Provider == null && server.Host is "github.com" or "gitlab.com" or "codeberg.org"))
            throw new ArgumentException("Use an HTTPS server origin without credentials or a path. Choose the dedicated provider for public hosts.");
        origin = server.GetLeftPart(UriPartial.Authority);
        username = user;
        commands = runner ?? new ProviderCli(data);
    }

    private static string Text(JsonElement item, string field) =>
        item.ValueKind == JsonValueKind.Object && item.TryGetProperty(field, out var value) ? value.ToString() : "";
    private static long Id(JsonElement item) => item.GetProperty("id").GetInt64();
    private static string Slug(string value)
    {
        if (value.Length > 512 || value.Split('/').Any(s => !Regex.IsMatch(s, @"\A[A-Za-z0-9_][A-Za-z0-9._-]*\z")))
            throw new InvalidDataException("Unsupported repository or namespace name.");
        return value;
    }

    private async Task<string> ServerCredentialAsync(bool interactive, CancellationToken token)
    {
        var start = new ProcessStartInfo(NativeTools.Executable("git"))
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true, WorkingDirectory = data
        };
        SafeFileSystem.RejectReparsePoints(data);
        Directory.CreateDirectory(data);
        NativeTools.ConfigureEnvironment(start);
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        foreach (var k in start.Environment.Keys.Where(k => k.StartsWith("GIT_TRACE") || k.StartsWith("GCM_")).ToArray()) start.Environment.Remove(k);
        start.Environment["GCM_INTERACTIVE"] = interactive ? "always" : "never";
        start.Environment["GCM_CREDENTIAL_STORE"] = "wincred";
        start.ArgumentList.Add("credential-manager");
        start.ArgumentList.Add("get");
        using var process = Process.Start(start) ?? throw new IOException("Cannot open Git Credential Manager.");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(token);
            var errors = process.StandardError.BaseStream.CopyToAsync(Stream.Null, token);
            await process.StandardInput.WriteAsync($"protocol=https\nhost={new Uri(origin).Authority}\nusername={username}\n\n");
            process.StandardInput.Close();
            await process.WaitForExitAsync(token);
            await errors;
            var password = (await output).Split('\n').FirstOrDefault(s => s.StartsWith("password=", StringComparison.Ordinal))?.TrimEnd();
            if (process.ExitCode != 0 || password is not { Length: > 9 }) throw new IOException("Sign in with Git Credential Manager and grant repository API access.");
            return password[9..];
        }
        finally { if (!process.HasExited) process.Kill(true); }
    }

    private async Task<JsonElement> Request(string endpoint, CancellationToken token, string? body = null, bool interactive = false)
    {
        string json;
        if (Provider is "github" or "gitlab")
        {
            var args = new List<string> { "api", "--hostname", ProviderCli.Host(Provider), endpoint };
            if (body != null) args.AddRange(["--method", "POST", "--header", "Content-Type: application/json", "--input", "-"]);
            var result = await commands.RunAsync(Provider, args, body, false, null, token);
            if (result.ExitCode != 0) throw new IOException(body == null ? "Request failed. Verify sign-in and organization access." :
                "Creation could not be confirmed. Check the provider before retrying.");
            json = result.Output;
        }
        else
        {
            var secret = Provider == "codeberg" ? await Codeberg.CredentialAsync(data, interactive, false, token)
                : await ServerCredentialAsync(interactive, token);
            using var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post,
                origin + (lab ? "/api/v4/" : "/api/v1/") + endpoint);
            request.Headers.UserAgent.ParseAdd("GitDrive/1");
            request.Headers.Authorization = new AuthenticationHeaderValue(Provider == "codeberg" ? "Bearer" : lab ? "Bearer" : "token", secret);
            if (body != null) request.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await Client.SendAsync(request, token);
            if (response.StatusCode == HttpStatusCode.Unauthorized) throw new IOException("Sign in again. Check the account and API access.");
            if (response.StatusCode == HttpStatusCode.Forbidden) throw new IOException("Permission denied. Check the selected namespace.");
            if (response.StatusCode != (body == null ? HttpStatusCode.OK : HttpStatusCode.Created))
                throw new IOException("Unexpected provider response. Check the server before retrying.");
            json = await response.Content.ReadAsStringAsync(token);
        }
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }

    private async Task<RepositoryOwner> Who(CancellationToken token, bool interactive = false)
    {
        var user = await Request("user", token, interactive: interactive);
        var login = Slug(Text(user, lab ? "username" : "login"));
        if (login.Contains('/') || Provider == null && !string.Equals(login, username, StringComparison.OrdinalIgnoreCase))
            throw new IOException("The authenticated account does not match your selection.");
        return new(login, Id(user), true);
    }

    public async Task<RepositoryOwner> ConnectAsync(bool login, IProgress<BrowserSignInPrompt>? prompt, CancellationToken token)
    {
        if (login && Provider != null) await new HostedRepositoryProvisioner(commands).SignInAsync(Provider, prompt, token);
        return Account = await Who(token, login);
    }

    private async Task<List<JsonElement>> Pages(string prefix, CancellationToken token)
    {
        var result = new List<JsonElement>();
        var separator = prefix.Contains('?') ? '&' : '?';
        var limit = Provider == "github" || lab ? "per_page" : "limit";
        for (int page = 1; page <= 100; page++)
        {
            var items = await Request($"{prefix}{separator}{limit}=20&page={page}", token);
            result.AddRange(items.EnumerateArray());
            if (items.GetArrayLength() < 20) break;
        }
        return result;
    }

    public async Task<RepositoryOwner[]> OwnersAsync(CancellationToken token)
    {
        var owners = new List<RepositoryOwner> { Account ?? throw new IOException("Verify your account first.") };
        foreach (var item in await Pages(lab ? "groups?min_access_level=30" : "user/orgs", token))
        {
            var name = Text(item, lab ? "full_path" : "login");
            if (name == "") name = Text(item, "username");
            owners.Add(new(Slug(name), Id(item)));
        }
        return owners.ToArray();
    }

    private CatalogItem Read(JsonElement item)
    {
        var slug = Slug(Text(item, lab ? "path_with_namespace" : "full_name"));
        var remote = Text(item, lab ? "http_url_to_repo" : "clone_url");
        if (!string.Equals(remote, origin + "/" + slug + ".git", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("The clone address does not match the reviewed provider and path.");
        var visibility = Text(item, "visibility");
        if (visibility == "") visibility = item.GetProperty("private").GetBoolean() ? "private" : "public";
        var permission = "access unknown";
        if (item.TryGetProperty("permissions", out var permissions) && permissions.ValueKind == JsonValueKind.Object)
        {
            if (lab)
            {
                var level = new[] { "project_access", "group_access" }.Max(p =>
                    permissions.TryGetProperty(p, out var access) && int.TryParse(Text(access,"access_level"), out var n) ? n : 0);
                if (level > 0) permission = level >= 30 ? "write" : "read";
            }
            else if (permissions.TryGetProperty("push", out var push)) permission = push.GetBoolean() ? "write" : "read";
        }
        var when = Text(item, lab ? "last_activity_at" : "updated_at");
        return new(slug, remote, visibility, permission, DateTimeOffset.TryParse(when, out var date) ? date.LocalDateTime.ToString("g") : "",
            long.TryParse(Text(item, "size"), out var size) ? size : null);
    }

    public async Task<CatalogItem[]> BrowseAsync(CancellationToken token)
    {
        if (Account == null || Account != await Who(token)) throw new IOException("Account changed. Verify again.");
        var repos = await Pages(lab ? "projects?membership=true&order_by=last_activity_at" : "user/repos", token);
        return repos.Select(Read).ToArray();
    }

    public async Task<CatalogItem> CreateAsync(RepositoryOwner owner, string name, bool privateRepo, CancellationToken token)
    {
        HostedRepositoryProvisioner.ValidateName(name);
        if (Account == null || Account != await Who(token) || !(await OwnersAsync(token)).Contains(owner))
            throw new IOException("Account or namespace changed. Review access again.");
        var endpoint = lab ? "projects" : owner.Personal ? "user/repos" : $"orgs/{Slug(owner.Path)}/repos";
        var payload = new Dictionary<string, object> { ["name"] = name };
        if (lab)
        {
            payload["visibility"] = privateRepo ? "private" : "public";
            payload["initialize_with_readme"] = false;
            if (!owner.Personal) payload["namespace_id"] = owner.Id;
        }
        else { payload["private"] = privateRepo; payload["auto_init"] = false; }
        var created = await Request(endpoint, token, JsonSerializer.Serialize(payload));
        var result = Read(created);
        var actual = created.GetProperty(lab ? "namespace" : "owner");
        if (result.Name != owner.Path + "/" + name || result.Visibility != (privateRepo ? "private" : "public") ||
            (lab && owner.Personal ? Text(actual, "kind") != "user" : Id(actual) != owner.Id))
            throw new IOException("Creation returned an unexpected owner or visibility. Check the provider website.");
        return result;
    }
}
