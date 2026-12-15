using System.Globalization;

namespace SampleAudition.Core.Listing;

/// <summary>Text shown in the sample list's columns.</summary>
public static class DisplayFormat
{
    private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

    /// <summary>"0:02.35" for short samples, "1:05:12" for anything an hour or longer.</summary>
    public static string Duration(TimeSpan? duration)
    {
        if (duration is not { } d) return "";
        if (d.TotalHours >= 1) return d.ToString(@"h\:mm\:ss", Culture);
        // Round to hundredths first so 59.999s becomes 1:00.00, not 0:60.00.
        var rounded = TimeSpan.FromMilliseconds(Math.Round(d.TotalMilliseconds / 10) * 10);
        return $"{(int)rounded.TotalMinutes}:{rounded.Seconds:00}.{rounded.Milliseconds / 10:00}";
    }

    /// <summary>"44.1 kHz", "48 kHz".</summary>
    public static string SampleRate(int? hz) =>
        hz is { } v ? (v / 1000.0).ToString("0.###", Culture) + " kHz" : "";

    public static string BitDepth(int? bits) => bits is { } b ? $"{b}-bit" : "";

    public static string Channels(int? channels) => channels switch
    {
        null => "",
        1 => "Mono",
        2 => "Stereo",
        var n => $"{n} ch",
    };

    public static string Bpm(double? bpm) => bpm is { } b ? b.ToString("0.##", Culture) : "";

    /// <summary>"512 B", "1.2 KB", "34.5 MB".</summary>
    public static string FileSize(long? bytes)
    {
        if (bytes is not { } b) return "";
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double size = b;
        int unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }
        return unit == 0 ? $"{b} B" : size.ToString(size < 10 ? "0.0" : "0", Culture) + " " + units[unit];
    }
}
