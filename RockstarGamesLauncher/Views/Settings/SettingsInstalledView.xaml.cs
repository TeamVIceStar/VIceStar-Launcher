using System.Linq;
using System.Windows;
using System.Windows.Controls;
using RockstarGamesLauncher.Services;
using RockstarGamesLauncher.ViewModels;

namespace RockstarGamesLauncher.Views.Settings
{
    public partial class SettingsInstalledView : Page
    {
        public SettingsInstalledView()
        {
            InitializeComponent();
            DataContext = new InstalledViewModel();
        }

        private void ScanNow_Click(object sender, RoutedEventArgs e)
        {
            var detectedCount = GameInstallLocator.ScanSupportedInstalls().Values.Count(path => path is not null);
            ScanStatus.Text = detectedCount == 1
                ? "Scan complete. Found 1 supported game installation."
                : $"Scan complete. Found {detectedCount} supported game installations.";
            ScanStatus.Visibility = Visibility.Visible;
        }
    }
}
