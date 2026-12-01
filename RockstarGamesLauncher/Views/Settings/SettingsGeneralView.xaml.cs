using System.Windows.Controls;
using RockstarGamesLauncher.ViewModels;

namespace RockstarGamesLauncher.Views.Settings
{
    public partial class SettingsGeneralView : Page
    {
        public SettingsGeneralView()
        {
            InitializeComponent();
            DataContext = new SettingsGeneralViewModel();
        }

    }
}
