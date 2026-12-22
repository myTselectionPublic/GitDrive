using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using GitDrive.Infrastructure;

namespace GitDrive.Desktop;

internal sealed partial class ProfileHost
{
    private DashboardWindow? dashboard;
    private readonly AlertGate gate = new();
    public DashboardSettings Preferences { get; private set; } = new();
    private string SettingsPath => Path.Combine(Store.Data, "dashboard.json");
    internal bool Held => Preferences.PausedUntil > DateTimeOffset.UtcNow;
    internal bool IsPreview => preview;
    internal MainWindow[] Profiles => windows.Values.ToArray();
    internal void LoadDashboard()
    {
        if (preview) return;
        try
        {
            SafeFileSystem.RejectReparsePoints(SettingsPath);
            if (File.Exists(SettingsPath))
                Preferences = Task.Run(() => JsonFiles.ReadAsync<DashboardSettings>(SettingsPath)).GetAwaiter().GetResult().Validate();
        }
        catch (Exception)
        {
            Preferences = new(PausedUntil: DateTimeOffset.MaxValue);
            System.Windows.MessageBox.Show("Dashboard settings could not be read. All profiles are on hold. Review preferences before choosing Resume all.");
        }
        Appearance.Apply(Preferences);
    }

    internal void SaveDashboard(DashboardSettings settings)
    {
        settings.Validate();
        if (!preview) SafeFileSystem.RejectReparsePoints(SettingsPath);
        if (!preview) Task.Run(() => JsonFiles.WriteAsync(SettingsPath, settings)).GetAwaiter().GetResult();
        var redraw = settings.Theme != Preferences.Theme || settings.Scale != Preferences.Scale;
        Preferences = settings;
        if (redraw) Appearance.Apply(settings);
    }

    internal DashboardWindow ShowDashboard()
    {
        dashboard ??= new DashboardWindow(this);
        if (!exiting)
        {
            dashboard.Show();
            dashboard.WindowState = WindowState.Normal;
            if (!preview) dashboard.Activate();
            dashboard.RefreshRows();
        }
        return dashboard;
    }

    public void Hold(DateTimeOffset? until)
    {
        try
        {
            SaveDashboard(Preferences with { PausedUntil = until });
            foreach (var w in Profiles) w.GroupPause(until);
            RefreshIcons();
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(ex.Message, "Cannot change global pause"); }
    }

    internal void SyncAll()
    {
        if (Held || exiting) return;
        foreach (var w in Profiles.Where(w => w.Running && !w.Busy && !w.NeedsReview)) w.RequestSync();
    }

    internal void Notify(MainWindow w, Alert kind, string message)
    {
        if (preview || exiting || !windows.ContainsKey(w.ProfileId) ||
            !gate.TryShow(w.ProfileId, kind, Preferences, DateTimeOffset.Now)) return;
        NotifySync(w, Store.Get(w.ProfileId).Name + " · " + kind, message);
    }

    // Only the explicit button calls this public endpoint. No repository or account data is sent.
    internal async Task<string> CheckUpdateAsync()
    {
        using var http = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
            { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1_000_000 };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("GitDrive/1");
        using var doc = JsonDocument.Parse(await http.GetStringAsync("https://api.github.com/repos/myTselectionPublic/GitDrive/releases/latest"));
        var latest = Version.Parse(doc.RootElement.GetProperty("tag_name").GetString()!.TrimStart('v'));
        var here = typeof(ProfileHost).Assembly.GetName().Version!;
        if (latest <= here) return "No newer stable release found.";
        var text = $"GitDrive {latest} is available on GitHub Releases.";
        if (!exiting && Profiles.FirstOrDefault() is { } profile)
        {
            profile.RecordUpdate();
            Notify(profile, Alert.Update, text);
        }
        return text;
    }
}
