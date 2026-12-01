using System.IO;
using System.Diagnostics;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using RockstarGamesLauncher.ViewModels;
using RockstarGamesLauncher.Services;
using Microsoft.Win32;

namespace RockstarGamesLauncher
{
    public partial class MainWindow : Window
    {
        private System.Windows.Forms.NotifyIcon? _trayIcon;
        private System.Drawing.Icon? _trayIconAsset;
        private DispatcherTimer? _gameMonitorTimer;
        private DispatcherTimer? _overlayMonitorTimer;
        private Process? _socialClubOverlayProcess;
        private int _socialClubOverlayTargetPid;
        private bool _overlayNoTargetCleanupComplete;
        private DateTime _profilePictureLastLoadedUtc;
        private DispatcherTimer? _loadingTimer;
        private DispatcherTimer? _loadingFallbackTimer;
        private BitmapFrame[] _loadingFrames = [];
        private int _loadingFrameIndex;
        private bool _initialPageRevealed;
        private bool _initialAssetsReady;
        private bool _initialVisualTreeReady;
        private bool _revealDelayStarted;
        private EventHandler? _splashReleaseHandler;
        private bool _initialEntranceAnimationCompleted;
        private Views.DevLogWindow? _devLogWindow;
        private bool _exitRequested;
        private int _lastPresenceProcessId;
        private DateTime _lastPresenceMetricsSentUtc;
        private bool _lastPresenceHadTelemetry;
        private DateTimeOffset _lastPresenceTelemetrySampleUtc;
        private int _consecutivePresenceTelemetrySamples;
        private bool? _lastDiscordSharingEnabled;
        private static readonly (string ProcessName, string GameName, string AssetKey)[] PresenceGameProcesses =
        [
            ("GTA6", "Grand Theft Auto VI", "gtaicon"), ("PlayGTAVI", "Grand Theft Auto VI", "gtaicon"),
            ("GrandTheftAutoVI", "Grand Theft Auto VI", "gtaicon"),
            ("game_scarlett_master", "Grand Theft Auto VI", "gtaicon"),
            ("RDR2", "Red Dead Redemption 2", "rdr2"), ("PlayRDR2", "Red Dead Redemption 2", "rdr2"),
            ("GTA5", "Grand Theft Auto V", "gta_v"), ("GTA5_Enhanced", "Grand Theft Auto V", "gta_v"), ("PlayGTAV", "Grand Theft Auto V", "gta_v"),
            ("LibertyCity", "Grand Theft Auto III", "gta_iii_de"),
            ("ViceCity", "Grand Theft Auto: Vice City", "gta_vc_de"),
            ("SanAndreas", "Grand Theft Auto: San Andreas", "gta_sa_de"),
            ("GTAIV", "Grand Theft Auto: IV", "gta_iv"), ("PlayGTAIV", "Grand Theft Auto: IV", "gta_iv"),
            ("GTA3Definitive", "Grand Theft Auto III", "gta_iii_de"),
            ("ViceCityDefinitive", "Grand Theft Auto: Vice City", "gta_vc_de"),
            ("SanAndreasDefinitive", "Grand Theft Auto: San Andreas", "gta_sa_de")
        ];
        private static readonly (string ProcessName, string OverlayGameId)[] OverlayGameProcesses =
        [
            ("GTA6", "GTAVI"), ("PlayGTAVI", "GTAVI"), ("GrandTheftAutoVI", "GTAVI"),
            ("game_scarlett_master", "GTAVI"),
            ("RDR2", "RDR2"), ("PlayRDR2", "RDR2"),
            ("GTA5", "V"), ("GTA5_Enhanced", "V"), ("PlayGTAV", "V"),
            ("LibertyCity", "GTA-DE-III"),
            ("ViceCity", "GTA-DE-VICE"),
            ("SanAndreas", "GTA-DE-SA"),
            ("GTA3Definitive", "GTA-DE-III"),
            ("ViceCityDefinitive", "GTA-DE-VICE"),
            ("SanAndreasDefinitive", "GTA-DE-SA"),
            ("GTAIV", "IV"), ("PlayGTAIV", "IV")
        ];

