using ScreenRecorderLib;

namespace ScreenSparrow.Core;

public sealed record AudioDeviceChoice(string Id, string DisplayName, bool IsDefault)
{
    public override string ToString() => DisplayName;
}

public static class AudioDeviceCatalog
{
    public const string AutomaticId = "";

    public static IReadOnlyList<AudioDeviceChoice> GetPlaybackDevices()
    {
        var result = new List<AudioDeviceChoice> {
            new(AutomaticId, "Use Windows default (recommended)", false)
        };
        result.AddRange(Recorder.GetSystemAudioLoopbackDevices()
            .Select(x => new AudioDeviceChoice(x.DeviceName,
                (string.IsNullOrWhiteSpace(x.FriendlyName) ? "Unnamed audio output" : x.FriendlyName)
                  + (x.IsDefaultDevice ? "  [Windows default]" : ""), x.IsDefaultDevice)));
        return result;
    }

    public static string GetStatusReport(string selectedDeviceId)
    {
        var lines = new List<string> {
            "ScreenSparrow — Playback device diagnostics",
            "Generated: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
            "System audio selection: " + (string.IsNullOrWhiteSpace(selectedDeviceId) ? "Windows default (automatic)" : "Explicit device"),
            ""
        };
        try
        {
            var devices = Recorder.GetSystemAudioLoopbackDevices();
            lines.Add("Playback devices (Windows API): " + devices.Count);
            foreach (var d in devices)
            {
                var flags = new List<string>();
                if (d.IsDefaultDevice) flags.Add("default");
                if (d.DeviceName == selectedDeviceId) flags.Add("selected override");
                lines.Add("- " + d.FriendlyName + (flags.Count > 0 ? " [" + string.Join(", ", flags) + "]" : ""));
                lines.Add("  Endpoint ID: " + d.DeviceName);
            }
            if (!devices.Any(x => x.IsDefaultDevice)) lines.Add("WARNING: No default playback endpoint was reported.");
            if (selectedDeviceId.Length > 0 && !devices.Any(x => x.DeviceName == selectedDeviceId))
                lines.Add("WARNING: The configured playback endpoint is not currently connected.");
        }
        catch (Exception ex) { lines.Add("Device enumeration failed: " + ex.Message); }
        return string.Join(Environment.NewLine, lines);
    }
}
