using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

internal sealed partial class ProfileHost
{
    private static async Task<string> SignatureAsync(string path, CancellationToken token)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"))
        {
            CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true,
            WorkingDirectory = Environment.SystemDirectory,
            ArgumentList = { "-NoProfile", "-NonInteractive", "-Command",
                "$ErrorActionPreference='Stop'; $s=Get-AuthenticodeSignature -LiteralPath $env:GITDRIVE_PACKAGE; " +
                "if($s.Status -eq 'Valid'){Write-Output ('Windows verified signer: '+$s.SignerCertificate.Subject)} " +
                "elseif($s.Status -eq 'NotSigned'){Write-Output 'Unsigned application. Publisher identity is unverified.'} else {exit 2}" }
        };
        info.Environment["GITDRIVE_PACKAGE"] = path;
        info.Environment["PSModulePath"] = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\Modules");
        using var process = Process.Start(info) ?? throw new IOException("Unable to check Windows signature.");
        var result = await process.StandardOutput.ReadToEndAsync(token);
        await process.WaitForExitAsync(token);
        if (process.ExitCode != 0 || string.IsNullOrWhiteSpace(result))
            throw new IOException("Cannot validate application signature. Review the release manually.");
        return result.Trim();
    }

    private bool restoringPreferences, updating;
    private bool Installer => !string.Equals(Store.Root, Store.PackageRoot, StringComparison.OrdinalIgnoreCase);
    private string UpdateDirectory => Path.Combine(Store.Data, "updates");
    private static Version Installed => typeof(ProfileHost).Assembly.GetName().Version!;

    private void CheckInterruptedUpdate()
    {
        if (preview || Installer) return;
        SafeFileSystem.RejectReparsePoints(UpdateDirectory);
        if (!Directory.Exists(UpdateDirectory)) return;
        foreach (var dir in Directory.EnumerateDirectories(UpdateDirectory, "previous-*"))
        {
            SafeFileSystem.RejectReparsePoints(dir);
            if (!File.Exists(Path.Combine(dir, "pending.txt"))) continue;
            Preferences = Preferences with { PausedUntil = DateTimeOffset.MaxValue };
            MessageBox.Show("An application replacement was interrupted. Sync is on hold. Back up your portable data, reinstall the complete ZIP and review this backup before removing its pending.txt marker.\n" + dir, "GitDrive");
            break;
        }
    }

    private async Task StartupCheckAsync()
    {
        if (!Preferences.CheckOnLaunch || Preferences.RemindAfter > DateTimeOffset.UtcNow) return;
        try
        {
            await Task.Delay(3500);
            if (exiting) return;
            var releases = await UpdatePackage.FetchAsync(Installer, Preferences.Previews, default);
            var current = releases.FirstOrDefault();
            if (current == null || current.Tag == Preferences.Skipped || exiting ||
                Version.Parse(current.Tag.Split('-')[0]) <= Installed || Profiles.FirstOrDefault() is not { } window) return;
            window.RecordUpdate();
            Notify(window, Alert.Update, $"GitDrive {current.Tag} is available in Options → Updates.");
        }
        catch (Exception) { /* Launch must work offline. Explicit checks surface network errors. */ }
    }

    private string LocationNotice()
    {
        if (preview) return "Portable ZIP";
        var file = Path.Combine(Store.Data, "last-location.txt");
        SafeFileSystem.RejectReparsePoints(file);
        var previous = File.Exists(file) ? File.ReadAllText(file) : "";
        var moved = previous.Length > 0 && !previous.Equals(Store.Root, StringComparison.OrdinalIgnoreCase);
        if (!moved && previous.Length == 0) File.WriteAllText(file, Store.Root);
        return (Installer ? "PortableApps" : "Portable ZIP") + " · " + Store.Root +
            (moved ? " · Moved from " + previous + ". Check external folders and shortcuts." : "");
    }

    internal void WireUpdates(ProfileOptions page)
    {
        CancellationTokenSource? active = null;
        bool Confirm(string message) => MessageBox.Show(Options, message, "GitDrive updates", MessageBoxButton.YesNo,
            MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes;
        UpdatePackage Selected() => page.ReleaseList.SelectedItem as UpdatePackage ?? throw new IOException("Check now and select a release.");
        page.Tabs.SelectionChanged += (_, e) =>
        {
            if (e.OriginalSource != page.Tabs || !page.Updates.IsSelected) return;
            try
            {
                page.Edition.Text = $"GitDrive {Installed.ToString(3)} · {LocationNotice()}";
                page.OnLaunch.IsChecked = Preferences.CheckOnLaunch;
                page.PreviewFeed.IsChecked = Preferences.Previews;
                page.UpdateReport.Text = "Choose this version to repair tools, or an earlier release to revert. Back up files and portable data before changing versions.";
            }
            catch (Exception ex) { page.UpdateReport.Text = ex.Message; }
        };
        async Task Run(Func<CancellationToken, Task> action)
        {
            if (preview || updating || exiting) return;
            updating = true;
            active = new CancellationTokenSource(TimeSpan.FromMinutes(30));
            page.StopDownload.IsEnabled = true;
            try { await action(active.Token); }
            catch (OperationCanceledException) { page.UpdateReport.Text = "Operation cancelled."; }
            catch (Exception ex) { page.UpdateReport.Text = ex.Message; }
            finally
            {
                active.Dispose();
                active = null;
                page.StopDownload.IsEnabled = false;
                updating = false;
            }
        }
        void Report(Action action)
        {
            if (preview || updating || exiting) return;
            try { action(); } catch (Exception ex) { page.UpdateReport.Text = ex.Message; }
        }
        page.StopDownload.Click += (_, _) => active?.Cancel();
        page.SaveUpdates.Click += (_, _) => Report(() =>
        {
            var launch = page.OnLaunch.IsChecked == true;
            var alerts = launch ? Preferences.Alerts.Append(Alert.Update).Distinct().ToArray() : Preferences.Alerts;
            SaveDashboard(Preferences with { CheckOnLaunch = launch, Previews = page.PreviewFeed.IsChecked == true, Enabled = alerts,
                RemindAfter = null, Skipped = null });
            page.UpdateReport.Text = "Saved. Skips and reminders cleared. Adjust tray alerts in All profiles → Preferences.";
        });
        page.SkipVersion.Click += (_, _) => Report(() =>
        {
            SaveDashboard(Preferences with { Skipped = Selected().Tag });
            page.UpdateReport.Text = "Launch alerts will skip " + Preferences.Skipped;
        });
        page.Later.Click += (_, _) => Report(() =>
        {
            SaveDashboard(Preferences with { RemindAfter = DateTimeOffset.UtcNow.AddDays(7) });
            page.UpdateReport.Text = "Launch alerts deferred for seven days.";
        });
        page.ReleaseList.SelectionChanged += (_, _) =>
        {
            if (page.ReleaseList.SelectedItem is UpdatePackage item) page.Notes.Text = item.Notes;
        };
        page.FindRelease.Click += async (_, _) => await Run(async token =>
        {
            page.UpdateReport.Text = "Checking GitHub Releases…";
            var packages = await UpdatePackage.FetchAsync(Installer, page.PreviewFeed.IsChecked == true, token);
            page.ReleaseList.ItemsSource = packages;
            page.ReleaseList.SelectedIndex = 0;
            page.UpdateReport.Text = packages.Length == 0 ? "No compatible release with checksums." :
                "Newest available package · " + packages[0].Tag + " · Check the selected version before installing.";
        });
        page.VerifyBundle.Click += async (_, _) => await Run(async token =>
        {
            page.UpdateReport.Text = "Checking the tool inventory…";
            try { page.UpdateReport.Text = await Task.Run(() => PortableUpgrade.AuditTools(AppContext.BaseDirectory), token); }
            catch (Exception ex) { page.UpdateReport.Text = ex.Message + " Reinstall the matching release to repair tools."; }
        });
        page.RenewShortcut.Click += (_, _) => Report(() =>
        {
            if (!Store.List.Profiles.Any(p => p.Startup)) throw new IOException("Enable Windows startup for a profile first.");
            if (!Confirm("Recreate the GitDrive shortcut for this location in your Windows Startup folder? Remove any obsolete shortcut for a previous location separately.")) return;
            if (!Shortcut.Apply(true)) throw new IOException("Startup shortcut could not be verified.");
            var file = Path.Combine(Store.Data, "last-location.txt");
            SafeFileSystem.RejectReparsePoints(file);
            File.WriteAllText(file, Store.Root);
            page.UpdateReport.Text = "Startup shortcut repaired.";
        });
        page.OpenUpdates.Click += (_, _) => Report(() =>
        {
            SafeFileSystem.RejectReparsePoints(UpdateDirectory);
            Directory.CreateDirectory(UpdateDirectory);
            Process.Start(new ProcessStartInfo(UpdateDirectory) { UseShellExecute = true });
        });
        page.ClearDownloads.Click += (_, _) => Report(() =>
        {
            var candidates = UpdatePackage.Downloads(Store.Data).Select(p => new FileInfo(p)).ToArray();
            if (candidates.Length == 0) { page.UpdateReport.Text = "No cached downloads."; return; }
            var list = string.Join("\n", candidates.Select(f => f.Name));
            if (!Confirm($"Delete {candidates.Length} cached downloads ({candidates.Sum(f => f.Length)/1e6:N1} MB)? Rollback folders are kept.\n{list}")) return;
            foreach (var item in candidates)
            {
                SafeFileSystem.RejectReparsePoints(item.FullName);
                var current = new FileInfo(item.FullName);
                if (current.Length != item.Length || current.LastWriteTimeUtc != item.LastWriteTimeUtc)
                    throw new IOException("Download changed. Review again.");
                current.Delete();
            }
            page.UpdateReport.Text = "Cached downloads removed.";
        });
        page.RemoveVersion.Visibility = Installer ? Visibility.Collapsed : Visibility.Visible;
        page.RemoveVersion.Click += async (_, _) => await Run(async token =>
        {
            var picker = new Microsoft.Win32.OpenFolderDialog { InitialDirectory = UpdateDirectory, Title = "Choose a previous application backup to review" };
            if (picker.ShowDialog(Options) != true) return;
            var folder = picker.FolderName;
            var record = await Task.Run(() => PortableUpgrade.ReviewBackup(Store.Root, folder), token);
            if (!exiting && Confirm($"Permanently remove this verified application backup of {record.Version} and all its program files? Rollback to this copy will no longer be possible.\n{folder}"))
            {
                await Task.Run(() => PortableUpgrade.RemoveBackup(Store.Root, folder, record), token);
                page.UpdateReport.Text = "Application backup removed.";
            }
        });
        page.UndoUpdate.Click += async (_, _) => await Run(async token =>
        {
            if (Installer) throw new IOException("Select the earlier installer from Check now and install it into the same PortableApps folder. Back up Data first.");
            var prior = PortableUpgrade.Previous(Store.Root) ?? throw new IOException("No local rollback. Select a previous version from Check now.");
            if (Confirm($"Restore application version {prior.Record.Version} and exit? Back up personal files and settings before continuing."))
                await ApplyUpgradeAsync(prior.Path, prior.Record.Digest, null);
        });
        page.InstallPackage.Click += async (_, _) => await Run(async token =>
        {
            var package = Selected();
            page.UpdateReport.Text = "Downloading and verifying " + package.FileName;
            page.DownloadProgress.Value = 0;
            var path = await package.DownloadAsync(Store.Data, new Progress<double>(p => page.DownloadProgress.Value = p), token);
            await using var file = await package.OpenVerifiedAsync(path, token);
            if (exiting) return;
            var action = Installer ? "Exit and show the verified installer in Explorer. Run it manually and select the existing PortableApps folder." :
                "Replace application files and quit. Previous program files will be retained for rollback.";
            page.UpdateReport.Text = "Preparing application files…";
            var staged = Installer ? null : await Task.Run(() => PortableUpgrade.Stage(Store.Root, file), token);
            var handedOff = false;
            try
            {
                var seal = staged == null ? null : await Task.Run(() => PortableUpgrade.Seal(staged), token);
                var signer = await SignatureAsync(staged == null ? path : Path.Combine(staged, "GitDrive.Desktop.exe"), token);
                token.ThrowIfCancellationRequested();
                page.UpdateReport.Text = "SHA-256 verified · " + package.Digest;
                if (exiting || !Confirm($"{package.FileName}\n\nSHA-256 matches GitHub. {signer}\nVerify that you trust this publisher and release. Back up your portable data before proceeding.\n\n{action}")) return;
                handedOff = true;
                await ApplyUpgradeAsync(staged, seal, Installer ? path : null);
            }
            finally
            {
                if (!handedOff && staged != null && Directory.Exists(staged))
                    await Task.Run(() => PortableUpgrade.DiscardStage(Store.Root, staged));
            }
        });
    }

    private async Task ApplyUpgradeAsync(string? staged, string? digest, string? installer)
    {
        if (exiting || Options.Working || Profiles.Any(w => w.Busy || w.Preparing || w.NeedsReview))
            throw new IOException("Finish profile changes and reviews first.");
        if (!Installer && !string.Equals(Environment.ProcessPath, Path.Combine(Store.Root, "GitDrive.Desktop.exe"), StringComparison.OrdinalIgnoreCase))
            throw new IOException("Use the standalone Windows build for in-place updates.");
        Store.BackupNow();
        var roots = Store.List.Profiles.SelectMany(p => p.Connection?.Roots() ?? []).ToArray();
        await StopForShutdownAsync();
        dashboard?.Hide();
        try
        {
            if (installer != null)
                Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"))
                    { UseShellExecute = false, ArgumentList = { "/select,", installer } });
            else
            {
                var old = await Task.Run(() => PortableUpgrade.Swap(Store.Root, staged!, digest!, Installed.ToString(3), roots));
                MessageBox.Show("Application files replaced. Restart GitDrive to continue. Previous files are in " + old, "GitDrive");
            }
        }
        catch (Exception ex) { MessageBox.Show("Update stopped. Check the program folder and GitDriveData\\updates before restarting. " + ex.Message, "GitDrive"); }
        finally { System.Windows.Application.Current.Shutdown(); }
    }
}