        public MainWindow()
        {
            InitializeComponent();
            DataContext = new MainViewModel();
            if (DataContext is MainViewModel mainViewModel)
            {
                mainViewModel.GamesPageView.InitialContentReady += (_, _) =>
                {
                    _initialVisualTreeReady = true;
                    TryRevealInitialPage();
                };
                mainViewModel.GamesPageView.InitialContentAnimationCompleted += (_, _) =>
                {
                    _initialEntranceAnimationCompleted = true;
                    DevLogService.Info("Initial game-page entrance animation completed; waiting for the next composed frame before dismissing the loading screen.");
                    ReleaseSplashAfterPageRender();
                };
                _ = PreloadStartupAssetsAsync(mainViewModel);
            }
            StartLoadingAnimation();
            SocialClubOverlayIntegration.ReconcileProfilePicture();
            LoadSavedProfilePicture();
            ConfigureStartupRegistration();
            StartGameMonitor();
            Loaded += (_, _) =>
            {
                LocalizationManager.RegisterRoot(this);
                CheckForRunningGameAndMinimize();
                if (DevLogService.IsEnabled)
                {
                    DevLogService.Info($"Launcher window loaded. BaseDirectory='{AppContext.BaseDirectory}'.");
                    ShowDevLog();
                }
            };
        }

        private Views.GtaViSettingsWindow? _gtaViSettingsWindow;

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            // Ctrl+Shift+D — dev log (dev mode only).
            if (DevLogService.IsEnabled && e.Key == Key.D &&
                (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                ShowDevLog();
                e.Handled = true;
                return;
            }

            // F1 — GTA VI settings / RAGE handler panel.
            if (e.Key == Key.F1)
            {
                ShowGtaViSettings();
                e.Handled = true;
            }
        }

        private void ShowGtaViSettings()
        {
            if (_gtaViSettingsWindow is { IsVisible: true })
            {
                _gtaViSettingsWindow.Activate();
                return;
            }

            var gamesVm = (DataContext as MainViewModel)?.GamesPageViewModel;
            _gtaViSettingsWindow = new Views.GtaViSettingsWindow(gamesVm) { Owner = this };
            _gtaViSettingsWindow.Closed += (_, _) => _gtaViSettingsWindow = null;
            _gtaViSettingsWindow.Show();
            DevLogService.Info("GTA VI settings window opened via F1.");
        }

        private void ShowDevLog()
        {
            if (_devLogWindow is { IsVisible: true })
            {
                _devLogWindow.Activate();
                return;
            }

            _devLogWindow = new Views.DevLogWindow { Owner = this };
            _devLogWindow.Closed += (_, _) => _devLogWindow = null;
            _devLogWindow.Show();
        }

        private static void ConfigureStartupRegistration()
        {
            if (!LauncherSettings.LoadOnStartup)
                return;

            try
            {
                // Refresh the registration so it follows the current executable location.
                StartupRegistration.SetEnabled(true);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or InvalidOperationException or System.Security.SecurityException or IOException)
            {
                // Keep the saved preference; the user can retry it from Settings.
            }
        }

        private void StartGameMonitor()
        {
            _gameMonitorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _gameMonitorTimer.Tick += (_, _) => CheckForRunningGameAndMinimize();
            _gameMonitorTimer.Start();

            // Game processes often exist before their main window is ready.
            // Poll overlay attachment independently and quickly so startup
            // timing does not leave the companion bound to the desktop.
            _overlayMonitorTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            _overlayMonitorTimer.Tick += (_, _) => UpdateSocialClubOverlay();
            _overlayMonitorTimer.Start();
        }

