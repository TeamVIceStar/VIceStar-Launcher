using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using RockstarGamesLauncher.Services;

namespace RockstarGamesLauncher.ViewModels
{
    public partial class SettingsGeneralViewModel : ObservableObject
    {
        public IReadOnlyList<LanguageOption> Languages => LocalizationManager.Languages;

        public SettingsGeneralViewModel()
        {
            if (LauncherSettings.GetString("language") is null)
                LauncherSettings.SetString("language", "en");
        }

        private string _selectedLanguage = LauncherSettings.Language;
        public string SelectedLanguage
        {
            get => _selectedLanguage;
            set
            {
                if (SetProperty(ref _selectedLanguage, value))
                    LocalizationManager.SetLanguage(value);
            }
        }

        private bool _loadWhenComputerStarts = LauncherSettings.LoadOnStartup;
        public bool LoadWhenComputerStarts
        {
            get => _loadWhenComputerStarts;
            set
            {
                if (value == _loadWhenComputerStarts)
                    return;

                try
                {
                    StartupRegistration.SetEnabled(value);
                    LauncherSettings.SetBoolean("loadOnStartup", value);
                    SetProperty(ref _loadWhenComputerStarts, value);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException or System.IO.IOException)
                {
                    MessageBox.Show(
                        $"The startup setting could not be changed.\n\n{ex.Message}",
                        "Could not update startup setting",
                        MessageBoxButton.OK,
                        MessageBoxImage.Error);
                }
            }
        }

        private bool _minimizeOnClose = LauncherSettings.MinimizeOnClose;
        public bool MinimizeOnClose
        {
            get => _minimizeOnClose;
            set
            {
                if (SetProperty(ref _minimizeOnClose, value))
                    LauncherSettings.SetBoolean("minimizeOnClose", value);
            }
        }

        private bool _hibernateWhenRunningGame = LauncherSettings.HibernateWhenRunningGame;
        public bool HibernateWhenRunningGame
        {
            get => _hibernateWhenRunningGame;
            set
            {
                if (SetProperty(ref _hibernateWhenRunningGame, value))
                    LauncherSettings.SetBoolean("hibernateWhenRunningGame", value);
            }
        }

    }
}
