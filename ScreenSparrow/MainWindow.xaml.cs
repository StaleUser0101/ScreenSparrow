using ScreenRecorderLib;
using ScreenSparrow.Core;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using Forms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace ScreenSparrow;

public partial class MainWindow : Window
{
    private enum Phase { Idle, Countdown, Recording, Paused, Saving }
    private Phase _phase;
    private Preferences _prefs = PreferencesStore.Load();
    private readonly RecordingService _recording = new();
    private readonly Stopwatch _stopwatch = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
    private CancellationTokenSource? _countdown;
    private CountdownWindow? _countdownWindow;
    private Forms.NotifyIcon? _tray;
    private Forms.ToolStripMenuItem? _trayStart;
    private Forms.ToolStripMenuItem? _trayPause;
    private Forms.ToolStripMenuItem? _trayStop;
    private Drawing.Icon? _idleIcon;
    private Drawing.Icon? _recordIcon;
    private HwndSource? _source;
    private bool _wantExit;
    private bool _hotkey1Registered;
    private bool _hotkey2Registered;
    // Saved physical desktop position, only when ScreenSparrow is moved off the capture screen.
    private Drawing.Point? _positionBeforeRecording;

    private const int WmHotkey = 0x0312;
    private const int StartHotkey = 0x4A01;
    private const int PauseHotkey = 0x4A02;
    private const uint ModCtrlAlt = 0x0002 | 0x0001;
    private const uint VkR = 0x52;
    private const uint VkP = 0x50;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoZOrder = 0x0004;
    private const uint SwpNoActivate = 0x0010;

    [StructLayout(LayoutKind.Sequential)]
    private struct WinRect
    {
        public int Left, Top, Right, Bottom;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hWnd, out WinRect rect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter,
        int x, int y, int cx, int cy, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public MainWindow()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => { TimerText.Text = _stopwatch.Elapsed.ToString(@"hh\:mm\:ss"); UpdateTrayText(); };
        _recording.Completed += (path, report) => Dispatcher.BeginInvoke(() => FinishRecording(path, report));
        _recording.Failed += error => Dispatcher.BeginInvoke(() => RecordingFailed(error));
        _recording.StatusChanged += status => Dispatcher.BeginInvoke(() =>
        {
            if (status == RecorderStatus.Recording && _phase == Phase.Countdown) SetPhase(Phase.Recording);
            else if (status == RecorderStatus.Finishing && _phase != Phase.Idle) SetPhase(Phase.Saving);
        });
        RefreshSourceList();
        SelectAudio();
        RefreshSummary();
        SetPhase(Phase.Idle);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Assets");
            _idleIcon = new Drawing.Icon(Path.Combine(path, "tray-idle.ico"));
            _recordIcon = new Drawing.Icon(Path.Combine(path, "tray-recording.ico"));
            _tray = new Forms.NotifyIcon { Icon = _idleIcon, Text = "ScreenSparrow — ready", Visible = true };
            var menu = new Forms.ContextMenuStrip();
            _trayStart = new Forms.ToolStripMenuItem("Start Recording", null, (_, _) => Dispatcher.BeginInvoke(() => _ = StartRecordingAsync()))
                { ShortcutKeyDisplayString = "Ctrl+Alt+R" };
            _trayPause = new Forms.ToolStripMenuItem("Pause / Resume", null, (_, _) => Dispatcher.BeginInvoke(TogglePause))
                { ShortcutKeyDisplayString = "Ctrl+Alt+P" };
            _trayStop = new Forms.ToolStripMenuItem("Stop Recording", null, (_, _) => Dispatcher.BeginInvoke(StopRecording))
                { ShortcutKeyDisplayString = "Ctrl+Alt+R" };
            menu.Items.AddRange([
                _trayStart, _trayPause, _trayStop,
                new Forms.ToolStripSeparator(),
                new Forms.ToolStripMenuItem("Open Recordings Folder", null, (_, _) => Dispatcher.BeginInvoke(OpenFolder)),
                new Forms.ToolStripMenuItem("Hotkeys", null, (_, _) => Dispatcher.BeginInvoke(ShowHotkeys)),
                new Forms.ToolStripMenuItem("Show ScreenSparrow", null, (_, _) => Dispatcher.BeginInvoke(ShowWindow)),
                new Forms.ToolStripMenuItem("Exit", null, (_, _) => Dispatcher.BeginInvoke(ExitFromTray))
            ]);
            _tray.ContextMenuStrip = menu;
            _tray.DoubleClick += (_, _) => Dispatcher.BeginInvoke(ShowWindow);
            SetPhase(Phase.Idle);
            Dispatcher.BeginInvoke(new Action(ReviewPendingRecordings), DispatcherPriority.ContextIdle);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, "The tray icon could not be initialized: " + ex.Message,
                "ScreenSparrow", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Window_SourceInitialized(object? sender, EventArgs e)
    {
        _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _source?.AddHook(HotkeyHook);
        var hwnd = new WindowInteropHelper(this).Handle;
        _hotkey1Registered = RegisterHotKey(hwnd, StartHotkey, ModCtrlAlt, VkR);
        _hotkey2Registered = RegisterHotKey(hwnd, PauseHotkey, ModCtrlAlt, VkP);
        if (!_hotkey1Registered || !_hotkey2Registered)
            StatusText.Text = "One or more recording shortcuts are used by another app.";
    }

