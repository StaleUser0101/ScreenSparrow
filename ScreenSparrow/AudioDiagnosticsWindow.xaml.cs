using System.Windows;
using ScreenSparrow.Core;

namespace ScreenSparrow;

public partial class AudioDiagnosticsWindow : Window
{
    private readonly string _selectedId;

    public AudioDiagnosticsWindow(string selectedId)
    {
        InitializeComponent();
        _selectedId = selectedId;
        RefreshReport();
    }

    private void RefreshReport() => ReportBox.Text = AudioDeviceCatalog.GetStatusReport(_selectedId);
    private void Refresh_Click(object sender, RoutedEventArgs e) => RefreshReport();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Copy_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            System.Windows.Clipboard.SetText(ReportBox.Text);
            System.Windows.MessageBox.Show(this, "Audio diagnostic details copied to the clipboard.",
                "ScreenSparrow", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show(this, "Unable to copy diagnostics: " + ex.Message,
                "ScreenSparrow", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
