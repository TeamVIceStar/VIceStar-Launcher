using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RockstarGamesLauncher.Models;
using RockstarGamesLauncher.Services;

namespace RockstarGamesLauncher.ViewModels
{
    public partial class GamesViewModel : ObservableObject, IDisposable
    {
        private FileSystemWatcher? _acfWatcher;
        private System.Threading.Timer? _refreshDebounce;

        public ObservableCollection<GameModel> Games { get; set; }

        [ObservableProperty]
        public GameModel? selectedGame;

        [ObservableProperty]
        private string selectedGameButtonText = "PLAY NOW";

        [ObservableProperty]
        private string? selectedGameExecutablePath;

        [ObservableProperty]
        private bool isTrilogyChooserOpen;

        [ObservableProperty]
        private bool isGtaIiiInstalled;

        [ObservableProperty]
        private bool isViceCityInstalled;

        [ObservableProperty]
        private bool isSanAndreasInstalled;

        [ObservableProperty]
        private string? pressedTrilogyGameSlug;

        [ObservableProperty]
        private string injectStatus = string.Empty;

        [ObservableProperty]
        private bool isInjecting;

        private string? _gtaIiiExecutablePath;
        private string? _viceCityExecutablePath;
        private string? _sanAndreasExecutablePath;

        [ObservableProperty]
        public bool isExpanded = true;

        public GamesViewModel()
        {
            LocalizationManager.LanguageChanged += (_, _) => RefreshSelectedGameInstall();
            GameInstallLocator.InstallFoldersChanged += OnInstallFoldersChanged;
            Games = GetGames();
            SelectedGame = Games.FirstOrDefault();
            StartSteamappsWatcher();
            SyncAllPatchWatchers();
        }

        partial void OnSelectedGameChanged(GameModel? value)
        {
            InjectStatus = string.Empty;
            RefreshSelectedGameInstall();
        }

        public void RefreshSelectedGameInstall()
        {
            var game = SelectedGame;
            SelectedGameExecutablePath = GameInstallLocator.FindExecutable(game?.Slug);
            var luaReady = game is null || game.LuaToolsAppId == 0 ||
                           SteamLibraryManager.HasLuaPackage(game.LuaToolsAppId);
            // GTA VI remains a static product-page action. Other Lua-enabled titles
            // offer PLAY NOW only when both the executable and its managed Lua package
            // are present in the selected Steam folder.
            SelectedGameButtonText = game?.Slug == "gta-vi" ||
                                     (SelectedGameExecutablePath is not null && luaReady)
                ? LocalizationManager.Translate("PLAY NOW")
                : LocalizationManager.Translate("INJECT STEAM");
            if (DevLogService.IsEnabled && game?.Slug is { } slug)
            {
                var luaStatus = game.LuaToolsAppId == 0 ? "not applicable" : (luaReady ? "present" : "missing");
                DevLogService.Info($"Selected game '{game.Name}' ({slug}); detected path: {SelectedGameExecutablePath ?? "<none>"}; Lua package: {luaStatus}; button: {SelectedGameButtonText}.");
                DevLogService.Info(GameInstallLocator.GetDetectionReport(slug));
            }
        }

        private void OnInstallFoldersChanged(object? sender, EventArgs e)
        {
            if (Application.Current?.Dispatcher.CheckAccess() == true)
                RefreshSelectedGameInstall();
            else
                Application.Current?.Dispatcher.BeginInvoke(RefreshSelectedGameInstall);
        }

        // ── Steamapps filesystem watcher ─────────────────────────────────────

        private string? GetSteamPath()
        {
            var path = LauncherSettings.SteamInstallDirectory;
            if (string.IsNullOrWhiteSpace(path))
                path = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            return string.IsNullOrWhiteSpace(path) ? null : path.Replace('/', '\\');
        }

