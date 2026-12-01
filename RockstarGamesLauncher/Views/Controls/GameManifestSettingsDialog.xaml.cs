using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using RockstarGamesLauncher.Services;

namespace RockstarGamesLauncher.Views.Controls
{
    public partial class GameManifestSettingsDialog : Window
    {
        private readonly LuaGameInfo _game;
        private readonly ObservableCollection<ManifestEditRow> _rows = [];

        public GameManifestSettingsDialog(LuaGameInfo game)
        {
            InitializeComponent();
            _game = game;
            GameNameText.Text = $"{LocalizationManager.Translate(game.Name)} · App {game.AppId}";
            ManifestRowsList.ItemsSource = _rows;
            LoadManifestRows();
            LoadGameSettings();
            LocalizationManager.RegisterRoot(this);
            GameSettingsTab_Click(this, new RoutedEventArgs());
        }

        private void LoadGameSettings()
        {
            var slug = RockstarFixService.GetSlugForAppId(_game.AppId);
            var hasPack = slug is not null && RockstarFixService.HasPatchPack(slug);

            RockstarLauncherFixCheckBox.IsEnabled = hasPack;
            RockstarLauncherFixCheckBox.IsChecked = hasPack && RockstarFixService.IsEnabled(slug!);

            DisableTitleUpdatesCheckBox.IsChecked = _game.UpdatesPinned;
        }

        private void GameSettingsTab_Click(object sender, RoutedEventArgs e)
        {
            GameSettingsPanel.Visibility = Visibility.Visible;
            ManualPanel.Visibility = Visibility.Collapsed;
            AutomaticPanel.Visibility = Visibility.Collapsed;
            SelectTab(GameSettingsTabButton);
            OpenSteamDbButton.Visibility = Visibility.Collapsed;
            ApplyButton.Visibility = Visibility.Visible;
            ApplyButton.IsEnabled = true;
            DialogStatusText.Text = string.Empty;
        }

        private void LoadManifestRows()
        {
            _rows.Clear();
            foreach (var entry in SteamLibraryManager.ReadManifestEntries(_game.AppId))
                _rows.Add(new ManifestEditRow(entry));

            EmptyManifestPanel.Visibility = Visibility.Collapsed;
            OpenSteamDbButton.IsEnabled = true;
            ApplyButton.IsEnabled = _rows.Count > 0;
            SetStatus(_rows.Count == 0
                ? string.Empty
                : $"{_rows.Count} depot{(_rows.Count == 1 ? "" : "s")} found · {_rows.Count(row => row.Enabled)} currently pinned.", false);
        }

        private void ManualTab_Click(object sender, RoutedEventArgs e)
        {
            ManualPanel.Visibility = Visibility.Visible;
            GameSettingsPanel.Visibility = Visibility.Collapsed;
            AutomaticPanel.Visibility = Visibility.Collapsed;
            SelectTab(ManualTabButton);
            OpenSteamDbButton.Visibility = Visibility.Visible;
            ApplyButton.Visibility = Visibility.Visible;
            ApplyButton.IsEnabled = _rows.Count > 0;
        }

        private void AutomaticTab_Click(object sender, RoutedEventArgs e)
        {
            ManualPanel.Visibility = Visibility.Collapsed;
            GameSettingsPanel.Visibility = Visibility.Collapsed;
            AutomaticPanel.Visibility = Visibility.Visible;
            SelectTab(AutomaticTabButton);
            OpenSteamDbButton.Visibility = Visibility.Collapsed;
            ApplyButton.Visibility = Visibility.Collapsed;
        }

