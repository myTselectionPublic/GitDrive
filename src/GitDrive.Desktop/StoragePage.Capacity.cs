using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class StoragePage
{
    internal PortableProfiles? Catalog { get; init; }
    private CapacityReport? capacity;

    private void Graph(UsageLine[] lines, long scale)
    {
        Breakdown.ItemsSource = lines.Select(x => new
        {
            x.Label, Value = Size(x.Bytes), Ratio = x.Bytes * 100d / Math.Max(1L, scale)
        }).ToArray();
    }
    private void ShowCapacity(CapacityReport report)
    {
        capacity = report;
        Totals.Text = $"{Size(report.Total)} local footprint   ·   {Size(report.Free)} free on profile drive";
        Graph(report.Categories, report.Total);
        Estimate.Text = $"Stored baseline {Size(report.Branch)}" + (report.BudgetLevel > 0 ? $" · Budget warning {report.BudgetLevel}%" : "") +
            $"\nEstimated outgoing {Size(report.Outgoing)} · Allow {Size(report.Needed)} including reserve. Based on local changes before compression. Remote changes can require additional space.";
        if (report.Growth.Length >= 2 && report.Total - report.Growth[^2].Bytes > Math.Max(100_000_000, report.Growth[^2].Bytes / 4))
            Status.Text = "Rapid growth since the previous scan. Review large versions under Health.";
        if (report.Needed > report.Free) Status.Text = "Low disk space. Review caches before the next transfer.";
    }
    private void Capacity_Click(object sender, RoutedEventArgs e) { if (capacity != null) ShowCapacity(capacity); }
    private void Largest_Click(object sender, RoutedEventArgs e)
    {
        if (capacity == null) return;
        ShowCapacity(capacity);
        Graph(capacity.Largest, capacity.Largest.FirstOrDefault()?.Bytes ?? 0);
    }
    private void Growth_Click(object sender, RoutedEventArgs e)
    {
        if (capacity == null) return;
        ShowCapacity(capacity);
        var lines = capacity.Growth.Select(s => new UsageLine(s.Date.ToString("yyyy-MM-dd"), s.Bytes)).ToArray();
        Graph(lines, lines.Select(l => l.Bytes).DefaultIfEmpty().Max());
        Estimate.Text = "Daily local footprint at the latest storage scan · up to 90 UTC dates.";
    }
    private async void Profiles_Click(object sender, RoutedEventArgs e)
    {
        if (Catalog == null) { Capacity_Click(sender,e); return; }
        var profiles = Catalog.List.Profiles;
        await RunAsync("Measuring connected profiles…", async token =>
        {
            var lines = new List<UsageLine>();
            var skipped = new List<string>();
            foreach (var p in profiles.Where(p => p.Connection != null))
            {
                try
                {
                    var bytes = await Task.Run(() =>
                    {
                        Catalog.EnsureAvailable(p.Connection!);
                        return StorageInspector.TotalBytes(Catalog.State(p.Id), p.Connection!, token);
                    }, token);
                    lines.Add(new(p.Name, bytes));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { skipped.Add(p.Name); }
            }
            var sum = lines.Sum(x => x.Bytes);
            Graph(lines.ToArray(), sum);
            Totals.Text = $"{Size(sum)} across {lines.Count} available profiles";
            Estimate.Text = "Logical lengths including excluded files. Active profiles can change during measurement.";
            Status.Text = skipped.Count == 0 ? "All connected profiles measured." : "Unavailable · " + string.Join(", ", skipped);
        });
    }

    private async void Provider_Click(object sender, RoutedEventArgs e) =>
        await RunAsync("Reading hosted repository size…", async token =>
        {
            var size = await inspector.ProviderBytesAsync(token);
            Status.Text = $"Provider-reported repository size · {Size(size)}. Account quotas may include other data.";
        });

    private async void SaveLimits_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(Reserve.Text, out var reserve) || !int.TryParse(Budget.Text, out var budget))
        { Status.Text = "Enter whole numbers in MB."; return; }
        await RunAsync("Saving storage limits…", async token =>
        {
            await inspector.ConfigureAsync(new(reserve, budget, HistoryEnabled.IsChecked == true), token);
            ShowCapacity(await Task.Run(() => inspector.CapacityAsync(token), token));
            Status.Text = "Limits saved for this profile.";
        });
    }
    private async void Review_Click(object sender, RoutedEventArgs e) =>
        await RunAsync("Checking private cache ownership…", async token =>
        {
            Cleanups.ItemsSource = await Task.Run(() => inspector.Review(token), token);
            Status.Text = "Estimates overlap. Only one selection can be removed. Pre-restore copies are excluded from cleanup.";
        });

    private async void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (Cleanups.SelectedItem is not CleanupItem item) { Status.Text = "Review and select one cache or backup."; return; }
        if (System.Windows.MessageBox.Show(Window.GetWindow(this),
            $"Permanently remove {item.Label} ({Size(item.Bytes)})?\n\nMaintenance backups cannot be recreated. Caches rebuild on next use. Clearing offline history requires a new download.",
            "Confirm local cleanup", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        Cleanups.ItemsSource = null;
        await RunAsync("Cleaning reviewed files…", async token =>
        {
            await Task.Run(() => inspector.Clean(item, token), token);
            ShowCapacity(await Task.Run(() => inspector.CapacityAsync(token), token));
            Status.Text = "Local cleanup finished. Refresh for a full scan.";
        });
    }
    private async void Optimize_Click(object sender, RoutedEventArgs e)
    {
        if (System.Windows.MessageBox.Show(Window.GetWindow(this), "Verify and repack the private Git repository? This needs temporary space and leaves remote history intact.",
            "Optimize private Git", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
        await RunAsync("Verifying and repacking Git objects…", async token =>
        {
            if (capacity == null || capacity.Free < capacity.Categories.Single(c => c.Label == "Private Git").Bytes + inspector.Limits.ReserveMB * 1_000_000L)
                throw new IOException("Allow space for a second copy of the private repository before repacking.");
            await Task.Run(() => inspector.OptimizeAsync(token), token);
            ShowCapacity(await Task.Run(() => inspector.CapacityAsync(token), token));
            Status.Text = "Git repack and verification finished.";
        });
    }
    private async void Analyze_Click(object sender, RoutedEventArgs e) =>
        await RunAsync("Inspecting snapshots and Git objects…", async token =>
        {
            var stats = await Task.Run(() => inspector.AnalyzeAsync(token), token);
            Health.Text = $"{stats.Commits:N0} commits since {stats.First.LocalDateTime:d}   ·   {stats.Objects.Length} large objects shown";
            Versions.ItemsSource = stats.Objects.Concat(stats.Activity).ToArray();
            Status.Text = "Large Git blobs (40 MB and up) precede file history. Review frequent large edits and your provider budget.";
        });
}
