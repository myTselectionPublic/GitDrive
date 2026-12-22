using System;
using System.IO;
using System.Linq;
using System.Windows;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class MainWindow
{
    private void WireBackups()
    {
        options.Days.ItemsSource = new[] { 0, 7, 30, 90, 365 };
        BackupItem[]? preview = null;
        BackupPolicy? policy = null;
        options.LoadCopies.Click += Manage;
        options.SaveLimits.Click += Manage;
        options.ProtectCopy.Click += Manage;
        options.CleanCopies.Click += Manage;

        async void Manage(object sender, RoutedEventArgs e)
        {
            if (Busy || saved == null) { options.RetentionStatus.Text = "Select a connected profile first."; return; }
            BeginMaintenance();
            try
            {
                var store = new BackupRetention(dataDirectory);
                var token = lifetime.Token;
                if (sender != options.LoadCopies && (preview == null || policy == null))
                    throw new IOException("Load the backup list first.");
                if (sender == options.SaveLimits)
                {
                    if (options.Days.SelectedItem is not int days || !int.TryParse(options.Latest.Text, out var latest) ||
                        !int.TryParse(options.SizeLimit.Text, out var mb)) throw new IOException("Enter whole numbers.");
                    await store.SaveAsync(new(days, latest, mb, policy!.Protected), token);
                }
                else if (sender == options.ProtectCopy)
                {
                    if (options.Copies.SelectedItem is not BackupItem item) throw new IOException("Select a backup.");
                    var ids = (policy!.Protected ?? []).ToHashSet();
                    if (!ids.Add(item.Id)) ids.Remove(item.Id);
                    await store.SaveAsync(policy with { Protected = ids.ToArray() }, token);
                }
                else if (sender == options.CleanCopies)
                {
                    if (Running) throw new IOException("Pause this profile before removing backups.");
                    var count = preview!.Count(x => x.Remove);
                    if (count == 0 || System.Windows.MessageBox.Show(DialogOwner,
                        $"Permanently remove the {count} local backup operations marked Remove? This cannot be undone. Git history stays unchanged.",
                        "Remove reviewed copies", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    await store.CleanAsync(preview!, token);
                }
                policy = await store.LoadAsync(token);
                options.Days.SelectedItem = policy.Days;
                options.Latest.Text = policy.Keep.ToString();
                options.SizeLimit.Text = policy.Megabytes.ToString();
                preview = await store.PreviewAsync(token);
                options.Copies.ItemsSource = preview;
                options.RetentionStatus.Text = $"{preview.Length} operations  ·  {preview.Count(x => x.Remove)} marked for removal  ·  {preview.Where(x => x.Remove).Sum(x => x.Bytes):N0} bytes to free";
            }
            catch (Exception ex) { preview = null; options.RetentionStatus.Text = ex.Message; }
            finally { EndMaintenance(); }
        }
    }
}