        private void SelectTab(Button selected)
        {
            foreach (var tab in new[] { GameSettingsTabButton, ManualTabButton, AutomaticTabButton })
            {
                if (tab == selected)
                {
                    tab.Background = new SolidColorBrush(Color.FromRgb(38, 41, 46));
                    tab.Foreground = Brushes.White;
                    tab.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 171, 0));
                }
                else
                {
                    tab.ClearValue(BackgroundProperty);
                    tab.ClearValue(ForegroundProperty);
                    tab.ClearValue(BorderBrushProperty);
                }
            }
        }

        private async void Apply_Click(object sender, RoutedEventArgs e)
        {
            if (GameSettingsPanel.Visibility == Visibility.Visible)
            {
                ApplyButton.IsEnabled = false;

                // ── Rockstar Launcher Fix ─────────────────────────────────────
                var slug = RockstarFixService.GetSlugForAppId(_game.AppId);
                if (slug is not null)
                {
                    var fixEnabled = RockstarLauncherFixCheckBox.IsChecked == true;
                    RockstarFixService.SetEnabled(slug, fixEnabled);

                    // Start or stop the heartbeat watcher immediately on toggle.
                    var execPath = GameInstallLocator.FindExecutable(slug);
                    var gameRoot = execPath is not null
                        ? RockstarFixService.ResolveGameRoot(slug, execPath)
                        : null;
                    GamePatchWatcherRegistry.Sync(slug, gameRoot);
                }

                // ── Disable title updates ─────────────────────────────────────
                // SetManifestPins writes the lua; then RefreshLuaPackages touches
                // it so ViceStarCore's DirWatch fires NotifyLicenseChanged and
                // picks up the new pin state without a Steam restart.
                var pinEnabled = DisableTitleUpdatesCheckBox.IsChecked == true;
                var (pinOk, pinError) = SteamLibraryManager.SetManifestPins(_game.AppId, pinEnabled);
                if (!pinOk)
                {
                    SetStatus(pinError, true);
                    ApplyButton.IsEnabled = true;
                    return;
                }

                // Notify ViceStarCore immediately via DirWatch.
                await Task.Run(() => SteamLibraryManager.RefreshLuaPackages());

                // When pinning, pre-seed the pinned manifest GIDs into depotcache
                // so ViceStarCore's ManifestBridge can return code 0 on the first
                // GetManifestRequestCode intercept without waiting for Hubcap.
                if (pinEnabled)
                {
                    var steamPath = LauncherSettings.SteamInstallDirectory
                        ?? Microsoft.Win32.Registry.GetValue(
                            @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;

                    if (!string.IsNullOrWhiteSpace(steamPath))
                    {
                        var depots = ManifestProviderService.GetDepotManifestPairs(_game.AppId).ToList();
                        if (depots.Count > 0)
                        {
                            SetStatus("Caching manifests for pinned version…", false);
                            var seedResults = await ManifestProviderService.EnsureManifestsAsync(depots, steamPath, _game.AppId);
                            var seeded = seedResults.Count(r => r.Ok && r.Error != "already present");
                            DevLogService.Info($"Update-block manifest pre-seed for App {_game.AppId}: {seeded}/{depots.Count} cached.");
                        }
                    }
                }

                SetStatus("Game settings saved.", false);
                ApplyButton.IsEnabled = true;
                return;
            }

            var edits = _rows
                .Select(row => new LuaManifestEdit(row.LineIndex, row.ManifestId.Trim(), row.Enabled))
                .ToArray();
            var (ok, error) = SteamLibraryManager.SaveManifestEntries(_game.AppId, edits);
            if (!ok)
            {
                SetStatus(error, true);
                return;
            }

            LoadManifestRows();
            SetStatus("Manifest changes applied. Restart Steam to use the updated pins.", false);
        }

        private void UseLatest_Click(object sender, RoutedEventArgs e)
        {
            if (_rows.Count == 0)
            {
                SetStatus("No manifest pins are set for this game.", false);
                return;
            }

            var confirm = new LauncherConfirmDialog(
                "Use latest version",
                $"Remove the manifest pins for {_game.Name}? Steam will use the version available to your account and may update the game.",
                "USE LATEST VERSION")
            {
                Owner = this
            };
            if (confirm.ShowDialog() != true)
                return;

            var (ok, error) = SteamLibraryManager.SetManifestPins(_game.AppId, false);
            if (!ok)
            {
                SetStatus(error, true);
                return;
            }

            LoadManifestRows();
            SetStatus("Manifest pins removed. Steam can update this game normally.", false);
        }

        private void OpenSteamDb_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo($"https://steamdb.info/app/{_game.AppId}/depots/")
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
                SetStatus($"Could not open SteamDB: {ex.Message}", true);
            }
        }

        private void SetStatus(string message, bool isError)
        {
            DialogStatusText.Text = message;
            DialogStatusText.Foreground = isError
                ? new SolidColorBrush(Color.FromRgb(232, 111, 104))
                : new SolidColorBrush(Color.FromRgb(166, 168, 172));
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }

    public sealed class ManifestEditRow
    {
        public int LineIndex { get; }
        public string DepotId { get; }
        public string ManifestId { get; set; }
        public bool Enabled { get; set; }

        public ManifestEditRow(LuaManifestEntry entry)
        {
            LineIndex = entry.LineIndex;
            DepotId = entry.DepotId;
            ManifestId = entry.ManifestId;
            Enabled = entry.Enabled;
        }
    }
}
