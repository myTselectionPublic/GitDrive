using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GitDrive.Application;
using GitDrive.Infrastructure;
using Forms = System.Windows.Forms;

namespace GitDrive.Desktop;

public partial class MainWindow : Window
{
    private readonly string dataDirectory;
    private readonly ProfileHost? host;
    internal Guid ProfileId { get; }
    internal SyncIndicator Indicator { get; private set; }
    internal bool Running => worker is not null;
    internal bool Busy => changing || exiting;
    internal void UpdateStartup(bool enabled) => options.StartupBox.IsChecked = enabled;
    internal bool Connected => saved is not null;
    internal void UpdateName(string name)
    {
        Title = "GitDrive - " + name;
        options.Tabs.Tag = name;
        if (options.IsVisible) popupWindow.Title = Title + " | Options";
        var symbol = host?.Store.Get(ProfileId).Symbol ?? "";
        ProfileCaption.Text = (symbol + " " + name).Trim();
        ProfileCaption.ToolTip = name;
    }
    internal void ManageProfiles() => ShowOptions(options.ProfilesTab);
    internal void EditConnection() => ShowOptions(ReadyForConnection ? options.Connection : options.EncryptionTab);
    internal void RequestSync()
    {
        if (review is not null) ShowWindow();
        else worker?.RequestSync();
    }
    internal async Task ToggleAsync()
    {
        if (Busy || options.Profiles.Working || !Connected) return;
        if (Running) await PauseAsync();
        else await StartAsync();
    }
    private Task SaveConnectionAsync(SyncProfile profile, bool start = false)
    {
        if (host is null) throw new InvalidOperationException("No portable profile is active.");
        host.Store.Connect(ProfileId, profile, start);
        return Task.CompletedTask;
    }
    private readonly Forms.NotifyIcon? tray;
    private readonly DesktopIcons icons = new();
    private SyncProfile? saved;
    private SyncSession? session;
    private SyncWorker? worker;
    private bool exiting;
    private bool changing;
    private readonly CancellationTokenSource lifetime = new();
    private Task? authentication;
    private Task? maintenance;
    private HistoryResetWindow? historyDialog;
    private readonly ProfileOptions options = new();
    private readonly OptionsWindow popupWindow;
    private InspectionPage? inspection;
    private Uri? repositoryUri;
    private RepositorySetupWindow? setupDialog;
    private Task? onboarding;
    private string? credentialProvider;
    private SafetyOptions safety = new();
    private SafetyReview? review;

