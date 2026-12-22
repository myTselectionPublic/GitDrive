using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using GitDrive.Application;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class RecoveryPage
{
    private Row[] listing = [];
    private const int PageSize = 100;
    private int page;
    private string? folderRestore;
    private CancellationTokenSource? indexing;
    private Task? background;
    private Revision? older, newer;
    private IReadOnlyList<SnapshotChange> differences = [];

    internal async Task StopIndexAsync()
    {
        if (indexing == null) return;
        await indexing.CancelAsync();
        if (background != null) await background;
        indexing.Dispose();
        indexing = null;
    }

    private async Task LoadHistoryAsync(CancellationToken token)
    {
        await StopIndexAsync();
        pinned = null;
        Pin.Content = "Mark snapshot";
        revisions = [];
        Snapshots();
        revisions = await Task.Run(() => service.OpenAsync(token), token);
        Context.Text = profile.Branch + "   ·   Local time   ·   " +
            (Offline?.Invoke() == true ? "Offline copy • remote updates unavailable" : "Independent history cache");
        Snapshots();
        indexing = CancellationTokenSource.CreateLinkedTokenSource(token);
        var stop = indexing.Token;
        background = Task.Run(async () =>
        {
            try
            {
                foreach (var revision in revisions)
                {
                    stop.ThrowIfCancellationRequested();
                    while (true)
                    {
                        try { await service.FilesAsync(revision, stop); break; }
                        catch (SpaceException) { await Task.Delay(TimeSpan.FromSeconds(15), stop); }
                    }
                }
            }
            catch (Exception) { /* Optional warm-up. Foreground queries surface verification and disk failures. */ }
        });
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await RunAsync(LoadHistoryAsync);
    private void DisplayPage()
    {
        Rows.ItemsSource = listing.Skip(page * PageSize).Take(PageSize).ToArray();
        Rows.SelectedIndex = Rows.Items.Count == 0 ? -1 : 0;
        Counter.Text = $"{page + 1} / {Math.Max(1, (listing.Length + PageSize - 1) / PageSize)}";
    }
    private void Previous_Click(object sender, RoutedEventArgs e) { if (page > 0) { page--; DisplayPage(); } }
    private void Next_Click(object sender, RoutedEventArgs e) { if ((page + 1) * PageSize < listing.Length) { page++; DisplayPage(); } }
    private void ExpandSearch(object sender, RoutedEventArgs e) =>
        SearchPanel.Visibility = ((Expander)sender).IsExpanded ? Visibility.Visible : Visibility.Collapsed;

    private async void Search_Click(object sender, RoutedEventArgs e)
    {
        var query = Query.Text.Trim();
        var name = FileQuery.Text.Trim().Replace('\\', '/');
        var from = FromDay.SelectedDate;
        var until = ToDay.SelectedDate;
        await RunAsync(async token =>
        {
            var found = await Task.Run(() => service.SearchAsync(query, name, from, until, token), token);
            ShowRows("Search results", found.Select(r => new Row(r)));
        });
    }

    private Revision? pinned;
    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        pinned = pinned == null && Rows.SelectedItem is Row { Path: null } row ? row.Source : null;
        Pin.Content = pinned == null ? "Mark snapshot" : "Unmark " + pinned.Id[..8];
        UpdateActions();
        Status.Text = pinned == null ? "Select a snapshot to mark for comparison." : "Select a second snapshot on any page and choose Compare two.";
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        var folder = FilePath.Text.Trim().Replace('\\', '/').TrimEnd('/');
        if (Rows.SelectedItems.Count != 1 || folder.Length == 0 || Rows.SelectedItem is not Row { Path: null })
        { Status.Text = "Select one snapshot and enter a relative folder, for example Documents."; return; }
        folderRestore = folder;
        Restore_Click(sender, e);
    }

    private async void ExportTree_Click(object sender, RoutedEventArgs e)
    {
        if (Rows.SelectedItem is not Row row) return;
        var picker = new Microsoft.Win32.OpenFolderDialog { Title = "Choose an empty folder outside GitDrive" };
        if (picker.ShowDialog(Window.GetWindow(this)) != true) return;
        await RunAsync(async token =>
        {
            var folder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(picker.FolderName));
            SafeFileSystem.RejectReparsePoints(folder);
            foreach (var root in profile.Roots().Append(directory))
                if ((folder + Path.DirectorySeparatorChar).StartsWith(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Choose a folder outside the profile and its sources.");
            await Task.Run(() => service.ExportSnapshotAsync(row.Source, folder, token), token);
            Status.Text = "Snapshot exported to " + folder;
        });
    }

    private async void Compare_Click(object sender, RoutedEventArgs e)
    {
        var selected = Rows.SelectedItems.OfType<Row>().ToList();
        if (selected.Count == 1 && pinned != null) selected.Add(new Row(pinned));
        var order = revisions.ToArray();
        var pair = selected.OrderBy(r => Array.IndexOf(order, r.Source)).ToArray();
        if (pair.Length != 2) return;
        newer = pair[0].Source;
        older = pair[1].Source;
        await RunAsync(async token =>
        {
            differences = await Task.Run(() => service.CompareAsync(older, newer, token), token);
            ShowDetail($"Before   {older.Id[..10]}       →       After   {newer.Id[..10]}      ·      {differences.Count} changes", "", false);
            Details.Visibility = Visibility.Collapsed;
            Comparison.Visibility = Visibility.Visible;
            Kind.SelectedIndex = 0;
            FilterChanges();
            Status.Text = "Select a change to compare verified previews.";
        });
    }
    private void Kind_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (Changes != null) FilterChanges();
    }

    private void FilterChanges()
    {
        LeftSide.Content = RightSide.Content = null;
        Changes.ItemsSource = differences.Where(d => Kind.SelectedIndex == 0 ||
            d.Kind == (Kind.SelectedItem as ComboBoxItem)?.Content?.ToString()).ToArray();
        if (Changes.Items.Count > 0) Changes.SelectedIndex = 0;
    }

    private static BitmapImage? ReadImage(string file, string name)
    {
        if (Path.GetExtension(name).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".gif" or ".bmp")
            || new FileInfo(file).Length > 20_000_000) return null;
        using var stream = File.OpenRead(file);
        var dimensions = BitmapFrame.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        if (dimensions.PixelWidth <= 0 || dimensions.PixelHeight <= 0 ||
            (long)dimensions.PixelWidth * dimensions.PixelHeight > 40_000_000) return null;
        stream.Position = 0;
        var image = new BitmapImage();
        image.BeginInit();
        image.StreamSource = stream;
        image.CacheOption = BitmapCacheOption.OnLoad;
        if (dimensions.PixelWidth >= dimensions.PixelHeight)
            image.DecodePixelWidth = Math.Min(800, dimensions.PixelWidth);
        else image.DecodePixelHeight = Math.Min(600, dimensions.PixelHeight);
        image.EndInit();
        image.Freeze();
        return image;
    }

    private async Task<object> ContentAsync(Revision source, string path, CancellationToken token)
    {
        var temp = Path.Combine(directory, "preview-" + Guid.NewGuid().ToString("N"));
        try
        {
            await Task.Run(() => service.ExportAsync(source, path, temp, token), token);
            if (ReadImage(temp, path) is { } bitmap) return new Image { Source = bitmap, Stretch = Stretch.Uniform };
            using var input = File.OpenRead(temp);
            var bytes = new byte[(int)Math.Min(input.Length, 65536)];
            await input.ReadExactlyAsync(bytes, token);
            return bytes.Contains((byte)0) ? "Binary content" : System.Text.Encoding.UTF8.GetString(bytes).Replace("\r", "").Split('\n');
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    private async void Diff_Click(object sender, RoutedEventArgs e)
    {
        if (Changes.SelectedItem is not SnapshotChange entry || older == null || newer == null) return;
        await RunAsync(async token =>
        {
            var left = entry.Before == null ? "Absent" : await ContentAsync(older, entry.Original ?? entry.Path, token);
            var right = entry.After == null ? "Absent" : await ContentAsync(newer, entry.Path, token);
            static object Format(object side, object other)
            {
                if (side is not string[] lines) return side;
                var compare = other as string[] ?? [];
                return new TextBox
                {
                    IsReadOnly = true, FontFamily = new FontFamily("Consolas"),
                    HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Text = string.Join("\n", lines.Select((line, i) => (i < compare.Length && line == compare[i] ? "  " : "• ") + line))
                };
            }
            LeftSide.Content = Format(left, right);
            RightSide.Content = Format(right, left);
            Status.Text = "Before and after • dots mark differing line positions in the first 64 KiB of text.";
        });
    }
}
