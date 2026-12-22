using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using GitDrive.Application;
using GitDrive.Core;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class StoragePage : InspectionPage
{
    private readonly StorageInspector inspector;
    private DuplicateGroup[] groups = [];
    public bool Resume { get; private set; } = true;

    public StoragePage(StorageInspector inspector, string root, CancellationToken lifetime, StorageReport? sample = null)
    {
        this.inspector = inspector;
        LinkLifetime(lifetime);
        InitializeComponent();
        Folder.Text = $"{root}   ·   Sync paused while viewing storage";

        if (sample is null) Loaded += async (_, _) => await ScanAsync();
        else
        {
            Display(sample);
            ShowCapacity(new CapacityReport([new("Source files",846000000), new("Private Git",1940000000),
                new("Offline history",870000000), new("Recovery copies",12000000)], [], [],3668000000,42000000000,12000000,52000000,782000000,75));
        }
    }

    private static string Size(long bytes) => bytes switch
    {
        >= 1_000_000_000 => $"{bytes / 1e9:N2} GB",
        >= 1_000_000 => $"{bytes / 1e6:N2} MB",
        >= 1_000 => $"{bytes / 1e3:N1} KB",
        _ => $"{bytes:N0} B"
    };

    private void Display(StorageReport report)
    {
        Local.Text = Size(report.LocalBytes);
        FileCount.Text = $"{report.Files:N0} included files";
        Repo.Text = Size(report.RepositoryBytes);
        Objects.Text = $"Includes {Size(report.GitObjects)} in Git objects";
        Extra.Text = Size(report.ExtraBytes);
        groups = report.Duplicates;
        Groups.Text = groups.Length == 1 ? "1 group of identical files" : $"{groups.Length:N0} groups of identical files";
        Folders.ItemsSource = report.Folders.Select(f => new
        {
            Name = $"{f.Folder}  ·  {f.Files:N0}",
            Size = Size(f.Bytes),
            Percent = 100d * f.Bytes / Math.Max(1, report.LocalBytes)
        }).ToArray();
        Snapshot.Text = $"Stored payload    {Size(report.SnapshotBytes)}\n" +
            (report.ArchiveSavings < 0 ? $"Compression overhead    {Size(-report.ArchiveSavings)}" : $"Compression saved    {Size(report.ArchiveSavings)}");
        Other.Text = $"Staging cache    {Size(report.StagingBytes)}\nPrivate backups    {Size(report.BackupBytes)}";
        DuplicateHint.Text = groups.Length == 0 ? "No duplicate files found." :
            "Same SHA-256 and length. Extra bytes count all but one file per group. Inspect copies before removing any in Explorer. Deletions sync across devices.";
        Matches.ItemsSource = groups.Select((g, index) => $"{index + 1}.    {g.Paths.Length:N0} × {Size(g.Content.Length)}").ToArray();
        Matches.SelectedIndex = groups.Length == 0 ? -1 : 0;
        Status.Text = "Excluded paths are omitted from local files and duplicate groups.";
    }

    private void DisplayCheck(IntegritySettings settings)
    {
        Monthly.IsChecked = settings.Monthly;
        var report = settings.LastCheck;
        LastCheck.Text = report is null ? "No completed verification yet." :
            $"Last completed {report.CheckedAt.LocalDateTime:g}   ·   {report.Files:N0} branch files, {report.Archives:N0} archives, {report.Parts:N0} parts\n" +
            $"{report.LocalChanges:N0} local changes and {report.MetadataChanges:N0} branch metadata differences. Ordinary edits can explain differences." +
            (report.LocalChanges + report.MetadataChanges > 100 ? " Showing the first 100." : "");
        Differences.ItemsSource = report?.Details;
    }

    private async Task RunAsync(string message, Func<CancellationToken, Task> work)
    {
        if (busy || closing) return;
        busy = true;
        Tabs.IsEnabled = Refresh.IsEnabled = false;
        CloseButton.Visibility = Visibility.Visible;
        Status.Text = message;
        try { await work(StopToken); }
        catch (OperationCanceledException) when (StopToken.IsCancellationRequested) { }
        catch (Exception ex) { Status.Text = "Check failed. " + ex.Message; }
        finally
        {
            busy = false;
            Tabs.IsEnabled = Refresh.IsEnabled = true;
            CloseButton.Visibility = Visibility.Collapsed;
            if (closing) Finish();
        }
    }

    private Task ScanAsync() => RunAsync("Measuring files and checking for duplicate content…", async token =>
    {
        DisplayCheck(await inspector.SettingsAsync(token));
        var settings = inspector.Limits;
        Reserve.Text = settings.ReserveMB.ToString();
        Budget.Text = settings.BudgetMB.ToString();
        HistoryEnabled.IsChecked = settings.HistoryEnabled;
        Health.Text = inspector.PendingOperations.Length == 0 ? "No interrupted operations detected." :
            "Inspect pending operations in Diagnostics · " + inspector.PendingOperations;
        Display(await Task.Run(() => inspector.MeasureAsync(token), token));
        ShowCapacity(await Task.Run(() => inspector.CapacityAsync(token), token));
    });
    private async void Refresh_Click(object sender, RoutedEventArgs e) => await ScanAsync();
    private async void Verify_Click(object sender, RoutedEventArgs e)
    {
        Resume = false;
        await RunAsync("Checking integrity…", async token =>
        {
            var progress = new Progress<string>(message => { if (busy) Status.Text = message; });
            await Task.Run(() => inspector.VerifyAsync(token, progress), token);
            DisplayCheck(await inspector.SettingsAsync(token));
            Resume = true;
            Status.Text = "Git objects and current archives verified. Review any listed differences.";
        });
    }
    private async void Monthly_Click(object sender, RoutedEventArgs e)
    {
        var enabled = Monthly.IsChecked == true;
        Monthly.IsChecked = !enabled;
        await RunAsync("Saving preference…", async token =>
        {
            await inspector.SetMonthlyAsync(enabled, token);
            DisplayCheck(await inspector.SettingsAsync(token));
            Status.Text = enabled ? "Monthly checks run before sync when due." : "Automatic checks disabled.";
        });
    }
    private void Group_Changed(object sender, SelectionChangedEventArgs e)
    {
        var index = Matches.SelectedIndex;
        Paths.ItemsSource = index < 0 || index >= groups.Length ? null : groups[index].Paths;
        Paths.SelectedIndex = Paths.Items.Count > 0 ? 0 : -1;
    }
    private void Path_Changed(object sender, SelectionChangedEventArgs e) => Reveal.IsEnabled = Paths.SelectedItem is string;
    private void Reveal_Click(object sender, RoutedEventArgs e)
    {
        if (Paths.SelectedItem is not string path) return;
        try
        {
            var file = inspector.ResolveSource(path);
            SafeFileSystem.RejectReparsePoints(file);
            if (!File.Exists(file)) throw new IOException("The file moved. Rescan the folder.");
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
                { UseShellExecute = false, ArgumentList = { "/select,", file } });
        }
        catch (Exception ex) { Status.Text = ex.Message; }
    }
    private void Close_Click(object sender, RoutedEventArgs e) => RequestClose();
}
