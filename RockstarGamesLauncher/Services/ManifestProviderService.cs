using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading;
using System.Threading.Tasks;

namespace RockstarGamesLauncher.Services
{
    public sealed record ManifestResult(uint DepotId, ulong ManifestGid, bool Ok, string Error);

    /// <summary>
    /// Pre-seeds Steam's depotcache with binary manifest files so that ViceStarCore's
    /// ManifestBridge can return code 0 on the first GetManifestRequestCode intercept
    /// without waiting for a background Hubcap fetch.
    ///
    /// Fallback order per depot:
    ///   1. Local depotcache hit  — already present, skip
    ///   2. Hubcap               — if hubcapApiKey is configured (Bearer auth)
    ///   3. Ryuu                 — if ryuuApiKey is configured
    ///   4. DepotBox             — if depotboxApiKey is configured; downloads full AppID ZIP
    ///                             and extracts the specific depot manifest from it.
    ///                             The ZIP is downloaded once per AppId call and cached in
    ///                             memory for the duration of the loop.
    ///   5. GitHub mirror        — free, no key required
    ///
    /// ViceStarCore handles its own on-demand Hubcap fetches at download time, so a
    /// failed pre-seed is not fatal — it just means the first download attempt will
    /// block briefly while ViceStarCore's worker fetches the manifest.
    /// </summary>
    public static class ManifestProviderService
    {
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

        // DepotBox downloads can take longer — the server builds the ZIP while the
        // request is open. 5 minutes covers even large multi-depot games.
        private static readonly HttpClient DepotBoxHttp = new() { Timeout = TimeSpan.FromMinutes(5) };

        // Hubcap: same endpoint ViceStarCore's ManifestFetch.cpp hits internally.
        private const string HubcapBaseUrl = "https://hubcapmanifest.com/api/v1/generate/manifest";

        // Ryuu: endpoint format — confirm with generator.ryuu.lol docs if changed.
        // Current best-known structure mirrors Hubcap with an api_key query param.
        private const string RyuuBaseUrl = "https://generator.ryuu.lol/api/manifest";

        // DepotBox: AppID-level ZIP download. Auth via X-API-Key header.
        // Keys are UUID-format (e.g. 8497ccb0-1317-4c6b-9dcf-c6bb95552c77).
        private const string DepotBoxBaseUrl = "https://depotbox.lol";

        // GitHub community mirror — free, covers many popular depots.
        private const string GitHubMirrorBase = "https://raw.githubusercontent.com/Sainan/k25FCdfEOoEJ42S6/main";

