using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Navigation;
using RockstarGamesLauncher.Services;
using RockstarGamesLauncher.Views.Controls;

namespace RockstarGamesLauncher.Views.Settings
{
    public partial class SettingsSecuroServView : Page, INotifyPropertyChanged
    {
        private readonly LuaToolsAuthService _auth = LuaToolsAuthService.Instance;
        private readonly ObservableCollection<LuaGameInfo> _managedGames = [];
        private bool _authBusy;
        private bool _showingAuthError;
        private bool _repairBusy;
        private bool _loadingApiKeys;
        private string _authButtonLabel = "LOGIN";

        private static readonly Uri HubcapUri = new("https://hubcapmanifest.com/");
        private static readonly Uri RyuuUri = new("https://generator.ryuu.lol/");
        private static readonly Uri DepotboxUri = new("https://depotbox.lol/");

        public event PropertyChangedEventHandler? PropertyChanged;
        public string AuthButtonLabel => _authButtonLabel;

        public SettingsSecuroServView()
        {
            InitializeComponent();
            AuthButton.SetBinding(ContentControl.ContentProperty, new Binding(nameof(AuthButtonLabel))
            {
                Source = this,
                Mode = BindingMode.OneWay
            });
            ManagedGamesList.ItemsSource = _managedGames;
            SetApiLinkContent(HubcapLinkText, HubcapUri, "hubcapmanifest.com");
            SetApiLinkContent(RyuuLinkText, RyuuUri, "generator.ryuu.lol");
            SetApiLinkContent(DepotboxLinkText, DepotboxUri, "depotbox.lol");
            _loadingApiKeys = true;
            HubcapApiKeyTextBox.Password = LauncherSettings.GetProtectedString("hubcapApiKey") ?? string.Empty;
            RyuuApiKeyTextBox.Password = LauncherSettings.GetProtectedString("ryuuApiKey") ?? string.Empty;
            DepotboxApiKeyTextBox.Password = LauncherSettings.GetProtectedString("depotboxApiKey") ?? string.Empty;
            _loadingApiKeys = false;
            UpdateApiKeyPlaceholder(HubcapApiKeyTextBox, HubcapApiKeyPlaceholder, "Hubcap API Key...");
            UpdateApiKeyPlaceholder(RyuuApiKeyTextBox, RyuuApiKeyPlaceholder, "Ryuu API Key...");
            UpdateApiKeyPlaceholder(DepotboxApiKeyTextBox, DepotboxApiKeyPlaceholder, "DepotBox API Key...");
            SteamFolderText.Text = LauncherSettings.SteamInstallDirectory ?? LocalizationManager.Translate("Not selected");
            RefreshAuthStatus();
            RefreshManagedGames();
            Loaded += (_, _) => RefreshAuthStatus();
            LocalizationManager.LanguageChanged += (_, _) =>
            {
                SetApiLinkContent(HubcapLinkText, HubcapUri, "hubcapmanifest.com");
                SetApiLinkContent(RyuuLinkText, RyuuUri, "generator.ryuu.lol");
                SetApiLinkContent(DepotboxLinkText, DepotboxUri, "depotbox.lol");
                UpdateApiKeyPlaceholder(HubcapApiKeyTextBox, HubcapApiKeyPlaceholder, "Hubcap API Key...");
                UpdateApiKeyPlaceholder(RyuuApiKeyTextBox, RyuuApiKeyPlaceholder, "Ryuu API Key...");
                UpdateApiKeyPlaceholder(DepotboxApiKeyTextBox, DepotboxApiKeyPlaceholder, "DepotBox API Key...");
                RefreshAuthStatus();
                RefreshManagedGames();
            };
        }

        private void SetApiLinkContent(TextBlock target, Uri uri, string urlText)
        {
            target.Inlines.Clear();
            target.Inlines.Add(new Run(LocalizationManager.Translate("Manage your key at")));
            target.Inlines.Add(new Run(" "));
            var link = new Hyperlink(new Run(urlText))
            {
                NavigateUri = uri,
                Style = (Style)FindResource("SecuroServInlineLink")
            };
            link.RequestNavigate += ApiLink_RequestNavigate;
            target.Inlines.Add(link);
            target.Inlines.Add(new Run("."));
        }

