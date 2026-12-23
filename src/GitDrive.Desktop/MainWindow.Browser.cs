using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using GitDrive.Application;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class MainWindow
{
    private string? trustedPath;
    private void WireBrowser()
    {
        var o = options;
        var services = new[] { "github", "gitlab", "codeberg", "gitlab-server", "gitea", "forgejo" };
        o.CatalogService.ItemsSource = new[] { "GitHub", "GitLab", "Codeberg", "GitLab server", "Gitea", "Forgejo" };
        RepositoryCatalog? api = null;
        CatalogItem[] items = [];
        string? selected = null, bare = null;
        var last = Path.Combine(dataDirectory, "recent-provider.txt");
        void Reset()
        {
            api = null;
            selected = null;
            items = [];
            o.CatalogResults.ItemsSource = null;
            o.CatalogOwner.ItemsSource = null;
            o.CatalogAccount.Text = o.CatalogService.SelectedIndex >= 3
                ? "Enter the HTTPS server and username. Use Git Credential Manager for API access."
                : "Search results by owner, name, visibility or permission.";
        }
        o.CatalogService.SelectionChanged += (_, _) =>
        {
            o.ServerPanel.Visibility = o.CatalogService.SelectedIndex >= 3 ? Visibility.Visible : Visibility.Collapsed;
            Reset();
        };
        o.CatalogService.SelectedIndex = 0;
        try
        {
            SafeFileSystem.RejectReparsePoints(last);
            if (File.Exists(last)) o.CatalogService.SelectedIndex = Math.Max(0, Array.IndexOf(services, File.ReadAllText(last)));
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        o.ServerHost.TextChanged += (_, _) => Reset();
        o.ServerUser.TextChanged += (_, _) => Reset();
        o.Tabs.SelectionChanged += (_, e) =>
        {
            if (e.OriginalSource != o.Tabs || !o.Browser.IsSelected || o.CatalogUrl.Text.Length != 0) return;
            o.CatalogUrl.Text = o.RemoteBox.Text;
            o.CatalogBranch.Text = o.BranchBox.Text;
            if (saved?.TrustedBare == true) bare = saved.RemoteUrl;
        };
        void Filter() => o.CatalogResults.ItemsSource = items.Where(x =>
            x.ToString().Contains(o.CatalogFilter.Text.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        o.CatalogFilter.TextChanged += (_, _) => Filter();
        void Pick(CatalogItem item)
        {
            o.CatalogUrl.Text = selected = item.Remote;
            o.CatalogBranch.Text = "gitdrive";
        }
        o.CatalogResults.SelectionChanged += (_, _) => { if (o.CatalogResults.SelectedItem is CatalogItem item) Pick(item); };
        bool Confirm(string message) => System.Windows.MessageBox.Show(DialogOwner, message, "Repository browser",
            MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes;
        async Task Run(Func<Task> action)
        {
            if (Busy || Running) { o.CatalogStatus.Text = "Pause syncing before changing this profile."; return; }
            BeginMaintenance();
            o.BrowserForm.IsEnabled = false;
            o.CatalogStatus.Text = "Checking connection…";
            try { await action(); }
            catch (OperationCanceledException) { o.CatalogStatus.Text = "Cancelled."; }
            catch (InvalidDataException) { o.CatalogStatus.Text = "Unexpected repository format. Choose a dedicated empty branch or verify the provider."; }
            catch (Exception ex) when (ex is IOException or ArgumentException) { o.CatalogStatus.Text = ex.Message; }
            catch (Exception) { o.CatalogStatus.Text = "Could not verify the response. Check your account, permissions and repository."; }
            finally { o.BrowserForm.IsEnabled = true; EndMaintenance(); }
        }
        var token = lifetime.Token;
        async Task Load(bool login)
        {
            Reset();
            var service = services[o.CatalogService.SelectedIndex];
            var client = new RepositoryCatalog(dataDirectory, service, o.ServerHost.Text.Trim(), o.ServerUser.Text.Trim());
            if (client.Provider == null && !Confirm($"Use Git credentials with {o.ServerHost.Text.Trim()}? Only continue for a server you trust."))
            { o.CatalogStatus.Text = "Cancelled."; return; }
            var account = await client.ConnectAsync(login, new Progress<BrowserSignInPrompt>(p =>
                o.CatalogStatus.Text = $"Open {p.VerificationUrl}   {p.Code}"), token);
            o.CatalogAccount.Text = $"{account.Path}   ·   Search by owner, repository, visibility or permission";
            items = await client.BrowseAsync(token);
            Filter();
            api = client;
            o.CatalogStatus.Text = $"{items.Length:N0} repositories loaded. Select one to review its branches.";
            o.CatalogOwner.ItemsSource = await api.OwnersAsync(token);
            o.CatalogOwner.SelectedIndex = 0;
            SafeFileSystem.RejectReparsePoints(last);
            await File.WriteAllTextAsync(last, service, token);
        }
        o.CatalogLoad.Click += async (_, _) => await Run(() => Load(false));
        o.CatalogLogin.Click += async (_, _) => await Run(() => Load(true));
        o.CatalogCreate.Click += async (_, _) => await Run(async () =>
        {
            if (api == null || o.CatalogOwner.SelectedItem is not RepositoryOwner owner) throw new IOException("Verify and select a namespace first.");
            var name = o.CatalogName.Text.Trim();
            var privacy = o.CatalogPrivate.IsChecked == true;
            if (!Confirm($"Create {(privacy ? "private" : "PUBLIC")} repository {owner.Path}/{name}?"))
            { o.CatalogStatus.Text = "Cancelled."; return; }
            Pick(await api.CreateAsync(owner, name, privacy, token));
            o.CatalogStatus.Text = "Repository created. Check and use the proposed branch.";
        });
        o.CatalogBare.Click += (_, _) =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose an existing, trusted bare Git repository" };
            if (dialog.ShowDialog(DialogOwner) == true && Confirm($"Trust {dialog.FolderName} as a Git server? Local Git repositories can run server hooks."))
                o.CatalogUrl.Text = bare = Path.TrimEndingDirectorySeparator(dialog.FolderName);
        };
        o.CatalogClear.Click += async (_, _) => await Run(() =>
        {
            Reset();
            credentialProvider = null;
            o.GitUsernameBox.Clear();
            o.GitUsernameBox.IsReadOnly = false;
            o.CatalogStatus.Text = "Selection cleared. Resume to save. System and CLI credentials remain available.";
            return Task.CompletedTask;
        });
        async Task Inspect(bool use)
        {
            var remote = o.CatalogUrl.Text.Trim();
            var branch = o.CatalogBranch.Text.Trim();
            var match = remote == selected && api?.Account != null;
            var current = remote == o.RemoteBox.Text.Trim();
            var profile = new SyncProfile(remote, branch, ResolveFolder(o.FolderBox.Text.Trim()),
                GitUsername: match ? api!.Account!.Path : current ? o.GitUsernameBox.Text.Trim() : null,
                CredentialProvider: match ? api!.Provider : current ? credentialProvider : null,
                Policy: policy, Sources: sources, EncryptionKey: use ? RequireRecipient() : null, TrustedBare: remote == bare);
            if (use && saved != null && (remote != saved.RemoteUrl || branch != saved.Branch))
                throw new IOException("Add a new profile for another repository or branch.");
            profile.Validate(dataDirectory, offline: true);
            CheckRoots(profile);
            var result = await GitRepository.InspectAsync(dataDirectory, profile, use, token);
            o.CatalogBranch.ItemsSource = result.Branches;
            o.CatalogBranch.Text = branch;
            o.CatalogStatus.Text = $"{result.Branches.Length} branches. Select one or type a new name.";
            if (!use || !Confirm($"{remote}\n{branch}\n" + (result.Initialized == true ? "Use this GitDrive snapshot?" :
                "Initialize this new or empty branch on first sync?"))) return;
            trustedPath = profile.TrustedBare ? remote : null;
            o.RemoteBox.Text = remote;
            o.BranchBox.Text = branch;
            credentialProvider = profile.CredentialProvider;
            o.GitUsernameBox.Text = profile.GitUsername ?? "";
            o.ConnectionHint.Text = "Review the folder and Sync & backup mode before starting. Read access checked. Push access is checked during sync.";
            o.Tabs.SelectedItem = o.Connection;
        }
        o.CatalogUse.Click += async (_, _) => await Run(() => Inspect(true));
        o.CatalogList.Click += async (_, _) => await Run(() => Inspect(false));
    }
}