        private void StartSteamappsWatcher()
        {
            var steamPath = GetSteamPath();
            if (steamPath is null) return;

            var steamapps = Path.Combine(steamPath, "steamapps");
            if (!Directory.Exists(steamapps)) return;

            try
            {
                _acfWatcher = new FileSystemWatcher(steamapps)
                {
                    Filter = "appmanifest_*.acf",
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite,
                    EnableRaisingEvents = true,
                };
                _acfWatcher.Created += OnSteamLibraryChanged;
                _acfWatcher.Changed += OnSteamLibraryChanged;
                _acfWatcher.Renamed += OnSteamLibraryChanged;
                _acfWatcher.Deleted += OnSteamLibraryChanged;
                DevLogService.Info($"Watching steamapps at '{steamapps}' for library changes.");
            }
            catch (Exception ex)
            {
                DevLogService.Error($"Could not start steamapps watcher: {ex.Message}");
            }
        }

        private void OnSteamLibraryChanged(object sender, FileSystemEventArgs e)
        {
            // Debounce: Steam writes ACF files in multiple passes; wait 600 ms quiet period.
            _refreshDebounce?.Dispose();
            _refreshDebounce = new System.Threading.Timer(_ =>
            {
                Application.Current?.Dispatcher.Invoke(RefreshSelectedGameInstall);
                // If a new ACF appeared, a game was just installed — apply the fix
                // in the background for every slug that has it enabled.
                if (e.ChangeType is WatcherChangeTypes.Created or WatcherChangeTypes.Changed)
                    _ = ApplyFixForNewInstallAsync();
            }, null, 600, System.Threading.Timeout.Infinite);
        }

        private async Task ApplyFixForNewInstallAsync()
        {
            foreach (var slug in RockstarFixService.PatchedSlugs)
            {
                if (!RockstarFixService.IsEnabled(slug)) continue;
                var execPath = GameInstallLocator.FindExecutable(slug);
                if (string.IsNullOrWhiteSpace(execPath)) continue;
                var gameRoot = RockstarFixService.ResolveGameRoot(slug, execPath);
                if (string.IsNullOrWhiteSpace(gameRoot)) continue;
                SyncPatchWatcher(slug, gameRoot);
                var result = await RockstarFixService.ApplyFixAsync(slug, gameRoot);
                if (result.Applied > 0)
                    DevLogService.Info($"RockstarFix post-install apply for '{slug}': {result.Applied} applied, {result.Skipped} skipped.");
            }
        }

        private async Task ApplyRockstarFixIfEnabledAsync(string? slug, string? executablePath)
        {
            if (string.IsNullOrWhiteSpace(slug) || string.IsNullOrWhiteSpace(executablePath))
                return;
            if (!RockstarFixService.HasPatchPack(slug) || !RockstarFixService.IsEnabled(slug))
                return;

            var gameRoot = RockstarFixService.ResolveGameRoot(slug, executablePath);
            if (string.IsNullOrWhiteSpace(gameRoot)) return;

            SyncPatchWatcher(slug, gameRoot);
            var result = await RockstarFixService.ApplyFixAsync(slug, gameRoot);
            if (result.Failed > 0)
                DevLogService.Error($"RockstarFix pre-launch for '{slug}': {result.Failed} file(s) failed — {result.Error}");
            else if (result.Applied > 0)
                DevLogService.Info($"RockstarFix pre-launch for '{slug}': {result.Applied} applied, {result.Skipped} skipped.");
        }

        private static void SyncPatchWatcher(string slug, string gameRoot) =>
            GamePatchWatcherRegistry.Sync(slug, gameRoot);

        private void SyncAllPatchWatchers()
        {
            foreach (var slug in RockstarFixService.PatchedSlugs)
            {
                var execPath = GameInstallLocator.FindExecutable(slug);
                var gameRoot = execPath is not null ? RockstarFixService.ResolveGameRoot(slug, execPath) : null;
                GamePatchWatcherRegistry.Sync(slug, gameRoot);
            }
        }

        public void Dispose()
        {
            GameInstallLocator.InstallFoldersChanged -= OnInstallFoldersChanged;
            _refreshDebounce?.Dispose();
            _refreshDebounce = null;
            _acfWatcher?.Dispose();
            _acfWatcher = null;
            GamePatchWatcherRegistry.StopAll();
        }