        private void CheckForRunningGameAndMinimize()
        {
            SocialClubOverlayIntegration.SyncOverlayProfilePictureToLauncher();
            LoadSavedProfilePicture();
            bool sharingEnabled = LauncherSettings.DiscordRichPresenceEnabled;
            if (_lastDiscordSharingEnabled is bool wasEnabled && wasEnabled != sharingEnabled)
            {
                _lastPresenceMetricsSentUtc = DateTime.MinValue;
                _lastPresenceHadTelemetry = false;
                _lastPresenceTelemetrySampleUtc = DateTimeOffset.MinValue;
                _consecutivePresenceTelemetrySamples = 0;
                DiscordRichPresenceService.RefreshConfiguration();
            }
            else if (_lastDiscordSharingEnabled is null && !sharingEnabled)
            {
                DiscordRichPresenceService.RefreshConfiguration();
            }
            _lastDiscordSharingEnabled = sharingEnabled;

            var runningGame = GetRunningGameForPresence();
            if (runningGame is not null)
            {
                if (_lastPresenceProcessId != runningGame.Value.ProcessId)
                {
                    DevLogService.Info($"Discord Rich Presence detected {runningGame.Value.GameName} process '{runningGame.Value.ProcessName}' (PID {runningGame.Value.ProcessId}); switching activity from browsing to in-game.");
                    _lastPresenceProcessId = runningGame.Value.ProcessId;
                    _lastPresenceMetricsSentUtc = DateTime.MinValue;
                    _lastPresenceHadTelemetry = false;
                    _lastPresenceTelemetrySampleUtc = DateTimeOffset.MinValue;
                    _consecutivePresenceTelemetrySamples = 0;
                }

                var telemetry = sharingEnabled ? GameMonitorTelemetry.ReadForProcess(runningGame.Value.ProcessId) : null;
                bool validTelemetry = telemetry?.HasMetrics == true;
                if (validTelemetry && telemetry!.UpdatedAtUtc > _lastPresenceTelemetrySampleUtc)
                {
                    _lastPresenceTelemetrySampleUtc = telemetry!.UpdatedAtUtc;
                    _consecutivePresenceTelemetrySamples++;
                }
                else if (!validTelemetry)
                {
                    _lastPresenceTelemetrySampleUtc = DateTimeOffset.MinValue;
                    _consecutivePresenceTelemetrySamples = 0;
                }

                bool telemetryReady = validTelemetry && _consecutivePresenceTelemetrySamples >= 2;
                bool telemetryBecameAvailable = telemetryReady && !_lastPresenceHadTelemetry;
                bool refreshMetrics = DateTime.UtcNow - _lastPresenceMetricsSentUtc >= TimeSpan.FromSeconds(LauncherSettings.DiscordRpcUpdateIntervalSeconds);
                bool initialActivity = _lastPresenceMetricsSentUtc == DateTime.MinValue;

                // Publish ordinary in-game presence immediately, but keep live
                // performance values private until two fresh, valid samples arrive.
                // If the monitor drops out or emits bad data, clear those values at once.
                if (sharingEnabled && (initialActivity || telemetryBecameAvailable ||
                    (telemetryReady && refreshMetrics) || (!telemetryReady && _lastPresenceHadTelemetry)))
                {
                    DiscordRichPresenceService.SetActivity(
                        "Playing on ViceStar",
                        telemetryReady ? telemetry!.ToDiscordState() : "In game",
                        GetPresenceCoverAssetKey(runningGame.Value.AssetKey),
                        runningGame.Value.GameName,
                        "vicestar",
                        "ViceStar",
                        runningGame.Value.GameName);
                    _lastPresenceMetricsSentUtc = DateTime.UtcNow;
                    if (telemetryReady && !_lastPresenceHadTelemetry)
                        DevLogService.Info($"Discord FPS sharing enabled for {runningGame.Value.GameName}: received two fresh, valid monitor samples.");
                    else if (!telemetryReady && _lastPresenceHadTelemetry)
                        DevLogService.Warning($"Discord FPS details hidden for {runningGame.Value.GameName}: monitor data became missing, stale, or invalid.");
                    _lastPresenceHadTelemetry = telemetryReady;
                }
            }
            else
            {
                if (_lastPresenceProcessId != 0)
                {
                    DevLogService.Info("Discord Rich Presence game process exited; returning activity to browsing.");
                    _lastPresenceProcessId = 0;
                    _lastPresenceTelemetrySampleUtc = DateTimeOffset.MinValue;
                    _consecutivePresenceTelemetrySamples = 0;
                    _lastPresenceHadTelemetry = false;
                    _lastPresenceMetricsSentUtc = DateTime.MinValue;
                }

                if (sharingEnabled && DataContext is MainViewModel mainViewModel &&
                     mainViewModel.GamesPageViewModel.SelectedGame is { } selectedGame)
                {
                    // Keep the small game icon populated while browsing, even when no game
                    // process is running. A running executable always takes precedence.
                    var assetKey = GetPresenceAssetKey(selectedGame.Slug);
                    DiscordRichPresenceService.SetActivity(
                        "Browsing games",
                        selectedGame.Name ?? "ViceStar Launcher",
                        assetKey,
                        selectedGame.Name);
                }
                else if (sharingEnabled)
                {
                    DiscordRichPresenceService.SetActivity("Browsing games", "ViceStar Launcher");
                }
            }

            if (LauncherSettings.HibernateWhenRunningGame && IsVisible && WindowState != WindowState.Minimized && runningGame is not null)
                WindowState = WindowState.Minimized;
        }

