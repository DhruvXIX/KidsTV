using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace KidsTV;

public enum Days { EveryDay, Weekdays, Weekends }

public class Programme
{
    public string Name { get; set; } = "New show";
    public string Folder { get; set; } = "";
    public string Start { get; set; } = "17:00";
    public string End { get; set; } = "17:30";
    public int EpisodesPerDay { get; set; } = 1;
    public Days Days { get; set; } = Days.EveryDay;
    public DateTime FirstAired { get; set; } = DateTime.Today;

    public bool AirsOn(DateTime d) => Days == Days.EveryDay ||
        (Days == Days.Weekends) == (d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday);

    public static bool TryParseTime(string? value, out TimeOnly time) =>
        TimeOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out time) ||
        TimeOnly.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out time);
}

public class Settings
{
    public List<Programme> Programmes { get; set; } = new();
    public string AdsFolder { get; set; } = "";
    public string Pin { get; set; } = "1234";

    static string FilePath => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.ApplicationData), "KidsTV", "settings.json");

    public static Settings Load()
    {
        if (!File.Exists(FilePath)) return new();
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (JsonException) { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        var temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this));
        File.Move(temp, FilePath, overwrite: true);
    }
}

// What should be on screen: a file, and the wall-clock moment it started.
public record Airing(string Path, DateTime Start);

public static class Schedule
{
    static readonly string[] Video = { ".mp4", ".mkv", ".avi", ".mov", ".wmv", ".mpg", ".mpeg", ".m4v", ".webm", ".flv", ".vob" };

    static readonly EnumerationOptions ScanOptions = new() { RecurseSubdirectories = true, IgnoreInaccessible = true };

    // Includes season subfolders; "Episode 2" sorts before "Episode 10".
    public static List<string> Files(string folder) => string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder) ? new() :
        Directory.EnumerateFiles(folder, "*", ScanOptions)
            .Where(f => Video.Contains(Path.GetExtension(f).ToLowerInvariant()))
            .OrderBy(f => Regex.Replace(f, @"\d+", m => m.Value.PadLeft(10, '0')), StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static Airing? Now(Settings s, IReadOnlyDictionary<string, TimeSpan> lengths, DateTime now)
    {
        var gapStart = now.Date;
        foreach (var p in s.Programmes.Where(p => p.AirsOn(now)))
        {
            if (!Programme.TryParseTime(p.Start, out var from) || !Programme.TryParseTime(p.End, out var to) || to <= from || p.EpisodesPerDay < 1)
                continue;
            var start = now.Date + from.ToTimeSpan();
            var end = now.Date + to.ToTimeSpan();
            if (now < start) continue;

            var files = Files(p.Folder).Where(f => lengths.TryGetValue(f, out var len) && len > TimeSpan.Zero).ToList();
            var t = start;
            if (files.Count > 0)
            {
                // Count earlier air days, so nothing is skipped if the PC was off today.
                int day = 0;
                for (var d = p.FirstAired.Date; d < now.Date; d = d.AddDays(1))
                    if (p.AirsOn(d)) day++;

                for (int i = 0; i < p.EpisodesPerDay && t < end; i++)
                {
                    var file = files[(int)(((long)day * p.EpisodesPerDay + i) % files.Count)];
                    if (now < end && now < t + lengths[file]) return new(file, t);
                    t += lengths[file];
                }
            }
            var finished = t < end ? t : end;
            if (finished <= now && finished > gapStart) gapStart = finished;
        }

        // Nothing scheduled: loop the ads.
        var ads = Files(s.AdsFolder).Where(f => lengths.TryGetValue(f, out var len) && len > TimeSpan.Zero).ToList();
        long total = ads.Sum(a => lengths[a].Ticks);
        if (total == 0) return null;
        long into = (now - gapStart).Ticks % total;
        foreach (var ad in ads)
        {
            if (into < lengths[ad].Ticks) return new(ad, now.AddTicks(-into));
            into -= lengths[ad].Ticks;
        }
        return null;
    }
}
