namespace GitDrive.Infrastructure;

public enum Alert { Completed, Failed, Conflict, Review, Authentication, LowSpace, Budget, Disconnected, Reconnected, Update }

public sealed record DashboardSettings(string Theme = "Windows", int Scale = 100, bool Compact = false,
    double Width = 1080, double Height = 750, double? Left = null, double? Top = null, Guid? Selected = null,
    string QuietStart = "", string QuietEnd = "", Alert[]? Enabled = null, DateTimeOffset? PausedUntil = null,
    bool CheckOnLaunch = false, bool Previews = false, string? Skipped = null, DateTimeOffset? RemindAfter = null)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public Alert[] Alerts => Enabled ?? [Alert.Failed, Alert.Conflict, Alert.Review, Alert.Authentication,
        Alert.LowSpace, Alert.Budget, Alert.Disconnected, Alert.Reconnected];

    public DashboardSettings Validate()
    {
        if (Theme is not ("Light" or "Dark" or "Windows") || Scale is not (85 or 100 or 110 or 125 or 150) ||
            ((QuietStart != "" || QuietEnd != "") && (!Parse(QuietStart, out _) || !Parse(QuietEnd, out _))))
            throw new ArgumentException("Choose a theme, scale from 85 to 150 and two 24-hour times (HH:mm), or leave both blank.");
        return this;
    }
    private static bool Parse(string value, out TimeOnly time) => TimeOnly.TryParseExact(value, "HH:mm",
        System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out time);
    public bool Allows(Alert kind, TimeOnly now)
    {
        if (!Alerts.Contains(kind)) return false;
        if (!Parse(QuietStart, out var from) || !Parse(QuietEnd, out var to) || from == to) return true;
        return from < to ? now < from || now >= to : now >= to && now < from;
    }
}

public sealed class AlertGate
{
    private readonly Dictionary<(Guid, Alert), DateTimeOffset> recent = [];
    public bool TryShow(Guid profile, Alert kind, DashboardSettings settings, DateTimeOffset now)
    {
        if (!settings.Allows(kind, TimeOnly.FromDateTime(now.LocalDateTime))) return false;
        if (recent.TryGetValue((profile, kind), out var last) && now - last < TimeSpan.FromMinutes(5)) return false;
        recent[(profile, kind)] = now;
        return true;
    }
}