        static ObservableCollection<GameModel> GetGames()
        {
            var gamesFile = Path.Combine(AppContext.BaseDirectory, "Resources", "Data", "games.json");
            using StreamReader file = new(gamesFile);
            string json = file.ReadToEnd();
            return JsonSerializer.Deserialize<ObservableCollection<GameModel>>(json) ?? [];
        }

        [RelayCommand]
        private async Task LaunchSelectedGame()
        {
            if (SelectedGame is null)
                return;

            RefreshSelectedGameInstall();

            if (SelectedGame.Slug == "gta-trilogy")
            {
                RefreshTrilogyAvailability();
                IsTrilogyChooserOpen = true;
                return;
            }

            // Grand Theft Auto VI is launched via ViceStarRAGEhandler.dll —
            // the handler scans drives, sets up the full RAGE environment, and
            // starts GrandTheftAutoVI.exe with the right parameters.
            if (SelectedGame.Slug == "gta-vi")
            {
                await LaunchGrandTheftAutoVIAsync();
                return;
            }

            if (SelectedGame.LuaToolsAppId != 0 && !SteamLibraryManager.HasLuaPackage(SelectedGame.LuaToolsAppId))
            {
                await InstallLuaToolsPackAsync(SelectedGame.LuaToolsAppId, SelectedGame.Name ?? "the selected game", SelectedGame.Slug);
                return;
            }

            if (SelectedGameExecutablePath is null)
            {
                if (SelectedGame.LuaToolsAppId != 0)
                    await InstallLuaToolsPackAsync(SelectedGame.LuaToolsAppId, SelectedGame.Name ?? "the selected game", SelectedGame.Slug);
                else
                    InjectStatus = "No installed game executable or LuaTools package is configured for this title.";
                return;
            }

            await ApplyRockstarFixIfEnabledAsync(SelectedGame.Slug, SelectedGameExecutablePath);
            LaunchExecutable(SelectedGameExecutablePath, SelectedGame.Name ?? "the selected game");
        }

        private async Task LaunchGrandTheftAutoVIAsync(int mode = 0)
        {
            if (IsInjecting) return;

            DevLogService.Info($"GTA VI launch requested via ViceStarRAGEhandler. Mode={mode}.");

            var oldText = SelectedGameButtonText;
            SelectedGameButtonText = "LAUNCHING...";
            IsInjecting = true;
            InjectStatus = "Starting Grand Theft Auto VI…";

            try
            {
                // Ensure the game path is known before launching.
                var gamePath = await ViceStarRAGEhandlerClient.GetGamePathAsync();
                if (string.IsNullOrWhiteSpace(gamePath))
                {
                    InjectStatus = "Scanning for GTA VI game files…";
                    DevLogService.Info("RAGE: game path not configured, scanning drives.");
                    var (found, foundPath, scanErr) = await ViceStarRAGEhandlerClient.ScanForGameAsync();
                    if (!found)
                    {
                        // The standalone loader has its own drive scan. Do not make
                        // the optional native settings bridge a prerequisite for Play Now.
                        if (mode == 0)
                        {
                            gamePath = null;
                            DevLogService.Warning($"RAGE path scan unavailable; starting the GTA VI loader's fallback discovery. Detail: {scanErr}");
                        }
                        else
                        {
                            InjectStatus = string.IsNullOrWhiteSpace(scanErr)
                                ? "Grand Theft Auto VI not found. Set the game folder in Settings."
                                : scanErr;
                            DevLogService.Error($"RAGE: scan failed: {scanErr}");
                            return;
                        }
                    }
                    else
                    {
                        gamePath = foundPath;
                        DevLogService.Info($"RAGE: game found at '{gamePath}'.");
                    }
                }

                InjectStatus = "Launching Grand Theft Auto VI…";
                var expectedProcessName = mode == 0 ? GetExpectedGtaViProcessName(gamePath) : null;
                var existingProcessIds = expectedProcessName is null
                    ? null
                    : GetProcessIdsByName(expectedProcessName);
                var (launched, launchErr) = mode == 0
                    ? await LaunchGtaViLoaderAsync(gamePath)
                    : await ViceStarRAGEhandlerClient.LaunchGameAsync(mode);
                if (!launched)
                {
                    InjectStatus = string.IsNullOrWhiteSpace(launchErr)
                        ? "Could not start Grand Theft Auto VI."
                        : launchErr;
                    DevLogService.Error($"RAGE: launch failed: {launchErr}");

                    System.Windows.MessageBox.Show(
                        $"Could not start Grand Theft Auto VI.\n\n{launchErr}",
                        "Could not launch game",
                        System.Windows.MessageBoxButton.OK,
                        System.Windows.MessageBoxImage.Error);
                    return;
                }

                if (expectedProcessName is not null && existingProcessIds is not null)
                {
                    InjectStatus = "Waiting for Grand Theft Auto VI to start…";
                    var gameStarted = await WaitForNewProcessAsync(
                        expectedProcessName,
                        existingProcessIds,
                        TimeSpan.FromMinutes(2));
                    if (!gameStarted)
                    {
                        InjectStatus = "Grand Theft Auto VI did not appear in the process list.";
                        DevLogService.Error($"GTA VI loader started, but process '{expectedProcessName}' did not appear within 2 minutes.");
                        return;
                    }
                }

                DevLogService.Info("RAGE: Grand Theft Auto VI launched successfully.");
                InjectStatus = "Grand Theft Auto VI is running.";
            }
            finally
            {
                IsInjecting = false;
                SelectedGameButtonText = oldText;
            }
        }

