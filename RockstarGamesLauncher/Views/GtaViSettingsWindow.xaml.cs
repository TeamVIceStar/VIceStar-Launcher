using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;
using RockstarGamesLauncher.Services;
using RockstarGamesLauncher.ViewModels;

namespace RockstarGamesLauncher.Views
{
    /// <summary>
    /// Grand Theft Auto VI RAGE settings window (F1 from main launcher).
    /// Changes take effect immediately — settings are written to rage_settings.ini on change
    /// and the DLL hot-reloads them on the next launch (or while the game is running).
    /// </summary>
    public partial class GtaViSettingsWindow : Window
    {
        private readonly GamesViewModel? _gamesVm;
        private bool _loading = true;

        private static readonly (string ModeHint, string ConsoleHint)[] ModeHints =
        [
            ("Series X 1440p + DLSS Quality + Frame Gen 2× — best image quality.", "series-x"),
            ("Series X 1440p + DLSS Quality, Frame Gen off — lower latency.", "series-x"),
            ("Series S + DLSS Quality + Frame Gen 2× — faster, slightly softer.", "series-s"),
            ("Series X 1440p + DLSS Performance + Frame Gen 2× — higher FPS.", "series-x"),
            ("EXTREME: Series S, DLSS Performance + Frame Gen, process High priority.", "series-s"),
            ("EXTREME: Series X 1440p, DLSS Performance + Frame Gen, process High priority.", "series-x"),
        ];

        public GtaViSettingsWindow(GamesViewModel? gamesVm = null)
        {
            InitializeComponent();
            _gamesVm = gamesVm;
            Loaded += OnLoaded;
        }

        private async void OnLoaded(object sender, RoutedEventArgs e)
        {
            _loading = true;

            VersionText.Text = ViceStarRAGEhandlerClient.GetVersion();
            var logPath = ViceStarRAGEhandlerClient.GetLogPath();
            LogPathText.Text = logPath is not null ? $"Log: {logPath}" : "Log: not available";

            // Load current settings.
            GameDirBox.Text     = await ViceStarRAGEhandlerClient.GetGamePathAsync() ?? string.Empty;
            HandlerExeBox.Text  = await ViceStarRAGEhandlerClient.GetHandlerExePathAsync() ?? string.Empty;

            await SelectComboByTag(LaunchModeBox,   await ViceStarRAGEhandlerClient.GetSettingAsync("default_mode") ?? "1");
            await SelectComboByTag(DlssModeBox,     await ViceStarRAGEhandlerClient.GetSettingAsync("dlss_mode")    ?? "quality");
            await SelectComboByTag(FrameGenXBox,    await ViceStarRAGEhandlerClient.GetSettingAsync("framegen_x")   ?? "2");
            await SelectComboByTag(LogLevelBox,     await ViceStarRAGEhandlerClient.GetSettingAsync("log_level")    ?? "warn");

            UpdateModeHint();
            _loading = false;
            SetStatus("Settings loaded.", isError: false);
        }

        // ── Helpers ────────────────────────────────────────────────────────────

        private static System.Threading.Tasks.Task SelectComboByTag(ComboBox box, string tag)
        {
            foreach (ComboBoxItem item in box.Items)
            {
                if (item.Tag?.ToString() == tag)
                {
                    box.SelectedItem = item;
                    break;
                }
            }
            return System.Threading.Tasks.Task.CompletedTask;
        }

        private static string? GetSelectedTag(ComboBox box) =>
            (box.SelectedItem as ComboBoxItem)?.Tag?.ToString();

