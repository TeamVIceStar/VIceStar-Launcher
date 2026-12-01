using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace RockstarGamesLauncher.Services
{
    public sealed record LuaGameInfo(uint AppId, string Name, bool UpdatesPinned);
    public sealed record LuaManifestEntry(int LineIndex, string DepotId, string ManifestId, bool Enabled, string ManifestQuote);
    public sealed record LuaManifestEdit(int LineIndex, string ManifestId, bool Enabled);

    /// <summary>
    /// File-I/O-only service for managing ViceStar Lua plugin files in Steam's stplug-in folder.
    /// All methods return value-tuple results — no exceptions are thrown to callers.
    /// </summary>
    public static class SteamLibraryManager
    {
        // ── Path helpers ──────────────────────────────────────────────────────

        private static string? GetSteamPath()
        {
            var path = LauncherSettings.SteamInstallDirectory;
            if (string.IsNullOrWhiteSpace(path))
                path = Microsoft.Win32.Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string;
            return string.IsNullOrWhiteSpace(path) ? null : path.Replace('/', '\\');
        }

        public static string? GetPluginPath()
        {
            var steam = GetSteamPath();
            if (steam is null) return null;
            var path = Path.Combine(steam, "config", "stplug-in");
            return Directory.Exists(path) ? path : null;
        }

        // ── libraryfolders.vdf registration ──────────────────────────────────

        /// <summary>
        /// Adds <paramref name="appId"/> to the first library folder's apps section in
        /// libraryfolders.vdf so Steam associates the game with that library.
        /// No-op if the app is already listed anywhere in the file.
        /// </summary>
        public static (bool Ok, string Error) AddAppToLibraryFolders(uint appId)
        {
            var steam = GetSteamPath();
            if (steam is null)
                return (false, "Steam path not set.");

            var vdfPath = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdfPath))
                return (false, "libraryfolders.vdf not found.");

            string text;
            try { text = File.ReadAllText(vdfPath); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { return (false, ex.Message); }

            // Already registered anywhere in the file — nothing to do.
            if (Regex.IsMatch(text, $"\"(?i){appId}\""))
                return (true, string.Empty);

            // Find the closing brace of the first "apps" block and insert there.
            var appsMatch = Regex.Match(text, "\"apps\"\\s*\\{", RegexOptions.IgnoreCase);
            if (!appsMatch.Success)
                return (false, "No apps section found in libraryfolders.vdf.");

            // Walk forward from the opening brace to find the matching closing brace.
            int depth = 0, insertAt = -1;
            for (int i = appsMatch.Index + appsMatch.Length - 1; i < text.Length; i++)
            {
                if (text[i] == '{') depth++;
                else if (text[i] == '}') { depth--; if (depth == 0) { insertAt = i; break; } }
            }

            if (insertAt < 0)
                return (false, "Malformed apps section in libraryfolders.vdf.");

            var entry = $"\t\t\t\"{appId}\"\t\t\"0\"\n";
            var newText = text.Insert(insertAt, entry);

            try { File.WriteAllText(vdfPath, newText); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { return (false, ex.Message); }

            return (true, string.Empty);
        }

        /// <summary>
        /// Deletes any .manifest files in depotcache that were bundled with this app's
        /// lua.tools package, then clears the sidecar's manifest list.
        /// Without local manifest files, Steam fetches current manifests from CDN and
        /// displays the correct full game download size instead of a stale partial value.
        /// </summary>
        public static (bool Ok, string Error) ClearDepotManifests(uint appId)
        {
            var pluginPath = GetPluginPath();
            if (pluginPath is null)
                return (false, "Steam plugin folder not found.");

            var sidecarPath = Path.Combine(pluginPath, $"{appId}.vicestar");
            if (!File.Exists(sidecarPath))
                return (true, string.Empty); // package not managed by ViceStar — nothing to do

            var steam = GetSteamPath() ?? string.Empty;
            var depotCacheDir = Path.Combine(steam, "depotcache");

            try
            {
                foreach (var manifest in ReadOwnedManifestNames(sidecarPath).ToList())
                {
                    if (IsManifestReferencedByOtherPackage(pluginPath, appId, manifest))
                        continue;
                    TryDelete(Path.Combine(depotCacheDir, manifest));
                }

                // Rewrite sidecar as empty so VS_Uninstall won't try to re-delete already-removed files.
                File.WriteAllText(sidecarPath, string.Empty);
                return (true, string.Empty);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (false, ex.Message);
            }
        }

        private static string? LuaPath(uint appId)
        {
            var dir = GetPluginPath();
            if (dir is null) return null;
            if (!File.Exists(Path.Combine(dir, $"{appId}.vicestar"))) return null;
            var file = Path.Combine(dir, $"{appId}.lua");
            return File.Exists(file) ? file : null;
        }

        /// <summary>Checks the actual Steam plug-in file; this is also used for packages not yet marked as ViceStar-managed.</summary>
        public static bool HasLuaPackage(uint appId)
        {
            var pluginPath = GetPluginPath();
            return pluginPath is not null && File.Exists(Path.Combine(pluginPath, $"{appId}.lua"));
        }

        // ── Scan ─────────────────────────────────────────────────────────────

        public static List<LuaGameInfo> ScanLuaGames()
        {
            var entries = new List<LuaGameInfo>();
            var pluginPath = GetPluginPath();
            if (pluginPath is null) return entries;

            foreach (var sidecar in Directory.EnumerateFiles(pluginPath, "*.vicestar"))
            {
                if (!uint.TryParse(Path.GetFileNameWithoutExtension(sidecar), out var appId))
                    continue;

                var file = Path.Combine(pluginPath, $"{appId}.lua");
                if (!File.Exists(file))
                    continue;

                string[] lines;
                try { lines = File.ReadAllLines(file); }
                catch (IOException) { continue; }

                entries.Add(new LuaGameInfo(appId, ExtractName(lines, appId), AreUpdatesPinned(lines)));
            }

            return entries;
        }

        /// <summary>
        /// Re-publishes the existing managed Lua files without contacting LuaTools.
        /// The atomic replace produces a filesystem change for ViceStarCore's watcher
        /// while avoiding a partial file being read by Steam.
        /// </summary>
        public static (int Refreshed, string Error) RefreshLuaPackages()
        {
            var pluginPath = GetPluginPath();
            if (pluginPath is null)
                return (0, "Steam plugin folder not found. Set your Steam path in Settings > SecuroServ.");

            var refreshed = 0;
            var errors = new List<string>();
            foreach (var game in ScanLuaGames())
            {
                var luaFile = Path.Combine(pluginPath, $"{game.AppId}.lua");
                try
                {
                    // Direct overwrite — generates FILE_NOTIFY_CHANGE_LAST_WRITE on the
                    // .lua file itself. An atomic rename (write-to-tmp + move) generates
                    // FILE_ACTION_RENAMED_NEW_NAME where the event filename is the tmp name,
                    // which does not pass DirWatch's IsLuaPath check and is silently dropped.
                    var contents = File.ReadAllBytes(luaFile);
                    File.WriteAllBytes(luaFile, contents);
                    refreshed++;
                }
                catch (IOException ex)
                {
                    errors.Add($"App {game.AppId}: {ex.Message}");
                }
                catch (UnauthorizedAccessException ex)
                {
                    errors.Add($"App {game.AppId}: {ex.Message}");
                }
            }

            return (refreshed, string.Join(Environment.NewLine, errors));
        }

        // ── Remove ────────────────────────────────────────────────────────────

        public static (bool Ok, string Error) RemoveGame(uint appId)
        {
            var pluginPath = GetPluginPath();
            if (pluginPath is null)
                return (false, "Steam plugin folder not found. Set your Steam path in Settings > SecuroServ.");

            var luaFile = Path.Combine(pluginPath, $"{appId}.lua");
            var sidecar = Path.Combine(pluginPath, $"{appId}.vicestar");
            if (!File.Exists(sidecar))
                return (false, "This Lua package is not marked as ViceStar-managed.");

            var steam = GetSteamPath() ?? string.Empty;
            if (File.Exists(Path.Combine(steam, "steamapps", $"appmanifest_{appId}.acf")))
                return (false, $"App {appId} is currently installed in Steam. Uninstall it from Steam before removing it here.");

            try
            {
                foreach (var manifest in ReadOwnedManifestNames(sidecar))
                {
                    if (IsManifestReferencedByOtherPackage(pluginPath, appId, manifest))
                        continue;

                    var manifestPath = Path.Combine(steam, "depotcache", manifest);
                    TryDelete(manifestPath);
                }

                TryDelete(luaFile);
                TryDelete(luaFile + ".bak");
                TryDelete(sidecar);

                // If this was the last managed package, remove the ViceStarCore
                // injection files from Steam so nothing is left behind.
                if (ScanLuaGames().Count == 0)
                    RemoveCoreFilesFromSteam();

                return (true, string.Empty);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (false, ex.Message);
            }
        }

        public static (int Removed, string Error) RemoveAllGames()
        {
            var pluginPath = GetPluginPath();
            if (pluginPath is null)
                return (0, "Steam plugin folder not found. Set your Steam path in Settings > SecuroServ.");

            int removed = 0;
            var errors = new List<string>();

            foreach (var game in ScanLuaGames())
            {
                var (ok, error) = RemoveGame(game.AppId);
                if (ok) removed++;
                else errors.Add($"{game.Name}: {error}");
            }

            // When all Lua packages are cleared, also pull the ViceStarCore injection
            // files out of the Steam root so the installation is fully clean.
            if (errors.Count == 0)
                RemoveCoreFilesFromSteam();

            return (removed, errors.Count > 0 ? string.Join("\n", errors) : string.Empty);
        }

        /// <summary>
        /// Removes ViceStarCore.dll and xinput1_4.dll from the Steam root directory.
        /// Called automatically when the last Lua package is uninstalled so that no
        /// ViceStar files are left behind in Steam.
        /// </summary>
        private static void RemoveCoreFilesFromSteam()
        {
            var steam = GetSteamPath();
            if (steam is null) return;
            foreach (var file in new[] { "ViceStarCore.dll", "xinput1_4.dll" })
                TryDelete(Path.Combine(steam, file));
            DevLogService.Info("ViceStarCore injection files removed from Steam root.");
        }

        // ── Manifest pins (update blocking) ──────────────────────────────────

        /// <summary>
        /// pinned=true  → setManifestid lines are active  → game is locked to a specific version.
        /// pinned=false → setManifestid lines are commented out → Steam can update freely.
        /// </summary>
        public static (bool Ok, string Error) SetManifestPins(uint appId, bool pinned)
        {
            var file = LuaPath(appId);
            if (file is null)
                return (false, $"Lua file for app {appId} not found. Set your Steam path first.");

            try
            {
                var lines = File.ReadAllLines(file);
                for (int i = 0; i < lines.Length; i++)
                    lines[i] = RewriteManifestLine(lines[i], pinned);
                File.WriteAllLines(file, lines);
                return (true, string.Empty);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (false, ex.Message);
            }
        }

        public static (int Changed, string Error) SetAllManifestPins(bool pinned)
        {
            var pluginPath = GetPluginPath();
            if (pluginPath is null)
                return (0, "Steam plugin folder not found. Set your Steam path in Settings > SecuroServ.");

            int changed = 0;
            foreach (var game in ScanLuaGames())
            {
                var (ok, _) = SetManifestPins(game.AppId, pinned);
                if (ok) changed++;
            }
            return (changed, string.Empty);
        }

        public static List<LuaManifestEntry> ReadManifestEntries(uint appId)
        {
            var entries = new List<LuaManifestEntry>();
            var file = LuaPath(appId);
            if (file is null)
                return entries;

            string[] lines;
            try { lines = File.ReadAllLines(file); }
            catch (IOException) { return entries; }

            for (int i = 0; i < lines.Length; i++)
            {
                var match = ManifestLineRegex().Match(lines[i]);
                if (!match.Success)
                    continue;

                entries.Add(new LuaManifestEntry(
                    i,
                    match.Groups["depot"].Value,
                    match.Groups["gid"].Value,
                    !match.Groups["comment"].Success,
                    match.Groups["quote"].Value));
            }

            return entries;
        }

        public static (bool Ok, string Error) SaveManifestEntries(uint appId, IReadOnlyCollection<LuaManifestEdit> edits)
        {
            var file = LuaPath(appId);
            if (file is null)
                return (false, $"ViceStar Lua package for app {appId} was not found.");
            if (edits.Count == 0)
                return (false, "This package has no manifest entries to edit.");

            var editByLine = new Dictionary<int, LuaManifestEdit>();
            foreach (var edit in edits)
            {
                if (!ulong.TryParse(edit.ManifestId, out var gid) || gid == 0)
                    return (false, $"Enter a valid numeric manifest GID for depot row {edit.LineIndex + 1}.");
                if (!editByLine.TryAdd(edit.LineIndex, edit))
                    return (false, "The manifest list contains a duplicate row.");
            }

            try
            {
                var lines = File.ReadAllLines(file);
                foreach (var edit in editByLine.Values)
                {
                    if (edit.LineIndex < 0 || edit.LineIndex >= lines.Length)
                        return (false, "The Lua package changed while the editor was open. Reopen the manifest settings and try again.");

                    var match = ManifestLineRegex().Match(lines[edit.LineIndex]);
                    if (!match.Success)
                        return (false, "The Lua package changed while the editor was open. Reopen the manifest settings and try again.");

                    var comment = edit.Enabled ? string.Empty : "-- ";
                    var indent = match.Groups["indent"].Value;
                    var call = match.Groups["call"].Value;
                    var depot = match.Groups["depot"].Value;
                    var separator = match.Groups["separator"].Value;
                    var quote = match.Groups["quote"].Value;
                    var tail = match.Groups["tail"].Value;
                    lines[edit.LineIndex] = $"{indent}{comment}{call}{depot}{separator}{quote}{edit.ManifestId}{quote}{tail}";
                }

                File.WriteAllLines(file, lines);
                return (true, string.Empty);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return (false, ex.Message);
            }
        }

        // ── Version change ────────────────────────────────────────────────────

        /// <summary>
        /// Replaces the GID in every setManifestid() call in the game's Lua file and
        /// activates any commented-out pins so the new version takes effect immediately.
        /// </summary>
        public static (bool Ok, string Error) ChangeVersion(uint appId, string gidInput)
        {
            if (!ulong.TryParse(gidInput.Trim(), out var gid))
                return (false, "Invalid manifest GID — enter a numeric depot manifest ID from SteamDB (e.g. 1376135673068470825).");

            var edits = ReadManifestEntries(appId)
                .Select(entry => new LuaManifestEdit(entry.LineIndex, gid.ToString(), true))
                .ToArray();
            return SaveManifestEntries(appId, edits);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private static void TryDelete(string path)
        {
            if (File.Exists(path)) File.Delete(path);
        }

        private static Regex ManifestLineRegex() => new(
            """^(?<indent>\s*)(?<comment>--\s*)?(?<call>setManifestid\s*\(\s*)(?<depot>\d+)(?<separator>\s*,\s*)(?<quote>["']?)(?<gid>\d+)\k<quote>(?<tail>\s*(?:,\s*\d+)?\s*\).*)$""",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private static IEnumerable<string> ReadOwnedManifestNames(string sidecarPath)
        {
            foreach (var line in File.ReadLines(sidecarPath))
            {
                var name = line.Trim();
                if (name.Length == 0 || !string.Equals(Path.GetFileName(name), name, StringComparison.Ordinal) ||
                    !string.Equals(Path.GetExtension(name), ".manifest", StringComparison.OrdinalIgnoreCase))
                    continue;

                yield return name;
            }
        }

        private static bool IsManifestReferencedByOtherPackage(string pluginPath, uint appId, string manifest)
        {
            foreach (var otherSidecar in Directory.EnumerateFiles(pluginPath, "*.vicestar"))
            {
                if (!uint.TryParse(Path.GetFileNameWithoutExtension(otherSidecar), out var otherAppId) || otherAppId == appId)
                    continue;

                if (ReadOwnedManifestNames(otherSidecar).Any(name => string.Equals(name, manifest, StringComparison.OrdinalIgnoreCase)))
                    return true;
            }

            return false;
        }

        private static string ExtractName(string[] lines, uint appId)
        {
            foreach (var line in lines)
            {
                var generatedHeader = Regex.Match(line, @"^--\s*\d+\s*[-–]\s*(?<name>.+?)\s*$");
                if (generatedHeader.Success)
                    return generatedHeader.Groups["name"].Value.Trim();

                var m = Regex.Match(line, @"^--\s*(.+?)\s*\(\d+\)");
                if (m.Success) return m.Groups[1].Value.Trim();
            }

            return appId switch
            {
                12210 => "Grand Theft Auto IV",
                1174180 => "Red Dead Redemption 2",
                1546970 => "Grand Theft Auto III – The Definitive Edition",
                1546990 => "Grand Theft Auto: Vice City – The Definitive Edition",
                1547000 => "Grand Theft Auto: San Andreas – The Definitive Edition",
                3240220 => "Grand Theft Auto V Enhanced",
                _ => $"App {appId}"
            };
        }

        /// <summary>Returns true when at least one setManifestid line is active (not commented out).</summary>
        private static bool AreUpdatesPinned(string[] lines)
        {
            foreach (var line in lines)
                if (Regex.IsMatch(line, @"^\s*setManifestid\s*\("))
                    return true;
            return false;
        }

        private static string RewriteManifestLine(string line, bool pinned)
        {
            if (pinned)
                // Uncomment:  -- setManifestid(...)  →  setManifestid(...)
                return Regex.Replace(line, @"^(\s*)--\s*(setManifestid\s*\()", "$1$2");

            // Comment out active line:  setManifestid(...)  →  -- setManifestid(...)
            if (Regex.IsMatch(line, @"^\s*setManifestid\s*\("))
                return "-- " + line.TrimStart();

            return line;
        }
    }
}