        private static void UpdateApiKeyPlaceholder(PasswordBox passwordBox, TextBlock placeholder, string key)
        {
            placeholder.Text = LocalizationManager.Translate(key);
            placeholder.Visibility = string.IsNullOrEmpty(passwordBox.Password) && !passwordBox.IsKeyboardFocused
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void HubcapApiKeyTextBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            UpdateApiKeyPlaceholder(HubcapApiKeyTextBox, HubcapApiKeyPlaceholder, "Hubcap API Key...");
            if (!_loadingApiKeys)
                SaveProtectedApiKey("hubcapApiKey", HubcapApiKeyTextBox.Password);
        }

        private void RyuuApiKeyTextBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            UpdateApiKeyPlaceholder(RyuuApiKeyTextBox, RyuuApiKeyPlaceholder, "Ryuu API Key...");
            if (!_loadingApiKeys)
                SaveProtectedApiKey("ryuuApiKey", RyuuApiKeyTextBox.Password);
        }

        private void DepotboxApiKeyTextBox_PasswordChanged(object sender, RoutedEventArgs e)
        {
            UpdateApiKeyPlaceholder(DepotboxApiKeyTextBox, DepotboxApiKeyPlaceholder, "DepotBox API Key...");
            if (!_loadingApiKeys)
                SaveProtectedApiKey("depotboxApiKey", DepotboxApiKeyTextBox.Password);
        }

        private void HubcapApiKeyTextBox_FocusChanged(object sender, RoutedEventArgs e)
        {
            UpdateApiKeyPlaceholder(HubcapApiKeyTextBox, HubcapApiKeyPlaceholder, "Hubcap API Key...");
        }

        private void RyuuApiKeyTextBox_FocusChanged(object sender, RoutedEventArgs e)
        {
            UpdateApiKeyPlaceholder(RyuuApiKeyTextBox, RyuuApiKeyPlaceholder, "Ryuu API Key...");
        }

        private void DepotboxApiKeyTextBox_FocusChanged(object sender, RoutedEventArgs e)
        {
            UpdateApiKeyPlaceholder(DepotboxApiKeyTextBox, DepotboxApiKeyPlaceholder, "DepotBox API Key...");
        }

        private static void SaveProtectedApiKey(string key, string value)
        {
            try
            {
                LauncherSettings.SetProtectedString(key, value);

                // When the Hubcap key is updated, re-sync provider_credentials.dat so
                // ViceStarCore picks up the new key on the next frame tick without
                // requiring a fresh DeployCore cycle or Steam restart.
                if (key == "hubcapApiKey")
                {
                    var steamPath = LauncherSettings.SteamInstallDirectory;
                    if (!string.IsNullOrWhiteSpace(steamPath) && Directory.Exists(steamPath))
                    {
                        var (ok, error) = CredentialService.WriteViceStarCredentials(steamPath);
                        if (!ok)
                            DevLogService.Info($"Credential sync after Hubcap key update: {error}");
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
            {
                DevLogService.Error($"Could not save protected API setting '{key}'.", ex);
            }
        }

        private void OpenHubcap_Click(object sender, RoutedEventArgs e) => OpenExternalUri(HubcapUri);

        private void OpenRyuu_Click(object sender, RoutedEventArgs e) => OpenExternalUri(RyuuUri);

        private void ApiLink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            if (e.Uri is not null)
                OpenExternalUri(e.Uri);
            e.Handled = true;
        }

        private static void OpenExternalUri(Uri uri)
        {
            try
            {
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                DevLogService.Error($"Could not open external API page '{uri}'.", ex);
            }
        }

        private void SelectSteamFolder_Click(object sender, RoutedEventArgs e)
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Select your Steam installation folder",
                UseDescriptionForTitle = true,
                SelectedPath = Directory.Exists(LauncherSettings.SteamInstallDirectory)
                    ? LauncherSettings.SteamInstallDirectory!
                    : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)
            };

            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                return;

