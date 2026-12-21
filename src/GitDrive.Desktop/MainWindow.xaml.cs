using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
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
    private readonly Forms.NotifyIcon? tray;
    private readonly System.Drawing.Icon trayIcon = DesktopIcons.LoadTrayIcon();
    private SyncProfile? saved;
    private SyncSession? session;
    private SyncWorker? worker;
    private bool exiting;
    private bool changing;
    private readonly CancellationTokenSource lifetime = new();
    private Task? authentication;

    public MainWindow(string dataDirectory, bool noStart, string? smokeOutput)
    {
        InitializeComponent();
        var version = typeof(App).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "development";
        VersionText.Text = $"Preview {version} · GPL-3.0";
        this.dataDirectory = dataDirectory;
        FolderBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "GitDrive");
        if (smokeOutput is null)
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Show GitDrive", null, (_, _) => Dispatcher.Invoke(ShowWindow));
            menu.Items.Add("Open folder", null, (_, _) => Dispatcher.Invoke(OpenFolder));
            menu.Items.Add("Sync now", null, (_, _) => worker?.RequestSync());
            menu.Items.Add("Quit", null, async (_, _) => await ExitAsync());
            tray = new Forms.NotifyIcon { Icon = trayIcon, Text = "GitDrive", Visible = true, ContextMenuStrip = menu };
            tray.DoubleClick += (_, _) => Dispatcher.Invoke(ShowWindow);
        }
        Closing += OnClosing;
        Loaded += async (_, _) =>
        {
            if (smokeOutput is not null)
            {
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                var visual = (FrameworkElement)Content;
                var bitmap = new RenderTargetBitmap((int)Math.Ceiling(visual.ActualWidth), (int)Math.Ceiling(visual.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                Directory.CreateDirectory(Path.GetDirectoryName(smokeOutput)!);
                using (var stream = File.Create(smokeOutput)) encoder.Save(stream);
                using (var trayBitmap = trayIcon.ToBitmap())
                    trayBitmap.Save(Path.Combine(Path.GetDirectoryName(smokeOutput)!, "tray-icon.png"), System.Drawing.Imaging.ImageFormat.Png);
                await ExitAsync();
                return;
            }
            try
            {
                var path = Path.Combine(dataDirectory, "settings.json");
                if (!File.Exists(path)) return;
                saved = await JsonFiles.ReadAsync<SyncProfile>(path);
                RemoteBox.Text = saved.RemoteUrl;
                BranchBox.Text = saved.Branch;
                FolderBox.Text = saved.Folder;
                GitUsernameBox.Text = saved.GitUsername ?? "";
                IntervalBox.Text = saved.PollSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
                LockIdentity();
                if (!noStart) await StartAsync();
            }
            catch (Exception exception) { ShowStatus(new(exception.Message, true)); }
        };
    }

    private async void Start_Click(object sender, RoutedEventArgs e) => await StartAsync();
    private async Task StartAsync()
    {
        if (worker is not null || changing) return;
        changing = true;
        StartButton.IsEnabled = false;
        try
        {
            if (!int.TryParse(IntervalBox.Text, out var interval)) throw new ArgumentException("Enter a polling interval in seconds.");
            var profile = new SyncProfile(RemoteBox.Text.Trim(), BranchBox.Text.Trim(), FolderBox.Text.Trim(), interval, GitUsernameBox.Text.Trim());
            profile.Validate(dataDirectory);
            session = new SyncSession(profile, dataDirectory);
            await JsonFiles.WriteAsync(Path.Combine(dataDirectory, "settings.json"), profile);
            saved = profile;
            worker = new SyncWorker(session.Engine, profile.Folder, TimeSpan.FromSeconds(interval));
            worker.StatusChanged += status => Dispatcher.BeginInvoke(() => ShowStatus(status));
            worker.Start();
            IntervalBox.IsEnabled = false;
            LockIdentity();
            PauseButton.IsEnabled = true;
            SyncButton.IsEnabled = true;
            StartButton.Content = "Syncing enabled";
        }
        catch (Exception exception)
        {
            session?.Dispose();
            session = null;
            StartButton.IsEnabled = true;
            ShowStatus(new(exception.Message, true));
        }
        finally { changing = false; UpdateSignInAvailability(); }
    }

    private void LockIdentity()
    {
        RemoteBox.IsEnabled = BranchBox.IsEnabled = FolderBox.IsEnabled = BrowseButton.IsEnabled = false;
        ConnectionHint.Text = "Folder and repository are linked to this profile. Large-file archives stay hidden from your folder.";
    }

    private async void Pause_Click(object sender, RoutedEventArgs e)
    {
        if (changing) return;
        changing = true;
        PauseButton.IsEnabled = false;
        UpdateSignInAvailability();
        try
        {
            await StopAsync();
            ShowStatus(new("Synchronization paused"));
            StartButton.Content = "Resume syncing";
            StartButton.IsEnabled = true;
        }
        catch (Exception exception) { ShowStatus(new(exception.Message, true)); }
        finally { changing = false; UpdateSignInAvailability(); }
    }

    private void ConnectionDetails_Changed(object sender, System.Windows.Controls.TextChangedEventArgs e) => UpdateSignInAvailability();
    private void UpdateSignInAvailability()
    {
        if (SignInButton is not null && GitUsernameBox is not null)
            SignInButton.IsEnabled = !changing && !exiting && GitHubAuthentication.IsSupportedRemote(RemoteBox.Text.Trim()) && !string.IsNullOrWhiteSpace(GitUsernameBox.Text);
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
        var username = GitUsernameBox.Text.Trim();
        try
        {
            GitHubAuthentication.ValidateUsername(username);
            if (!GitHubAuthentication.IsSupportedRemote(RemoteBox.Text.Trim())) throw new ArgumentException("Browser sign-in supports HTTPS repositories on github.com. Use your Git credential tools for other hosts.");
        }
        catch (ArgumentException exception) { ShowStatus(new(exception.Message, true)); return; }
        var resume = worker is not null;
        var success = false;
        changing = true;
        StartButton.IsEnabled = PauseButton.IsEnabled = SignInButton.IsEnabled = GitUsernameBox.IsEnabled = RemoteBox.IsEnabled = false;
        try
        {
            await StopAsync();
            ShowStatus(new($"Complete GitHub sign-in as {username} in your browser…"));
            await new GitHubAuthentication().SignInAsync(username, lifetime.Token);
            if (saved is not null)
            {
                saved = saved with { GitUsername = username };
                await JsonFiles.WriteAsync(Path.Combine(dataDirectory, "settings.json"), saved, lifetime.Token);
            }
            success = true;
            ShowStatus(new($"GitHub sign-in completed for {username}. Repository access will be checked when syncing."));
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        catch (Exception exception) { ShowStatus(new(exception.Message, true)); }
        finally
        {
            changing = false;
            if (!exiting)
            {
                GitUsernameBox.IsEnabled = true;
                PauseButton.IsEnabled = SyncButton.IsEnabled = worker is not null;
                StartButton.IsEnabled = worker is null;
                StartButton.Content = worker is not null ? "Syncing enabled" : saved is null ? "Connect and start" : "Resume syncing";
                if (saved is null) RemoteBox.IsEnabled = true;
                UpdateSignInAvailability();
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
        session?.Dispose();
        session = null;
        SyncButton.IsEnabled = false;
        IntervalBox.IsEnabled = true;
    }

    private void ShowStatus(SyncStatus status)
    {
        StatusText.Text = status.IsError ? "Sync needs attention" : status.Message;
        StatusDot.Fill = new SolidColorBrush((Color)ColorConverter.ConvertFromString(status.IsError ? "#DE7655" : status.Result is null ? "#438BFA" : "#24A58A"));
        if (status.IsError) SummaryText.Text = worker is null ? "Your local files are retained. Update the connection and resume syncing." : "Your local files are retained. GitDrive will retry automatically.";
        else if (status.Result is { } result)
        {
            SummaryText.Text = $"{result.Files} file(s) synced · {result.Conflicts} conflict(s) preserved";
            LastSyncText.Text = $"Last synchronized {result.CompletedAt:HH:mm:ss} · All files available offline";
        }
        ActivityList.Items.Insert(0, $"{DateTime.Now:HH:mm:ss}   {status.Message}");
        while (ActivityList.Items.Count > 50) ActivityList.Items.RemoveAt(50);
        if (tray is not null) tray.Text = status.IsError ? "GitDrive · Sync needs attention" : "GitDrive · " + (status.Message.Length > 48 ? status.Message[..48] : status.Message);
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog { Title = "Choose your GitDrive folder", Multiselect = false };
        if (dialog.ShowDialog(this) == true) FolderBox.Text = dialog.FolderName;
    }
    private void Sync_Click(object sender, RoutedEventArgs e) => worker?.RequestSync();
    private void OpenFolder_Click(object sender, RoutedEventArgs e) => OpenFolder();
    private void OpenFolder()
    {
        var path = saved?.Folder ?? FolderBox.Text;
        if (Directory.Exists(path)) Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { path }, UseShellExecute = true });
    }
    private void ShowWindow() { Show(); WindowState = WindowState.Normal; Activate(); }
    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (exiting) return;
        e.Cancel = true;
        Hide();
    }
    private async Task ExitAsync()
    {
        if (exiting) return;
        exiting = true;
        IsEnabled = false;
        await lifetime.CancelAsync();
        if (authentication is not null) await authentication;
        await StopAsync();
        tray?.Dispose();
        trayIcon.Dispose();
        lifetime.Dispose();
        Close();
    }
}
