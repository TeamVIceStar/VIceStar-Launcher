using System.Windows;
using System.Windows.Controls;

namespace RockstarGamesLauncher.Views.Settings
{
    public partial class SettingsLegalView : Page
    {
        public SettingsLegalView()
        {
            InitializeComponent();
        }

        private void ViewPolicy_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: string policyTitle } && Window.GetWindow(this) is MainWindow mainWindow)
                mainWindow.ShowPolicy(policyTitle);
        }
    }
}
