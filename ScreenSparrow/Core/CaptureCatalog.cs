using ScreenRecorderLib;

namespace ScreenSparrow.Core;

public sealed record CaptureChoice(string Id, string DisplayName, bool IsWindow, string Identifier)
{
    public override string ToString() => DisplayName;
}

public static class CaptureCatalog
{
    public static List<CaptureChoice> GetChoices()
    {
        var choices = new List<CaptureChoice>();
        var number = 0;
        foreach (var display in Recorder.GetDisplays())
        {
            number++;
            var label = string.IsNullOrWhiteSpace(display.FriendlyName)
                ? $"Screen {number}"
                : $"Screen {number} — {display.FriendlyName}";
            choices.Add(new CaptureChoice($"display:{display.DeviceName}", label, false, display.DeviceName));
        }

        foreach (var window in Recorder.GetWindows())
        {
            if (window.Pid == Environment.ProcessId ||
                !window.IsValidWindow() || window.IsMinmimized() ||
                string.IsNullOrWhiteSpace(window.Title)) continue;

            var title = window.Title.Trim();
            if (title.Length > 90) title = title[..87] + "…";
            var handle = window.Handle.ToInt64().ToString();
            choices.Add(new CaptureChoice($"window:{handle}", $"Window — {title}", true, handle));
        }

        return choices;
    }

    public static RecordingSourceBase Resolve(CaptureChoice choice, bool includeCursor)
    {
        if (choice.IsWindow)
        {
            if (!long.TryParse(choice.Identifier, out var handleValue))
                throw new InvalidOperationException("The selected window is no longer available.");
            var handle = new IntPtr(handleValue);
            var window = Recorder.GetWindows().FirstOrDefault(w => w.Handle == handle && w.IsValidWindow() && !w.IsMinmimized());
            if (window is null)
                throw new InvalidOperationException("That application window closed or was minimized. Choose it again.");
            return new WindowRecordingSource(handle)
            {
                IsCursorCaptureEnabled = includeCursor,
                AnchorPoint = Anchor.Center
            };
        }

        if (!Recorder.GetDisplays().Any(d => d.DeviceName == choice.Identifier))
            throw new InvalidOperationException("That screen is no longer connected. Choose another screen.");

        return new DisplayRecordingSource(choice.Identifier)
        {
            RecorderApi = RecorderApi.WindowsGraphicsCapture,
            IsCursorCaptureEnabled = includeCursor,
            AnchorPoint = Anchor.Center
        };
    }
}