        private void UpdateSocialClubOverlay()
        {
            var overlayPath = Path.Combine(AppContext.BaseDirectory, "SocialClubOverlay", "SocialClubOverlay.exe");
            var target = FindRunningOverlayTarget();
            if (target is null)
            {
                if (_socialClubOverlayProcess is not null || _socialClubOverlayTargetPid != 0)
                    StopSocialClubOverlay("No supported game process is running.");
                if (!_overlayNoTargetCleanupComplete)
                {
                    StopExistingOverlayProcesses(overlayPath);
                    _overlayNoTargetCleanupComplete = true;
                }
                return;
            }

            _overlayNoTargetCleanupComplete = false;

            if (_socialClubOverlayProcess is { HasExited: false } && _socialClubOverlayTargetPid == target.Value.ProcessId)
                return;

            StopSocialClubOverlay("Switching the overlay to a different game process.");
            if (!File.Exists(overlayPath))
            {
                DevLogService.Error($"Social Club overlay companion was not found at '{overlayPath}'.");
                return;
            }

            try
            {
                StopExistingOverlayProcesses(overlayPath);
                var startInfo = new ProcessStartInfo(overlayPath) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(overlayPath)! };
                startInfo.ArgumentList.Add("--game");
                startInfo.ArgumentList.Add(target.Value.GameId);
                startInfo.ArgumentList.Add("--pid");
                startInfo.ArgumentList.Add(target.Value.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                startInfo.ArgumentList.Add("--native-frame");
                _socialClubOverlayProcess = Process.Start(startInfo);
                _socialClubOverlayTargetPid = target.Value.ProcessId;
                if (_socialClubOverlayProcess is not null)
                    DevLogService.Info($"Started Social Club overlay for {target.Value.GameId} (PID {target.Value.ProcessId}). Insert opens the overlay.");
            }
            catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or IOException or UnauthorizedAccessException)
            {
                DevLogService.Error($"Could not start the Social Club overlay for {target.Value.GameId}.", ex);
            }
        }

