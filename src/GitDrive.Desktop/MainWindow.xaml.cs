using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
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
    private SyncProfile? saved;
    private SyncSession? session;
    private SyncWorker? worker;
    private bool exiting;
    private bool changing;

    public MainWindow(string dataDirectory, bool noStart, string? smokeOutput)
    {
        InitializeComponent();
        this.dataDirectory = dataDirectory;
        FolderBox.Text = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "GitDrive");
        if (smokeOutput is null)
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Show GitDrive", null, (_, _) => Dispatcher.Invoke(ShowWindow));
            menu.Items.Add("Open folder", null, (_, _) => Dispatcher.Invoke(OpenFolder));
            menu.Items.Add("Sync now", null, (_, _) => worker?.RequestSync());
            menu.Items.Add("Quit", null, async (_, _) => await ExitAsync());
            tray = new Forms.NotifyIcon { Icon = System.Drawing.SystemIcons.Application, Text = "GitDrive", Visible = true, ContextMenuStrip = menu };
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
            var profile = new SyncProfile(RemoteBox.Text.Trim(), BranchBox.Text.Trim(), FolderBox.Text.Trim(), interval);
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
        finally { changing = false; }
    }

    private void LockIdentity()
    {
        RemoteBox.IsEnabled = BranchBox.IsEnabled = FolderBox.IsEnabled = BrowseButton.IsEnabled = false;
        ConnectionHint.Text = "Folder and repository are linked to this profile. Large-file archives stay hidden from your folder.";
    }

    private async void Pause_Click(object sender, RoutedEventArgs e)
    {
        PauseButton.IsEnabled = false;
        await StopAsync();
        ShowStatus(new("Synchronization paused"));
        StartButton.Content = "Resume syncing";
        StartButton.IsEnabled = true;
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
        if (status.IsError) SummaryText.Text = "Your local files are retained. GitDrive will retry automatically.";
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
        await StopAsync();
        tray?.Dispose();
        Close();
    }
}
