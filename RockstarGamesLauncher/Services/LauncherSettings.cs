using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace RockstarGamesLauncher.Services
{
    public static class LauncherSettings
    {
        private static readonly string SettingsDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "RockstarGamesLauncher");
        private static readonly string ConfigurationPath = Path.Combine(SettingsDirectory, "launcher.cfg");
        private static readonly Dictionary<string, string> Values = LoadValues();

        public static bool LoadOnStartup => GetBoolean("loadOnStartup");
        public static bool MinimizeOnClose => GetBoolean("minimizeOnClose");
        public static bool HibernateWhenRunningGame => GetBoolean("hibernateWhenRunningGame");
        public static bool DiscordRichPresenceEnabled => SocialClubOverlayIntegration.GetDiscordRpcEnabled();
        public static int DiscordRpcUpdateIntervalSeconds => SocialClubOverlayIntegration.GetDiscordRpcUpdateIntervalSeconds();
        public const string DiscordApplicationId = "1575798510429667358";
        public static string? SteamInstallDirectory => GetString("steamInstallDirectory");
        public static string Language => GetString("language") ?? "en";

        public static string? GetString(string key) => Values.TryGetValue(key, out var value) ? value : null;

        public static void SetString(string key, string value) => SetValue(key, value);

        public static string? GetProtectedString(string key)
        {
            if (!Values.TryGetValue(key, out var stored) || !stored.StartsWith("dpapi:", StringComparison.Ordinal))
                return null;

            try
            {
                var encrypted = Convert.FromBase64String(stored[6..]);
                var plaintext = ProtectedData.Unprotect(encrypted, null, DataProtectionScope.CurrentUser);
                return Encoding.UTF8.GetString(plaintext);
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                DevLogService.Error($"Could not decrypt protected setting '{key}'.", ex);
                return null;
            }
        }

        public static void SetProtectedString(string key, string value)
        {
            var plaintext = Encoding.UTF8.GetBytes(value);
            var encrypted = ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
            SetValue(key, "dpapi:" + Convert.ToBase64String(encrypted));
        }

        public static void SetBoolean(string key, bool value) => SetValue(key, value ? "true" : "false");

        public static bool GetBoolean(string key) =>
            Values.TryGetValue(key, out var value) && bool.TryParse(value, out var enabled) && enabled;

        private static void SetValue(string key, string value)
        {
            Values[key] = value;
            Directory.CreateDirectory(SettingsDirectory);
            File.WriteAllLines(ConfigurationPath, Values.Select(pair => $"{pair.Key}={pair.Value}"));
        }

        private static Dictionary<string, string> LoadValues()
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(ConfigurationPath))
                    return values;

                foreach (var line in File.ReadLines(ConfigurationPath))
                {
                    var separator = line.IndexOf('=');
                    if (separator > 0)
                        values[line[..separator].Trim()] = line[(separator + 1)..].Trim();
                }
            }
            catch (IOException)
            {
                // Use defaults if settings cannot be read; the next change can recreate the file.
            }
            catch (UnauthorizedAccessException)
            {
                // Use defaults if settings cannot be read; the next change can recreate the file.
            }

            return values;
        }
    }
}