        /// <summary>
        /// Attempts to fetch and cache a binary manifest file for each (depotId, manifestGid)
        /// pair into Steam's depotcache directory, using the provider fallback chain.
        /// Pass <paramref name="appId"/> to enable the DepotBox provider, which downloads a
        /// single ZIP for the whole AppID and extracts individual depots from it.
        /// </summary>
        public static async Task<List<ManifestResult>> EnsureManifestsAsync(
            IEnumerable<(uint DepotId, ulong ManifestGid)> depots,
            string steamPath,
            uint? appId = null,
            CancellationToken ct = default)
        {
            var results = new List<ManifestResult>();
            var depotCacheDir = Path.Combine(steamPath, "depotcache");
            Directory.CreateDirectory(depotCacheDir);

            var hubcapKey    = LauncherSettings.GetProtectedString("hubcapApiKey");
            var ryuuKey      = LauncherSettings.GetProtectedString("ryuuApiKey");
            var depotBoxKey  = LauncherSettings.GetProtectedString("depotboxApiKey");

            // DepotBox provides manifests as a per-AppID ZIP. Download it once and
            // cache the bytes for the duration of this call so each depot lookup
            // doesn't re-download the same archive.
            byte[]? depotBoxZip = null;
            bool depotBoxAttempted = false;

            foreach (var (depotId, gid) in depots)
            {
                if (ct.IsCancellationRequested)
                    break;

                var fileName = $"{depotId}_{gid}.manifest";
                var destPath = Path.Combine(depotCacheDir, fileName);

                if (File.Exists(destPath))
                {
                    results.Add(new ManifestResult(depotId, gid, true, "already present"));
                    DevLogService.Info($"Manifest pre-seed: {fileName} already in depotcache.");
                    continue;
                }

                byte[]? data = null;
                string lastError = "No provider succeeded.";

                // 1. Hubcap
                if (!string.IsNullOrWhiteSpace(hubcapKey))
                {
                    var (bytes, err) = await TryHubcapAsync(depotId, gid, hubcapKey, ct);
                    if (bytes is not null)
                    {
                        data = bytes;
                        DevLogService.Info($"Manifest pre-seed: {fileName} fetched from Hubcap.");
                    }
                    else
                    {
                        lastError = err;
                        DevLogService.Info($"Manifest pre-seed: Hubcap miss for {fileName} — {err}");
                    }
                }

                // 2. Ryuu
                if (data is null && !string.IsNullOrWhiteSpace(ryuuKey))
                {
                    var (bytes, err) = await TryRyuuAsync(depotId, gid, ryuuKey, ct);
                    if (bytes is not null)
                    {
                        data = bytes;
                        DevLogService.Info($"Manifest pre-seed: {fileName} fetched from Ryuu.");
                    }
                    else
                    {
                        lastError = err;
                        DevLogService.Info($"Manifest pre-seed: Ryuu miss for {fileName} — {err}");
                    }
                }

                // 3. DepotBox — downloads the full AppID ZIP once, then extracts per-depot.
                if (data is null && appId.HasValue && !string.IsNullOrWhiteSpace(depotBoxKey))
                {
                    if (!depotBoxAttempted)
                    {
                        depotBoxAttempted = true;
                        depotBoxZip = await TryDownloadDepotBoxZipAsync(appId.Value, depotBoxKey, ct);
                        if (depotBoxZip is null)
                            DevLogService.Info($"Manifest pre-seed: DepotBox ZIP download failed for App {appId.Value}.");
                        else
                            DevLogService.Info($"Manifest pre-seed: DepotBox ZIP downloaded for App {appId.Value} ({depotBoxZip.Length} bytes).");
                    }

                    if (depotBoxZip is not null)
                    {
                        var (bytes, err) = TryExtractFromDepotBoxZip(depotBoxZip, depotId, gid);
                        if (bytes is not null)
                        {
                            data = bytes;
                            DevLogService.Info($"Manifest pre-seed: {fileName} extracted from DepotBox ZIP.");
                        }
                        else
                        {
                            lastError = err;
                            DevLogService.Info($"Manifest pre-seed: DepotBox miss for {fileName} — {err}");
                        }
                    }
                }

                // 4. GitHub mirror (free fallback, no key required)
                if (data is null)
                {
                    var (bytes, err) = await TryGitHubMirrorAsync(depotId, gid, ct);
                    if (bytes is not null)
                    {
                        data = bytes;
                        DevLogService.Info($"Manifest pre-seed: {fileName} fetched from GitHub mirror.");
                    }
                    else
                    {
                        lastError = err;
                        DevLogService.Info($"Manifest pre-seed: GitHub mirror miss for {fileName} — {err}");
                    }
                }

                if (data is not null)
                {
                    try
                    {
                        await File.WriteAllBytesAsync(destPath, data, ct);
                        results.Add(new ManifestResult(depotId, gid, true, string.Empty));
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        results.Add(new ManifestResult(depotId, gid, false, ex.Message));
                        DevLogService.Error($"Manifest pre-seed: could not write {fileName}.", ex);
                    }
                }
                else
                {
                    results.Add(new ManifestResult(depotId, gid, false, lastError));
                }
            }

            return results;
        }

        // ── Providers ────────────────────────────────────────────────────────────

        private static async Task<(byte[]? Data, string Error)> TryHubcapAsync(
            uint depotId, ulong gid, string apiKey, CancellationToken ct)
        {
            try
            {
                var url = $"{HubcapBaseUrl}?depot_id={depotId}&manifest_id={gid}";
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
                using var resp = await Http.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode)
                    return (null, $"Hubcap HTTP {(int)resp.StatusCode}");
                var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
                return bytes.Length > 0 ? (bytes, string.Empty) : (null, "Hubcap returned empty body.");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                return (null, $"Hubcap: {ex.Message}");
            }
        }

