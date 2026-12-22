using System;
using System.IO;
using GitDrive.Application;
using GitDrive.Infrastructure;
using Forms = System.Windows.Forms;

namespace GitDrive.Desktop;

public partial class MainWindow
{
    private void LoadPerformance(PerformanceOptions? preference)
    {
        preference ??= new();
        options.ScanPreset.ItemsSource = Enum.GetNames<ScanMode>();
        options.ArchivePreset.ItemsSource = Enum.GetNames<ArchiveMode>();
        options.ScanPreset.SelectedIndex = (int)preference.Mode;
        options.ArchivePreset.SelectedIndex = (int)preference.Compression;
        options.ScanPeriod.Text = preference.VerifyMinutes.ToString();
        options.StoreCompressed.IsChecked = preference.StoreCompressed;
    }

    private PerformanceOptions ReadPerformance()
    {
        if (!int.TryParse(options.ScanPeriod.Text, out var period)) throw new ArgumentException("Enter a verification interval in minutes.");
        var preference = new PerformanceOptions((ScanMode)options.ScanPreset.SelectedIndex,
            (ArchiveMode)options.ArchivePreset.SelectedIndex, period, options.StoreCompressed.IsChecked == true);
        preference.Validate();
        return preference;
    }

    private static bool Conserve(SyncProfile profile, string data)
    {
        if (Forms.SystemInformation.PowerStatus.PowerLineStatus != Forms.PowerLineStatus.Online) return true;
        foreach (var path in System.Linq.Enumerable.Append(profile.Roots(), data))
            if (new DriveInfo(Path.GetPathRoot(path)!).DriveType != DriveType.Fixed) return true;
        return false;
    }

    private void ShowPerformance(SyncResult result)
    {
        if (session?.LastScan is not { } scan) return;
        var rate = scan.Files / Math.Max(.001, scan.Duration.TotalSeconds);
        options.ScanSummary.Text = $"{(scan.Full ? "Full" : "Incremental")}   ·   {scan.Files:N0} files   ·   {scan.Bytes / 1e6:N2} MB   ·   {scan.Workers} workers   ·   {scan.Duration.TotalSeconds:N2} s";
        options.ScanRates.Text = $"{rate:N0} files/s   ·   {scan.Cached:N0} cache hits   ·   {session.ReusedParts:N0} checkout parts reused this session   ·   Sync {result.Duration.TotalSeconds:N2} s";
    }
}
