using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

public partial class MainWindow
{
    private void WireDiagnostics()
    {
        options.RunChecks.Click += async (_, _) =>
        {
            if (Busy || saved == null) { options.CheckResults.Text = "Connect a profile and finish any active operation first."; return; }
            maintenance = CheckProfileAsync(saved);
            await maintenance;
            maintenance = null;
        };
        options.SaveChecks.Click += (_, _) =>
        {
            var picker = new Microsoft.Win32.SaveFileDialog { FileName = "GitDrive-diagnostics.txt", Filter = "Text|*.txt" };
            if (picker.ShowDialog(DialogOwner) != true) return;
            try
            {
                using var output = new StreamWriter(new FileStream(picker.FileName, FileMode.CreateNew));
                output.WriteLine(options.CheckResults.Text);
            }
            catch (IOException) { options.Feedback.Text = "Choose a new, writable report filename."; }
            catch (UnauthorizedAccessException) { options.Feedback.Text = "Choose a writable folder."; }
        };
        options.ReviewInterruption.Click += (_, _) =>
        {
            if (Busy || Running || saved == null || !ProfileDiagnostics.Pending(dataDirectory))
            { options.Feedback.Text = "Pause first. Only interrupted restores or history resets need approval."; return; }
            if (System.Windows.MessageBox.Show(DialogOwner, "Have you checked the branch and saved copies of affected files? Resuming will reconcile the current contents. The interrupted action will never be repeated automatically.",
                "Allow a fresh sync", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            try
            {
                ProfileDiagnostics.Acknowledge(saved, dataDirectory);
                options.CheckResults.Text = "Review recorded. Resume manually when ready.";
                options.SaveChecks.IsEnabled = false;
            }
            catch (Exception ex) { options.Feedback.Text = ex.Message; }
        };
    }

    private async Task CheckProfileAsync(SyncProfile profile)
    {
        var resume = Running;
        BeginMaintenance();
        options.SaveChecks.IsEnabled = false;
        options.CheckResults.Text = "Finishing sync and checking the connection…";
        try
        {
            if (worker != null) await worker.FinishCurrentPassAsync(lifetime.Token);
            await StopAsync();
            options.CheckResults.Text = await Task.Run(() => ProfileDiagnostics.RunAsync(profile, dataDirectory, lifetime.Token));
            options.SaveChecks.IsEnabled = true;
        }
        catch (Exception) { options.CheckResults.Text = "Cannot check this profile. Verify the drive, profile binding and exclusive access."; }
        finally { EndMaintenance(); }
        if (resume && !exiting) await StartAsync();
    }
}
