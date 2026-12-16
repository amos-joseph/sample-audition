using System.Text.Json;
using System.Text.Json.Serialization;

namespace SampleAudition.Core.Settings;

public sealed class WindowPlacement
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public bool Maximized { get; set; }
}

public sealed class AppSettings
{
    /// <summary>The folder that was open when the app last closed.</summary>
    public string? LastFolder { get; set; }

    public double Volume { get; set; } = 0.8;
    public bool Loop { get; set; }

    public WindowPlacement? Window { get; set; }
    public double? TreeWidth { get; set; }
    public double? WaveformHeight { get; set; }

    /// <summary>List column widths keyed by column name.</summary>
    public Dictionary<string, double> ColumnWidths { get; set; } = [];

    public string? SortColumn { get; set; }
    public bool SortDescending { get; set; }
}

/// <summary>Loads and saves <see cref="AppSettings"/> as JSON. Never throws on a missing or corrupt file.</summary>
public sealed class SettingsStore(string filePath)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string FilePath { get; } = filePath;

    /// <summary>
    /// Windows: %AppData%\SampleAudition\settings.json.
    /// macOS: ~/Library/Application Support/SampleAudition/settings.json (.NET's ApplicationData is ~/.config there).
    /// </summary>
    public static SettingsStore CreateDefault()
    {
        string baseFolder = OperatingSystem.IsMacOS()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "Application Support")
            : Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return new(Path.Combine(baseFolder, "SampleAudition", "settings.json"));
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath)) return new AppSettings();
            using var stream = File.OpenRead(FilePath);
            return JsonSerializer.Deserialize<AppSettings>(stream, JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AppSettings();
        }
    }

    /// <summary>Writes to a temp file then swaps it in, so a crash mid-save can't corrupt settings.</summary>
    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        string temp = FilePath + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, JsonOptions));
        File.Move(temp, FilePath, overwrite: true);
    }
}
