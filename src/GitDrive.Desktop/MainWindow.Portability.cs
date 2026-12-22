using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

internal static class WindowsVolume
{
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool GetVolumeInformationW(string root, IntPtr name, uint size, out uint serial,
        out uint max, out uint flags, IntPtr fs, uint fsSize);

    internal static string? Identify(string path)
    {
        var root = Path.GetPathRoot(path);
        if (root == null || root.StartsWith(@"\\") || root.Equals(Path.GetPathRoot(Environment.SystemDirectory),
            StringComparison.OrdinalIgnoreCase)) return null;
        return GetVolumeInformationW(root, IntPtr.Zero, 0, out var serial, out _, out _, IntPtr.Zero, 0)
            ? serial.ToString("X8") : null;
    }
}

public partial class MainWindow
{
    internal bool Transferring => Busy || (worker != null && review == null && worker.Monitor.Current.Stage.Length > 0);
    internal static bool ConfirmQuit() => System.Windows.MessageBox.Show(
        "Unsynced files may remain on this device. Quit now and cancel any active transfers?", "Quit GitDrive",
        MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;

    private void WirePortability()
    {
        if (host == null) { options.Portability.Visibility = Visibility.Collapsed; return; }
        var store = host.Store;
        var colors = new[] { "#195ACA", "#14745D", "#8842AA", "#AC4719", "#A62246", "#374760" };
        var current = store.Get(ProfileId);
        options.EnabledProfile.IsChecked = !current.Disabled;
        options.ProfileSymbol.ItemsSource = new[] { "", "★", "●", "◆", "☁", "⌂", "♫", "✦", "▣" };
        options.ProfileSymbol.SelectedItem = current.Symbol;
        options.ProfileColor.ItemsSource = new[] { "Blue", "Green", "Purple", "Orange", "Red", "Slate" };
        options.ProfileColor.SelectedIndex = Math.Max(0, Array.IndexOf(colors, current.Color));

        void Inspect()
        {
            var c = store.Get(ProfileId).Connection;
            var mode = store.PackageRoot == store.Root ? "Standalone ZIP" : "PortableApps";
            var free = new DriveInfo(Path.GetPathRoot(store.Root)!).AvailableFreeSpace / 1e9;
            options.LocationSummary.Text = $"{mode}   ·   {VersionText.Text}   ·   {free:N1} GB free\n" +
                $"Settings    {Path.Combine(store.Root, "profiles.json")}\nData    {store.Data}\n" +
                $"Folder    {c?.Folder ?? store.DefaultFolder(ProfileId)}\n" +
                $"External folders    {c?.Roots().Count(f => !PortableProfiles.InsideFiles(store.Root, f)) ?? 0}";
            if (c != null) store.EnsureAvailable(c);
            options.PortableStatus.Text = c == null ? "Choose a connection to check its folders." :
                "Folders available. External locations and Windows sign-in may need attention after moving.";
        }

        void Run(Action operation)
        {
            try { operation(); }
            catch (Exception ex) { options.PortableStatus.Text = ex.Message; }
        }

        options.Tabs.SelectionChanged += (_, e) => { if (e.OriginalSource == options.Tabs && options.Portability.IsSelected) Run(Inspect); };
        options.CheckPaths.Click += (_, _) => Run(Inspect);
        options.OpenData.Click += (_, _) => Run(() => Process.Start(new ProcessStartInfo("explorer.exe")
            { ArgumentList = { store.Root }, UseShellExecute = true }));
        options.SaveAppearance.Click += async (_, _) =>
        {
            try
            {
                var disabled = options.EnabledProfile.IsChecked != true;
                if (disabled && worker != null)
                {
                    await worker.FinishCurrentPassAsync(lifetime.Token);
                    await PauseAsync();
                }
                store.Personalize(ProfileId, disabled, options.ProfileSymbol.SelectedItem as string ?? "",
                    colors[options.ProfileColor.SelectedIndex]);
                UpdateName(store.Get(ProfileId).Name);
                options.Profiles.Refresh();
                host.RefreshIcons();
                options.PortableStatus.Text = disabled ? "Disabled. Enable this profile to resume." : "Saved. Resume when ready.";
            }
            catch (Exception ex) { options.PortableStatus.Text = ex.Message; }
        };
        void Export(bool all)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "GitDrive settings|*.json", FileName = all ? "GitDrive-profiles" : "GitDrive-profile", OverwritePrompt = false };
            if (dialog.ShowDialog(DialogOwner) != true) return;
            store.Backup(dialog.FileName, all ? null : ProfileId);
            options.PortableStatus.Text = "Exported to " + dialog.FileName;
        }
        async Task Import(bool restore)
        {
            try
            {
                var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "GitDrive settings|*.json" };
                if (restore) dialog.InitialDirectory = store.BackupDirectory;
                if (dialog.ShowDialog(DialogOwner) != true) return;
                if (restore && System.Windows.MessageBox.Show(DialogOwner,
                    "Back up and replace the profile list, then quit GitDrive? Existing files and private caches stay in place. Reopen to review connections.",
                    "Restore settings", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                await host.LoadTransferAsync(dialog.FileName, restore);
                if (restore) return;
                options.Profiles.Refresh();
                options.PortableStatus.Text = "Imported. Select a profile in Profiles & connection and review it before resuming.";
            }
            catch (Exception ex) { options.PortableStatus.Text = ex.Message; }
        }
        options.ExportOne.Click += (_, _) => Run(() => Export(false));
        options.ExportAll.Click += (_, _) => Run(() => Export(true));
        options.ImportFile.Click += async (_, _) => await Import(false);
        options.RestoreSettings.Click += async (_, _) => await Import(true);
        options.BackupSettings.Click += (_, _) => Run(() => options.PortableStatus.Text = "Saved " + store.BackupNow());
    }
}
