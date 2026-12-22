using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using MessageBox = System.Windows.MessageBox;

namespace GitDrive.Desktop;

public partial class MainWindow
{
    private bool preparing;
    internal bool Preparing => preparing;

    internal static async Task PrepareExitAsync(MainWindow[] windows, bool sync, Func<Task> quit)
    {
        if (windows.Any(w => w.Busy || w.switching || w.pollingDrive))
        {
            MessageBox.Show("Finish open operations and close inspection tabs before preparing to exit.");
            return;
        }
        var choice = sync ? MessageBoxResult.Yes : MessageBox.Show(
            "Finish active transfers before closing?\n\nYes — wait for active transfers.\nNo — cancel them and wait for Git to stop.\nCancel — keep GitDrive running.\n\nPending files may still be unsynced.",
            "Prepare for safe removal", MessageBoxButton.YesNoCancel, MessageBoxImage.Warning);
        if (choice == MessageBoxResult.Cancel || windows.Any(w => w.Busy || w.switching)) return;
        var active = windows.Where(w => w.Running).ToArray();
        foreach (var w in windows)
        {
            w.preparing = true;
            w.BeginMaintenance();
            w.popupWindow.Hide();
            w.IsEnabled = false;
            w.StatusText.Text = sync ? "Finishing final sync…" : "Stopping GitDrive…";
        }
        var drains = active.ToDictionary(w => w, w => choice == MessageBoxResult.Yes
            ? w.worker!.FinishCurrentPassAsync(w.lifetime.Token) : Task.CompletedTask);
        try
        {
            var results = await Task.WhenAll(windows.Select(async w =>
            {
                if (w.worker == null) return w.Connected ? w.Title + " — inactive" : null;
                try
                {
                    await drains[w];
                    if (sync) await Task.Run(() => w.worker.FinalPassAsync(w.lifetime.Token));
                    return (string?)null;
                }
                catch (Exception ex) { return w.Title + " — " + ex.Message; }
                finally { await w.StopAsync(); }
            }));
            var warnings = results.Where(s => s != null).ToArray();
            if (sync && warnings.Length != 0 && MessageBox.Show(
                "Some profiles may have unsynced files. Exit anyway?\n\n" + string.Join("\n", warnings),
                "Final sync incomplete", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            if (!sync) MessageBox.Show("GitDrive has stopped its workers. Select OK, wait for the app to close, then use Windows Eject. Keep the drive connected until Windows confirms removal.", "Transfers stopped");
            await quit();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "Could not finish shutdown"); }
        finally
        {
            foreach (var w in windows.Where(w => !w.exiting))
            {
                w.preparing = false;
                w.IsEnabled = true;
                w.EndMaintenance();
                if (active.Contains(w)) await w.StartAsync();
            }
        }
    }
}
