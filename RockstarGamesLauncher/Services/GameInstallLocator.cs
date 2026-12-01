using System;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace RockstarGamesLauncher.Services
{
    public static class GameInstallLocator
    {
        public static event EventHandler? InstallFoldersChanged;
        private static readonly string InstallSettingsFile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RockstarGamesLauncher",
            "game-installs.json");
        private static readonly Dictionary<string, string> ManualInstallFolders = LoadManualInstallFolders();
        private static readonly string[] EpicInstallRoots = GetEpicInstallRoots().ToArray();
        private static readonly string[] RegisteredInstallRoots = GetRegisteredInstallRoots().ToArray();

        public static string? FindExecutable(string? slug)
        {
            if (string.IsNullOrWhiteSpace(slug))
                return null;

            if (string.Equals(slug, "gta-trilogy", StringComparison.OrdinalIgnoreCase))
                return FindTrilogyExecutables().Values.FirstOrDefault(path => path is not null);

            var search = GetSearchDefinition(slug);
            if (search is null)
                return null;

            foreach (var root in GetCandidateRoots(slug, search))
            {
                foreach (var relativeExecutable in search.Executables)
                {
                    var candidate = Path.Combine(root, relativeExecutable);
                    if (File.Exists(candidate))
                        return candidate;
                }
            }

            return null;
        }

        public static string GetDetectionReport(string slug)
        {
            if (string.Equals(slug, "gta-trilogy", StringComparison.OrdinalIgnoreCase))
                return string.Join(Environment.NewLine, new[]
                {
                    "Trilogy title detection:",
                    GetDetectionReport("gta-trilogy-iii"),
                    GetDetectionReport("gta-trilogy-vice-city"),
                    GetDetectionReport("gta-trilogy-san-andreas")
                });

            var search = GetSearchDefinition(slug);
            if (search is null)
                return $"No detection definition exists for '{slug}'.";

            var candidates = GetCandidateRoots(slug, search)
                .SelectMany(root => search.Executables.Select(executable => Path.Combine(root, executable)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var found = candidates.Where(File.Exists).ToArray();
            return $"Detection report for {slug}: {found.Length} executable(s) found.\n" +
                   string.Join(Environment.NewLine, candidates.Select(path => $"{(File.Exists(path) ? "FOUND " : "MISS  ")}{path}"));
        }

        private static HashSet<string> GetCandidateRoots(string slug, SearchDefinition search)
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (ManualInstallFolders.TryGetValue(slug, out var manualFolder))
                AddRoot(roots, manualFolder);
            else if (slug.StartsWith("gta-trilogy-", StringComparison.OrdinalIgnoreCase) &&
                     ManualInstallFolders.TryGetValue("gta-trilogy", out var trilogyFolder))
                AddRoot(roots, trilogyFolder);

            var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);

            foreach (var relativeRoot in search.ProgramRoots)
            {
                AddRoot(roots, Path.Combine(programFiles, relativeRoot));
                AddRoot(roots, Path.Combine(programFilesX86, relativeRoot));
            }

            foreach (var libraryRoot in GetSteamLibraryRoots())
            {
                foreach (var relativeRoot in search.SteamRoots)
                    AddRoot(roots, Path.Combine(libraryRoot, "steamapps", "common", relativeRoot));
            }

            foreach (var epicRoot in EpicInstallRoots)
                AddRoot(roots, epicRoot);

            foreach (var registeredRoot in RegisteredInstallRoots)
                AddRoot(roots, registeredRoot);

            return roots;
        }

        public static IReadOnlyDictionary<string, string?> FindTrilogyExecutables() =>
            new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            {
                ["gta-trilogy-iii"] = FindExecutable("gta-trilogy-iii"),
                ["gta-trilogy-vice-city"] = FindExecutable("gta-trilogy-vice-city"),
                ["gta-trilogy-san-andreas"] = FindExecutable("gta-trilogy-san-andreas")
            };

        public static string? GetManualInstallFolder(string slug) =>
            ManualInstallFolders.TryGetValue(slug, out var folder) ? folder : null;

        public static void SetManualInstallFolder(string slug, string folder)
        {
            if (!Directory.Exists(folder))
                throw new DirectoryNotFoundException("The selected install folder no longer exists.");

            ManualInstallFolders[slug] = Path.GetFullPath(folder);
            var directory = Path.GetDirectoryName(InstallSettingsFile)!;
            Directory.CreateDirectory(directory);
            File.WriteAllText(InstallSettingsFile, JsonSerializer.Serialize(ManualInstallFolders, new JsonSerializerOptions { WriteIndented = true }));
            InstallFoldersChanged?.Invoke(null, EventArgs.Empty);
        }

        public static bool ClearManualInstallFolder(string slug)
        {
            if (!ManualInstallFolders.Remove(slug, out var previousFolder))
                return false;

            try
            {
                var directory = Path.GetDirectoryName(InstallSettingsFile)!;
                Directory.CreateDirectory(directory);
                File.WriteAllText(InstallSettingsFile, JsonSerializer.Serialize(ManualInstallFolders, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch
            {
                ManualInstallFolders[slug] = previousFolder;
                throw;
            }

            InstallFoldersChanged?.Invoke(null, EventArgs.Empty);
            return true;
        }

        public static IReadOnlyDictionary<string, string?> ScanSupportedInstalls()
        {
            var results = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var slug in new[]
            {
                "gta-vi", "rdr2", "gta-trilogy-iii", "gta-trilogy-vice-city",
                "gta-trilogy-san-andreas", "gta-v", "gta-iv"
            })
                results[slug] = FindExecutable(slug);

            return results;
        }

        private static Dictionary<string, string> LoadManualInstallFolders()
        {
            try
            {
                if (File.Exists(InstallSettingsFile))
                    return JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(InstallSettingsFile)) ?? new(StringComparer.OrdinalIgnoreCase);
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                // Ignore invalid or inaccessible saved overrides and continue with automatic detection.
            }

            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        }

        private static SearchDefinition? GetSearchDefinition(string slug) => slug switch
        {
            "gta-vi" => new(
                ["Rockstar Games\\Grand Theft Auto VI", "Epic Games\\GTAVI"],
                ["Grand Theft Auto VI"],
                ["GrandTheftAutoVI.exe", "GTA6.exe", "PlayGTAVI.exe", "game_scarlett_master.exe"]),
            "rdr2" => new(
                ["Rockstar Games\\Red Dead Redemption 2", "Epic Games\\RedDeadRedemption2"],
                ["Red Dead Redemption 2"],
                ["RDR2.exe", "PlayRDR2.exe"]),
            "gta-trilogy-iii" => new(
                ["Rockstar Games\\GTA III - Definitive Edition", "Rockstar Games\\GTA III - The Definitive Edition", "Epic Games\\GTAIIIDefinitiveEdition"],
                ["GTA III - The Definitive Edition", "GTA III - Definitive Edition"],
                ["Gameface\\Binaries\\Win64\\LibertyCity.exe"]),
            "gta-trilogy-vice-city" => new(
                ["Rockstar Games\\GTA Vice City - Definitive Edition", "Epic Games\\GTAViceCityDefinitiveEdition"],
                ["GTA Vice City - Definitive Edition"],
                ["Gameface\\Binaries\\Win64\\ViceCity.exe"]),
            "gta-trilogy-san-andreas" => new(
                ["Rockstar Games\\GTA San Andreas - Definitive Edition", "Rockstar Games\\GTA San Andreas - The Definitive Edition", "Epic Games\\GTASanAndreasDefinitiveEdition"],
                ["GTA San Andreas - Definitive Edition"],
                ["Gameface\\Binaries\\Win64\\SanAndreas.exe"]),
            "gta-v" => new(
                ["Rockstar Games\\Grand Theft Auto V", "Rockstar Games\\Grand Theft Auto V Enhanced", "Epic Games\\GTAV"],
                ["Grand Theft Auto V", "Grand Theft Auto V Enhanced"],
                ["GTA5_Enhanced.exe", "GTA5.exe"]),
            "gta-iv" => new(
                ["Rockstar Games\\Grand Theft Auto IV", "Rockstar Games\\Grand Theft Auto IV\\GTAIV"],
                ["Grand Theft Auto IV"],
                ["GTAIV\\GTAIV.exe", "GTAIV.exe", "PlayGTAIV.exe"]),
            _ => null
        };

        private static IEnumerable<string> GetSteamLibraryRoots()
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var steamPath = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;

            AddRoot(roots, steamPath);
            AddRoot(roots, LauncherSettings.SteamInstallDirectory);
            AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"));
            AddRoot(roots, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam"));

            foreach (var root in roots.ToArray())
            {
                var libraryFile = Path.Combine(root, "steamapps", "libraryfolders.vdf");
                if (!File.Exists(libraryFile))
                    continue;

                string contents;
                try
                {
                    contents = File.ReadAllText(libraryFile);
                }
                catch (IOException)
                {
                    continue;
                }

                foreach (Match match in Regex.Matches(contents, "\\\"path\\\"\\s+\\\"([^\\\"]+)\\\""))
                    AddRoot(roots, match.Groups[1].Value.Replace("\\\\", "\\"));

                foreach (Match match in Regex.Matches(contents, "\\\"\\d+\\\"\\s+\\\"([A-Za-z]:\\\\\\\\[^\\\"]+)\\\""))
                    AddRoot(roots, match.Groups[1].Value.Replace("\\\\", "\\"));
            }

            return roots;
        }

        private static IEnumerable<string> GetEpicInstallRoots()
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var manifestsPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "Epic", "EpicGamesLauncher", "Data", "Manifests");

            if (!Directory.Exists(manifestsPath))
                return roots;

            foreach (var manifest in Directory.EnumerateFiles(manifestsPath, "*.item"))
            {
                try
                {
                    using var document = JsonDocument.Parse(File.ReadAllText(manifest));
                    if (document.RootElement.TryGetProperty("InstallLocation", out var installLocation))
                        AddRoot(roots, installLocation.GetString());
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
                {
                    // Ignore incomplete or unreadable launcher manifests.
                }
            }

            return roots;
        }

        private static IEnumerable<string> GetRegisteredInstallRoots()
        {
            var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            {
                foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
                {
                    try
                    {
                        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                        using var rockstarKey = baseKey.OpenSubKey(@"SOFTWARE\Rockstar Games");
                        if (rockstarKey is null)
                            continue;

                        AddRegistryPaths(roots, rockstarKey);
                        foreach (var subKeyName in rockstarKey.GetSubKeyNames())
                        {
                            using var subKey = rockstarKey.OpenSubKey(subKeyName);
                            if (subKey is not null)
                                AddRegistryPaths(roots, subKey);
                        }
                    }
                    catch (UnauthorizedAccessException)
                    {
                        // Registry access can be restricted on some machines.
                    }
                }
            }

            return roots;
        }

        private static void AddRegistryPaths(HashSet<string> roots, RegistryKey key)
        {
            foreach (var valueName in key.GetValueNames())
            {
                if (key.GetValue(valueName) is string value &&
                    (valueName.Contains("path", StringComparison.OrdinalIgnoreCase) ||
                     valueName.Contains("folder", StringComparison.OrdinalIgnoreCase) ||
                     valueName.Contains("location", StringComparison.OrdinalIgnoreCase)))
                {
                    AddRoot(roots, value);
                }
            }
        }

        private static void AddRoot(HashSet<string> roots, string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            var normalized = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            if (Directory.Exists(normalized))
                roots.Add(Path.GetFullPath(normalized));
        }

        private sealed record SearchDefinition(
            string[] ProgramRoots,
            string[] SteamRoots,
            string[] Executables);
    }
}
