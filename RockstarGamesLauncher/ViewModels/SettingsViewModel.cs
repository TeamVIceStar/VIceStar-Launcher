using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RockstarGamesLauncher.Views.Settings;
using RockstarGamesLauncher.Services;

namespace RockstarGamesLauncher.ViewModels
{
    partial class SettingsViewModel : ObservableObject
    {
        [ObservableProperty]
        object? currentPage;

        private int _selectedPageIndex;
        public int SelectedPageIndex
        {
            get { return _selectedPageIndex; }
            set
            {
                if (SetProperty(ref _selectedPageIndex, value))
                    Navigate();
            }
        }

        public SettingsViewModel()
        {
            SettingsItems = new[] { "General", "Installed", "SecuroServ", "Patches", "Legal" }
                .Select(LocalizationManager.Translate).ToList();
            LocalizationManager.LanguageChanged += (_, _) =>
                SettingsItems = new[] { "General", "Installed", "SecuroServ", "Patches", "Legal" }
                    .Select(LocalizationManager.Translate).ToList();
            Navigate();
        }

        [ObservableProperty]
        public List<string> settingsItems = ["General", "Installed", "SecuroServ", "Patches", "Legal"];

        [RelayCommand]
        void Navigate()
        {
            switch (SelectedPageIndex)
            {
                case 0:
                    CurrentPage = new SettingsGeneralView();
                    break;
                case 1:
                    CurrentPage = new SettingsInstalledView();
                    break;
                case 2:
                    CurrentPage = new SettingsSecuroServView();
                    break;
                case 3:
                    CurrentPage = new SettingsPatchesView();
                    break;
                case 4:
                    CurrentPage = new SettingsLegalView();
                    break;
            }
            LocalizationManager.Refresh(System.Windows.Application.Current?.MainWindow);
        }
    }
}