        private static async Task<(byte[]? Data, string Error)> TryRyuuAsync(
            uint depotId, ulong gid, string apiKey, CancellationToken ct)
        {
            try
            {
                // Ryuu endpoint format: confirm at generator.ryuu.lol if the API version changes.
                var url = $"{RyuuBaseUrl}?depot_id={depotId}&manifest_id={gid}&api_key={apiKey}";
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                using var resp = await Http.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode)
                    return (null, $"Ryuu HTTP {(int)resp.StatusCode}");
                var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
                return bytes.Length > 0 ? (bytes, string.Empty) : (null, "Ryuu returned empty body.");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                return (null, $"Ryuu: {ex.Message}");
            }
        }

        /// <summary>
        /// Downloads the full depot package ZIP for <paramref name="appId"/> from DepotBox.
        /// DepotBox builds the ZIP on-demand — the connection stays open until it is ready,
        /// which can take up to several minutes for large games. Returns null on any failure.
        /// </summary>
        private static async Task<byte[]?> TryDownloadDepotBoxZipAsync(
            uint appId, string apiKey, CancellationToken ct)
        {
            try
            {
                var url = $"{DepotBoxBaseUrl}/api/direct-download?appid={appId}";
                using var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.Add("X-API-Key", apiKey);
                using var resp = await DepotBoxHttp.SendAsync(req, ct);
                if (!resp.IsSuccessStatusCode)
                {
                    DevLogService.Info($"DepotBox: HTTP {(int)resp.StatusCode} for App {appId}.");
                    return null;
                }
                var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
                return bytes.Length > 0 ? bytes : null;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                DevLogService.Info($"DepotBox: download failed for App {appId} — {ex.Message}");
                return null;
            }
        }

        /// <summary>
        /// Looks inside the DepotBox ZIP bytes for a manifest file matching
        /// <c>{depotId}_{gid}.manifest</c> (at any path depth) and returns its bytes.
        /// </summary>
        private static (byte[]? Data, string Error) TryExtractFromDepotBoxZip(
            byte[] zipBytes, uint depotId, ulong gid)
        {
            try
            {
                var targetName = $"{depotId}_{gid}.manifest";
                using var ms = new MemoryStream(zipBytes);
                using var zip = new ZipArchive(ms, ZipArchiveMode.Read);

                // DepotBox may nest files inside a per-game folder — match by filename only.
                var entry = zip.Entries.FirstOrDefault(e =>
                    string.Equals(Path.GetFileName(e.FullName), targetName, StringComparison.OrdinalIgnoreCase));

                if (entry is null)
                    return (null, $"DepotBox ZIP does not contain {targetName}.");

                using var entryStream = entry.Open();
                using var result = new MemoryStream((int)entry.Length);
                entryStream.CopyTo(result);
                var data = result.ToArray();
                return data.Length > 0 ? (data, string.Empty) : (null, $"DepotBox ZIP entry {targetName} is empty.");
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException)
            {
                return (null, $"DepotBox ZIP extraction error: {ex.Message}");
            }
        }

        private static async Task<(byte[]? Data, string Error)> TryGitHubMirrorAsync(
            uint depotId, ulong gid, CancellationToken ct)
        {
            try
            {
                var url = $"{GitHubMirrorBase}/{depotId}_{gid}.manifest";
                using var resp = await Http.GetAsync(url, ct);
                if (!resp.IsSuccessStatusCode)
                    return (null, $"GitHub mirror HTTP {(int)resp.StatusCode}");
                var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
                return bytes.Length > 0 ? (bytes, string.Empty) : (null, "GitHub mirror returned empty body.");
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or OperationCanceledException)
            {
                return (null, $"GitHub mirror: {ex.Message}");
            }
        }

        /// <summary>
        /// Parses (depotId, manifestGid) pairs from an installed game's Lua file.
        /// Includes both active and commented-out setManifestid entries — the GIDs
        /// are still valid targets for pre-seeding even when pins are deactivated.
        /// </summary>
        public static IEnumerable<(uint DepotId, ulong ManifestGid)> GetDepotManifestPairs(uint appId)
        {
            return SteamLibraryManager.ReadManifestEntries(appId)
                .Where(e => uint.TryParse(e.DepotId, out _) && ulong.TryParse(e.ManifestId, out _) && e.ManifestId != "0")
                .Select(e => (uint.Parse(e.DepotId), ulong.Parse(e.ManifestId)))
                .Distinct();
        }
    }
}
