using System.Windows;

namespace ScreenSparrow;

public partial class HotkeysWindow : Window
{
    public HotkeysWindow(bool allHotkeysAvailable)
    {
        InitializeComponent();
        RegistrationWarning.Visibility = allHotkeysAvailable ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
