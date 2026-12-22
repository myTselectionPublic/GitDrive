using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using GitDrive.Application;
using GitDrive.Infrastructure;
using Forms = System.Windows.Forms;

namespace GitDrive.Desktop;

public partial class MainWindow
{
    private readonly DispatcherTimer driveTimer = new() { Interval = TimeSpan.FromSeconds(15) };
    private bool driveWaiting, pollingDrive;

    [ComImport, Guid("DCB00008-570F-4A9B-8D69-199FDBA5723B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface INetworkCostManager
    {
        void GetCost(out uint cost, IntPtr address);
    }

    private static string? RunRestriction(RunRules? rules)
    {
        if (rules == null) return null;
        if (rules.AcOnly)
        {
            try
            {
                if (Forms.SystemInformation.PowerStatus.PowerLineStatus != Forms.PowerLineStatus.Online)
                    return "Waiting for AC power";
            }
            catch (Exception) { return "Waiting for Windows power status"; }
        }
        if (!rules.AvoidMetered) return null;
        object? manager = null;
        try
        {
            manager = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B"), true)!);
            ((INetworkCostManager)manager!).GetCost(out var cost, IntPtr.Zero);
            return cost == 1 ? null : "Waiting for an unmetered connection";
        }
        catch (Exception) { return "Waiting for Windows network cost information"; }
        finally { if (manager != null && Marshal.IsComObject(manager)) Marshal.ReleaseComObject(manager); }
    }

    private async Task CheckDrivesAsync()
    {
        if (pollingDrive || saved == null || host == null || exiting || Busy || switching ||
            (!driveWaiting && worker == null) || host.Store.Get(ProfileId).Disabled) return;
        pollingDrive = true;
        try
        {
            var snapshot = saved;
            var active = worker;
            var available = await Task.Run(() =>
            {
                try
                {
                    host.Store.EnsureAvailable(active == null ? host.Store.Locate(snapshot) : snapshot);
                    return true;
                }
                catch (IOException) { return false; }
                catch (UnauthorizedAccessException) { return false; }
            });
            if (exiting || Busy || switching || active != worker || snapshot != saved) return;
            if (!available && active != null)
            {
                await PauseAsync();
                driveWaiting = true;
                Record(SyncEventKind.Disconnected);
                host.Notify(this, Alert.Disconnected, "The original drive or folder is unavailable.");
                ShowStatus(new("Waiting for the original drive or folder", Category: "Waiting"));
            }
            else if (available && driveWaiting && active == null)
            {
                Record(SyncEventKind.Reconnected);
                host.Notify(this, Alert.Reconnected, "The drive is available again.");
                await StartAsync(driveReturned: true);
            }
        }
        catch (Exception ex) { ShowStatus(new(ex.Message, true)); }
        finally { pollingDrive = false; }
    }

    private void WireSchedule()
    {
        driveTimer.Tick += async (_, _) => await CheckDrivesAsync();
        options.ApplySchedule.Click += ApplyPolicy;
        if (host == null) options.QueueSettings.Visibility = Visibility.Collapsed;
        options.ApplyParallel.Click += (_, _) =>
        {
            try
            {
                if (!int.TryParse(options.ParallelCount.Text, out var value) || value is < 1 or > 32)
                    throw new ArgumentException("Enter 1–32 simultaneous profiles.");
                host!.Store.Parallelism(value);
                host.Queue.Limit = value;
                options.PolicyHint.Text = "App-wide limit saved.";
            }
            catch (Exception ex) { options.PolicyHint.Text = ex.Message; }
        };
        options.PauseTimed.Click += (_, _) => SetTimer(options.PauseLength.SelectedIndex switch
        {
            1 => DateTimeOffset.Now.AddHours(1), 2 => DateTimeOffset.Now.AddHours(4),
            3 => new DateTimeOffset(DateTime.Today.AddDays(1)), _ => DateTimeOffset.Now.AddMinutes(15)
        });
        options.EndPause.Click += (_, _) => SetTimer(null);
        options.CancelTransfer.Click += async (_, _) =>
        {
            if (Busy || exiting) return;
            driveWaiting = false;
            await PauseAsync();
            options.PolicyHint.Text = "Paused. Resume this profile to reconcile pending changes.";
        };
        options.Tabs.SelectionChanged += (_, e) =>
        {
            if (e.OriginalSource == options.Tabs && options.Schedule.IsSelected && host != null)
                options.ParallelCount.Text = host.Queue.Limit.ToString();
        };
    }

    private void SetTimer(DateTimeOffset? end)
    {
        try
        {
            if (worker == null && end != null) throw new IOException("Resume this profile before setting a timer.");
            host?.Store.PauseUntil(ProfileId, end);
            worker?.PauseUntil(end);
            options.PolicyHint.Text = end.HasValue ? $"No new passes until {end.Value.LocalDateTime:g}." : "Timer cleared.";
        }
        catch (Exception ex) { options.PolicyHint.Text = ex.Message; }
    }

    private void LoadSchedule()
    {
        var rules = policy.Rules ?? new RunRules();
        options.CalendarSlots.Text = rules.Times;
        options.QuietFrom.Text = rules.QuietFrom;
        options.QuietTo.Text = rules.QuietTo;
        options.AtLaunch.IsChecked = rules.AtStartup;
        options.AtNetwork.IsChecked = rules.OnReconnect;
        options.AtDrive.IsChecked = rules.OnDrive;
        options.CatchUp.IsChecked = rules.CatchUp;
        options.PowerOnly.IsChecked = rules.AcOnly;
        options.UnmeteredOnly.IsChecked = rules.AvoidMetered;
        options.Priority.SelectedIndex = rules.Priority;
        options.RetryDelay.Text = rules.RetrySeconds.ToString();
        options.UpLimit.Text = rules.UploadKiB.ToString();
        options.DownLimit.Text = rules.DownloadKiB.ToString();
    }

    private RunRules? ReadSchedule()
    {
        if (!int.TryParse(options.RetryDelay.Text, out var retry) || !int.TryParse(options.UpLimit.Text, out var up) ||
            !int.TryParse(options.DownLimit.Text, out var down))
            throw new ArgumentException("Use whole numbers for retry and bandwidth settings.");
        var rules = new RunRules(options.CalendarSlots.Text, options.AtLaunch.IsChecked == true,
            options.AtNetwork.IsChecked == true, options.AtDrive.IsChecked == true, options.CatchUp.IsChecked == true,
            options.QuietFrom.Text.Trim(), options.QuietTo.Text.Trim(), options.PowerOnly.IsChecked == true,
            options.UnmeteredOnly.IsChecked == true, options.Priority.SelectedIndex, retry, up, down);
        return rules == new RunRules() ? null : rules;
    }
}
