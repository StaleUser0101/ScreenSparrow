using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using ScreenSparrow.Core;
using Forms = System.Windows.Forms;

namespace ScreenSparrow;

public partial class CountdownWindow : Window
{
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoZOrder = 0x0004;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y,
        int width, int height, uint flags);

    public CountdownWindow(CaptureChoice source)
    {
        InitializeComponent();
        var screen = FindScreen(source);
        SourceInitialized += (_, _) =>
        {
            // Windows Forms screen bounds are physical pixels. SetWindowPos uses the
            // same coordinate space, even with mixed-DPI external monitors.
            var hwnd = new WindowInteropHelper(this).Handle;
            var scale = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformToDevice;
            var width = (int)Math.Round(Width * (scale?.M11 ?? 1.0));
            var height = (int)Math.Round(Height * (scale?.M22 ?? 1.0));
            var x = screen.Bounds.Left + (screen.Bounds.Width - width) / 2;
            var y = screen.Bounds.Top + (screen.Bounds.Height - height) / 2;
            SetWindowPos(hwnd, IntPtr.Zero, x, y, width, height, SwpNoActivate | SwpNoZOrder);
        };
    }

    public void SetNumber(int seconds) => NumberText.Text = seconds.ToString();

    private static Forms.Screen FindScreen(CaptureChoice source)
    {
        if (!source.IsWindow)
            return Forms.Screen.AllScreens.FirstOrDefault(x =>
                string.Equals(x.DeviceName, source.Identifier, StringComparison.OrdinalIgnoreCase))
                ?? Forms.Screen.PrimaryScreen!;
        if (long.TryParse(source.Identifier, out var handle))
            return Forms.Screen.FromHandle(new IntPtr(handle));
        return Forms.Screen.PrimaryScreen!;
    }
}