            LauncherSettings.SetString("steamInstallDirectory", dialog.SelectedPath);
            SteamFolderText.Text = dialog.SelectedPath;
            ActionStatus.Visibility = Visibility.Collapsed;
            RefreshManagedGames();
        }

        private async void RefreshLibrary_Click(object sender, RoutedEventArgs e)
        {
            var (refreshed, error) = SteamLibraryManager.RefreshLuaPackages();
            RefreshManagedGames();
            RepairStatusText.Text = string.Empty;

            if (!string.IsNullOrWhiteSpace(error))
            {
                ShowActionStatus(error, true);
                return;
            }

            if (refreshed == 0)
            {
                ShowActionStatus("No ViceStar-managed Lua packages were found to refresh.", true);
                return;
            }

            var coreActive = await ViceStarBridgeClient.IsActiveAsync();
            var status = coreActive
                ? $"Refreshed {refreshed} Lua package file{(refreshed == 1 ? "" : "s")}. ViceStarCore is active and should pick up the changes."
                : $"Refreshed {refreshed} Lua package file{(refreshed == 1 ? "" : "s")}. Restart Steam to load them; ViceStarCore is not detected in the running Steam client.";
            DevLogService.Info($"Steam Lua library refresh republished {refreshed} package file(s); ViceStarCore active={coreActive}.");
            ShowActionStatus(status, false);
        }

        private void RefreshManagedGames()
        {
            var games = SteamLibraryManager.ScanLuaGames();
            _managedGames.Clear();
            foreach (var game in games)
                _managedGames.Add(game);

            LibraryStatusText.Text = games.Count == 0
                ? LocalizationManager.Translate("No ViceStar-managed games found in the selected Steam folder.")
                : string.Format(
                    LocalizationManager.Translate(games.Count == 1 ? "{0} Lua game managed by ViceStar." : "{0} Lua games managed by ViceStar."),
                    games.Count);
        }

        private void BlockUpdates_Click(object sender, RoutedEventArgs e)
        {
            int affected = _managedGames.Count;
            if (affected == 0)
            {
                ShowActionStatus("No ViceStar-managed Lua games were found.", true);
                return;
            }

            const string explanation = "Block or unblock updates for every Lua game in your library, using the same manifest pins as the per-game Enable / Disable Update button in Modify. Blocking restores the pins so Steam keeps each game on its current version; unblocking removes them so games update normally.";
            var confirm = new LauncherConfirmDialog(
                "Game updates",
                $"{explanation}\n\n{affected} Lua game{(affected == 1 ? "" : "s")} will be affected.",
                "BLOCK ALL UPDATES")
            {
                Owner = Window.GetWindow(this)
            };

            if (confirm.ShowDialog() != true)
                return;

            var (changed, error) = SteamLibraryManager.SetAllManifestPins(true);
            if (string.IsNullOrEmpty(error))
            {
                ShowActionStatus($"Updates blocked for {changed} ViceStar Lua game{(changed == 1 ? "" : "s")}.", false);
                RefreshManagedGames();
            }
            else
                ShowActionStatus(error, true);
        }

        private async void RepairAll_Click(object sender, RoutedEventArgs e)
        {
            if (_repairBusy)
                return;

            if (_managedGames.Count == 0)
            {
                ShowActionStatus("No ViceStar-managed Lua games were found to repair.", true);
                return;
            }

            var steamPath = LauncherSettings.SteamInstallDirectory;
            if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
            {
                ShowActionStatus("Select your Steam installation folder first.", true);
                return;
            }

            _repairBusy = true;
            ActionStatus.Visibility = Visibility.Collapsed;
            var failures = new List<string>();
            var games = _managedGames.ToArray();
            try
            {
                var token = await _auth.TryGetAccessTokenAsync() ?? string.Empty;
                for (int i = 0; i < games.Length; i++)
                {
                    var game = games[i];
                    RepairStatusText.Text = $"Repairing {game.Name} ({i + 1}/{games.Length})…";
                    var result = await ViceStarBridgeClient.InstallAsync(game.AppId, token, steamPath);
                    if (!result.Success)
                        failures.Add($"{game.Name}: {result.Error}");
                }

                RepairStatusText.Text = failures.Count == 0
                    ? $"Repaired {games.Length} ViceStar Lua game{(games.Length == 1 ? "" : "s")}."
                    : $"{games.Length - failures.Count}/{games.Length} repaired; {failures.Count} failed.";
                if (failures.Count > 0)
                    ShowActionStatus(string.Join(Environment.NewLine, failures), true);
                RefreshManagedGames();
            }
            finally
            {
                _repairBusy = false;
            }
        }

        private void RemoveManagedGame_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: uint appId })
                return;

            var game = _managedGames.FirstOrDefault(entry => entry.AppId == appId);
            if (game is null)
                return;

            var confirm = new LauncherConfirmDialog(
                "Remove from library",
                $"Remove {game.Name} (App {appId}) from your Steam library? This removes the ViceStar Lua package and the manifests tracked for it.",
                "UNINSTALL",
                isDestructive: true)
            {
                Owner = Window.GetWindow(this)
            };

            if (confirm.ShowDialog() != true)
                return;

            var (ok, error) = SteamLibraryManager.RemoveGame(appId);
            if (!ok)
                ShowActionStatus(error, true);
            else
                ShowActionStatus($"{game.Name} removed from your Steam library.", false);
            RefreshManagedGames();
        }

        private void ManifestSettings_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not FrameworkElement { Tag: uint appId })
                return;

            var game = _managedGames.FirstOrDefault(entry => entry.AppId == appId);
            if (game is null)
                return;

            var dialog = new GameManifestSettingsDialog(game)
            {
                Owner = Window.GetWindow(this)
            };
            dialog.ShowDialog();
            RefreshManagedGames();
        }

        private void Uninstall_Click(object sender, RoutedEventArgs e)
        {
            var games = SteamLibraryManager.ScanLuaGames();
            if (games.Count == 0)
            {
                ShowActionStatus("No ViceStar-managed games found in the configured Steam folder.", true);
                return;
            }

            var confirm = new LauncherConfirmDialog(
                "Uninstall SecuroServ",
                $"Remove all {games.Count} ViceStar-managed Lua package{(games.Count == 1 ? "" : "s")} from the selected Steam library?",
                "UNINSTALL",
                isDestructive: true)
            {
                Owner = Window.GetWindow(this)
            };

            if (confirm.ShowDialog() != true)
                return;

            var (removed, error) = SteamLibraryManager.RemoveAllGames();
            ShowActionStatus(string.IsNullOrEmpty(error)
                ? $"{removed} ViceStar Lua package{(removed == 1 ? "" : "s")} removed from your Steam library."
                : error,
                !string.IsNullOrEmpty(error));
            RefreshManagedGames();
        }

        private void ShowActionStatus(string text, bool isError)
        {
            ActionStatus.Text = text;
            ActionStatus.Foreground = isError
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(232, 111, 104))
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(184, 184, 184));
            ActionStatus.Visibility = Visibility.Visible;
        }

        private async void AuthButton_Click(object sender, RoutedEventArgs e)
        {
            if (_authBusy)
                return;

            if (_auth.Status().SignedIn)
            {
                DevLogService.Info("SecuroServ auth button clicked while signed in; signing out.");
                try
                {
                    _auth.SignOut();
                    _showingAuthError = false;
                }
                catch (Exception ex)
                {
                    DevLogService.Error("Could not remove the saved SecuroServ session during logout.", ex);
                    AuthStatusText.Text = $"Could not log out: {ex.Message}";
                    AuthStatusText.Foreground = new System.Windows.Media.SolidColorBrush(
                        System.Windows.Media.Color.FromRgb(232, 111, 104));
                    return;
                }

                RefreshAuthStatus();
                return;
            }

            DevLogService.Info("SecuroServ auth button clicked while signed out; starting Discord sign-in.");

            _authBusy = true;
            _showingAuthError = false;
            AuthButton.IsEnabled = false;
            AuthStatusText.Text = "Waiting for Discord sign-in in your browser…";
            AuthStatusText.Foreground = System.Windows.Media.Brushes.White;

            try
            {
                await _auth.SignInWithDiscordAsync();
                _showingAuthError = false;
            }
            catch (Exception ex)
            {
                _showingAuthError = true;
                AuthStatusText.Text = ex.Message;
                AuthStatusText.Foreground = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(232, 111, 104));
            }
            finally
            {
                _authBusy = false;
                AuthButton.IsEnabled = true;
                if (!_showingAuthError)
                    RefreshAuthStatus();
            }
        }

        private void RefreshAuthStatus()
        {
            AuthStatusText.Foreground = new System.Windows.Media.SolidColorBrush(
                System.Windows.Media.Color.FromRgb(184, 184, 184));
            var status = _auth.Status();
            if (status.SignedIn)
            {
                AuthStatusText.Text = string.Format(
                    LocalizationManager.Translate("Logged in as {0}"),
                    status.DisplayName ?? status.Email ?? LocalizationManager.Translate("Discord user"));
                SetAuthButtonLabel(LocalizationManager.Translate("LOGOUT"));
                DevLogService.Info("SecuroServ auth UI refreshed: signed in; button set to LOGOUT.");
            }
            else
            {
                AuthStatusText.Text = LocalizationManager.Translate("Not currently Logged in, Login to your SecuroServ account to download from its available manifest sources.");
                SetAuthButtonLabel(LocalizationManager.Translate("LOGIN"));
                DevLogService.Info("SecuroServ auth UI refreshed: signed out; button set to LOGIN.");
            }
            AuthButton.GetBindingExpression(ContentControl.ContentProperty)?.UpdateTarget();
        }

        private void SetAuthButtonLabel(string value)
        {
            if (string.Equals(_authButtonLabel, value, StringComparison.Ordinal))
                return;

            _authButtonLabel = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AuthButtonLabel)));
        }
    }
}