        private static string GetExpectedGtaViProcessName(string? gamePath)
        {
            if (!string.IsNullOrWhiteSpace(gamePath) && File.Exists(gamePath))
                return Path.GetFileNameWithoutExtension(gamePath);

            return "game_scarlett_master";
        }

        private static HashSet<int> GetProcessIdsByName(string processName)
        {
            var processIds = new HashSet<int>();
            foreach (var process in Process.GetProcessesByName(processName))
            {
                using (process)
                    processIds.Add(process.Id);
            }
            return processIds;
        }

        private static async Task<bool> WaitForNewProcessAsync(
            string processName,
            HashSet<int> existingProcessIds,
            TimeSpan timeout)
        {
            var startedAt = DateTime.UtcNow;
            while (DateTime.UtcNow - startedAt < timeout)
            {
                foreach (var process in Process.GetProcessesByName(processName))
                {
                    using (process)
                    {
                        if (!existingProcessIds.Contains(process.Id))
                            return true;
                    }
                }

                await Task.Delay(200);
            }

            return false;
        }

        private static async Task<(bool Success, string Error)> LaunchGtaViLoaderAsync(string? gamePath)
        {
            try
            {
                var loaderExe = Path.Combine(AppContext.BaseDirectory, "GTAVILoader", "GrandTheftAutoVI_Loader.exe");
                if (!File.Exists(loaderExe))
                    return (false, $"The GTA VI loader is missing from the launcher files:\n{loaderExe}");

                var startInfo = new ProcessStartInfo(loaderExe)
                {
                    WorkingDirectory = Path.GetDirectoryName(loaderExe)!,
                    UseShellExecute = false
                };

                string? gameExe = null;
                if (!string.IsNullOrWhiteSpace(gamePath))
                {
                    gameExe = File.Exists(gamePath)
                        ? gamePath
                        : Path.Combine(gamePath, "game_scarlett_master.exe");
                    if (!File.Exists(gameExe))
                        return (false, $"GTA VI executable was not found in the configured folder:\n{gamePath}");

                    startInfo.ArgumentList.Add("--game");
                    startInfo.ArgumentList.Add(gameExe);
                    startInfo.Environment["RAGE_GAME_DIR"] = Path.GetDirectoryName(gameExe)!;
                }

                var engineExe = await ViceStarRAGEhandlerClient.GetHandlerExePathAsync();
                if (!string.IsNullOrWhiteSpace(engineExe) && File.Exists(engineExe))
                {
                    startInfo.ArgumentList.Add("--engine");
                    startInfo.ArgumentList.Add(engineExe);
                }

                Process.Start(startInfo);
                DevLogService.Info(gameExe is null
                    ? $"Started GTA VI loader '{loaderExe}' without a configured game path; loader fallback discovery will run."
                    : $"Started GTA VI loader '{loaderExe}' for game '{gameExe}'.");
                return (true, string.Empty);
            }
            catch (Exception ex)
            {
                return (false, ex.Message);
            }
        }