    internal MainWindow(string dataDirectory, bool noStart, string? smokeOutput, ProfileHost? host = null, Guid id = default, SyncProfile? template = null)
    {
        this.host = host;
        ProfileId = id;
        popupWindow = host?.Options ?? new OptionsWindow();
        InitializeComponent();
        AllProfilesButton.Visibility = host == null ? Visibility.Collapsed : Visibility.Visible;
        WireOptions(smokeOutput is not null);
        WireIssues();
        if (host == null) options.Updates.Visibility = Visibility.Collapsed;
        else host.WireUpdates(options);
        if (host is not null) UpdateName(host.Store.Get(id).Name);
        if (host is not null) options.Profiles.Attach(host, this, options);
        if (smokeOutput is not null) UpdateName("Personal");
        var version = typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "development";
        VersionText.Text = $"Preview {version} · GPL-3.0";
        this.dataDirectory = dataDirectory;
        templateKey = template?.EncryptionKey;
        WireEncryption(smokeOutput == null);
        LoadPerformance(null);
        WirePortability();
        InitializeActivity(smokeOutput is null ? dataDirectory : Path.Combine(dataDirectory, "activity-test-" + Guid.NewGuid().ToString("N")));
        options.FolderBox.Text = smokeOutput is null
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "GitDrive")
            : @"C:\GitDrive\Field notes";
        if (host is not null)
        {
            options.FolderBox.Text = host.Store.DefaultFolder(id);
            options.FolderBox.ToolTip = "Use Files/Name, %APPDIR%/Files/Name, %DRIVE%/Name, %USERPROFILE%/Name or an absolute path.";
            if (template is not null)
            {
                options.RemoteBox.Text = template.RemoteUrl;
                options.BranchBox.Text = template.Branch;
                options.GitUsernameBox.Text = template.GitUsername;
                options.IntervalBox.Text = template.PollSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
                safety = template.Safety ?? new();
                policy = template.Policy ?? new();
                LoadPerformance(template.Performance);
                LoadPolicy();
                credentialProvider = template.CredentialProvider;
            }
            try { options.StartupBox.IsChecked = host.StartupEnabled(id); }
            catch (Exception ex) { options.StartupBox.IsEnabled = false; options.StartupBox.ToolTip = ex.Message; }
            SetIndicator(SyncIndicator.Ready);
        }
        else if (smokeOutput is null)
        {
            try { options.StartupBox.IsChecked = Startup.Apply(); }
            catch (Exception ex) { options.StartupBox.IsEnabled = false; options.StartupBox.ToolTip = ex.Message; }
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Show GitDrive", null, (_, _) => Dispatcher.Invoke(ShowWindow));
            menu.Items.Add("Open folder", null, (_, _) => Dispatcher.Invoke(OpenFolder));
            menu.Items.Add("Sync now", null, (_, _) => worker?.RequestSync());
            menu.Items.Add("Prepare for safe removal…", null, async (_, _) => await PrepareExitAsync([this], false, ExitAsync));
            menu.Items.Add("Sync all and exit", null, async (_, _) => await PrepareExitAsync([this], true, ExitAsync));
            menu.Items.Add("Quit", null, async (_, _) => { if (!preparing && ConfirmQuit()) await ExitAsync(); });
            tray = new Forms.NotifyIcon { ContextMenuStrip = menu };
            SetIndicator(SyncIndicator.Ready);
            tray.Visible = true;
            tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowWindow);
        }
        if (smokeOutput is null)
        {
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += NetworkChanged;
            Microsoft.Win32.SystemEvents.PowerModeChanged += PowerChanged;
        }
        if (host != null && smokeOutput == null) driveTimer.Start();
        Closing += OnClosing;
        var loaded = false;
        Loaded += async (_, _) =>
        {
            if (loaded) return;
            loaded = true;
            if (smokeOutput is not null)
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                StartupShortcut.SmokeTest(Path.Combine(dataDirectory, "shortcut-test", Guid.NewGuid().ToString("N")));
                // Public documentation uses only these offline sample values, never a saved profile.
                options.RemoteBox.Text = "https://github.com/example/field-notes.git";
                options.GitUsernameBox.Text = "example";
                LockIdentity();
                options.SetAvailable(true, true, false);
                UpdateDashboard(true, true);
                options.IntervalBox.IsEnabled = false;
                ShowStatus(new("Synchronizing..."));
                ShowStatus(new("Everything is up to date", Result: new(128, 0, DateTimeOffset.Now.Date.AddHours(10))), running: true);
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                var visual = (FrameworkElement)Content;
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth), (int)Math.Ceiling(visual.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                Directory.CreateDirectory(Path.GetDirectoryName(smokeOutput)!);
                using (var stream = File.Create(smokeOutput)) encoder.Save(stream);
                CheckIndicators(Path.GetDirectoryName(smokeOutput)!);
                if (options.RemoteBox.IsVisible || !PauseButton.IsVisible || !RepositoryLink.IsEnabled ||
                    repositoryUri?.AbsoluteUri != "https://github.com/example/field-notes" ||
                    RepositoryPage("git@gitlab.com:team/sub/project.git")?.AbsoluteUri != "https://gitlab.com/team/sub/project" ||
                    RepositoryPage("ssh://git@codeberg.org:22/team/test.git")?.AbsoluteUri != "https://codeberg.org/team/test" ||
                    RepositoryPage("file:///C:/test.git") is not null)
                    throw new InvalidOperationException("Dashboard navigation failed.");
                popupWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                popupWindow.Left = popupWindow.Top = -20000;
                popupWindow.ShowActivated = false;
                ShowOptions(options.Connection);
                void Capture(System.Windows.Controls.TabItem tab, string name)
                {
                    options.Tabs.SelectedItem = tab;
                    options.UpdateLayout();
                    if (options.Tabs.SelectedItem != tab || tab.Content is not FrameworkElement { IsVisible: true })
                        throw new InvalidOperationException("Tab failed to open: " + name);
                    SaveVisual((FrameworkElement)popupWindow.Content, Path.Combine(Path.GetDirectoryName(smokeOutput)!, name + ".png"));
                }
                driveTimer.Stop();
        progressTimer.Stop();
                Record(SyncEventKind.Completed, new(128, 0, DateTimeOffset.UtcNow));
                Record(SyncEventKind.Started);
                options.CurrentTransfer.Text = "Preparing upload   42%   6.40 MB/s   ~11s left   Maps/trail-map.tif";
                options.QueueTitle.Text = "Current plan • 3 changes";
                options.Queue.ItemsSource = new PendingChange[] {
                    new("Upload", "Maps/trail-map.tif", 120_000_000),
                    new("Download", "Notes/field-guide.md", 4872),
                    new("Remove locally", "Notes/draft.txt", 0) };
                Capture(options.Activity, "activity");
                options.Direction.SelectedIndex = (int)SyncMode.Backup;
                options.Timing.SelectedIndex = (int)SyncTiming.Interval;
                options.PreviewSync.IsChecked = true;
                options.SourceList.Items.Add(new BackupFolder("Photos", @"C:\Projects\Photos"));
                Capture(options.SyncOptions, "sync-options");
                Capture(options.Schedule, "schedule");
                LoadPolicy();
                if (options.Queue.Items.Count != 3 || options.Events.Items.Count < 2)
                    throw new InvalidOperationException("Missing sync activity.");
                options.Search.Text = "Completed";
                if (options.Events.Items.Count == 0) throw new InvalidOperationException("Activity search failed.");
                var example = new GitDrive.Core.FileConflict("Notes/field-guide.md",
                    "Notes/field-guide (GitDrive conflict aaaaaaaaaaaa).md",
                    new(new string('a', 64), 4521), new(new string('b', 64), 4872));
                await new ConflictLog(activityDirectory).RecordAsync([example], lifetime.Token);
                options.Tabs.SelectedItem = options.Conflicts;
                await LoadReviewsAsync();
                if (options.Reviews.SelectedItem is not GitDrive.Core.FileConflict || options.Choices.IsEnabled)
                    throw new InvalidOperationException("Conflict choices require a connected profile.");
                Capture(options.Conflicts, "conflicts");
                Capture(options.Startup, "startup");

                Capture(options.Repair, "repair");
                Capture(options.Removal, "removal");
                using (var trayBitmap = icons.Get(SyncIndicator.Current).Tray.ToBitmap())
                    trayBitmap.Save(Path.Combine(Path.GetDirectoryName(smokeOutput)!, "tray-icon.png"), System.Drawing.Imaging.ImageFormat.Png);
                foreach (var sampleReview in new SafetyReview?[] { null, new(Guid.NewGuid(), "All synced files would be removed.", ["Delete from branch   example.txt"]) })
                {
                    options.Safety.Content = new SafetyPage(new(Exclusions: "*.tmp\n.cache\nDrafts/private"), sampleReview);
                    Capture(options.Safety, sampleReview is null ? "safety" : "review");
                }
                var probeKey = Path.Combine(dataDirectory,Guid.NewGuid().ToString("N") + ".age");
                try
                {
                    var password = Guid.NewGuid().ToString();
                    using var probe = await AgeIdentity.CreateAsync(probeKey,password,default);
                    identity = probe;
                    UpdateEncryption();
                    Capture(options.EncryptionTab, "key-management");
                    if (ReadyForConnection || options.ProtectionChoice.IsVisible)
                        throw new IOException("Unverified key allowed setup.");
                    var backup = probeKey + ".backup";
                    File.Copy(probeKey,backup);
                    try { await VerifyKeyBackupAsync(backup,password); }
                    finally { File.Delete(backup); }
                    UpdateEncryption();
                    if (!ReadyForConnection || RequireRecipient() != probe.Recipient)
                        throw new IOException("Verified key did not allow setup.");
                    ForgetKey();
                    verifiedKey = null;
                    templateKey = probe.Recipient;
                    ChooseProtection(Protection.Readable);
                    if (ReadyForConnection) throw new IOException("An encrypted template allowed readable storage.");
                    templateKey = null;
                    UpdateEncryption();
                }
                finally { if (File.Exists(probeKey)) File.Delete(probeKey); }
                var sampleProfile = new SyncProfile("https://example.invalid/demo.git", "gitdrive", Path.Combine(dataDirectory, "smoke-files"));
                using (var demo = new SyncSession(sampleProfile, Path.Combine(dataDirectory, "smoke-state")))
                {
                    var sampleStorage = new StorageReport(128, 846_000_000,
                        [new("Photos/", 64, 512_000_000), new("Maps/", 14, 238_000_000), new("Notes/", 50, 96_000_000)],
                        [new(new(new string('f', 64), 8_000_000), ["Photos/camp.jpg", "Photos/Trip/camp.jpg"])],
                        782_000_000, 64_000_000, 1_940_000_000, 1_130_000_000, 781_000_000, 12_000_000);
                    var storage = new StoragePage(demo.Storage, options.FolderBox.Text, lifetime.Token, sampleStorage);
                    options.Storage.Content = storage;
                    foreach (var tab in new[] { "storage", "duplicates", "integrity" })
                    {
                        storage.Tabs.SelectedIndex = tab == "storage" ? 0 : tab == "duplicates" ? 1 : 2;
                        Capture(options.Storage, tab);
                    }
                    storage.Tabs.SelectedIndex = 3;
                    Capture(options.Storage, "capacity");
                    Appearance.Apply(new DashboardSettings(Theme: "Dark"));
                    Capture(options.Storage, "capacity-dark");
                    Appearance.Apply(new DashboardSettings(Theme: "Light"));
                    storage.Finish();
                    var screen = new RecoveryPage(demo.Recovery, sampleProfile, dataDirectory, lifetime.Token, true);
                    options.History.Content = screen;
                    Capture(options.History, "recovery");
                    screen.Finish();
                }
                options.Hide();
                var sample = new HistoryResetPreview(Guid.NewGuid(), "https://github.com/example/GitDrive.git", "gitdrive", 6, 0, 42, new string('a', 40));
                var preview = new HistoryResetWindow(sample) { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false };
                preview.Show();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                if (preview.ConfirmButton.IsEnabled) throw new InvalidOperationException("History confirmation must start disabled.");
                preview.ConfirmationBox.Text = "wrong";
                if (preview.ConfirmButton.IsEnabled) throw new InvalidOperationException("Incorrect branch confirmation was accepted.");
                preview.ConfirmationBox.Text = sample.Branch.ToUpperInvariant();
                if (preview.ConfirmButton.IsEnabled) throw new InvalidOperationException("Branch confirmation must be case-sensitive.");
                preview.ConfirmationBox.Text = sample.Branch;
                if (!preview.ConfirmButton.IsEnabled) throw new InvalidOperationException("Correct branch confirmation was rejected.");
                preview.ConfirmationBox.Text = "";
                SaveVisual((FrameworkElement)preview.Content, Path.Combine(Path.GetDirectoryName(smokeOutput)!, "history-reset-preview.png"));
                preview.Close();
                var setup = new RepositorySetupWindow(new HostedRepositoryProvisioner(new ProviderCli(dataDirectory)), options.FolderBox.Text, false, _ => { }, lifetime.Token)
                { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false };
                setup.Show();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                if (setup.PrivateBox.IsChecked != true || setup.CreateButton.IsEnabled) throw new InvalidOperationException("Repository setup must default to private and require sign-in.");
                SaveVisual((FrameworkElement)setup.Content, Path.Combine(Path.GetDirectoryName(smokeOutput)!, "create-repository-github.png"));
                setup.ProviderBox.SelectedIndex = 1;
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                if (setup.PrivateBox.IsChecked != true || setup.CreateButton.IsEnabled) throw new InvalidOperationException("GitLab setup must remain private and require sign-in.");
                SaveVisual((FrameworkElement)setup.Content, Path.Combine(Path.GetDirectoryName(smokeOutput)!, "create-repository-gitlab.png"));
                setup.ProviderBox.SelectedIndex = 2;
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                if (setup.PrivateBox.IsChecked != true || setup.CreateButton.IsEnabled || !setup.ToolText.Text.Contains("100 MB"))
                    throw new InvalidOperationException("Codeberg must show usage guidance and default to private.");
                SaveVisual((FrameworkElement)setup.Content, Path.Combine(Path.GetDirectoryName(smokeOutput)!, "create-repository-codeberg.png"));
                setup.Close();
                foreach (var provider in new[] { "github", "gitlab", "codeberg" })
                {
                    var fixture = new SmokeProvisioner();
                    var reviewed = new RepositorySetupWindow(fixture, options.FolderBox.Text, false, _ => { }, lifetime.Token)
                    { Owner = this, WindowStartupLocation = WindowStartupLocation.Manual, Left = -20000, Top = -20000, ShowActivated = false };
                    reviewed.ProviderBox.SelectedIndex = provider == "github" ? 0 : provider == "gitlab" ? 1 : 2;
                    _ = Dispatcher.BeginInvoke(() =>
                    {
                        reviewed.SignInButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                        if (!reviewed.CreateButton.IsEnabled || !reviewed.AccountText.Text.Contains("smoke-user")) throw new InvalidOperationException("Verified account must enable reviewed creation.");
                        reviewed.UpdateLayout();
                        SaveVisual((FrameworkElement)reviewed.Content, Path.Combine(Path.GetDirectoryName(smokeOutput)!, $"create-repository-{provider}-review.png"));
                        reviewed.CreateButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    });
                    if (reviewed.ShowDialog() != true || reviewed.Created?.Account.Provider != provider || fixture.Request != new RepositoryCreationRequest("GitDrive"))
                        throw new InvalidOperationException("Repository setup did not return a verified private connection.");
                }
                await CheckProfileHostAsync(Path.GetDirectoryName(smokeOutput)!);
                await ExitAsync();
                return;
            }
            try
            {
                saved = host!.Store.Get(ProfileId).Connection;
                if (saved is null)
                {
                    if (host is not null)
                        SummaryText.Text = "Choose encryption before connecting a repository, or import a profile from Options.";
                    return;
                }
                safety = saved.Safety ?? new();
                policy = saved.Policy ?? new();
                LoadPerformance(saved.Performance);
                sources = saved.Sources ?? [];
                LoadPolicy();
                credentialProvider = saved.CredentialProvider;
                options.RemoteBox.Text = saved.RemoteUrl;
                options.BranchBox.Text = saved.Branch;
                options.FolderBox.Text = saved.Folder;
                options.GitUsernameBox.Text = saved.GitUsername ?? "";
                options.IntervalBox.Text = saved.PollSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
                LockIdentity();
                UpdateControls();
                var imported = host?.Store.Get(ProfileId).AwaitingReview == true;
                if (imported) options.ConnectionHint.Text = "Imported profile. Check the original folder and account before resuming.";
                if (!noStart) await StartAsync(atLaunch: true);
                else
                {
                    options.StartButton.Content = "Resume syncing";
                    ShowStatus(new("Synchronization paused"));
                }
            }
            catch (Exception exception) { ShowStatus(new(exception.Message, true)); }
        };
    }

    private async Task CheckProfileHostAsync(string output)
    {
        var root = Path.Combine(dataDirectory, "profile-check-" + Guid.NewGuid().ToString("N"));
        using var sampleHost = new ProfileHost(new PortableProfiles(root), true);
        var store = sampleHost.Store;
        foreach (var name in new[] { "Personal", "Work" })
        {
            var profile = store.Add(name);
            store.Connect(profile.Id, new SyncProfile("https://example.invalid/" + name, "gitdrive", Path.Combine(root, "Files", name)));
        }
        sampleHost.Launch(true, true);
        sampleHost.CheckTrayLayout();
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        foreach (var p in store.List.Profiles)
        {
            var w = sampleHost.Window(p.Id);
            if (!w.Connected || w.Running || w.Indicator != SyncIndicator.Paused || w.IsVisible)
                throw new IOException("Background profile loading failed.");
        }
        if (ProfileHost.Combined([SyncIndicator.Current, SyncIndicator.Error]) != SyncIndicator.Error ||
            ProfileHost.Combined([SyncIndicator.Paused, SyncIndicator.Review]) != SyncIndicator.Review)
            throw new IOException("Aggregate tray priority failed.");
        sampleHost.Profiles[0].Track(new SyncStatus("Completed", Result: new SyncResult(42, 0, DateTimeOffset.Now)
        {
            Duration = TimeSpan.FromSeconds(4.5), LogicalBytes = 2_500_000,
            Changes = [new PendingChange("Upload", "Notes/field-guide.pdf", 2_500_000)]
        }));
        var dashboard = sampleHost.ShowDashboard();
        dashboard.UpdateLayout();
        if (dashboard.Cards.Items.Count != 2) throw new IOException("Missing profile cards.");
        sampleHost.Hold(DateTimeOffset.MaxValue);
        if (!sampleHost.Held || sampleHost.Profiles.Any(w => w.Running)) throw new IOException("Global pause changed a stopped worker.");
        sampleHost.Hold(null);
        if (sampleHost.Held || sampleHost.Profiles.Any(w => w.Running)) throw new IOException("Resume all enabled an individually paused profile.");
        dashboard.RefreshRows();
        SaveVisual((FrameworkElement)dashboard.Content, Path.Combine(output, "dashboard.png"));
        Appearance.Apply(new DashboardSettings(Theme: "Dark"));
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        dashboard.UpdateLayout();
        SaveVisual((FrameworkElement)dashboard.Content, Path.Combine(output, "dashboard-dark.png"));
        Appearance.Apply(new DashboardSettings(Theme: "Light"));
        dashboard.Pages.SelectedItem = dashboard.ActivityTab;
        dashboard.Query.Text = "field-guide";
        if (dashboard.Events.Items.Count != 1) throw new IOException("Session filename filter failed.");
        dashboard.UpdateLayout();
        SaveVisual((FrameworkElement)dashboard.Content, Path.Combine(output, "timeline.png"));
        dashboard.Pages.SelectedIndex = 2;
        Appearance.Apply(new DashboardSettings(Theme: "Dark", Scale: 125));
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        dashboard.UpdateLayout();
        SaveVisual((FrameworkElement)dashboard.Content, Path.Combine(output, "preferences.png"));
        Appearance.Apply(new DashboardSettings(Theme: "Light"));
        dashboard.Hide();
        var sample = sampleHost.Window(store.List.Profiles[0].Id);
        var popup = sample.options;
        var pages = popup.Tabs.Items.Cast<System.Windows.Controls.TabItem>().ToArray();
        if (pages.Length != 18 || pages[0] != popup.ProfilesTab || pages[1] != popup.EncryptionTab ||
            pages[2] != popup.Connection || pages[12] != popup.Activity ||
            !pages.Select(t => t.Tag).OfType<string>().SequenceEqual(new[] { "App settings", "Status & monitoring" }) ||
            pages.Any(t => t.Name is "Browser" or "Backups"))
            throw new IOException("Unexpected Options sections.");
        sampleHost.Options.WindowStartupLocation = WindowStartupLocation.Manual;
        sampleHost.Options.Left = sampleHost.Options.Top = -20000;
        sampleHost.Options.ShowActivated = false;
        sample.ShowOptions(popup.Connection);
        popup.Tabs.SelectedItem = popup.Portability;
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (!popup.LocationSummary.Text.Contains(store.Data) || !popup.EnabledProfile.IsChecked.GetValueOrDefault())
            throw new IOException("Portability page did not inspect the current profile.");
        popup.LocationSummary.Text = "PortableApps   ·   " + sample.VersionText.Text +
            @"   ·   124 GB free
Settings    E:\PortableApps\GitDrivePortable\Data\profiles.json
Data    E:\PortableApps\GitDrivePortable\Data\GitDriveData
Folder    E:\PortableApps\GitDrivePortable\Data\Files\Field notes
External folders    0";
        popup.PortableStatus.Text = "Folders available. Check sign-in when moving to another computer.";
        popup.ProfileSymbol.SelectedIndex = 1;
        popup.UpdateLayout();
        SaveVisual(popup, Path.Combine(output, "portability.png"));
        Click(popup.BackupSettings);
        sample.ShowIssues(new("File busy", true, Category: "Locked", Issues:
            [new FileIssueException("Documents/Report.xlsx", "File busy", "Close the editor and try again")]));
        popup.Tabs.SelectedItem = popup.Issues;
        popup.UpdateLayout();
        SaveVisual(popup, Path.Combine(output, "issues.png"));
        popup.Tabs.SelectedItem = popup.PerformanceTab;
        popup.UpdateLayout();
        SaveVisual(popup, Path.Combine(output, "performance.png"));
        popup.Tabs.SelectedItem = popup.Updates;
        popup.UpdateReport.Text = "Bundled tools available. Profile settings and files stay on the portable drive.";
        popup.UpdateLayout();
        SaveVisual(popup, Path.Combine(output, "updates.png"));
        popup.Tabs.SelectedItem = popup.Diagnostics;
        popup.CheckResults.Text = "Network    ✓  Interface available\nBundled tools    ✓  OK\nRepository    ✓  Reachable\nBranch    ✓  Found";
        popup.UpdateLayout();
        SaveVisual(popup, Path.Combine(output, "diagnostics.png"));
        if (!Directory.EnumerateFiles(store.BackupDirectory, "profiles-*.json").Any())
            throw new IOException("Manual settings backup failed.");
        popup.Tabs.SelectedItem = popup.SyncOptions;
        popup.Timing.SelectedIndex = (int)SyncTiming.Interval;
        popup.Minutes.Text = "43";
        popup.Direction.SelectedIndex = (int)SyncMode.Backup;
        popup.Includes.Text = "*.txt";
        popup.PreviewSync.IsChecked = true;
        Click(popup.SavePolicy);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (sample.Running || store.Get(sample.ProfileId).Connection?.Policy != new SyncPolicy(SyncMode.Backup, SyncTiming.Interval, 43, true, "*.txt"))
            throw new IOException("Sync options did not persist for the paused profile. " + popup.PolicyHint.Text);
        popup.Tabs.SelectedItem = popup.Schedule;
        popup.ScheduleTiming.SelectedIndex = (int)SyncTiming.Calendar;
        popup.CalendarSlots.Text = "Mon,Fri 17:30";
        popup.CatchUp.IsChecked = true;
        popup.Priority.SelectedIndex = 2;
        Click(popup.ApplySchedule);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (store.Get(sample.ProfileId).Connection?.Policy is not
            { Timing: SyncTiming.Calendar, Rules: { Times: "Mon,Fri 17:30", CatchUp: true, Priority: 2 } })
            throw new IOException("Calendar controls did not persist. " + popup.PolicyHint.Text);
        popup.UpdateLayout();
        SaveVisual(popup, Path.Combine(output, "schedule.png"));
        popup.Tabs.SelectedItem = popup.Storage;
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (sample.inspection is not StoragePage || !sample.Busy)
            throw new IOException("Storage did not acquire the paused profile.");
        popup.Tabs.SelectedItem = popup.Safety;
        await (sample.maintenance ?? Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(10));
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (sample.Busy || sample.Running || popup.Safety.Content is not SafetyPage || sample.inspection is not null)
            throw new IOException("Leaving Storage did not restore the paused profile.");
        sampleHost.Options.Close();
        sample.ShowOptions(popup.Connection);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (!popup.IsVisible || !popup.RemoteBox.IsVisible)
            throw new IOException($"Options did not reopen (visible {popup.IsVisible}, tab {popup.Tabs.SelectedIndex}, busy {sample.Busy}).");
        var second = store.List.Profiles[1].Id;
        if (popup.Profiles.Picker.Items.Count != 2 || popup.Profiles.Picker.SelectedValue is not Guid current || current != sample.ProfileId)
            throw new IOException("Missing profile selection.");
        popup.GitUsernameBox.Text = "sample-user";
        sample.ManageProfiles();
        popup.UpdateLayout();
        popup.Profiles.Picker.SelectedValue = second;
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var work = sampleHost.Window(second);
        if (!work.options.IsVisible || popup.IsVisible || work.options.RemoteBox.Text != "https://example.invalid/Work" ||
            work.options.GitUsernameBox.Text.Length != 0 || !ReferenceEquals(Window.GetWindow(work.options), sampleHost.Options))
            throw new IOException("Profile selection did not switch connection in place.");
        sampleHost.Manage(sample);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        if (!popup.IsVisible || popup.GitUsernameBox.Text != "sample-user" || sample.IsVisible || work.IsVisible)
            throw new IOException("Tray navigation lost a draft or opened a dashboard.");
        popup.FolderBox.Text = @"C:\GitDrive\Field notes";
        popup.RemoteBox.Text = "https://github.com/example/field-notes.git";
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        popup.UpdateLayout();
        SaveVisual(popup, Path.Combine(output, "profiles.png"));
        static void Click(System.Windows.Controls.Button button) =>
            button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Click(popup.Profiles.Add);
        popup.Profiles.NameBox.Text = "Travel";
        Click(popup.Profiles.Apply);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var travel = sampleHost.Window(store.List.Profiles[^1].Id);
        if (!travel.options.IsVisible || travel.IsVisible || travel.Connected || travel.options.RemoteBox.Text.Length != 0 ||
            travel.options.FolderBox.Text == popup.FolderBox.Text || store.Get(travel.ProfileId).Name != "Travel")
            throw new IOException("New profile did not open a separate draft in Options.");
        var setup = travel.options;
        setup.UpdateLayout();
        if (!setup.EncryptionTab.IsSelected || !setup.ProtectionChoice.IsVisible || travel.ReadyForConnection)
            throw new IOException("New profile skipped encryption.");
        SaveVisual(setup, Path.Combine(output, "encryption.png"));
        setup.Tabs.SelectedItem = setup.Connection;
        setup.UpdateLayout();
        if (setup.RemoteBox.IsVisible || setup.CreateRepositoryButton.IsVisible)
            throw new IOException("Unconfigured profile showed connection controls.");
        try { travel.RequireRecipient(); throw new InvalidOperationException("Protection choice was bypassed."); }
        catch (IOException) { }
        Click(setup.ReviewProtection);
        Click(setup.ChooseEncrypted);
        if (travel.ReadyForConnection || setup.KeyForm.Visibility != Visibility.Visible)
            throw new IOException("Encrypted setup bypassed key creation.");
        Click(setup.ChooseReadable);
        setup.UpdateLayout();
        if (!setup.Connection.IsSelected || !setup.RemoteBox.IsVisible || travel.RequireRecipient() != null)
            throw new IOException("Readable setup failed.");
        setup.RemoteBox.Text = "https://github.com/example/travel.git";
        setup.FolderBox.Text = @"C:\GitDrive\Travel";
        setup.UpdateLayout();
        SaveVisual(setup, Path.Combine(output, "connection.png"));
        travel.ManageProfiles();
        Click(travel.options.Profiles.Rename);
        travel.options.Profiles.NameBox.Text = "Trips";
        Click(travel.options.Profiles.Apply);
        if (store.Get(travel.ProfileId).Name != "Trips" || travel.options.Tabs.Tag as string != "Trips")
            throw new IOException("Inline rename failed.");
        sampleHost.Manage(sample);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        Click(popup.Profiles.Duplicate);
        Click(popup.Profiles.Apply);
        await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        var copy = sampleHost.Window(store.List.Profiles[^1].Id);
        if (!copy.options.EncryptionTab.IsSelected || !copy.options.IsVisible || copy.Connected || copy.IsVisible || copy.options.RemoteBox.Text != store.Get(sample.ProfileId).Connection!.RemoteUrl ||
            copy.options.FolderBox.Text == sample.saved!.Folder) throw new IOException("Duplicate profile did not open an isolated draft.");
        copy.options.Hide();
        await sampleHost.RemoveAsync(copy.ProfileId);
        await sampleHost.RemoveAsync(travel.ProfileId);
        sampleHost.Rename(second, "Team");
        await sampleHost.RemoveAsync(second);
        await sampleHost.Window(store.List.Profiles[0].Id).ExitAsync();
    }

    private StartupShortcut Startup => new(Environment.GetFolderPath(Environment.SpecialFolder.Startup), dataDirectory, Environment.ProcessPath!);

    private void Startup_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (host is null) options.StartupBox.IsChecked = Startup.Apply(options.StartupBox.IsChecked == true);
            else host.SetStartup(ProfileId, options.StartupBox.IsChecked == true);
            options.Feedback.Text = options.StartupBox.IsChecked == true
                ? "This profile will start at Windows sign-in." : "Windows startup disabled for this profile.";
        }
        catch (Exception ex)
        {
            options.StartupBox.IsChecked = options.StartupBox.IsChecked != true;
            ShowStatus(new("Could not change Windows startup. " + ex.Message, true));
        }
    }

    private static void SaveVisual(FrameworkElement visual, string path)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth), (int)Math.Ceiling(visual.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    private sealed class SmokeProvisioner : IRepositoryProvisioner
    {
        public RepositoryCreationRequest? Request { get; private set; }
        public Task<HostedAccount> SignInAsync(string provider, IProgress<BrowserSignInPrompt>? progress, CancellationToken cancellationToken) => Task.FromResult(new HostedAccount(provider, "smoke-user", 1));
        public Task<CreatedRepository> CreateAsync(HostedAccount account, RepositoryCreationRequest request, CancellationToken cancellationToken)
        {
            Request = request;
            return Task.FromResult(new CreatedRepository($"https://{ProviderCli.Host(account.Provider)}/smoke-user/{request.Name}.git", account, request.IsPrivate));
        }
    }

    private async void Start_Click(object sender, RoutedEventArgs e)
    {
        await StartAsync();
        if (Running && options.IsVisible) { options.Hide(); ShowWindow(); }
    }
    private async Task StartAsync(bool atLaunch = false, bool driveReturned = false)
    {
        if (worker is not null || changing || exiting) return;
        if (KeyLocked) { ShowStatus(new("Locked. Unlock this profile under Options → Encryption.")); return; }
        changing = true;
        options.StartButton.IsEnabled = false;
        try
        {
            UpdateControls();
            var profile = ReadProfile();
            await PrepareKeysAsync();
            profile = profile with { DeviceKeys = DeviceList };
            if (saved == null)
            {
                await GitRepository.InspectAsync(dataDirectory,profile,true,lifetime.Token,identity);
                RequireRecipient();
            }
            if (host?.Store.Get(ProfileId).Disabled == true)
                throw new IOException("Enable this profile in Options → Portability before resuming.");
            var interval = profile.PollSeconds;
            if (host is not null && saved is not null && File.Exists(Path.Combine(dataDirectory, "binding.json")) && !Directory.Exists(profile.Folder))
                throw new DirectoryNotFoundException("Waiting for the missing profile folder before syncing.");
            host?.Store.EnsureAvailable(profile, !File.Exists(Path.Combine(dataDirectory, "binding.json")));
            session = new SyncSession(profile, dataDirectory, identity: identity) { ConservePower = () => Conserve(profile, dataDirectory) };
            if (host != null) session.Engine.CheckAvailability = () => host.Store.EnsureAvailable(profile);
            sources = profile.Sources ?? [];
            await SaveConnectionAsync(profile, start: true);
            saved = profile;
            if (KeyLocked) throw new IOException("Session locked. Unlock again to resume.");
            options.FolderBox.Text = profile.Folder;
            worker = new SyncWorker(session.Engine, profile.Folder, TimeSpan.FromSeconds(interval), session.Storage, profile.Sources)
            {
                VerifyInterval = profile.Performance is { VerifyMinutes: > 0 } prefs ? TimeSpan.FromMinutes(prefs.VerifyMinutes) : null,
                Queue = host?.Queue, AtLaunch = atLaunch, DriveReturned = driveReturned,
                ScheduleFile = Path.Combine(dataDirectory, "schedule.json"),
                Restriction = () => RunRestriction(profile.Policy?.Rules)
            };
            driveWaiting = false;
            if (host?.Store.Get(ProfileId).PausedUntil is { } until && until > DateTimeOffset.UtcNow)
                worker.PauseUntil(until);
            if (host?.Held == true) worker.PauseGroupUntil(host.Preferences.PausedUntil);
            var active = worker;
            worker.StatusChanged += status => Dispatcher.BeginInvoke(() =>
            {
                if (active != worker) return;
                Track(status);
                if (status.Result != null) ShowPerformance(status.Result);
                var previousReview = review;
                review = status.Review;
                if (options.IsVisible && options.Safety.IsSelected && previousReview != review) LoadSafety();
                options.Safety.Header = review is null ? "Sync safety" : "Review changes";
                SyncButton.Content = review is null ? "Sync now" : "Review changes";
                ShowStatus(status, running: true);
                if (review is null) return;
                StatusText.Text = "Paused for review";
                SummaryText.Text = $"{review.Changes.Length} pending changes. Review before syncing.";
                host?.NotifyReview(this);
                if (tray is not null)
                {
                    tray.ShowBalloonTip(5000, "GitDrive paused", "Open GitDrive to review unusual changes.", Forms.ToolTipIcon.Warning);
                }
            });
            SetIndicator(SyncIndicator.Syncing);
            if (!profile.TrustedBare && !System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()) worker.SetConnectivity(false);
            worker.Start();
            options.IntervalBox.IsEnabled = false;
            LockIdentity();
            PauseButton.IsEnabled = true;
            SyncButton.IsEnabled = true;
            options.StartButton.Content = "Syncing enabled";
        }
        catch (Exception exception)
        {
            if (worker != null)
            {
                await worker.DisposeAsync();
                worker = null;
            }
            if (exception is DirectoryNotFoundException && saved != null) driveWaiting = true;
            review = null;
            options.Safety.Header = "Sync safety";
            SyncButton.Content = "Sync now";
            session?.Dispose();
            session = null;
            options.StartButton.IsEnabled = true;
            ShowStatus(new(exception.Message, true));
        }
        finally { changing = false; UpdateControls(); }
    }

    private void LockIdentity()
    {
        options.RemoteBox.IsEnabled = options.BranchBox.IsEnabled = options.FolderBox.IsEnabled = options.BrowseButton.IsEnabled = false;
        FolderLabel.Text = options.FolderBox.Text;
        FolderLink.ToolTip = FolderLabel.Text;
        BranchLabel.Text = options.BranchBox.Text;
        BranchLabel.ToolTip = BranchLabel.Text;
        repositoryUri = RepositoryPage(options.RemoteBox.Text.Trim());
        RepositoryLink.IsEnabled = repositoryUri is not null;
        RepositoryLabel.Text = repositoryUri?.GetLeftPart(UriPartial.Path) ?? "No web link available";
        RepositoryLink.ToolTip = RepositoryLabel.Text;
        options.ConnectionHint.Text = host is null
            ? "Folder and repository are linked to this profile. Large-file archives stay hidden from your folder."
            : "The repository, branch and folder are fixed for this profile. Add a profile to connect a different folder.";
    }

    private async void Pause_Click(object sender, RoutedEventArgs e) => await PauseAsync();
    private async Task PauseAsync()
    {
        if (changing) return;
        changing = true;
        PauseButton.IsEnabled = false;
        UpdateControls();
        try
        {
            await StopAsync();
            Record(SyncEventKind.Paused);
            ShowStatus(new("Synchronization paused"));
            options.StartButton.Content = "Resume syncing";
            options.StartButton.IsEnabled = true;
        }
        catch (Exception exception) { ShowStatus(new(exception.Message, true)); }
        finally { changing = false; UpdateControls(); }
    }

    private void ConnectionDetails_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e)
    {
        if (sender == options.RemoteBox && credentialProvider == "codeberg" && !Codeberg.Supports(options.RemoteBox.Text.Trim()))
            credentialProvider = null;
        UpdateControls();
    }
    private void UpdateControls()
    {
        UpdateEncryption();
        if (options.SignInButton is not null && options.GitUsernameBox is not null)
        {
            var codeberg = Codeberg.Supports(options.RemoteBox.Text.Trim());
            options.GitUsernameBox.IsReadOnly = credentialProvider == "codeberg";
            options.SignInButton.Content = codeberg ? "Sign in to Codeberg…" : credentialProvider == "gitlab" ? "Sign in to GitLab…" : "Sign in to GitHub…";
            options.SignInButton.IsEnabled = !changing && !exiting && (codeberg || (credentialProvider is not null || GitHubAuthentication.IsSupportedRemote(options.RemoteBox.Text.Trim())) && !string.IsNullOrWhiteSpace(options.GitUsernameBox.Text));
        }
        options.PerformanceForm.IsEnabled = !Running && !Busy;
        options.SetAvailable(Connected, Running, switching || Busy && inspection is null);
        UpdateDashboard(Connected, Running);
        if (options.CreateRepositoryButton is not null) options.CreateRepositoryButton.IsEnabled = !changing && !exiting;
        if (options.ReinitializeButton is not null && options.RemoveHistoryButton is not null)
            options.ReinitializeButton.IsEnabled = options.RemoveHistoryButton.IsEnabled = saved is not null && !changing && !exiting;
    }

    private string ResolveFolder(string value)
    {
        if (host is null || Path.IsPathFullyQualified(value)) return value;
        if (value.StartsWith('%')) return host.Store.ResolvePath(value);
        var path = Path.GetFullPath(value, host.Store.Root);
        var relative = Path.GetRelativePath(host.Store.Root, path);
        if (Path.IsPathRooted(value) || !relative.StartsWith("Files" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Enter an absolute folder path or a relative path such as Files/Personal.");
        return path;
    }

    private SyncProfile ReadProfile()
    {
        if (!int.TryParse(options.IntervalBox.Text, out var interval)) throw new ArgumentException("Enter a polling interval in seconds.");
        var profile = new SyncProfile(options.RemoteBox.Text.Trim(), options.BranchBox.Text.Trim(), ResolveFolder(options.FolderBox.Text.Trim()), interval, options.GitUsernameBox.Text.Trim(), credentialProvider, safety, policy, sources,
            Performance: ReadPerformance(), EncryptionKey: RequireRecipient(), DeviceKeys: DeviceList, TrustedBare: saved?.TrustedBare == true && saved.RemoteUrl == options.RemoteBox.Text.Trim());
        if (host != null)
        {
            var raw = options.FolderBox.Text.Trim();
            profile = host.Store.Identify(host.Store.Locate(profile with
            {
                Location = raw.StartsWith('%') ? raw : saved?.Location,
                Volume = saved?.Volume
            }));
        }
        profile.Validate(dataDirectory);
        CheckRoots(profile);
        return profile;
    }

    private async void CreateRepository_Click(object sender, RoutedEventArgs e)
    {
        if (changing || exiting) return;
        if (host is not null && saved is not null)
        {
            options.Hide();
            host.NewRepository(this);
            return;
        }
        if (!ReadyForConnection) { EditConnection(); return; }
        onboarding = CreateRepositoryAsync();
        await onboarding;
        onboarding = null;
    }

    private async Task CreateRepositoryAsync()
    {
        var folder = options.FolderBox.Text;
        CreatedRepository? created = null;
        var connectHere = false;
        BeginMaintenance();
        try
        {
            await PrepareKeysAsync();
            var recipient = RequireRecipient();
            void ValidateFolder(string candidate)
            {
                candidate = ResolveFolder(candidate);
                var pending = new SyncProfile("https://github.com/account/repository.git", "gitdrive", candidate,
                    Policy: policy, Sources: sources);
                CheckRoots(pending);
                pending.Validate(dataDirectory);
            }
            setupDialog = new RepositorySetupWindow(new HostedRepositoryProvisioner(new ProviderCli(dataDirectory)), folder, false, ValidateFolder, lifetime.Token) { Owner = DialogOwner };
            if (setupDialog.ShowDialog() != true || setupDialog.Created is null) return;
            created = setupDialog.Created;
            var profile = new SyncProfile(created.RemoteUrl, "gitdrive", ResolveFolder(setupDialog.Folder), GitUsername: created.Account.Username, CredentialProvider: created.Account.Provider, Safety: safety, Policy: policy, Sources: sources, EncryptionKey: recipient, DeviceKeys: DeviceList);
            profile.Validate(dataDirectory);
            await SaveConnectionAsync(profile);
            if (exiting) return;
            saved = profile;
            credentialProvider = profile.CredentialProvider;
            options.RemoteBox.Text = profile.RemoteUrl;
            options.BranchBox.Text = profile.Branch;
            options.FolderBox.Text = profile.Folder;
            options.GitUsernameBox.Text = profile.GitUsername;
            options.IntervalBox.Text = profile.PollSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            LockIdentity();
            connectHere = true;
            ShowStatus(new($"Created {created.RemoteUrl}. Connecting GitDrive…"));
        }
        catch (Exception exception)
        {
            var message = created is null ? exception.Message : $"Created {created.RemoteUrl}, but connection setup needs attention. Profile: {dataDirectory}. {exception.Message}";
            ShowStatus(new(message, true));
        }
        finally { setupDialog = null; EndMaintenance(); }
        if (connectHere && !exiting) await StartAsync();
    }

    private async void Reinitialize_Click(object sender, RoutedEventArgs e)
    {
        if (changing || saved is null) return;
        if (System.Windows.MessageBox.Show(DialogOwner,
            $"Rebuild local GitDrive state and reconnect?\n\nRepository: {saved.RemoteUrl}\nBranch: {saved.Branch}\n\nYour local folder and remote history are kept. The private cache and old baseline are archived locally, then normal synchronization restarts.",
            "Re-initialize GitDrive", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        maintenance = ReinitializeAsync();
        await maintenance;
        maintenance = null;
    }

    private void BeginMaintenance()
    {
        changing = true;
        options.StartButton.IsEnabled = PauseButton.IsEnabled = SyncButton.IsEnabled = false;
        UpdateControls();
    }

    private void EndMaintenance()
    {
        changing = false;
        if (exiting) return;
        options.StartButton.IsEnabled = worker is null;
        PauseButton.IsEnabled = SyncButton.IsEnabled = worker is not null;
        options.StartButton.Content = worker is null ? "Resume syncing" : "Syncing enabled";
        UpdateControls();
    }

    private async Task ReinitializeAsync()
    {
        BeginMaintenance();
        var success = false;
        try
        {
            var profile = ReadProfile();
            await PrepareKeysAsync();
            profile = profile with { DeviceKeys = DeviceList };
            await StopAsync();
            ShowStatus(new("Rebuilding local sync state…"));
            var result = await Task.Run(() => ProfileMaintenance.ReinitializeAsync(profile, dataDirectory, lifetime.Token), lifetime.Token);
            await SaveConnectionAsync(profile);
            saved = profile;
            ShowStatus(new($"Local state re-initialized. Previous cache/baseline: {result.BackupDirectory}"));
            success = true;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception exception) { ShowStatus(new(exception.Message, true)); }
        finally { EndMaintenance(); }
        if (success && !exiting) await StartAsync();
    }

    private async Task InspectStorageAsync(SyncProfile profile)
    {
        var resume = worker is not null;
        BeginMaintenance();
        try
        {
            if (worker is not null) await worker.FinishCurrentPassAsync(lifetime.Token);
            await StopAsync();
            if (exiting) return;
            using var operation = new SyncSession(profile, dataDirectory, reviewSpools: true, identity: identity);
            var storageDialog = new StoragePage(operation.Storage, profile.Folder, lifetime.Token)
                { Catalog = host?.Store };
            await InspectPageAsync(options.Storage, storageDialog);
            resume &= storageDialog.Resume;
            if (!storageDialog.Resume) ShowStatus(new("Verification incomplete. Sync paused. Check storage before resuming.", true));
        }
        catch (Exception ex) { resume = false; ShowStatus(new(ex.Message, true)); }
        finally
        {
            EndMaintenance();
            if (resume && !exiting) await StartAsync();
        }
    }

    private async Task RecoverAsync(SyncProfile profile)
    {
        var resume = worker is not null;
        BeginMaintenance();
        try
        {
            using var browser = new HistoryBrowser(profile, dataDirectory, identity: identity);
            SyncSession? operation = null;
            async Task<Recovery> Exclusive(CancellationToken token)
            {
                options.Feedback.Text = "Finishing sync for restore review…";
                if (worker != null) await worker.FinishCurrentPassAsync(lifetime.Token);
                await StopAsync();
                token.ThrowIfCancellationRequested();
                host?.Store.EnsureAvailable(profile);
                operation ??= new SyncSession(profile, dataDirectory, identity: identity);
                if (host != null) operation.Recovery.CheckAvailability = () => host.Store.EnsureAvailable(profile);
                options.Feedback.Text = "Sync paused for restore review until you leave History.";
                return operation.Recovery;
            }
            var recoveryDialog = new RecoveryPage(browser.Reader, profile, dataDirectory, lifetime.Token)
                { AcquireWriter = Exclusive, Offline = () => browser.Offline };
            try { await InspectPageAsync(options.History, recoveryDialog); }
            finally { await recoveryDialog.StopIndexAsync(); operation?.Dispose(); }
            resume &= recoveryDialog.Resume && !Running;
            if (recoveryDialog.Result is string result) ShowStatus(new(result));
            else if (!recoveryDialog.Resume) ShowStatus(new("Restore interrupted. Check the branch and local files before resuming.", true));
        }
        catch (Exception ex) { resume = false; ShowStatus(new(ex.Message, true)); }
        finally
        {
            EndMaintenance();
            if (resume && !exiting) await StartAsync();
        }
    }

    private async void RemoveHistory_Click(object sender, RoutedEventArgs e)
    {
        if (changing || saved is null) return;
        maintenance = RemoveHistoryAsync();
        await maintenance;
        maintenance = null;
    }

    private async Task RemoveHistoryAsync()
    {
        var resume = worker is not null;
        var allowResume = false;
        BeginMaintenance();
        try
        {
            var profile = ReadProfile();
            await PrepareKeysAsync();
            profile = profile with { DeviceKeys = DeviceList };
            await StopAsync();
            await SaveConnectionAsync(profile);
            saved = profile;
            using var operation = new SyncSession(profile, dataDirectory, identity: identity);
            if (host != null) operation.Engine.CheckAvailability = () => host.Store.EnsureAvailable(profile);
            ShowStatus(new("Preparing current files for history review…"));
            var preview = await Task.Run(() => operation.Engine.PrepareHistoryResetAsync(lifetime.Token), lifetime.Token);
            if (exiting) return;
            historyDialog = new HistoryResetWindow(preview) { Owner = DialogOwner };
            var confirmed = historyDialog.ShowDialog() == true;
            var branch = historyDialog.ConfirmedBranch;
            historyDialog = null;
            if (!confirmed)
            {
                ShowStatus(new("History reset cancelled. Remote history was kept."));
                allowResume = true;
                return;
            }
            ShowStatus(new("Replacing storage-branch history with the reviewed snapshot…"));
            var result = await Task.Run(() => operation.Engine.ApplyHistoryResetAsync(preview.Id, branch, lifetime.Token), lifetime.Token);
            ShowStatus(new("Branch history reset to one current snapshot", Result: result));
            allowResume = true;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception exception) { ShowStatus(new(exception.Message, true)); }
        finally
        {
            historyDialog = null;
            EndMaintenance();
            if (allowResume && resume && !exiting) await StartAsync();
        }
    }

    private async void SignIn_Click(object sender, RoutedEventArgs e)
    {
        if (changing) return;
        authentication = AuthenticateAsync();
        await authentication;
        authentication = null;
    }

    private async Task AuthenticateAsync()
    {
        var username = options.GitUsernameBox.Text.Trim();
        var provider = Codeberg.Supports(options.RemoteBox.Text.Trim()) ? "codeberg" : credentialProvider;
        try
        {
            if (provider is null)
            {
                GitHubAuthentication.ValidateUsername(username);
                if (!GitHubAuthentication.IsSupportedRemote(options.RemoteBox.Text.Trim())) throw new ArgumentException("Browser sign-in supports HTTPS repositories on github.com. Use your Git credential tools for other hosts.");
            }
        }
        catch (ArgumentException exception) { ShowStatus(new(exception.Message, true)); return; }
        var resume = worker is not null;
        var success = false;
        changing = true;
        UpdateControls();
        options.StartButton.IsEnabled = PauseButton.IsEnabled = options.SignInButton.IsEnabled = options.GitUsernameBox.IsEnabled = options.RemoteBox.IsEnabled = false;
        try
        {
            await StopAsync();
            var providerName = provider == "codeberg" ? "Codeberg" : provider == "gitlab" ? "GitLab" : "GitHub";
            ShowStatus(new($"Complete {providerName} sign-in in your browser…"));
            if (provider is null) await new GitHubAuthentication().SignInAsync(username, lifetime.Token);
            else
            {
                var progress = new Progress<BrowserSignInPrompt>(prompt =>
                {
                    // This path is for reconnecting; expose only the short-lived code, never CLI diagnostics.
                    options.Feedback.Text = SummaryText.Text = $"Enter code {prompt.Code} at {prompt.VerificationUrl}";
                    try { Process.Start(new ProcessStartInfo(prompt.VerificationUrl) { UseShellExecute = true }); }
                    catch (Exception) { /* The verification URL and code remain visible for manual opening. */ }
                });
                var account = await new HostedRepositoryProvisioner(new ProviderCli(dataDirectory)).SignInAsync(provider, progress, lifetime.Token);
                credentialProvider = provider;
                username = account.Username;
                options.GitUsernameBox.Text = username;
                SummaryText.Text = "Browser sign-in completed.";
            }
            if (saved is not null)
            {
                saved = saved with { GitUsername = username, CredentialProvider = provider };
                await SaveConnectionAsync(saved);
            }
            success = true;
            ShowStatus(new($"{providerName} sign-in completed for {username}. Repository access will be checked when syncing."));
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception exception) { ShowStatus(new(exception.Message, true)); }
        finally
        {
            changing = false;
            if (!exiting)
            {
                options.GitUsernameBox.IsEnabled = true;
                PauseButton.IsEnabled = SyncButton.IsEnabled = worker is not null;
                options.StartButton.IsEnabled = worker is null;
                options.StartButton.Content = worker is not null ? "Syncing enabled" : saved is null ? "Connect and start" : "Resume syncing";
                if (saved is null) options.RemoteBox.IsEnabled = true;
                UpdateControls();
            }
        }
        if (success && resume && !exiting) await StartAsync();
    }

    private async Task StopAsync()
    {
        if (worker is not null)
        {
            await worker.DisposeAsync();
            worker = null;
        }
        retryAt = null;
        UpdateTransfer();
        review = null;
        options.Safety.Header = "Sync safety";
        SyncButton.Content = "Sync now";
        session?.Dispose();
        session = null;
        SyncButton.IsEnabled = false;
        options.IntervalBox.IsEnabled = true;
        if (!exiting && saved is not null)
        {
            SetIndicator(SyncIndicator.Paused);
            StatusText.Text = "Synchronization paused";
        }
    }

    private void SetIndicator(SyncIndicator state)
    {
        if (KeyLocked) state = SyncIndicator.Locked;
        Indicator = state;
        options.Profiles.UpdateActions();
        host?.RefreshIcons();
        var (label, color) = DesktopIcons.Describe(state);
        var pair = icons.Get(state);
        if (ReferenceEquals(StatusLogo.Source, pair.Window)) return;
        Icon = pair.Window;
        StatusLogo.Source = pair.Window;
        StatusLogo.ToolTip = label;
        System.Windows.Automation.AutomationProperties.SetName(StatusLogo, label);
        StatusDot.Fill = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
        if (tray is null) return;
        tray.Icon = pair.Tray;
        tray.Text = "GitDrive · " + label;
    }

    private void CheckIndicators(string directory)
    {
        var cases = new (SyncStatus Status, bool Running, bool Connected, SyncIndicator Expected)[]
        {
            (new(""), false, false, SyncIndicator.Ready),
            (new(""), true, true, SyncIndicator.Syncing),
            (new("", Result: new(1, 0, DateTimeOffset.Now)), true, true, SyncIndicator.Current),
            (new(""), false, true, SyncIndicator.Paused),
            (new("", true, Review: new(Guid.NewGuid(), "Review", ["file"])), true, true, SyncIndicator.Review),
            (new("", true), true, true, SyncIndicator.Error)
        };
        var images = new System.Collections.Generic.HashSet<string>();
        foreach (var test in cases)
        {
            var state = DesktopIcons.ForStatus(test.Status, test.Running, test.Connected);
            if (state != test.Expected) throw new InvalidOperationException("Incorrect sync indicator.");
            SetIndicator(state);
            using var bitmap = icons.Get(state).Tray.ToBitmap();
            using var bytes = new MemoryStream();
            bitmap.Save(bytes, System.Drawing.Imaging.ImageFormat.Png);
            if (!images.Add(Convert.ToBase64String(bytes.ToArray()))) throw new InvalidOperationException("Duplicate sync indicator.");
            File.WriteAllBytes(Path.Combine(directory, $"tray-{state}.png"), bytes.ToArray());
        }
        SetIndicator(SyncIndicator.Current);
    }

    private void ShowStatus(SyncStatus status, bool? running = null)
    {
        StatusText.Text = status.Offline ? "Offline" : status.IsError ? "Sync needs attention" : status.Message;
        // An unrelated action such as creating another profile does not change this worker's badge.
        if (running.HasValue || worker is null)
            SetIndicator(DesktopIcons.ForStatus(status, running == true, saved is not null));
        if (status.Category == "Waiting")
            SummaryText.Text = $"{DirectionLabel}. See Schedule & limits for run conditions.";
        else if (status.Offline && !status.RetryAt.HasValue) SummaryText.Text = "Sync will resume when the network returns.";
        else if (status.IsError) SummaryText.Text = worker is null ? "Your local files are retained. Update the connection and resume syncing." : policy.Timing == SyncTiming.Manual ? "Use Sync now to try again." : "Your local files are retained. GitDrive will retry automatically.";
        else if (worker is null && saved is not null && status.Result is null)
            SummaryText.Text = $"{DirectionLabel}. Resume to enable this profile.";
        else if (status.Result is { } result)
        {
            SummaryText.Text = $"{result.Files} file(s) synced · {result.Conflicts} conflict(s) preserved";
            LastSyncText.Text = $"Last synchronized {result.CompletedAt:HH:mm:ss} · {DirectionLabel}";
        }
        options.Feedback.Text = status.Message;
        ActivityList.Items.Insert(0, $"{DateTime.Now:HH:mm:ss}   {status.Message}");
        while (ActivityList.Items.Count > 50) ActivityList.Items.RemoveAt(50);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose your GitDrive folder", Multiselect = false };
        if (dialog.ShowDialog(DialogOwner) == true) options.FolderBox.Text = dialog.FolderName;
    }
    private void Sync_Click(object sender, RoutedEventArgs e)
    {
        if (review is not null) ShowOptions(options.Safety);
        else worker?.RequestSync();
    }

    private async Task SaveSafetyAsync(SafetyPage dialog, SafetyReview? pending)
    {
        if (Busy || pending != review) return;
        options.Hide();
        if (pending is not null) { worker?.Review(dialog.Approval); return; }
        var resume = worker is not null;
        BeginMaintenance();
        try
        {
            await StopAsync();
            var updatedSafety = dialog.Options!;
            if (saved is not null)
            {
                var updated = saved with { Safety = updatedSafety };
                await SaveConnectionAsync(updated);
                saved = updated;
            }
            safety = updatedSafety;
            ShowStatus(new(saved is null ? "Safety settings ready for connection" : "Safety settings saved"));
        }
        catch (Exception ex) { ShowStatus(new(ex.Message, true)); return; }
        finally { EndMaintenance(); }
        if (resume && !exiting) await StartAsync();
    }
    private void OpenFolder_Click(object sender, RoutedEventArgs e) => OpenFolder();
    internal void OpenFolder()
    {
        string path;
        try { path = saved?.Folder ?? ResolveFolder(options.FolderBox.Text.Trim()); }
        catch (Exception ex) { ShowStatus(new(ex.Message, true)); return; }
        if (Directory.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = true });
    }
    internal void ShowWindow() { Show(); WindowState = WindowState.Normal; Activate(); }
    private void NetworkChanged(object? sender, System.Net.NetworkInformation.NetworkAvailabilityEventArgs e) =>
        Dispatcher.BeginInvoke(() => { if (!exiting) worker?.SetConnectivity(saved?.TrustedBare == true || e.IsAvailable); });

    private void PowerChanged(object sender, Microsoft.Win32.PowerModeChangedEventArgs e) =>
        Dispatcher.BeginInvoke(() =>
        {
            if (exiting) return;
            if (e.Mode == Microsoft.Win32.PowerModes.Suspend) worker?.SetSuspended(true);
            if (e.Mode == Microsoft.Win32.PowerModes.Resume)
            {
                worker?.SetConnectivity(saved?.TrustedBare == true || System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable());
                worker?.SetSuspended(false);
            }
        });

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (exiting) return;
        e.Cancel = true;
        options.Hide();
        Hide();
    }
    internal async Task ExitAsync()
    {
        if (exiting) return;
        exiting = true;
        driveTimer.Stop();
        progressTimer.Stop();
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged -= NetworkChanged;
        Microsoft.Win32.SystemEvents.PowerModeChanged -= PowerChanged;
        IsEnabled = false;
        await lifetime.CancelAsync();
        options.Hide();
        inspection?.Finish();
        historyDialog?.Close();
        setupDialog?.RequestClose();
        if (setupDialog is not null) await setupDialog.Completion;
        if (onboarding is not null) await onboarding;
        if (authentication is not null) await authentication;
        if (maintenance is not null) await maintenance;
        await StopAsync();
        Microsoft.Win32.SystemEvents.SessionSwitch -= SessionChanged;
        ForgetKey();
        tray?.Dispose();
        if (host is null) popupWindow.Release();
        icons.Dispose();
        lifetime.Dispose();
        Close();
    }
}
