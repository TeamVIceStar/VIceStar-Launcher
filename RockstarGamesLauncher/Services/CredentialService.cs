using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace RockstarGamesLauncher.Services
{
    /// <summary>
    /// Writes the two files that ViceStarCore reads at startup to locate its data
    /// directory and authenticate against the Hubcap manifest API:
    ///   • &lt;Steam&gt;\vicestarcore\desk_path.cfg   — absolute path to ViceStarData dir
    ///   • &lt;ViceStarData&gt;\config\provider_credentials.dat — DPAPI-encrypted JSON with API keys
    ///
    /// ViceStarCore (injected into steam.exe) reads these on its own boot sequence,
    /// so they must exist before or immediately after DeployCore runs.
    /// </summary>
    public static class CredentialService
    {
        private static readonly string ViceStarDataPath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ViceStarData");

        /// <summary>
        /// Writes desk_path.cfg into the Steam vicestarcore directory, then DPAPI-encrypts
        /// the saved Hubcap API key into provider_credentials.dat inside ViceStarData.
        ///
        /// Call this after a successful DeployCore and again whenever the Hubcap key changes.
        ///
        /// Returns (true, empty) even when no Hubcap key is configured — desk_path.cfg is
        /// still written so that ViceStarCore can find its other data (ACF backups, etc.).
        /// </summary>
        public static (bool Ok, string Error) WriteViceStarCredentials(string steamPath)
        {
            if (string.IsNullOrWhiteSpace(steamPath) || !Directory.Exists(steamPath))
                return (false, $"Steam path is not valid: '{steamPath}'.");

            try
            {
                // 1. Ensure the vicestarcore sub-directory and ViceStarData config dir exist.
                var vicestarCoreDir = Path.Combine(steamPath, "vicestarcore");
                Directory.CreateDirectory(vicestarCoreDir);

                var configDir = Path.Combine(ViceStarDataPath, "config");
                Directory.CreateDirectory(configDir);

                // 2. Write desk_path.cfg — always, even when no key is present.
                //    ViceStarCore reads this to find its data root for ACF backups,
                //    depot restore, and credentials. Without it g_state.deskDataDir stays
                //    empty and every feature that depends on deskDataDir silently skips.
                File.WriteAllText(
                    Path.Combine(vicestarCoreDir, "desk_path.cfg"),
                    ViceStarDataPath,
                    Encoding.UTF8);

                DevLogService.Info($"desk_path.cfg written → '{ViceStarDataPath}'.");

                // 3. Write provider_credentials.dat only when a Hubcap key is available.
                //    The JSON format matches what ProviderCredentials.cpp expects after
                //    CryptUnprotectData: { "hubcap_api_key": "<plaintext key>" }
                var hubcapKey = LauncherSettings.GetProtectedString("hubcapApiKey");
                if (!string.IsNullOrWhiteSpace(hubcapKey))
                {
                    var json = $"{{\"hubcap_api_key\":\"{hubcapKey}\"}}";
                    var plaintext = Encoding.UTF8.GetBytes(json);
                    var encrypted = ProtectedData.Protect(plaintext, null, DataProtectionScope.CurrentUser);
                    File.WriteAllBytes(Path.Combine(configDir, "provider_credentials.dat"), encrypted);
                    DevLogService.Info("provider_credentials.dat written with Hubcap key.");
                }
                else
                {
                    DevLogService.Info("Hubcap key not configured; provider_credentials.dat skipped.");
                }

                return (true, string.Empty);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
            {
                DevLogService.Error("CredentialService.WriteViceStarCredentials failed.", ex);
                return (false, ex.Message);
            }
        }
    }
}