        /// <summary>
        /// Launches Grand Theft Auto VI with a specific mode (1–6).
        /// Called from the GTA VI settings window (F1 menu).
        /// </summary>
        public Task LaunchGtaVIWithModeAsync(int mode) => LaunchGrandTheftAutoVIAsync(mode);

        private void RefreshTrilogyAvailability()
        {
            var executables = GameInstallLocator.FindTrilogyExecutables();
            _gtaIiiExecutablePath = executables["gta-trilogy-iii"];
            _viceCityExecutablePath = executables["gta-trilogy-vice-city"];
            _sanAndreasExecutablePath = executables["gta-trilogy-san-andreas"];
            IsGtaIiiInstalled = _gtaIiiExecutablePath is not null;
            IsViceCityInstalled = _viceCityExecutablePath is not null;
            IsSanAndreasInstalled = _sanAndreasExecutablePath is not null;
        }

        [RelayCommand]
        private void CloseTrilogyChooser() => IsTrilogyChooserOpen = false;

        [RelayCommand]
        private async Task LaunchTrilogyGame(string? slug)
        {
            if (slug is null)
                return;

            var (path, name) = slug switch
            {
                "gta-trilogy-iii" => (_gtaIiiExecutablePath, "Grand Theft Auto III – The Definitive Edition"),
                "gta-trilogy-vice-city" => (_viceCityExecutablePath, "Grand Theft Auto: Vice City – The Definitive Edition"),
                "gta-trilogy-san-andreas" => (_sanAndreasExecutablePath, "Grand Theft Auto: San Andreas – The Definitive Edition"),
                _ => (null, "the selected game")
            };

            var appId = slug switch
            {
                "gta-trilogy-iii" => 1546970u,
                "gta-trilogy-vice-city" => 1546990u,
                "gta-trilogy-san-andreas" => 1547000u,
                _ => 0u
            };

            try
            {
                PressedTrilogyGameSlug = slug;
                await Task.Delay(130);
            }
            finally
            {
                PressedTrilogyGameSlug = null;
            }

            if (path is null && appId != 0)
            {
                IsTrilogyChooserOpen = false;
                await InstallLuaToolsPackAsync(appId, name, slug);
                return;
            }

            if (path is null)
                return;

            if (appId != 0 && !SteamLibraryManager.HasLuaPackage(appId))
            {
                IsTrilogyChooserOpen = false;
                await InstallLuaToolsPackAsync(appId, name, slug);
                return;
            }

            IsTrilogyChooserOpen = false;
            await ApplyRockstarFixIfEnabledAsync(slug, path);
            LaunchExecutable(path, name);
        }

