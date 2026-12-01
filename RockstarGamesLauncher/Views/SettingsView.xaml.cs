using System.Windows.Controls;
using RockstarGamesLauncher.ViewModels;

namespace RockstarGamesLauncher.Views
{
    public partial class SettingsView : Page
    {
        public SettingsView()
        {
            InitializeComponent();
            DataContext = new SettingsViewModel();
        }

        public void NavigateToPage(int pageIndex)
        {
            if (DataContext is SettingsViewModel viewModel &&
                pageIndex >= 0 && pageIndex < viewModel.SettingsItems.Count)
            {
                viewModel.SelectedPageIndex = pageIndex;
            }
        }
    }
}
