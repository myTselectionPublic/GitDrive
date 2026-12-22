using System;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace GitDrive.Desktop;

public partial class MainWindow
{
    private Window DialogOwner => options.IsVisible ? popupWindow : this;
    private bool switching;

    private void WireOptions(bool smoke)
    {
        WirePolicy();
        WireDiagnostics();
        WireBackups();
        options.StartButton.Click += Start_Click;
        options.PauseSettings.Click += Pause_Click;
        options.SignInButton.Click += SignIn_Click;
        options.CreateRepositoryButton.Click += CreateRepository_Click;
        options.BrowseButton.Click += Browse_Click;
        options.RemoteBox.TextChanged += ConnectionDetails_Changed;
        options.GitUsernameBox.TextChanged += ConnectionDetails_Changed;
        options.SyncSelected.Click += Sync_Click;
        options.SyncSelected.SetBinding(ContentControl.ContentProperty, new System.Windows.Data.Binding("Content") { Source = SyncButton });
        options.StartupBox.Click += Startup_Click;
        options.ReinitializeButton.Click += Reinitialize_Click;
        options.RemoveHistoryButton.Click += RemoveHistory_Click;
        options.SetAvailable(false, false, false);
        if (smoke) return;
        options.Tabs.SelectionChanged += async (_, e) =>
        {
            if (e.OriginalSource == options.Tabs) await ChangePageAsync();
        };
        options.IsVisibleChanged += async (_, _) =>
        {
            if (!options.IsVisible)
            {
                options.Safety.Content = null;
                await ChangePageAsync();
            }
        };
    }

    private void Options_Click(object sender, RoutedEventArgs e) => ShowOptions(options.Connection);

    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (saved is null || host?.Store.Get(ProfileId).AwaitingReview == true)
            ShowOptions(options.Connection);
        else await StartAsync();
    }

    private void ShowOptions(TabItem tab)
    {
        if (exiting) return;
        if (popupWindow.Working || (popupWindow.IsVisible && popupWindow.Content is ProfileOptions active &&
            (!active.Tabs.IsEnabled || active.Storage.IsSelected || active.History.IsSelected)))
        {
            popupWindow.Activate();
            return;
        }
        if (Busy || switching) return;
        popupWindow.Title = Title + " | Options";
        popupWindow.Icon = Icon;
        options.Profiles.Refresh();
        options.Tabs.SelectedItem = tab;
        if (tab == options.Safety) LoadSafety();
        popupWindow.Content = options;
        popupWindow.Show();
        popupWindow.WindowState = WindowState.Normal;
        popupWindow.Activate();
    }

    private void LoadSafety()
    {
        var pending = review;
        if (options.Safety.Content is SafetyPage current && current.Review == pending) return;
        var page = new SafetyPage(safety, pending);
        page.Accepted += async () => await SaveSafetyAsync(page, pending);
        page.Cancel.Click += (_, _) => options.Hide();
        options.Safety.Content = page;
    }

    private async Task ChangePageAsync()
    {
        if (switching) return;
        if (inspection is not null)
        {
            switching = true;
            options.Tabs.IsEnabled = false;
            inspection.Finish();
            try { await maintenance!; }
            finally
            {
                switching = false;
                UpdateControls();
            }
        }
        if (!options.IsVisible || Busy) return;
        var tab = options.Tabs.SelectedItem;
        if (tab == options.Safety)
        {
            LoadSafety();
            return;
        }
        if (saved is null || (tab != options.Storage && tab != options.History)) return;
        options.Feedback.Text = "Preparing to open the repository...";
        var operation = tab == options.Storage ? InspectStorageAsync(saved) : RecoverAsync(saved);
        maintenance = operation;
        await operation;
        if (maintenance == operation) maintenance = null;
        if (tab == options.History || options.Feedback.Text == "Sync paused while this tab is open.")
            options.Feedback.Text = StatusText.Text;
    }

    private async Task InspectPageAsync(TabItem tab, InspectionPage page)
    {
        if (!options.IsVisible || options.Tabs.SelectedItem != tab || exiting)
        {
            page.Finish();
            return;
        }
        inspection = page;
        page.CloseRequested += options.Hide;
        options.Feedback.Text = tab == options.History ? "Browsing a separate history cache." : "Sync paused while this tab is open.";
        tab.Content = page;
        options.Tabs.IsEnabled = true;
        try { await page.Completion; }
        finally
        {
            tab.Content = null;
            inspection = null;
            options.Tabs.IsEnabled = false;
        }
    }

    private void UpdateDashboard(bool connected, bool running)
    {
        Links.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
        SyncButton.Visibility = PauseButton.Visibility = running ? Visibility.Visible : Visibility.Collapsed;
        ConnectButton.Visibility = running ? Visibility.Collapsed : Visibility.Visible;
        ConnectButton.IsEnabled = !Busy;
        ConnectButton.Content = !connected ? "Set up connection" :
            host?.Store.Get(ProfileId).AwaitingReview == true ? "Review connection" : "Resume";
    }

    private static Uri? RepositoryPage(string remote)
    {
        // Translate Git's scp-style SSH syntax before parsing. Never launch the raw remote.
        var split = remote.IndexOf(':');
        if (remote.StartsWith("git@", StringComparison.Ordinal) && split > 4)
            remote = "ssh://" + remote[..split] + "/" + remote[(split + 1)..];
        if (!Uri.TryCreate(remote, UriKind.Absolute, out var address) ||
            address.Scheme is not ("https" or "http" or "ssh") || address.Host.Length == 0) return null;
        var path = address.AbsolutePath.TrimEnd('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) path = path[..^4];
        if (path.Length <= 1) return null;
        var web = new UriBuilder(address) { UserName = "", Password = "", Query = "", Fragment = "", Path = path };
        if (address.Scheme == "ssh") { web.Scheme = Uri.UriSchemeHttps; web.Port = -1; }
        return web.Uri;
    }

    private void OpenRepository_Click(object sender, RoutedEventArgs e)
    {
        if (repositoryUri is null) return;
        try { Process.Start(new ProcessStartInfo(repositoryUri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception ex) { ShowStatus(new(ex.Message, true)); }
    }
}