        private void StopSocialClubOverlay(string reason)
        {
            if (_socialClubOverlayProcess is { HasExited: false } companion)
            {
                try
                {
                    companion.Kill(entireProcessTree: true);
                    DevLogService.Info($"Stopped Social Club overlay PID {companion.Id}: {reason}");
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
                {
                    DevLogService.Error("Could not stop the tracked Social Club overlay companion.", ex);
                }
            }

            _socialClubOverlayProcess?.Dispose();
            _socialClubOverlayProcess = null;
            _socialClubOverlayTargetPid = 0;
        }

        private static void StopExistingOverlayProcesses(string overlayPath)
        {
            string expectedPath = Path.GetFullPath(overlayPath);
            foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(overlayPath)))
            {
                using (process)
                {
                    try
                    {
                        string? runningPath = process.MainModule?.FileName;
                        if (process.HasExited || string.IsNullOrWhiteSpace(runningPath) ||
                            !string.Equals(Path.GetFullPath(runningPath), expectedPath, StringComparison.OrdinalIgnoreCase))
                            continue;

                        process.Kill(entireProcessTree: true);
                        DevLogService.Info($"Stopped stale Social Club overlay PID {process.Id} before starting the current companion.");
                    }
                    catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException or UnauthorizedAccessException)
                    {
                        DevLogService.Error("Could not clear an older Social Club overlay companion.", ex);
                    }
                }
            }
        }

        private static (string GameId, int ProcessId)? FindRunningOverlayTarget()
        {
            foreach (var (processName, gameId) in OverlayGameProcesses)
            {
                try
                {
                    foreach (var process in Process.GetProcessesByName(processName))
                    {
                        using (process)
                        {
                            if (!process.HasExited)
                                return (gameId, process.Id);
                        }
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
                {
                    // The game can exit while Windows is enumerating its process list.
                }
            }
            return null;
        }

        private static (string GameName, string AssetKey, string ProcessName, int ProcessId)? GetRunningGameForPresence()
        {
            foreach (var (processName, gameName, assetKey) in PresenceGameProcesses)
            {
                try
                {
                    foreach (var process in Process.GetProcessesByName(processName))
                    {
                        var processId = process.Id;
                        var actualProcessName = process.ProcessName;
                        process.Dispose();
                        return (gameName, assetKey, actualProcessName, processId);
                    }
                }
                catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
                {
                    // A game can exit while the process list is being read.
                }
            }

            return null;
        }

        private static string? GetPresenceAssetKey(string? slug) => slug switch
        {
            "gta-vi" => "gtaicon",
            "rdr2" => "rdr2",
            "gta-v" => "gta_v",
            "gta-iv" => "gta_iv",
            "gta-trilogy" => "gta_trilogy",
            _ => null
        };

        // Upload cover art to the Discord application's Rich Presence assets using
        // these exact keys. The separate 'vicestar' asset is used as the small badge.
        private static string GetPresenceCoverAssetKey(string assetKey) => assetKey switch
        {
            "gtaicon" => "gta_vi_cover",
            "rdr2" => "rdr2_cover",
            "gta_v" => "gta_v_cover",
            "gta_iv" => "gta_iv_cover",
            "gta_iii_de" => "gta_iii_de_cover",
            "gta_vc_de" => "gta_vc_de_cover",
            "gta_sa_de" => "gta_sa_de_cover",
            _ => assetKey
        };

        private void ShowInTray()
        {
            if (_trayIcon is not null)
            {
                _trayIcon.Visible = true;
                return;
            }

            var iconPath = Path.Combine(AppContext.BaseDirectory, "Resources", "Icons", "RockstarGamesLogo.ico");
            if (!File.Exists(iconPath))
                iconPath = Path.Combine(AppContext.BaseDirectory, "RockstarGamesLauncher.exe");

            _trayIconAsset = new System.Drawing.Icon(iconPath);
            var menu = new System.Windows.Forms.ContextMenuStrip
            {
                BackColor = System.Drawing.Color.FromArgb(29, 29, 29),
                ForeColor = System.Drawing.Color.FromArgb(220, 220, 220),
                Font = new System.Drawing.Font("Segoe UI", 9F),
                ShowImageMargin = false,
                Padding = new System.Windows.Forms.Padding(2),
                Renderer = new System.Windows.Forms.ToolStripProfessionalRenderer(new TrayMenuColorTable())
            };

            var openItem = CreateTrayMenuItem("Open");
            openItem.Click += (_, _) => RestoreFromTray();
            menu.Items.Add(openItem);

            var settingsItem = CreateTrayMenuItem("Settings");
            settingsItem.Click += (_, _) =>
            {
                if (DataContext is MainViewModel viewModel)
                    viewModel.SelectedPageIndex = 1;
                RestoreFromTray();
            };
            menu.Items.Add(settingsItem);

            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator
            {
                Margin = new System.Windows.Forms.Padding(6, 4, 6, 4)
            });

            var exitItem = CreateTrayMenuItem("Exit");
            exitItem.Click += (_, _) =>
            {
                _exitRequested = true;
                Close();
            };
            menu.Items.Add(exitItem);

            _trayIcon = new System.Windows.Forms.NotifyIcon
            {
                Icon = _trayIconAsset,
                Text = "ViceStar",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
        }

        private static System.Windows.Forms.ToolStripMenuItem CreateTrayMenuItem(string text) =>
            new(text)
            {
                BackColor = System.Drawing.Color.FromArgb(29, 29, 29),
                ForeColor = System.Drawing.Color.FromArgb(220, 220, 220),
                Padding = new System.Windows.Forms.Padding(8, 4, 24, 4),
                Margin = System.Windows.Forms.Padding.Empty
            };

        private sealed class TrayMenuColorTable : System.Windows.Forms.ProfessionalColorTable
        {
            private static readonly System.Drawing.Color MenuBackground = System.Drawing.Color.FromArgb(29, 29, 29);
            private static readonly System.Drawing.Color MenuHover = System.Drawing.Color.FromArgb(55, 55, 55);
            private static readonly System.Drawing.Color MenuBorderColor = System.Drawing.Color.FromArgb(88, 88, 88);

            public override System.Drawing.Color ToolStripDropDownBackground => MenuBackground;
            public override System.Drawing.Color ImageMarginGradientBegin => MenuBackground;
            public override System.Drawing.Color ImageMarginGradientMiddle => MenuBackground;
            public override System.Drawing.Color ImageMarginGradientEnd => MenuBackground;
            public override System.Drawing.Color MenuBorder => MenuBorderColor;
            public override System.Drawing.Color MenuItemBorder => MenuHover;
            public override System.Drawing.Color MenuItemSelected => MenuHover;
            public override System.Drawing.Color MenuItemSelectedGradientBegin => MenuHover;
            public override System.Drawing.Color MenuItemSelectedGradientEnd => MenuHover;
            public override System.Drawing.Color SeparatorDark => System.Drawing.Color.FromArgb(100, 100, 100);
            public override System.Drawing.Color SeparatorLight => MenuBackground;
            public override System.Drawing.Color ToolStripBorder => MenuBorderColor;
        }

        private void RestoreFromTray()
        {
            Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
        }

        private void Window_Closing(object? sender, CancelEventArgs e)
        {
            if (!_exitRequested && LauncherSettings.MinimizeOnClose)
            {
                e.Cancel = true;
                ShowInTray();
                Hide();
                return;
            }

            if (_trayIcon is not null)
                _trayIcon.Visible = false;
        }

        private void Window_Closed(object? sender, EventArgs e)
        {
            _gameMonitorTimer?.Stop();
            _overlayMonitorTimer?.Stop();
            _socialClubOverlayProcess?.Dispose();
            _socialClubOverlayProcess = null;
            _loadingTimer?.Stop();
            _loadingFallbackTimer?.Stop();
            if (_splashReleaseHandler is not null)
                CompositionTarget.Rendering -= _splashReleaseHandler;
            _trayIcon?.Dispose();
            _trayIconAsset?.Dispose();
            DiscordRichPresenceService.Shutdown();
            _trayIcon = null;
            _trayIconAsset = null;
        }

        private void StartLoadingAnimation()
        {
            try
            {
                var path = Path.Combine(AppContext.BaseDirectory, "Resources", "Gifs", "logo_loading_grey_128.gif");
                var decoder = new GifBitmapDecoder(new Uri(path), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                _loadingFrames = decoder.Frames.ToArray();
                if (_loadingFrames.Length == 0)
                    throw new InvalidDataException("The loading GIF contains no frames.");

                // Frame 0 is the nearly dark idle pose. The bundled GIF is stored
                // with full-canvas frames; frame 17 starts on its bright glint pose.
                _loadingFrameIndex = Math.Min(17, _loadingFrames.Length - 1);
                LoadingLogo.Source = _loadingFrames[_loadingFrameIndex];
                DevLogService.Info($"Loaded {_loadingFrames.Length} frames for the startup logo animation; starting on visible glint frame {_loadingFrameIndex}.");
                _loadingTimer = new DispatcherTimer { Interval = GetGifFrameDelay(_loadingFrames[_loadingFrameIndex]) };
                _loadingTimer.Tick += (_, _) =>
                {
                    _loadingFrameIndex = (_loadingFrameIndex + 1) % _loadingFrames.Length;
                    LoadingLogo.Source = _loadingFrames[_loadingFrameIndex];
                    _loadingTimer.Interval = GetGifFrameDelay(_loadingFrames[_loadingFrameIndex]);
                };
                _loadingTimer.Start();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UriFormatException or FileFormatException or NotSupportedException)
            {
                LoadingLogo.Source = TryFindResource("RockstarLogoVector") as ImageSource;
                DevLogService.Error("Could not load the animated Rockstar loading mark.", ex);
            }

            // Keep a bad page-load event from leaving the splash screen over the app forever.
            _loadingFallbackTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) };
            _loadingFallbackTimer.Tick += (_, _) =>
            {
                if (!_initialAssetsReady)
                {
                    _initialAssetsReady = true;
                    DevLogService.Info("Startup asset preload exceeded the 12 second fallback; continuing with available assets.");
                }

                if (DataContext is MainViewModel mainViewModel)
                {
                    mainViewModel.GamesPageView.SignalInitialContentReadyForFallback();
                    TryRevealInitialPage();
                }
            };
            _loadingFallbackTimer.Start();
        }

        private async Task PreloadStartupAssetsAsync(MainViewModel viewModel)
        {
            try
            {
                var games = viewModel.GamesPageViewModel.Games;
                await LauncherAssetCache.PreloadAsync(games);
                foreach (var game in games)
                    game.NotifyAssetsLoaded();
                _initialAssetsReady = true;
                TryRevealInitialPage();
            }
            catch (Exception ex)
            {
                DevLogService.Error("Startup artwork preload failed; continuing with available assets.", ex);
                _initialAssetsReady = true;
                TryRevealInitialPage();
            }
        }

        private void TryRevealInitialPage()
        {
            if (!_initialAssetsReady || !_initialVisualTreeReady || _revealDelayStarted || _initialPageRevealed)
                return;

            _revealDelayStarted = true;
            // Let the sidebar's first-load width animation finish behind the splash.
            var settleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            settleTimer.Tick += (_, _) =>
            {
                settleTimer.Stop();
                RevealInitialPage();
            };
            settleTimer.Start();
        }

        private static TimeSpan GetGifFrameDelay(BitmapFrame frame)
        {
            if (frame.Metadata is BitmapMetadata metadata)
            {
                try
                {
                    if (metadata.GetQuery("/grctlext/Delay") is ushort delayHundredths)
                        return TimeSpan.FromMilliseconds(Math.Clamp(delayHundredths * 10, 20, 1000) / 1.005);
                }
                catch (Exception ex) when (ex is NotSupportedException or ArgumentException)
                {
                    // Some GIF encoders omit frame-delay metadata.
                }
            }

            return TimeSpan.FromMilliseconds(30 / 1.005);
        }

        private void RevealInitialPage()
        {
            if (_initialPageRevealed)
                return;

            _initialPageRevealed = true;
            _loadingFallbackTimer?.Stop();

            // Keep the animated splash covering the app until the real page entrance
            // animation has finished. This prevents its dark page background from
            // flashing through while the logo, action button, and news are fading in.
            if (DataContext is MainViewModel mainViewModel)
                mainViewModel.GamesPageView.AnimateInitialContent();

            foreach (var header in new UIElement[] { WindowControls, HeaderNavigation })
            {
                header.Visibility = Visibility.Visible;
            }

        }

        private void ReleaseSplashAfterPageRender()
        {
            if (!_initialEntranceAnimationCompleted || _splashReleaseHandler is not null)
                return;

            _splashReleaseHandler = (_, _) =>
            {
                if (_splashReleaseHandler is not null)
                    CompositionTarget.Rendering -= _splashReleaseHandler;
                _splashReleaseHandler = null;
                LoadingOverlay.Visibility = Visibility.Collapsed;
                _loadingTimer?.Stop();
                DevLogService.Info("Loading screen dismissed after the completed game page reached a composition frame.");
            };
            CompositionTarget.Rendering += _splashReleaseHandler;
        }

        private static string GetProfileSettingsDirectory() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RockstarGamesLauncher");

        private static string GetProfileConfigurationPath() => Path.Combine(GetProfileSettingsDirectory(), "launcher.cfg");

        private void LoadSavedProfilePicture()
        {
            try
            {
                var profilePictureFileName = "profile.png";
                var configPath = GetProfileConfigurationPath();
                if (File.Exists(configPath))
                {
                    var configuredValue = File.ReadLines(configPath)
                        .FirstOrDefault(line => line.StartsWith("profilePicture=", StringComparison.OrdinalIgnoreCase))?
                        .Split('=', 2).LastOrDefault();
                    if (!string.IsNullOrWhiteSpace(configuredValue) &&
                        string.Equals(Path.GetFileName(configuredValue), configuredValue, StringComparison.Ordinal))
                    {
                        profilePictureFileName = configuredValue;
                    }
                }

                var profilePicturePath = Path.Combine(GetProfileSettingsDirectory(), profilePictureFileName);
                if (File.Exists(profilePicturePath))
                {
                    var updatedUtc = File.GetLastWriteTimeUtc(profilePicturePath);
                    if (updatedUtc == _profilePictureLastLoadedUtc)
                        return;
                    ProfilePictureImage.Source = LoadPng(profilePicturePath);
                    _profilePictureLastLoadedUtc = updatedUtc;
                }
            }

            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
            {
                // Keep the bundled default avatar if a saved custom image is invalid or unavailable.
            }
        }

        private void ProfilePicture_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Title = "Choose a profile picture",
                Filter = "PNG images (*.png)|*.png",
                CheckFileExists = true,
                Multiselect = false
            };

            if (dialog.ShowDialog(this) != true)
                return;

            try
            {
                var image = LoadPng(dialog.FileName);
                var settingsDirectory = GetProfileSettingsDirectory();
                var savedPath = Path.Combine(settingsDirectory, "profile.png");
                Directory.CreateDirectory(settingsDirectory);
                File.Copy(dialog.FileName, savedPath, overwrite: true);
                File.SetLastWriteTimeUtc(savedPath, DateTime.UtcNow);
                LauncherSettings.SetString("profilePicture", "profile.png");
                SocialClubOverlayIntegration.SyncLauncherPictureToOverlay(savedPath);
                ProfilePictureImage.Source = image;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
            {
                MessageBox.Show(
                    $"The profile picture could not be saved. Choose a valid PNG image and try again.\n\n{ex.Message}",
                    "Could not save profile picture",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void LogoHome_Click(object sender, RoutedEventArgs e)
        {
            if (DataContext is MainViewModel viewModel)
                viewModel.SelectedPageIndex = 0;
        }

        private static BitmapSource LoadPng(string path)
        {
            using var stream = File.OpenRead(path);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            if (decoder is not PngBitmapDecoder)
                throw new NotSupportedException("The selected file is not a PNG image.");

            var frame = decoder.Frames[0];
            frame.Freeze();
            return frame;
        }

        public void ShowPolicy(string policyTitle)
        {
            PolicyTitle.Text = LocalizationManager.Translate(policyTitle);
            PolicyContent.Children.Clear();
            AddPolicyDocument(policyTitle);

            PolicyModal.Visibility = Visibility.Visible;
            LocalizationManager.Refresh(this);
        }

        private void AddPolicyDocument(string policyTitle)
        {
            var fileName = policyTitle switch
            {
                "Terms of Service" => "TermsOfService.txt",
                "Privacy Policy" => "PrivacyPolicy.txt",
                "End User License Agreement" => "EndUserLicenseAgreement.txt",
                "Third-Party Licenses" => "ThirdPartyLicenses.txt",
                _ => null
            };

            if (fileName is null)
            {
                AddBodyText("This policy is not available.");
                return;
            }

            var legalRoot = Path.Combine(AppContext.BaseDirectory, "Resources", "Legal");
            var localizedFilePath = Path.Combine(legalRoot, LauncherSettings.Language, fileName);
            var filePath = File.Exists(localizedFilePath)
                ? localizedFilePath
                : Path.Combine(legalRoot, fileName);
            if (!File.Exists(filePath))
            {
                AddBodyText("The policy document could not be loaded. Rebuild or reinstall the Launcher to restore its legal documents.");
                return;
            }

            var document = File.ReadAllText(filePath);
            foreach (var block in document.Split(new[] { "\r\n\r\n", "\n\n" }, StringSplitOptions.RemoveEmptyEntries))
            {
                var lines = block.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length == 0)
                    continue;

                var firstLine = lines[0].Trim();
                var isDocumentTitle = firstLine.StartsWith("ViceStar —", StringComparison.Ordinal);
                var isSectionHeading = char.IsDigit(firstLine[0]) && firstLine.Contains('.');
                if (isDocumentTitle || isSectionHeading || firstLine == "NOTICE")
                {
                    AddPolicyHeading(firstLine);
                    lines = lines.Skip(1).ToArray();
                }

                foreach (var line in lines)
                    AddBodyText(line.Trim());
            }
        }

        private void AddPolicyHeading(string text)
        {
            var heading = new TextBlock
            {
                Margin = new Thickness(0, 12, 0, 10),
                FontSize = text.StartsWith("[LAUNCHER NAME]", StringComparison.Ordinal) ? 22 : 16,
                FontWeight = FontWeights.SemiBold,
                Foreground = Brushes.White
            };
            heading.Text = LocalizationManager.Translate(text);
            PolicyContent.Children.Add(heading);
        }

        private void AddBodyText(string text)
        {
            PolicyContent.Children.Add(new TextBlock
            {
                Text = LocalizationManager.Translate(text),
                Margin = new Thickness(0, 0, 10, 18),
                FontSize = 14,
                LineHeight = 18,
                Foreground = new SolidColorBrush(Color.FromRgb(160, 162, 165)),
                TextWrapping = TextWrapping.Wrap
            });
        }

        private void ClosePolicy_Click(object sender, RoutedEventArgs e) => PolicyModal.Visibility = Visibility.Collapsed;

        private void DragApp(object sender, MouseButtonEventArgs e)
        {
            // Ignore mouse events bubbling from title bar buttons so their clicks work.
            if (e.OriginalSource is DependencyObject source)
            {
                while (source is not null)
                {
                    if (source is Button)
                        return;

                    source = VisualTreeHelper.GetParent(source);
                }
            }

            DragMove();
        }

        private void MinimizeApp(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

        private void MaximizeApp(object sender, RoutedEventArgs e)
        {
            if (WindowState is WindowState.Maximized)
                WindowState = WindowState.Normal;
            else
                WindowState = WindowState.Maximized;
        }

        private void CloseApp(object sender, RoutedEventArgs e) => Close();
    }
}
