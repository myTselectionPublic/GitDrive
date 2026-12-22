using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GitDrive.Application;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class RecoveryWindow : Window
{
    private readonly Recovery service;
    private readonly string directory;
    private readonly SyncProfile profile;
    private readonly CancellationTokenSource stop;
    private IReadOnlyList<Revision> revisions = [];
    private RestorePreview? preview;
    private bool busy;
    private bool closing;
    public bool Resume { get; private set; } = true;
    public string? Result { get; private set; }
    private sealed record Row(Revision Source, string? Path = null, long? Length = null, DateTimeOffset? Deleted = null)
    {
        public string Timestamp => Source.Time.LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss");
        public string ShortId => Source.Id[..10];
        public string Subject => string.IsNullOrWhiteSpace(Source.Subject) ? "(No commit message)" : Source.Subject;
        public override string ToString() =>
            $"{(Deleted ?? Source.Time).LocalDateTime:yyyy-MM-dd HH:mm:ss}     {Source.Id[..10]}     {Path}  {(Length is null ? "" : $"{Length:N0} bytes")}";
    }

    public RecoveryWindow(Recovery service, SyncProfile profile, string directory, CancellationToken lifetime, bool smoke = false)
    {
        this.service = service;
        this.directory = directory;
        this.profile = profile;
        stop = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        InitializeComponent();
        Context.Text = $"{profile.RemoteUrl}   ·   {profile.Branch}   ·   Local time   ·   Sync paused while browsing";
        Day.SelectedDate = DateTime.Today;
        Clock.Text = DateTime.Now.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
        Closed += (_, _) => stop.Dispose();
        if (smoke)
        {
            var day = new DateTimeOffset(new DateTime(2026, 6, 15, 10, 0, 0));
            revisions = [
                new("f318e7009b", day, "Update trail map and field notes"),
                new("a37c5281b6", day.AddHours(-2), "GitDrive: synchronize 128 file(s)"),
                new("07d331f9c2", day.AddDays(-1), "Restore the original campsite photos"),
                new("779da50edf", day.AddDays(-4), "GitDrive: synchronize 115 file(s)")
            ];
            Day.SelectedDate = revisions[0].Time.LocalDateTime.Date;
            Clock.Text = "23:59:59";
            Find_Click(this, new RoutedEventArgs());
            if (Rows.Items.Count != 1 || !Restore.IsEnabled || Preview.IsEnabled)
                throw new InvalidOperationException("Snapshot lookup did not select a reviewable revision.");
            if (Rows.SelectedItem is not Row current || current.Subject != revisions[0].Subject ||
                SnapshotHeader.Visibility != Visibility.Visible) throw new InvalidOperationException("Missing snapshot log.");
            ShowRows("File versions", [new Row(revisions[0], "Notes/field-guide.md", 4872)]);
            if (Rows.ItemTemplate is not null || SnapshotHeader.Visibility != Visibility.Collapsed)
                throw new InvalidOperationException("Snapshot columns leaked into file browsing.");
            Snapshots();
        }
        else Loaded += async (_, _) => await RunAsync(async token =>
        {
            revisions = await Task.Run(() => service.OpenAsync(token), token);
            Snapshots();
        });
    }

    private async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (busy) return;
        busy = true;
        Browser.IsEnabled = Detail.IsEnabled = false;
        CloseButton.Content = "Cancel and close";
        Status.Text = "Reading and verifying repository data…";
        try { await action(stop.Token); }
        catch (OperationCanceledException) { Status.Text = "Cancelled."; }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally
        {
            busy = false;
            Browser.IsEnabled = Detail.IsEnabled = true;
            CloseButton.Content = "Close";
            if (closing || Result is not null) Close();
        }
    }

    private void ShowRows(string title, IEnumerable<Row> items)
    {
        Heading.Text = title;
        var rows = items.ToArray();
        var snapshots = rows.FirstOrDefault() is { Path: null };
        SnapshotHeader.Visibility = snapshots ? Visibility.Visible : Visibility.Collapsed;
        Rows.ItemsSource = null;
        Rows.ItemTemplate = snapshots ? (System.Windows.DataTemplate)FindResource("SnapshotRow") : null;
        System.Windows.Controls.ScrollViewer.SetHorizontalScrollBarVisibility(Rows, snapshots
            ? System.Windows.Controls.ScrollBarVisibility.Disabled : System.Windows.Controls.ScrollBarVisibility.Auto);
        Rows.ItemsSource = rows;
        Rows.SelectedIndex = Rows.Items.Count == 0 ? -1 : 0;
        UpdateActions();
        Status.Text = Rows.Items.Count == 0 ? "No matching entries in available branch history." :
            Rows.SelectedItem is Row { Path: null }
                ? "Browse a snapshot, enter a relative path for file versions, or review a full restore."
                : "Select a file to preview it, save a copy or review a restore.";
    }
    private void Snapshots() => ShowRows("Storage branch snapshots", revisions.Select(r => new Row(r)));
    private void Snapshots_Click(object sender, RoutedEventArgs e) => Snapshots();
    private void Row_Changed(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => UpdateActions();
    private void UpdateActions()
    {
        var row = Rows.SelectedItem as Row;
        Browse.IsEnabled = row is { Path: null };
        Preview.IsEnabled = Export.IsEnabled = row?.Path is not null;
        Restore.IsEnabled = row is not null;
        Restore.Content = row?.Path is null ? "Review snapshot restore…" : "Review file restore…";
        if (row?.Path is not null) FilePath.Text = row.Path;
    }
    private void Find_Click(object sender, RoutedEventArgs e)
    {
        if (Day.SelectedDate is not DateTime day || !TimeSpan.TryParseExact(Clock.Text.Trim(), @"hh\:mm\:ss", null, out var time) || time.TotalHours >= 24)
        { Status.Text = "Choose a date and enter local time as HH:mm:ss."; return; }
        var when = new DateTimeOffset(day.Date + time);
        var selected = revisions.Where(r => r.Time <= when).OrderByDescending(r => r.Time).FirstOrDefault();
        ShowRows("Latest snapshot at or before " + when.LocalDateTime.ToString("g"), selected is null ? [] : [new Row(selected)]);
    }
    private async void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Row row) return;
        await RunAsync(async token =>
        {
            var files = await Task.Run(() => service.FilesAsync(row.Source, token), token);
            ShowRows("Files at " + row.Source.Time.LocalDateTime.ToString("g"), files.Select(p => new Row(row.Source, p)));
        });
    }
    private async void Versions_Click(object sender, RoutedEventArgs e)
    {
        var path = FilePath.Text.Trim().Replace('\\', '/');
        if (path.Length == 0) { Status.Text = "Enter a relative path or choose Browse files first."; return; }
        await RunAsync(async token =>
        {
            var versions = await Task.Run(() => service.VersionsAsync(path, token), token);
            ShowRows("File versions", versions.Select(v => new Row(v.Source, v.Path, v.Length)));
        });
    }
    private async void Deleted_Click(object sender, RoutedEventArgs e) => await RunAsync(async token =>
    {
        var files = await Task.Run(() => service.DeletedAsync(DateTimeOffset.Now.AddDays(-30), token), token);
        ShowRows("Deleted in the last 30 days · deletion time and last available version", files.Select(v => new Row(v.Source, v.Path, v.Length, v.Deleted)));
    });

    private void ShowDetail(string title, string text, bool restore)
    {
        Summary.Text = title;
        Details.Text = text;
        Apply.Visibility = restore ? Visibility.Visible : Visibility.Collapsed;
        Detail.Visibility = Visibility.Visible;
        Browser.Visibility = Visibility.Collapsed;
    }
    private void Back_Click(object sender, RoutedEventArgs e)
    {
        preview = null;
        Detail.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Visible;
        Status.Text = "Select another entry or close to return.";
    }
    private async void Preview_Click(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Row { Path: not null } row) return;
        await RunAsync(async token =>
        {
            var temp = Path.Combine(directory, "preview-" + Guid.NewGuid().ToString("N"));
            try
            {
                await Task.Run(() => service.ExportAsync(row.Source, row.Path, temp, token), token);
                using var input = File.OpenRead(temp);
                var bytes = new byte[(int)Math.Min(input.Length, 65536)];
                await input.ReadExactlyAsync(bytes, token);
                var text = bytes.Contains((byte)0) ? "Binary file. Use Save a copy to inspect the full version." : System.Text.Encoding.UTF8.GetString(bytes);
                ShowDetail($"{row.Path}   ·   {input.Length:N0} bytes   ·   {row.Source.Id[..10]}", text, false);
                Status.Text = "Read-only UTF-8 preview of the first 64 KiB. No file was executed.";
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        });
    }
    private async void Export_Click(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Row { Path: not null } row) return;
        var picker = new Microsoft.Win32.SaveFileDialog { FileName = Path.GetFileName(row.Path), Title = "Save as a new file outside GitDrive" };
        if (picker.ShowDialog(this) != true) return;
        await RunAsync(async token =>
        {
            foreach (var root in new[] { directory, profile.Folder })
                if (Path.GetFullPath(picker.FileName).StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Choose a new file outside the sync and profile folders.");
            await Task.Run(() => service.ExportAsync(row.Source, row.Path, picker.FileName, token), token);
            Status.Text = "Saved " + picker.FileName;
        });
    }
    private async void Restore_Click(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Row row) return;
        await RunAsync(async token =>
        {
            preview = await Task.Run(() => service.PrepareAsync(row.Source, row.Path, token), token);
            var scope = row.Path ?? "All non-excluded files";
            ShowDetail($"{scope}   ·   {row.Source.Time.LocalDateTime:g}   ·   {row.Source.Id[..10]}\n{preview.Changes.Length} changes to the folder or branch. Remote changes create a new commit. Later history stays available.",
                string.Join(Environment.NewLine, preview.Changes), preview.Changes.Length != 0);
            Status.Text = preview.Backup is null ? "No existing local contents need a backup." : "Local copies saved in " + preview.Backup;
        });
    }
    private async void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (preview is null) return;
        var reviewed = preview;
        preview = null;
        Apply.Visibility = Visibility.Collapsed;
        Resume = false;
        await RunAsync(async token =>
        {
            await Task.Run(() => service.ApplyAsync(reviewed.Id, token), token);
            Resume = true;
            Result = "Restored " + (reviewed.Path ?? "snapshot") + " from " + reviewed.Source.Id[..10] +
                (reviewed.Backup is null ? "" : ". Local copies in " + reviewed.Backup);
        });
    }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (!busy) return;
        closing = true;
        e.Cancel = true;
        stop.Cancel();
    }
}
