using System.IO;
using System.Text.Json;

namespace ScreenSparrow.Core;

public sealed class Preferences
{
    // Use the Windows Videos known folder (also works when Windows redirects it).
    public string DestinationFolder { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "ScreenSparrow");
    public string AudioMode { get; set; } = "Both";
    // Empty means follow the Windows default playback device at the start of each recording.
    public string SystemAudioDeviceId { get; set; } = "";
    public string Quality { get; set; } = "Standard";
    public string FitMode { get; set; } = "Fit";
    public bool IncludeCursor { get; set; } = true;
    public bool HighlightClicks { get; set; }
    // Default to GPU encoding for new profiles; retain saved choices on upgrades.
    public bool HardwareEncoding { get; set; } = true;
    public int SettingsVersion { get; set; } = 4;
    public bool Countdown { get; set; } = true;
    public bool OpenFolderAfterRecording { get; set; }
    public double SystemVolume { get; set; } = 0.75;
    public double MicrophoneVolume { get; set; } = 2.0;
    public string LastSourceId { get; set; } = "";

    public Preferences Clone() => (Preferences)MemberwiseClone();
}

public static class PreferencesStore
{
    private static readonly string StorePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ScreenSparrow", "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static Preferences Load()
    {
        try
        {
            if (!File.Exists(StorePath)) return new Preferences();
            var json = File.ReadAllText(StorePath);
            var prefs = JsonSerializer.Deserialize<Preferences>(json) ?? new Preferences();
            using var document = JsonDocument.Parse(json);
            if (!document.RootElement.TryGetProperty(nameof(Preferences.SettingsVersion), out var version)
                || version.ValueKind != JsonValueKind.Number || version.GetInt32() < 2)
            {
                // v0.1.1 enabled hardware encoding by default and failed on some PCs.
                // Migrate its preferences once to the known-working software default.
                // After migration, explicitly enabled hardware encoding is respected.
                prefs.HardwareEncoding = false;
                prefs.SettingsVersion = 2;
                try { Save(prefs); } catch { /* The migrated values still apply this session. */ }
            }
            if (prefs.SettingsVersion < 3)
            {
                // v0.1.5 changes ONLY the old default recording quality and mix levels.
                // Preserve deliberately different levels and Standard/Maximum selections.
                // (An old explicit High selection cannot be distinguished from the old default.)
                if (prefs.Quality == "High") prefs.Quality = "Standard";
                if (Math.Abs(prefs.SystemVolume - 1.0) < 0.0001) prefs.SystemVolume = 0.75;
                if (Math.Abs(prefs.MicrophoneVolume - 1.0) < 0.0001) prefs.MicrophoneVolume = 2.0;
                prefs.SettingsVersion = 3;
                try { Save(prefs); } catch { /* Use migrated values for this session. */ }
            }
            if (prefs.SettingsVersion < 4)
            {
                // v0.1.7 changed the default destination from Videos\Screen Recordings
                // to Videos\ScreenSparrow. Only migrate the old DEFAULT folder; an
                // user-selected custom folder must remain untouched.
                var videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                var previousDefault = Path.Combine(videos, "Screen Recordings");
                if (IsSameDirectory(prefs.DestinationFolder, previousDefault))
                    prefs.DestinationFolder = Path.Combine(videos, "ScreenSparrow");
                prefs.SettingsVersion = 4;
                try { Save(prefs); } catch { /* In-memory migration still applies. */ }
            }
            return prefs;
        }
        catch (Exception)
        {
            // Invalid settings should not block recording. Defaults are safer.
            return new Preferences();
        }
    }

    private static bool IsSameDirectory(string? first, string second)
    {
        if (string.IsNullOrWhiteSpace(first)) return false;
        try
        {
            return string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(first)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)),
                StringComparison.OrdinalIgnoreCase);
        }
        catch (ArgumentException) { return false; }
        catch (NotSupportedException) { return false; }
    }

    public static void Save(Preferences prefs)
    {
        var dir = Path.GetDirectoryName(StorePath)!;
        Directory.CreateDirectory(dir);
        var tmp = StorePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(prefs, JsonOptions));
        File.Move(tmp, StorePath, true);
    }
}
