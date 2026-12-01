using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace RockstarGamesLauncher.Services
{
    public sealed record FixResult(int Applied, int Skipped, int Failed, string Error);

    /// <summary>
    /// Applies per-game Rockstar Launcher Fix files from embedded ZIP resources into
    /// the game's install directory. Idempotent: files already matching the embedded
    /// version (by SHA-256) are skipped. Triggered on Play and by the heartbeat watcher
    /// when Steam reverts a patched file.
    /// </summary>
    public static class RockstarFixService
    {
        // Slug → embedded ZIP name (Resources/Patches/{name}.zip)
        private static readonly Dictionary<string, string> PatchPacks = new(StringComparer.OrdinalIgnoreCase)
        {
            ["gta-trilogy-iii"]          = "GTAIII-DE",
            ["gta-trilogy-san-andreas"]  = "SA-DE",
            ["gta-v"]                    = "GTAV-Enhanced",
            ["gta-iv"]                   = "GTAIV",
            ["rdr2"]                     = "RDR2",
        };

        public static bool HasPatchPack(string slug) => PatchPacks.ContainsKey(slug);

        public static IEnumerable<string> PatchedSlugs => PatchPacks.Keys;

        // Reverse lookup: appId → slug, for dialogs that only know the appId.
        private static readonly Dictionary<uint, string> AppIdToSlug = new()
        {
            [1546970] = "gta-trilogy-iii",
            [1547000] = "gta-trilogy-san-andreas",
            [3240220] = "gta-v",
            [12210]   = "gta-iv",
            [1174180] = "rdr2",
        };

        public static string? GetSlugForAppId(uint appId) =>
            AppIdToSlug.TryGetValue(appId, out var slug) ? slug : null;

        public static bool IsEnabled(string slug) =>
            LauncherSettings.GetBoolean($"rockstarFixEnabled_{slug}");

        public static void SetEnabled(string slug, bool value) =>
            LauncherSettings.SetBoolean($"rockstarFixEnabled_{slug}", value);

        /// <summary>
        /// Applies (or re-applies) all patch files for the given slug into gameRoot.
        /// Files already matching the embedded version are skipped.
        /// </summary>
        public static async Task<FixResult> ApplyFixAsync(string slug, string gameRoot)
        {
            if (!PatchPacks.TryGetValue(slug, out var packName))
                return new FixResult(0, 0, 0, $"No patch pack registered for '{slug}'.");

            var stream = OpenPackStream(packName);
            if (stream is null)
                return new FixResult(0, 0, 0, $"Embedded patch pack '{packName}.zip' not found.");

            int applied = 0, skipped = 0, failed = 0;
            var errors = new List<string>();

            try
            {
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);

                var manifest = ReadManifest(zip);
                if (manifest is null)
                    return new FixResult(0, 0, 0, "Could not read manifest.json from patch pack.");

                foreach (var file in manifest.Files)
                {
                    var entryPath = file.Src;                          // e.g. "files/MTLX.dll"
                    var destFileName = Path.GetFileName(file.Src);     // "MTLX.dll"
                    var destRelDir = file.Dest.Replace('/', Path.DirectorySeparatorChar)
                                              .TrimEnd(Path.DirectorySeparatorChar);
                    var destDir = string.IsNullOrEmpty(destRelDir)
                        ? gameRoot
                        : Path.Combine(gameRoot, destRelDir);
                    var destPath = Path.Combine(destDir, destFileName);

                    var entry = zip.GetEntry(entryPath);
                    if (entry is null)
                    {
                        errors.Add($"ZIP entry '{entryPath}' missing.");
                        ++failed;
                        continue;
                    }

                    // Skip if on-disk file already matches embedded bytes (SHA-256).
                    if (await AlreadyAppliedAsync(entry, destPath))
                    {
                        ++skipped;
                        DevLogService.Info($"RockstarFix: skip {destFileName} (already applied).");
                        continue;
                    }

                    try
                    {
                        Directory.CreateDirectory(destDir);
                        await ExtractEntryAsync(entry, destPath);
                        ++applied;
                        DevLogService.Info($"RockstarFix: applied {destFileName} → {destPath}.");
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        errors.Add($"{destFileName}: {ex.Message}");
                        ++failed;
                        DevLogService.Error($"RockstarFix: failed to write {destPath}.", ex);
                    }
                }
            }
            finally
            {
                await stream.DisposeAsync();
            }

            return new FixResult(applied, skipped, failed,
                errors.Count > 0 ? string.Join("; ", errors) : string.Empty);
        }

        /// <summary>
        /// Returns the set of destination file paths the patch pack would write,
        /// relative to gameRoot. Used by the heartbeat watcher to know what to watch.
        /// </summary>
        public static List<string> GetWatchedPaths(string slug, string gameRoot)
        {
            var paths = new List<string>();
            if (!PatchPacks.TryGetValue(slug, out var packName))
                return paths;

            var stream = OpenPackStream(packName);
            if (stream is null) return paths;

            try
            {
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
                var manifest = ReadManifest(zip);
                if (manifest is null) return paths;

                foreach (var file in manifest.Files)
                {
                    var destFileName = Path.GetFileName(file.Src);
                    var destRelDir = file.Dest.Replace('/', Path.DirectorySeparatorChar)
                                              .TrimEnd(Path.DirectorySeparatorChar);
                    var destDir = string.IsNullOrEmpty(destRelDir)
                        ? gameRoot
                        : Path.Combine(gameRoot, destRelDir);
                    paths.Add(Path.Combine(destDir, destFileName));
                }
            }
            finally
            {
                stream.Dispose();
            }

            return paths;
        }

        // ── Helpers ──────────────────────────────────────────────────────────────

        /// <summary>
        /// Resolves the game's install root from the executable path using the
        /// manifest's installDir segment. e.g. for GTA IV, the exe is inside
        /// Grand Theft Auto IV\GTAIV\ but the install root is Grand Theft Auto IV\.
        /// </summary>
        public static string? ResolveGameRoot(string slug, string executablePath)
        {
            if (!PatchPacks.TryGetValue(slug, out var packName))
                return Path.GetDirectoryName(executablePath);

            var stream = OpenPackStream(packName);
            if (stream is null)
                return Path.GetDirectoryName(executablePath);

            string? installDir;
            try
            {
                using var zip = new ZipArchive(stream, ZipArchiveMode.Read);
                installDir = ReadManifest(zip)?.InstallDir;
            }
            finally
            {
                stream.Dispose();
            }

            if (string.IsNullOrWhiteSpace(installDir))
                return Path.GetDirectoryName(executablePath);

            // Walk the exe path upward looking for the installDir segment.
            var sep = new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar };
            var parts = executablePath.Split(sep, StringSplitOptions.RemoveEmptyEntries);
            for (int i = parts.Length - 1; i >= 0; i--)
            {
                if (string.Equals(parts[i], installDir, StringComparison.OrdinalIgnoreCase))
                    return string.Join(Path.DirectorySeparatorChar.ToString(), parts[..^(parts.Length - i - 1)]);
            }

            return Path.GetDirectoryName(executablePath);
        }

        private static async Task<bool> AlreadyAppliedAsync(ZipArchiveEntry entry, string destPath)
        {
            if (!File.Exists(destPath))
                return false;

            var diskInfo = new FileInfo(destPath);
            if (diskInfo.Length != entry.Length)
                return false;

            // Same size — compare SHA-256 to be certain.
            byte[] diskHash, embeddedHash;
            using (var sha = SHA256.Create())
            {
                await using var diskStream = new FileStream(destPath, FileMode.Open, FileAccess.Read,
                    FileShare.ReadWrite, 65536, useAsync: true);
                diskHash = await sha.ComputeHashAsync(diskStream);
            }

            using (var sha = SHA256.Create())
            {
                await using var entryStream = entry.Open();
                // ZipArchiveEntry streams are not seekable; buffer for hashing.
                using var ms = new MemoryStream((int)entry.Length);
                await entryStream.CopyToAsync(ms);
                ms.Position = 0;
                embeddedHash = await sha.ComputeHashAsync(ms);
            }

            return diskHash.AsSpan().SequenceEqual(embeddedHash);
        }

        private static async Task ExtractEntryAsync(ZipArchiveEntry entry, string destPath)
        {
            await using var src = entry.Open();
            await using var dst = new FileStream(destPath, FileMode.Create, FileAccess.Write,
                FileShare.None, 65536, useAsync: true);
            await src.CopyToAsync(dst);
        }

        private static Stream? OpenPackStream(string packName)
        {
            var asm = Assembly.GetExecutingAssembly();
            // Resource name: RockstarGamesLauncher.Resources.Patches.{packName}.zip
            // Hyphens in folder names become underscores in resource names.
            var resourceName = $"RockstarGamesLauncher.Resources.Patches.{packName.Replace('-', '_')}.zip";
            return asm.GetManifestResourceStream(resourceName);
        }

        private static PatchManifest? ReadManifest(ZipArchive zip)
        {
            var entry = zip.GetEntry("manifest.json");
            if (entry is null) return null;
            using var stream = entry.Open();
            return JsonSerializer.Deserialize<PatchManifest>(stream, JsonOptions);
        }

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true,
        };

        // ── Manifest schema ───────────────────────────────────────────────────────

        private sealed class PatchManifest
        {
            [JsonPropertyName("game")]       public string Game       { get; set; } = string.Empty;
            [JsonPropertyName("appId")]      public uint   AppId      { get; set; }
            [JsonPropertyName("installDir")] public string InstallDir { get; set; } = string.Empty;
            [JsonPropertyName("files")]      public List<PatchFile> Files { get; set; } = [];
        }

        private sealed class PatchFile
        {
            [JsonPropertyName("src")]  public string Src  { get; set; } = string.Empty;
            [JsonPropertyName("dest")] public string Dest { get; set; } = string.Empty;
        }
    }
}
