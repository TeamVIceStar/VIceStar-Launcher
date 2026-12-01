using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using RockstarGamesLauncher.Services;

namespace RockstarGamesLauncher.ViewModels
{
    public partial class InstalledViewModel : ObservableObject
    {
        public ObservableCollection<InstalledGameEntry> Games { get; } =
        [
            new("Grand Theft Auto VI", "gta-vi"),
            new("Red Dead Redemption 2", "rdr2"),
            new("Grand Theft Auto III – The Definitive Edition", "gta-trilogy-iii"),
            new("Grand Theft Auto: Vice City – The Definitive Edition", "gta-trilogy-vice-city"),
            new("Grand Theft Auto: San Andreas – The Definitive Edition", "gta-trilogy-san-andreas"),
            new("Grand Theft Auto V", "gta-v"),
            new("Grand Theft Auto IV", "gta-iv")
        ];

        public InstalledViewModel()
        {
            foreach (var game in Games)
                game.InstallFolder = GameInstallLocator.GetManualInstallFolder(game.Slug);
        }

        [RelayCommand]
        private void BrowseInstallFolder(InstalledGameEntry game)
        {
            var dialog = new OpenFolderDialog
            {
                Title = $"Select the install folder for {game.Name}",
                Multiselect = false
            };

            if (Directory.Exists(game.InstallFolder))
                dialog.InitialDirectory = game.InstallFolder!;

            if (dialog.ShowDialog(Application.Current.MainWindow) != true)
                return;

            try
            {
                GameInstallLocator.SetManualInstallFolder(game.Slug, dialog.FolderName);
                game.InstallFolder = dialog.FolderName;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(
                    $"The install folder could not be saved.\n\n{ex.Message}",
                    "Could not save install folder",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        [RelayCommand]
        private void ClearInstallFolder(InstalledGameEntry game)
        {
            try
            {
                GameInstallLocator.ClearManualInstallFolder(game.Slug);
                game.InstallFolder = null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(
                    $"The saved install folder could not be cleared.\n\n{ex.Message}",
                    "Could not clear install folder",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }

    public partial class InstalledGameEntry : ObservableObject
    {
        public string Name { get; }
        public string Slug { get; }

        [ObservableProperty]
        private string? installFolder;

        public string InstallFolderDisplay => string.IsNullOrWhiteSpace(InstallFolder)
            ? LocalizationManager.Translate("Choose the folder containing this game. Automatic detection is also enabled.")
            : InstallFolder;

        public bool HasManualInstallFolder => !string.IsNullOrWhiteSpace(InstallFolder);

        public InstalledGameEntry(string name, string slug)
        {
            Name = name;
            Slug = slug;
            LocalizationManager.LanguageChanged += (_, _) => OnPropertyChanged(nameof(InstallFolderDisplay));
        }

        partial void OnInstallFolderChanged(string? value)
        {
            OnPropertyChanged(nameof(InstallFolderDisplay));
            OnPropertyChanged(nameof(HasManualInstallFolder));
        }
    }
}