        private async Task InstallLuaToolsPackAsync(uint appId, string gameName, string? gameSlug)
        {
            if (IsInjecting)
                return;

            if (SteamLibraryManager.HasLuaPackage(appId))
            {
                var existingInstall = gameSlug is null ? null : GameInstallLocator.FindExecutable(gameSlug);
                DevLogService.Info($"LuaTools install skipped for {gameName} (App {appId}); managed package already exists. Executable: '{existingInstall ?? "<not detected>"}'.");
                InjectStatus = existingInstall is null
                    ? $"The LuaTools package for {gameName} is already in Steam. Install the game through Steam, then return here to play."
                    : $"The LuaTools package for {gameName} is already in Steam. Select PLAY NOW to launch it.";
                RefreshSelectedGameInstall();
                return;
            }

            var steamPath = LauncherSettings.SteamInstallDirectory;
            if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
                steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            steamPath = steamPath?.Replace('/', '\\');

            if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
            {
                InjectStatus = "Select your Steam folder in Settings > SecuroServ first.";
                DevLogService.Error($"Lua install aborted for {gameName} (App {appId}): no Steam folder is available. Configured='{LauncherSettings.SteamInstallDirectory ?? "<empty>"}', registry='{Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) ?? "<empty>"}'.");
                return;
            }

            // ── Core injection check ──────────────────────────────────────────
            // ViceStarCore (or AetherCore / LumaCore) must be injected into the
            // running Steam process for lua packages to take effect. If none is
            // detected, copy the ViceStarCore + xinput proxy to Steam's root so
            // they load on the next Steam start.
            var coreActive = await ViceStarBridgeClient.IsActiveAsync();
            DevLogService.Info($"Core active check for App {appId}: {coreActive}.");
            if (!coreActive)
            {
                DevLogService.Info($"Core not detected; attempting to deploy ViceStarCore to '{steamPath}'.");
                var (deployed, deployError) = await ViceStarBridgeClient.DeployCoreAsync(steamPath);
                if (!deployed)
                {
                    // Files aren't bundled with this build yet — let the user know
                    // but still proceed with the lua install so the package is ready
                    // for when they manually set up a core or restart Steam.
                    DevLogService.Error($"VS_DeployCore failed for App {appId}: {deployError}");
                }
                else
                {
                    DevLogService.Info($"ViceStarCore deployed to '{steamPath}'; Steam restart required.");
                }

                // Write desk_path.cfg + provider_credentials.dat so ViceStarCore can
                // locate its data dir and authenticate against Hubcap on first boot.
                // Safe to call even when deploy failed — the vicestarcore dir may already
                // exist from a previous manual install.
                var (credsOk, credsError) = await Task.Run(() => CredentialService.WriteViceStarCredentials(steamPath));
                if (!credsOk)
                    DevLogService.Error($"CredentialService failed for App {appId}: {credsError}");
            }

            DevLogService.Info($"Starting LuaTools install for {gameName} (App {appId}) into Steam folder '{steamPath}'.");

            // Try to get a signed-in token; fall back to anonymous (free packs still work)
            var auth = LuaToolsAuthService.Instance;
            var token = await auth.TryGetAccessTokenAsync();
            bool isAnon = string.IsNullOrWhiteSpace(token);
            DevLogService.Info($"LuaTools auth state for App {appId}: {(isAnon ? "anonymous" : "signed in")}; token value not recorded.");
            var anonStatus = "Not signed in to LuaTools — installing free pack. Sign in from Settings > SecuroServ to unlock more content.";
            if (isAnon)
            {
                InjectStatus = anonStatus;
                token = string.Empty;
            }

            if (!isAnon)
            {
                InjectStatus = $"Installing LuaTools pack for {gameName}…";
            }

            token ??= string.Empty;

            IsInjecting = true;
            if (!isAnon)
                InjectStatus = $"Installing the LuaTools pack for {gameName}…";
            var oldButtonText = SelectedGameButtonText;
            SelectedGameButtonText = "INSTALLING...";

            try
            {
                var result = await ViceStarBridgeClient.InstallAsync(appId, token, steamPath);
                DevLogService.Info($"ViceStar bridge result for App {appId}: success={result.Success}; error='{result.Error}'.");
                if (!result.Success)
                {
                    InjectStatus = isAnon ? $"{anonStatus} {result.Error}" : result.Error;
                    return;
                }

                if (!coreActive)
                {
                    InjectStatus = isAnon
                        ? $"Free LuaTools pack installed for {gameName}. Restart Steam, then install the game and return here to play."
                        : $"LuaTools pack installed for {gameName}. Restart Steam, then install the game and return here to play.";
                }
                else
                {
                    InjectStatus = isAnon
                        ? $"Free LuaTools pack installed for {gameName}. Install the game through Steam, then return here to play."
                        : $"LuaTools pack installed for {gameName}. Install the game through Steam, then return here to play.";
                }

                // Clear stale manifest files bundled by lua.tools. The bundled manifests
                // carry old GIDs/sizes (e.g. 272 MB partial builds). Removing them lets
                // ViceStarCore's Hubcap service generate current manifests on first
                // download, which fixes both the displayed size and CDN authorization.
                var clearResult = await Task.Run(() => SteamLibraryManager.ClearDepotManifests(appId));
                if (!clearResult.Ok)
                    DevLogService.Error($"ClearDepotManifests failed for App {appId}: {clearResult.Error}");
                else
                    DevLogService.Info($"Stale depot manifests cleared for App {appId}.");

                RefreshSelectedGameInstall();

                // Deactivate any setManifestid pins in the lua so Steam queries Steam CM
                // for current manifest GIDs instead of using the stale pinned values.
                // Hubcap then generates accurate manifests for those current GIDs.
                var pinResult = await Task.Run(() => SteamLibraryManager.SetManifestPins(appId, false));
                if (!pinResult.Ok)
                    DevLogService.Error($"SetManifestPins(false) failed for App {appId}: {pinResult.Error}");
                else
                    DevLogService.Info($"Manifest pins deactivated for App {appId}.");

                // Pre-seed manifest files into depotcache via Hubcap → Ryuu → GitHub mirror
                // before Steam attempts to download, so ViceStarCore's ManifestBridge can
                // return code 0 immediately without blocking on a background Hubcap fetch.
                // A miss here is non-fatal — ViceStarCore handles on-demand fetching at
                // GetManifestRequestCode intercept time using provider_credentials.dat.
                var depotPairs = ManifestProviderService.GetDepotManifestPairs(appId).ToList();
                if (depotPairs.Count > 0)
                {
                    var seedResults = await ManifestProviderService.EnsureManifestsAsync(depotPairs, steamPath);
                    var seeded = seedResults.Count(r => r.Ok && r.Error != "already present");
                    var skipped = seedResults.Count(r => r.Error == "already present");
                    var missed = seedResults.Count(r => !r.Ok);
                    DevLogService.Info($"Manifest pre-seed for App {appId}: {seeded} fetched, {skipped} already cached, {missed} not found (ViceStarCore will fetch on-demand).");
                }

                // Register the new game in libraryfolders.vdf so Steam associates
                // it with a library folder (shows correct install path and size).
                await Task.Run(() => SteamLibraryManager.AddAppToLibraryFolders(appId));

                // Refresh all existing Lua packages — this is SFF's "refresh all Luas":
                // touching each file triggers ViceStarCore's DirWatch which fires
                // NotifyLicenseChanged + RequestAll(LibraryAppIds()) for the entire
                // library simultaneously, forcing Steam to reconcile all download sizes.
                await Task.Run(() => SteamLibraryManager.RefreshLuaPackages());
                DevLogService.Info($"Post-install library refresh complete for App {appId}.");

                if (gameSlug?.StartsWith("gta-trilogy-", StringComparison.OrdinalIgnoreCase) == true)
                    IsTrilogyChooserOpen = false;
            }
            finally
            {
                IsInjecting = false;
                SelectedGameButtonText = oldButtonText;
                RefreshSelectedGameInstall();
            }
        }

        private static void LaunchExecutable(string executablePath, string gameName)
        {
            try
            {
                using var process = Process.Start(new ProcessStartInfo(executablePath)
                {
                    UseShellExecute = true,
                    WorkingDirectory = Path.GetDirectoryName(executablePath) ?? AppContext.BaseDirectory
                });
                if (process is null)
                    DevLogService.Warning($"Launch request for {gameName} returned no process handle. Executable='{executablePath}'.");
                else
                    DevLogService.Info($"Launched {gameName}. Executable='{executablePath}'; PID={process.Id}.");
            }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
            {
                DevLogService.Error($"Could not start {gameName} from '{executablePath}'.", ex);
                MessageBox.Show(
                    $"Could not start {gameName}.\n\n{ex.Message}",
                    "Could not launch game",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        [RelayCommand]
        public void ToggleExpand() => IsExpanded = !IsExpanded;

        [RelayCommand]
        public void SelectGame(GameModel selectGame) => SelectedGame = selectGame;
    }
}
