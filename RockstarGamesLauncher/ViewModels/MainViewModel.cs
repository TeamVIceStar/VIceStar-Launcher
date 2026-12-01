using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RockstarGamesLauncher.Views;
using RockstarGamesLauncher.ViewModels;
using System.Reflection;
using RockstarGamesLauncher.Services;

namespace RockstarGamesLauncher.ViewModels
{
    partial class MainViewModel : ObservableObject
    {
        [ObservableProperty]
        object? currentPage;

        private GamesView gamesView;
        private SettingsView settingsView;
        public GamesViewModel GamesPageViewModel => (GamesViewModel)gamesView.DataContext;
        public GamesView GamesPageView => gamesView;

        private int _selectedPageIndex;
        public bool IsTrilogyChooserVisible =>
            SelectedPageIndex == 0 &&
            gamesView.DataContext is GamesViewModel gamesViewModel &&
            gamesViewModel.IsTrilogyChooserOpen;

        public int SelectedPageIndex
        {
            get { return _selectedPageIndex; }
            set
            {
                if (SetProperty(ref _selectedPageIndex, value))
                {
                    if (value != 0 && gamesView.DataContext is GamesViewModel gamesViewModel)
                        gamesViewModel.IsTrilogyChooserOpen = false;

                    Navigate();
                    OnPropertyChanged(nameof(IsTrilogyChooserVisible));
                    OnPropertyChanged(nameof(IsLogoNavigationEnabled));
                    OnPropertyChanged(nameof(LogoToolTip));
                }
            }
        }

        public bool IsLogoNavigationEnabled => SelectedPageIndex == 1;
        public string? LogoToolTip => IsLogoNavigationEnabled ? "Games" : null;

        public void NavigateToSettingsPage(int settingsPageIndex)
        {
            SelectedPageIndex = 1;
            settingsView.NavigateToPage(settingsPageIndex);
        }

        public MainViewModel()
        {
            SelectedPageIndex = 0;
            gamesView = new GamesView();
            settingsView = new SettingsView();
            if (gamesView.DataContext is GamesViewModel gamesViewModel)
            {
                gamesViewModel.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(GamesViewModel.IsTrilogyChooserOpen))
                        OnPropertyChanged(nameof(IsTrilogyChooserVisible));
                };
            }
            Navigate();
            LocalizationManager.LanguageChanged += (_, _) =>
            {
                NavItems = [LocalizationManager.Translate("GAMES"), LocalizationManager.Translate("SETTINGS")];
                LocalizationManager.Refresh(System.Windows.Application.Current?.MainWindow);
            };
            NavItems = [LocalizationManager.Translate("GAMES"), LocalizationManager.Translate("SETTINGS")];
        }

        [ObservableProperty]
        public List<string> navItems = ["GAMES", "SETTINGS"];

        public string LauncherVersion => $"v{Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "1.0.1"}";

        [RelayCommand]
        void Navigate()
        {
            switch (SelectedPageIndex)
            {
                case 0:
                    CurrentPage = gamesView;
                    break;
                case 1:
                    CurrentPage = settingsView;
                    break;
            }
            LocalizationManager.Refresh(System.Windows.Application.Current?.MainWindow);
        }
    }
}