        private void SetStatus(string msg, bool isError)
        {
            StatusText.Text      = msg;
            StatusText.Foreground = isError
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(220, 90, 70))
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(130, 160, 130));
        }

        private void UpdateModeHint()
        {
            int idx = LaunchModeBox.SelectedIndex;
            if (idx >= 0 && idx < ModeHints.Length)
                ModeHint.Text = ModeHints[idx].ModeHint;
        }

        // ── Titlebar drag / close ──────────────────────────────────────────────

        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton == MouseButtonState.Pressed)
                DragMove();
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        // ── Game dir ──────────────────────────────────────────────────────────

        private async void BrowseGameDir_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title  = "Find game_scarlett_master.exe",
                Filter = "game_scarlett_master.exe|game_scarlett_master.exe|All executables (*.exe)|*.exe",
                CheckFileExists = true,
            };
            if (dialog.ShowDialog(this) != true) return;
            var dir = System.IO.Path.GetDirectoryName(dialog.FileName) ?? string.Empty;
            GameDirBox.Text = dir;
            var (ok, err) = await ViceStarRAGEhandlerClient.SetGamePathAsync(dir);
            SetStatus(ok ? $"Game path saved: {dir}" : err, isError: !ok);
            DevLogService.Info($"GtaViSettings: SetGamePath '{dir}': ok={ok}");
        }

        private async void ScanDrives_Click(object sender, RoutedEventArgs e)
        {
            SetStatus("Scanning drives…", isError: false);
            var (found, path, err) = await ViceStarRAGEhandlerClient.ScanForGameAsync();
            if (found)
            {
                GameDirBox.Text = path;
                SetStatus($"Found: {path}", isError: false);
            }
            else
            {
                SetStatus(string.IsNullOrWhiteSpace(err) ? "Game not found on any drive." : err, isError: true);
            }
        }

        private async void GameDirBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading || string.IsNullOrWhiteSpace(GameDirBox.Text)) return;
            var (ok, err) = await ViceStarRAGEhandlerClient.SetGamePathAsync(GameDirBox.Text.Trim());
            SetStatus(ok ? "Game path saved." : err, isError: !ok);
        }

        // ── Handler exe ───────────────────────────────────────────────────────

        private async void BrowseHandlerExe_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title  = "Find GrandTheftAutoVI.exe",
                Filter = "GrandTheftAutoVI.exe|GrandTheftAutoVI.exe|All executables (*.exe)|*.exe",
                CheckFileExists = true,
            };
            if (dialog.ShowDialog(this) != true) return;
            HandlerExeBox.Text = dialog.FileName;
            var (ok, err) = await ViceStarRAGEhandlerClient.SetHandlerExePathAsync(dialog.FileName);
            SetStatus(ok ? $"Runtime path saved." : err, isError: !ok);
        }

        private async void HandlerExeBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_loading || string.IsNullOrWhiteSpace(HandlerExeBox.Text)) return;
            var (ok, err) = await ViceStarRAGEhandlerClient.SetHandlerExePathAsync(HandlerExeBox.Text.Trim());
            SetStatus(ok ? "Runtime path saved." : err, isError: !ok);
        }

        // ── Launch mode ───────────────────────────────────────────────────────

        private async void LaunchModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateModeHint();
            if (_loading) return;
            var tag = GetSelectedTag(LaunchModeBox);
            if (tag is null) return;
            var (ok, err) = await ViceStarRAGEhandlerClient.SetSettingAsync("default_mode", tag);
            SetStatus(ok ? $"Default mode → {tag}." : err, isError: !ok);
        }

        // ── Other settings combo/live-write ───────────────────────────────────

        private async void Setting_Changed(object sender, SelectionChangedEventArgs e)
        {
            if (_loading) return;
            var box = (ComboBox)sender;
            var tag = GetSelectedTag(box);
            if (tag is null) return;

            string key = box.Name switch
            {
                "DlssModeBox"  => "dlss_mode",
                "FrameGenXBox" => "framegen_x",
                "LogLevelBox"  => "log_level",
                _              => string.Empty,
            };
            if (string.IsNullOrEmpty(key)) return;
            var (ok, err) = await ViceStarRAGEhandlerClient.SetSettingAsync(key, tag);
            SetStatus(ok ? $"{key} → {tag}." : err, isError: !ok);
        }

        // ── Bottom buttons ────────────────────────────────────────────────────

        private async void ReloadSettings_Click(object sender, RoutedEventArgs e)
        {
            var (ok, err) = await ViceStarRAGEhandlerClient.ReloadSettingsAsync();
            if (ok)
            {
                // Re-read values into controls.
                _loading = true;
                await SelectComboByTag(LaunchModeBox, await ViceStarRAGEhandlerClient.GetSettingAsync("default_mode") ?? "1");
                await SelectComboByTag(DlssModeBox,   await ViceStarRAGEhandlerClient.GetSettingAsync("dlss_mode")    ?? "quality");
                await SelectComboByTag(FrameGenXBox,  await ViceStarRAGEhandlerClient.GetSettingAsync("framegen_x")   ?? "2");
                await SelectComboByTag(LogLevelBox,   await ViceStarRAGEhandlerClient.GetSettingAsync("log_level")    ?? "warn");
                GameDirBox.Text    = await ViceStarRAGEhandlerClient.GetGamePathAsync() ?? string.Empty;
                HandlerExeBox.Text = await ViceStarRAGEhandlerClient.GetHandlerExePathAsync() ?? string.Empty;
                _loading = false;
                UpdateModeHint();
                SetStatus("Settings reloaded from disk.", isError: false);
            }
            else
            {
                SetStatus(err, isError: true);
            }
        }

        private void OpenLog_Click(object sender, RoutedEventArgs e)
        {
            var logPath = ViceStarRAGEhandlerClient.GetLogPath();
            if (logPath is null || !File.Exists(logPath))
            {
                SetStatus("Log file not found.", isError: true);
                return;
            }
            try { Process.Start(new ProcessStartInfo(logPath) { UseShellExecute = true }); }
            catch (Exception ex) { SetStatus($"Could not open log: {ex.Message}", isError: true); }
        }

        private async void Launch_Click(object sender, RoutedEventArgs e)
        {
            int mode = LaunchModeBox.SelectedIndex + 1;
            if (mode < 1 || mode > 6) mode = 1;

            LaunchButton.IsEnabled = false;
            SetStatus("Launching Grand Theft Auto VI…", isError: false);

            try
            {
                // Delegate to GamesViewModel if available (logs, button state, etc.).
                if (_gamesVm is not null)
                {
                    await _gamesVm.LaunchGtaVIWithModeAsync(mode);
                    SetStatus("Launch sent — check the game window.", isError: false);
                }
                else
                {
                    var (ok, err) = await ViceStarRAGEhandlerClient.LaunchGameAsync(mode);
                    SetStatus(ok ? "Grand Theft Auto VI launching." : err, isError: !ok);
                }
            }
            finally
            {
                LaunchButton.IsEnabled = true;
            }
        }
    }
}
