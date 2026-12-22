using System.Globalization;

namespace GitDrive.Application;

// Wall clock rules use the local time of the PC running the portable package.
public sealed record RunRules(string Times = "", bool AtStartup = false, bool OnReconnect = false,
    bool OnDrive = false, bool CatchUp = false, string QuietFrom = "", string QuietTo = "",
    bool AcOnly = false, bool AvoidMetered = false, int Priority = 1, int RetrySeconds = 10,
    int UploadKiB = 0, int DownloadKiB = 0)
{
    private static TimeOnly ParseTime(string value) =>
        TimeOnly.TryParseExact(value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time : throw new ArgumentException("Enter times as HH:mm, for example 08:30.");

    private IEnumerable<(DayOfWeek? Day, TimeOnly Time)> Entries()
    {
        foreach (var line in Times.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var time = ParseTime(fields[^1]);
            if (fields.Length == 1) { yield return (null, time); continue; }
            if (fields.Length != 2) throw new ArgumentException("Use one time or day list and time per line.");
            foreach (var name in fields[0].Split(','))
            {
                var day = Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.AbbreviatedDayNames,
                    d => name.Equals(d, StringComparison.OrdinalIgnoreCase));
                if (day < 0) throw new ArgumentException("Use Mon,Tue,Wed,Thu,Fri,Sat,Sun without spaces.");
                yield return ((DayOfWeek)day, time);
            }
        }
    }

    public void Validate(SyncTiming timing)
    {
        if (Times.Length > 4096 || Priority is < 0 or > 2 || RetrySeconds is < 5 or > 3600 ||
            UploadKiB is < 0 or > 1000000 || DownloadKiB is < 0 or > 1000000)
            throw new ArgumentException("Use 5–3600 retry seconds and 0–1000000 KiB/s per direction.");
        if (timing == SyncTiming.Events && !AtStartup && !OnReconnect && !OnDrive)
            throw new ArgumentException("Select at least one trigger for event-only sync.");
        var count = Entries().Count();
        if (count > 100 || (timing == SyncTiming.Calendar && count == 0))
            throw new ArgumentException("Enter 1–100 calendar slots.");
        if ((QuietFrom.Length != 0 || QuietTo.Length != 0) && ParseTime(QuietFrom) == ParseTime(QuietTo))
            throw new ArgumentException("Use different quiet hours or leave both blank.");
    }

    public bool Quiet(DateTime local) => QuietFrom.Length > 0 &&
        TimeOnly.FromDateTime(local).IsBetween(ParseTime(QuietFrom), ParseTime(QuietTo));

    public DateTime Next(DateTime after)
    {
        var next = DateTime.MaxValue;
        foreach (var (day, time) in Entries())
        {
            var candidate = after.Date.Add(time.ToTimeSpan());
            if (day.HasValue) candidate = candidate.AddDays(((int)day.Value - (int)candidate.DayOfWeek + 7) % 7);
            if (candidate <= after) candidate = candidate.AddDays(day.HasValue ? 7 : 1);
            if (candidate < next) next = candidate;
        }
        return next;
    }
}
