using System.Diagnostics;
using System.IO;
using System.Windows;
using ScreenSparrow.Core;

namespace ScreenSparrow;

public partial class RecoveryWindow : Window
{
    private readonly string _destination;

    public RecoveryWindow(string destination)
    {
        InitializeComponent();
        _destination = destination;
        Reload();
    }

    private void Reload()
    {
        FilesList.ItemsSource = RecordingRecovery.FindPending(_destination);
        if (FilesList.Items.Count == 0)
        {
            if (IsLoaded) Close();
        }
        else FilesList.SelectedIndex = 0;
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{RecordingRecovery.StagingDirectory(_destination)}\"")
                { UseShellExecute = true });
        }
        catch (Exception ex) { System.Windows.MessageBox.Show(this, ex.Message, "Unable to open folder"); }
    }

    private void Recover_Click(object sender, RoutedEventArgs e)
    {
        if (FilesList.SelectedItem is not RecordingRecovery.PendingRecording item)
        {
            System.Windows.MessageBox.Show(this, "Select one unfinished recording first.");
            return;
        }
        try
        {
            var saved = RecordingRecovery.SaveRecoveryCopy(_destination, item.FilePath);
            System.Windows.MessageBox.Show(this,
                "Saved a copy to:\n" + saved + "\n\nThis is a copy, not a repair. Check that it plays before deleting the original unfinished file.",
                "Recovery copy saved", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, "The recovery copy could not be saved: " + ex.Message,
                "Recovery issue", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var files = FilesList.SelectedItems.Cast<RecordingRecovery.PendingRecording>().Select(x => x.FilePath).ToArray();
        if (files.Length == 0)
        {
            System.Windows.MessageBox.Show(this, "Select one or more unfinished recordings first.");
            return;
        }
        var answer = System.Windows.MessageBox.Show(this,
            $"Permanently delete {files.Length} unfinished recording(s)? This cannot be undone.\n\nOnly do this after checking whether you need the recording.",
            "Confirm deletion", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No);
        if (answer != MessageBoxResult.Yes) return;
        try
        {
            RecordingRecovery.DeletePending(_destination, files);
            Reload();
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, "Unable to delete unfinished recording(s): " + ex.Message,
                "Cleanup issue", MessageBoxButton.OK, MessageBoxImage.Warning);
            Reload();
        }
    }

    private void Later_Click(object sender, RoutedEventArgs e) => Close();
}