    private IntPtr HotkeyHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey)
        {
            if (wParam.ToInt32() == StartHotkey)
            {
                if (_phase == Phase.Idle) _ = StartRecordingAsync();
                else if (_phase == Phase.Countdown) _countdown?.Cancel();
                else if (_phase is Phase.Recording or Phase.Paused) StopRecording();
                handled = true;
            }
            else if (wParam.ToInt32() == PauseHotkey)
            {
                TogglePause();
                handled = true;
            }
        }
        return IntPtr.Zero;
    }

    private void RefreshSourceList()
    {
        var previouslySelected = (SourceCombo.SelectedItem as CaptureChoice)?.Id ?? _prefs.LastSourceId;
        try
        {
            var choices = CaptureCatalog.GetChoices();
            SourceCombo.ItemsSource = choices;
            SourceCombo.SelectedItem = choices.FirstOrDefault(x => x.Id == previouslySelected) ?? choices.FirstOrDefault();
            if (choices.Count == 0) StatusText.Text = "No screens or application windows were detected.";
        }
        catch (Exception ex) { StatusText.Text = "Couldn't load screens: " + ex.Message; }
    }

    private void SelectAudio()
    {
        foreach (var item in AudioCombo.Items.OfType<ComboBoxItem>())
            if ((string)item.Tag == _prefs.AudioMode) { AudioCombo.SelectedItem = item; return; }
        AudioCombo.SelectedIndex = 0;
    }

    private void RefreshSummary()
    {
        QualityText.Text = $"1080p  ·  {_prefs.Quality} Quality  ·  MP4";
        FolderText.Text = "Saved to: " + _prefs.DestinationFolder;
        FolderText.ToolTip = _prefs.DestinationFolder;
    }

    private void SetPhase(Phase phase)
    {
        _phase = phase;
        SourceCombo.IsEnabled = phase == Phase.Idle;
        AudioCombo.IsEnabled = phase == Phase.Idle;
        SettingsMenuItem.IsEnabled = phase == Phase.Idle;
        StartButton.IsEnabled = phase == Phase.Idle && SourceCombo.SelectedItem is not null;
        StartButton.Visibility = phase == Phase.Idle ? Visibility.Visible : Visibility.Collapsed;
        RecordingActionPanel.Visibility = phase is Phase.Recording or Phase.Paused ? Visibility.Visible : Visibility.Collapsed;
        PauseButton.Visibility = phase is Phase.Recording or Phase.Paused ? Visibility.Visible : Visibility.Collapsed;
        PauseButton.Content = phase == Phase.Paused ? "Resume" : "Pause";
        StopButton.Visibility = phase is Phase.Recording or Phase.Paused ? Visibility.Visible : Visibility.Collapsed;
        OpenFolderButton.Visibility = phase == Phase.Idle ? Visibility.Visible : Visibility.Collapsed;
        StatusText.Text = phase switch
        {
            Phase.Countdown => "Preparing to record…",
            Phase.Recording => "● Recording — use tray icon or Ctrl + Alt + R to stop",
            Phase.Paused => "Paused",
            Phase.Saving => "Saving your recording…",
            _ => "Ready to record"
        };
        if (_trayStart is not null) _trayStart.Enabled = phase == Phase.Idle;
        if (_trayPause is not null) { _trayPause.Enabled = phase is Phase.Recording or Phase.Paused; _trayPause.Text = phase == Phase.Paused ? "Resume Recording" : "Pause Recording"; }
        if (_trayStop is not null) _trayStop.Enabled = phase is Phase.Recording or Phase.Paused;
        if (_tray is not null) _tray.Icon = phase is Phase.Recording or Phase.Paused or Phase.Saving ? _recordIcon : _idleIcon;
        UpdateTrayText();
    }

    private void UpdateTrayText()
    {
        if (_tray is null) return;
        _tray.Text = _phase switch
        {
            Phase.Recording => "ScreenSparrow — Recording " + _stopwatch.Elapsed.ToString(@"hh\:mm\:ss"),
            Phase.Paused => "ScreenSparrow — Paused",
            Phase.Saving => "ScreenSparrow — Saving",
            Phase.Countdown => "ScreenSparrow — Starting",
            _ => "ScreenSparrow — Ready"
        };
    }

    // Keep the recorder out of the video, but keep its Stop/Pause buttons accessible
    // on a second display. Screen coordinates here are Win32/WinForms desktop pixels,
    // not WPF device-independent units (important for mixed-DPI monitor setups).
    private void ArrangeWindowForRecording(CaptureChoice selected)
    {
        _positionBeforeRecording = null;
        var screens = Forms.Screen.AllScreens;
        if (screens.Length < 2)
        {
            Hide();
            return;
        }

        var hwnd = new WindowInteropHelper(this).Handle;
        // If a selected display cannot be mapped to a Windows screen, hiding is
        // safer than accidentally putting ScreenSparrow into the recorded video.
        Forms.Screen? capturedScreen;
        if (selected.IsWindow)
        {
            if (!long.TryParse(selected.Identifier, out var handleValue) || handleValue == 0)
            {
                Hide();
                return;
            }
            capturedScreen = Forms.Screen.FromHandle(new IntPtr(handleValue));
        }
        else
        {
            capturedScreen = screens.FirstOrDefault(screen =>
                string.Equals(screen.DeviceName, selected.Identifier, StringComparison.OrdinalIgnoreCase));
        }

        if (capturedScreen is null || hwnd == IntPtr.Zero || WindowState != WindowState.Normal)
        {
            Hide();
            return;
        }

        // The window is already on another monitor: keep its current position.
        var currentScreen = Forms.Screen.FromHandle(hwnd);
        if (!SameScreen(currentScreen, capturedScreen)) return;

        // Prefer the primary screen if it is not being recorded, otherwise pick
        // the first available screen that's different from the recording target.
        var otherScreen = screens.FirstOrDefault(screen =>
                              screen.Primary && !SameScreen(screen, capturedScreen))
                          ?? screens.FirstOrDefault(screen => !SameScreen(screen, capturedScreen));
        if (otherScreen is null || !GetWindowRect(hwnd, out var bounds))
        {
            Hide();
            return;
        }

        var width = bounds.Right - bounds.Left;
        var height = bounds.Bottom - bounds.Top;
        var work = otherScreen.WorkingArea;
        if (width <= 0 || height <= 0 || width > work.Width || height > work.Height)
        {
            Hide();
            return;
        }

        // Center in the available desktop area (not behind the Windows taskbar).
        var x = work.Left + (work.Width - width) / 2;
        var y = work.Top + (work.Height - height) / 2;
        if (SetWindowPos(hwnd, IntPtr.Zero, x, y, 0, 0,
                SwpNoSize | SwpNoZOrder | SwpNoActivate))
        {
            _positionBeforeRecording = new Drawing.Point(bounds.Left, bounds.Top);
            return;
        }

        Hide(); // Safe fallback if Windows refuses to move the window.
    }

    private static bool SameScreen(Forms.Screen left, Forms.Screen right) =>
        string.Equals(left.DeviceName, right.DeviceName, StringComparison.OrdinalIgnoreCase);

    private void RestoreWindowPosition()
    {
        var original = _positionBeforeRecording;
        _positionBeforeRecording = null;
        if (original is not { } position) return;

        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero || !GetWindowRect(hwnd, out var current)) return;

        // If the old monitor was unplugged, leave the window on its current
        // connected monitor rather than restoring it to an inaccessible location.
        var originalBounds = new Drawing.Rectangle(position.X, position.Y,
            current.Right - current.Left, current.Bottom - current.Top);
        if (!Forms.Screen.AllScreens.Any(screen =>
                screen.WorkingArea.IntersectsWith(originalBounds))) return;

        SetWindowPos(hwnd, IntPtr.Zero, position.X, position.Y, 0, 0,
            SwpNoSize | SwpNoZOrder | SwpNoActivate);
    }

    private async Task StartRecordingAsync()
    {
        if (_phase != Phase.Idle) return;
        if (SourceCombo.SelectedItem is not CaptureChoice selected)
        {
            System.Windows.MessageBox.Show(this, "Choose a screen or application window first.", "ScreenSparrow");
            return;
        }
        try
        {
            if (!Directory.Exists(_prefs.DestinationFolder)) Directory.CreateDirectory(_prefs.DestinationFolder);
            _countdown = new CancellationTokenSource();
            AudioStatusText.Visibility = Visibility.Collapsed;
            AudioStatusText.ToolTip = null;
            SetPhase(Phase.Countdown);
            ArrangeWindowForRecording(selected); // Hide on one screen; otherwise use an uncaptured screen.
            if (_prefs.Countdown)
            {
                _countdownWindow = new CountdownWindow(selected);
                _countdownWindow.Show();
                for (var seconds = 3; seconds > 0; seconds--)
                {
                    _countdown.Token.ThrowIfCancellationRequested();
                    _countdownWindow.SetNumber(seconds);
                    if (_tray is not null) _tray.Text = $"ScreenSparrow — Starting in {seconds}s";
                    await Task.Delay(1000, _countdown.Token);
                }
                CloseCountdownWindow();
                // Give the Windows compositor a brief chance to remove the overlay
                // before the very first recorded frame.
                await Task.Delay(200, _countdown.Token);
            }
            _recording.Start(selected, _prefs);
            _stopwatch.Restart();
            _timer.Start();
            SetPhase(Phase.Recording);
        }
        catch (OperationCanceledException) { SetPhase(Phase.Idle); if (_wantExit) Close(); else ShowWindow(); }
        catch (Exception ex)
        {
            _timer.Stop(); _stopwatch.Reset();
            SetPhase(Phase.Idle);
            ShowWindow();
            System.Windows.MessageBox.Show(this, ex.Message, "Couldn't start recording", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { CloseCountdownWindow(); _countdown?.Dispose(); _countdown = null; }
    }

    private void CloseCountdownWindow()
    {
        if (_countdownWindow is null) return;
        _countdownWindow.Close();
        _countdownWindow = null;
    }

    private void StopRecording()
    {
        if (_phase == Phase.Countdown) { _countdown?.Cancel(); return; }
        if (_phase is not (Phase.Recording or Phase.Paused)) return;
        try
        {
            SetPhase(Phase.Saving);
            _timer.Stop();
            _stopwatch.Stop();
            _recording.Stop();
        }
        catch (Exception ex) { RecordingFailed("Unable to stop: " + ex.Message); }
    }

    private void TogglePause()
    {
        try
        {
            if (_phase == Phase.Recording)
            {
                _recording.Pause(); _stopwatch.Stop(); SetPhase(Phase.Paused);
            }
            else if (_phase == Phase.Paused)
            {
                _recording.Resume(); _stopwatch.Start(); SetPhase(Phase.Recording);
            }
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "Unable to pause or resume", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void FinishRecording(string path, AudioCaptureReport audio)
    {
        _timer.Stop(); _stopwatch.Stop(); SetPhase(Phase.Idle);
        ShowWindow();
        StatusText.Text = "Saved: " + Path.GetFileName(path);
        if (audio.SystemAudioRequested)
        {
            // The diagnostics summarize signal reported by the recorder. It does not
            // inspect the finished MP4 or guarantee the audio track plays correctly.
            var message = audio.ActivityDescription + "  Output: " + audio.PlaybackDeviceName;
            // Keep the summary compact; expose the original detailed diagnostic
            // in a tooltip instead of allowing it to wrap over the bottom buttons.
            var summary = audio.SystemAudioPackets == 0
                ? "Audio status unavailable"
                : audio.SystemAudioActivePackets == 0
                    ? "No system audio detected"
                    : "System audio detected";
            AudioStatusText.Text = summary + " · " + audio.PlaybackDeviceName;
            AudioStatusText.ToolTip = message;
            AudioStatusText.Visibility = Visibility.Visible;
            if (audio.SystemAudioPackets > 0 && audio.SystemAudioActivePackets == 0)
                System.Windows.MessageBox.Show(this,
                    "ScreenSparrow did not detect system-audio activity in this recording.\n\n" +
                    "If sound was playing, verify the MP4 before sharing it and check the playback device in Settings.\n\n" +
                    "Output selected: " + audio.PlaybackDeviceName,
                    "Check recording audio", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        else { AudioStatusText.Visibility = Visibility.Collapsed; AudioStatusText.ToolTip = null; }
        if (_prefs.OpenFolderAfterRecording) OpenFolder();
        if (_wantExit) Close();
    }

    private void RecordingFailed(string error)
    {
        _timer.Stop(); _stopwatch.Stop(); SetPhase(Phase.Idle);
        ShowWindow();
        System.Windows.MessageBox.Show(this, error, "ScreenSparrow — Recording issue", MessageBoxButton.OK, MessageBoxImage.Warning);
        if (_wantExit) Close();
    }

    private void ShowWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        // Tray double-clicks during a recording must not move ScreenSparrow back
        // onto the captured monitor. Restore only after the recording has ended.
        if (_phase == Phase.Idle) RestoreWindowPosition();
        Activate();
    }

    private void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(_prefs.DestinationFolder);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_prefs.DestinationFolder}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(this, ex.Message, "Cannot open folder"); }
    }

    private void Hotkeys_Click(object sender, RoutedEventArgs e) => ShowHotkeys();

    private void ShowHotkeys()
    {
        var help = new HotkeysWindow(_hotkey1Registered && _hotkey2Registered) { Owner = this };
        help.ShowDialog();
    }

    private void ReviewPendingRecordings()
    {
        if (_phase != Phase.Idle) return;
        try
        {
            if (RecordingRecovery.FindPending(_prefs.DestinationFolder).Count == 0)
            {
                RecordingRecovery.CleanupEmpty(_prefs.DestinationFolder);
                return;
            }
            var review = new RecoveryWindow(_prefs.DestinationFolder) { Owner = this };
            review.ShowDialog();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this,
                "ScreenSparrow couldn't inspect the unfinished recordings folder. No recordings were deleted.\n\n" + ex.Message,
                "Recording recovery", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        if (_phase != Phase.Idle) return;
        var editor = new SettingsWindow(_prefs) { Owner = this };
        if (editor.ShowDialog() == true)
        {
            _prefs = editor.Result;
            try { PreferencesStore.Save(_prefs); }
            catch (Exception ex) { System.Windows.MessageBox.Show(this, "Settings could not be saved: " + ex.Message); }
            RefreshSummary();
            Dispatcher.BeginInvoke(new Action(ReviewPendingRecordings), DispatcherPriority.ContextIdle);
        }
    }

    private void Window_Closing(object? sender, CancelEventArgs e)
    {
        if (_phase is Phase.Countdown or Phase.Recording or Phase.Paused or Phase.Saving)
        {
            e.Cancel = true;
            if (_phase == Phase.Saving) { _wantExit = true; return; }
            var answer = System.Windows.MessageBox.Show(this, "Stop and save the current recording before exiting?",
                "ScreenSparrow", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (answer == MessageBoxResult.Yes) { _wantExit = true; StopRecording(); }
            return;
        }
        var hwnd = new WindowInteropHelper(this).Handle;
        if (_hotkey1Registered) UnregisterHotKey(hwnd, StartHotkey);
        if (_hotkey2Registered) UnregisterHotKey(hwnd, PauseHotkey);
        _source?.RemoveHook(HotkeyHook);
        if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); }
        _idleIcon?.Dispose(); _recordIcon?.Dispose();
        _recording.Dispose();
        RecordingRecovery.CleanupEmpty(_prefs.DestinationFolder);
    }

    private void ExitFromTray() => Close();
    private void FileExit_Click(object sender, RoutedEventArgs e) => Close();
    private void Start_Click(object sender, RoutedEventArgs e) => _ = StartRecordingAsync();
    private void Stop_Click(object sender, RoutedEventArgs e) => StopRecording();
    private void Pause_Click(object sender, RoutedEventArgs e) => TogglePause();
    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshSourceList();
    private void Folder_Click(object sender, RoutedEventArgs e) => OpenFolder();
    private void SourceCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (SourceCombo.SelectedItem is CaptureChoice choice)
        {
            _prefs.LastSourceId = choice.Id;
            try { PreferencesStore.Save(_prefs); } catch { /* Non-critical preference save. */ }
        }
        if (StartButton is not null) StartButton.IsEnabled = _phase == Phase.Idle && SourceCombo.SelectedItem is not null;
    }
    private void AudioCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (AudioCombo.SelectedItem is ComboBoxItem item)
        {
            _prefs.AudioMode = (string)item.Tag;
            try { PreferencesStore.Save(_prefs); } catch { /* Non-critical preference save. */ }
        }
    }
}
