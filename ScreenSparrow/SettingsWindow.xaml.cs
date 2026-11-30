using System.Windows;
using System.Windows.Controls;
using ScreenSparrow.Core;
using Forms = System.Windows.Forms;

namespace ScreenSparrow;

public partial class SettingsWindow : Window
{
    public Preferences Result { get; private set; }

    public SettingsWindow(Preferences existing)
    {
        InitializeComponent();
        Result = existing.Clone();
        try
        {
            var choices = AudioDeviceCatalog.GetPlaybackDevices();
            PlaybackCombo.ItemsSource = choices;
            PlaybackCombo.SelectedItem = choices.FirstOrDefault(x => x.Id == existing.SystemAudioDeviceId)
                ?? choices[0];
        }
        catch (Exception ex)
        {
            PlaybackCombo.ItemsSource = new[] { new AudioDeviceChoice("", "Audio devices unavailable: " + ex.Message, false) };
            PlaybackCombo.SelectedIndex = 0;
        }
        SelectTag(QualityCombo, existing.Quality);
        SelectTag(FitCombo, existing.FitMode);
        CursorCheck.IsChecked = existing.IncludeCursor;
        ClickCheck.IsChecked = existing.HighlightClicks;
        HardwareCheck.IsChecked = existing.HardwareEncoding;
        CountdownCheck.IsChecked = existing.Countdown;
        OpenFolderCheck.IsChecked = existing.OpenFolderAfterRecording;
        FolderBox.Text = existing.DestinationFolder;
        SystemVolumeSlider.Value = existing.SystemVolume;
        MicrophoneVolumeSlider.Value = existing.MicrophoneVolume;
    }

    private static void SelectTag(System.Windows.Controls.ComboBox combo, string value)
    {
        foreach (var item in combo.Items.OfType<ComboBoxItem>())
            if (Equals(item.Tag, value)) { combo.SelectedItem = item; return; }
        combo.SelectedIndex = 0;
    }

    private void Browse_Click(object sender, RoutedEventArgs e)
    {
        using var picker = new Forms.FolderBrowserDialog
        {
            Description = "Choose where ScreenSparrow saves recordings",
            ShowNewFolderButton = true,
            InitialDirectory = System.IO.Directory.Exists(FolderBox.Text) ? FolderBox.Text : ""
        };
        if (picker.ShowDialog() == Forms.DialogResult.OK) FolderBox.Text = picker.SelectedPath;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var fullPath = System.IO.Path.GetFullPath(FolderBox.Text.Trim());
            if (!System.IO.Path.IsPathFullyQualified(fullPath))
                throw new ArgumentException("Choose an absolute folder path.");
            Result.Quality = (string)((ComboBoxItem)QualityCombo.SelectedItem).Tag;
            Result.FitMode = (string)((ComboBoxItem)FitCombo.SelectedItem).Tag;
            Result.IncludeCursor = CursorCheck.IsChecked == true;
            Result.HighlightClicks = ClickCheck.IsChecked == true;
            Result.HardwareEncoding = HardwareCheck.IsChecked == true;
            Result.Countdown = CountdownCheck.IsChecked == true;
            Result.OpenFolderAfterRecording = OpenFolderCheck.IsChecked == true;
            Result.DestinationFolder = fullPath;
            Result.SystemVolume = SystemVolumeSlider.Value;
            Result.MicrophoneVolume = MicrophoneVolumeSlider.Value;
            Result.SystemAudioDeviceId = (PlaybackCombo.SelectedItem as AudioDeviceChoice)?.Id ?? "";
            DialogResult = true;
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, ex.Message, "Check save folder", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Diagnostics_Click(object sender, RoutedEventArgs e)
    {
        var selectedId = (PlaybackCombo.SelectedItem as AudioDeviceChoice)?.Id ?? "";
        var window = new AudioDiagnosticsWindow(selectedId) { Owner = this };
        window.ShowDialog();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
