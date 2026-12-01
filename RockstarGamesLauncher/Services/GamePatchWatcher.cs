using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace RockstarGamesLauncher.Services
{
    /// <summary>
    /// Lightweight heartbeat watcher per game. Monitors only the specific files
    /// that RockstarFixService deployed. When Steam (or any other process) writes
    /// one of those files back to the stock version, the watcher marks that slug
    /// dirty so the next Play press re-applies the fix automatically.
    ///
    /// Uses kernel FileSystemWatcher notifications — no polling, negligible CPU/RAM.
    /// One watcher instance is shared per game directory.
    /// </summary>
    public sealed class GamePatchWatcher : IDisposable
    {
        private readonly string _slug;
        private readonly string _gameRoot;
        private readonly HashSet<string> _watchedPaths;   // full absolute paths, lowercase
        private FileSystemWatcher? _watcher;
        private volatile bool _dirty;
        private Timer? _debounce;

        // Raised on the thread-pool after the debounce settles (~800 ms quiet period).
        public event Action<string>? FilesReverted;

        public string Slug => _slug;
        public bool IsDirty => _dirty;

        public GamePatchWatcher(string slug, string gameRoot)
        {
            _slug = slug;
            _gameRoot = gameRoot;

            var paths = RockstarFixService.GetWatchedPaths(slug, gameRoot);
            _watchedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var p in paths)
                _watchedPaths.Add(p);
        }

        /// <summary>Starts watching. No-op if already watching or no files are registered.</summary>
        public void Start()
        {
            if (_watcher is not null || _watchedPaths.Count == 0)
                return;

            if (!Directory.Exists(_gameRoot))
                return;

            try
            {
                _watcher = new FileSystemWatcher(_gameRoot)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                    EnableRaisingEvents = true,
                };
                _watcher.Changed += OnFileEvent;
                _watcher.Created += OnFileEvent;
                DevLogService.Info($"PatchWatcher started for '{_slug}' at '{_gameRoot}' ({_watchedPaths.Count} file(s) watched).");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
            {
                DevLogService.Error($"PatchWatcher could not start for '{_slug}'.", ex);
                _watcher?.Dispose();
                _watcher = null;
            }
        }

        /// <summary>Stops watching. Does not clear dirty state.</summary>
        public void Stop()
        {
            _debounce?.Dispose();
            _debounce = null;
            if (_watcher is null) return;
            _watcher.EnableRaisingEvents = false;
            _watcher.Dispose();
            _watcher = null;
            DevLogService.Info($"PatchWatcher stopped for '{_slug}'.");
        }

        /// <summary>Clears the dirty flag after a successful fix apply.</summary>
        public void ClearDirty() => _dirty = false;

        public void Dispose()
        {
            Stop();
            _debounce?.Dispose();
        }

        private void OnFileEvent(object sender, FileSystemEventArgs e)
        {
            if (!_watchedPaths.Contains(e.FullPath))
                return;

            _dirty = true;
            DevLogService.Info($"PatchWatcher: '{Path.GetFileName(e.FullPath)}' was modified for '{_slug}'; marked dirty.");

            // Debounce: Steam can write multiple files in quick succession during
            // an update. Wait 800 ms quiet period before firing the event.
            _debounce?.Dispose();
            _debounce = new Timer(_ =>
            {
                try { FilesReverted?.Invoke(_slug); }
                catch (Exception ex) { DevLogService.Error($"PatchWatcher: FilesReverted handler threw for '{_slug}'.", ex); }
            }, null, 800, Timeout.Infinite);
        }
    }

    /// <summary>
    /// Process-lifetime registry of GamePatchWatcher instances, one per active game.
    /// Start/stop watchers as the Rockstar Fix toggle changes per game.
    /// </summary>
    public static class GamePatchWatcherRegistry
    {
        private static readonly Dictionary<string, GamePatchWatcher> s_watchers =
            new(StringComparer.OrdinalIgnoreCase);
        private static readonly object s_lock = new();

        /// <summary>
        /// Ensures a watcher is running for the given slug+gameRoot if the fix is enabled.
        /// Stops and removes the watcher if the fix is disabled.
        /// </summary>
        public static void Sync(string slug, string? gameRoot)
        {
            var enabled = RockstarFixService.IsEnabled(slug);

            lock (s_lock)
            {
                if (!enabled || string.IsNullOrWhiteSpace(gameRoot))
                {
                    if (s_watchers.TryGetValue(slug, out var old))
                    {
                        old.Stop();
                        old.Dispose();
                        s_watchers.Remove(slug);
                    }
                    return;
                }

                // Already watching the right directory — nothing to do.
                if (s_watchers.TryGetValue(slug, out var existing))
                    return;

                var watcher = new GamePatchWatcher(slug, gameRoot);
                watcher.FilesReverted += OnFilesReverted;
                watcher.Start();
                s_watchers[slug] = watcher;
            }
        }

        public static bool IsDirty(string slug)
        {
            lock (s_lock)
                return s_watchers.TryGetValue(slug, out var w) && w.IsDirty;
        }

        public static void ClearDirty(string slug)
        {
            lock (s_lock)
            {
                if (s_watchers.TryGetValue(slug, out var w))
                    w.ClearDirty();
            }
        }

        public static void StopAll()
        {
            lock (s_lock)
            {
                foreach (var w in s_watchers.Values) { w.Stop(); w.Dispose(); }
                s_watchers.Clear();
            }
        }

        // When the heartbeat fires, re-apply automatically in the background.
        // The user does not have to click Play for the fix to be restored.
        private static async void OnFilesReverted(string slug)
        {
            DevLogService.Info($"PatchWatcher: auto-reapply triggered for '{slug}'.");
            var execPath = GameInstallLocator.FindExecutable(slug);
            if (string.IsNullOrWhiteSpace(execPath))
            {
                DevLogService.Info($"PatchWatcher: cannot auto-reapply '{slug}' — game not found.");
                return;
            }

            var gameRoot = RockstarFixService.ResolveGameRoot(slug, execPath);
            if (string.IsNullOrWhiteSpace(gameRoot))
                return;

            var result = await RockstarFixService.ApplyFixAsync(slug, gameRoot);
            if (result.Failed > 0)
                DevLogService.Error($"PatchWatcher auto-reapply for '{slug}': {result.Failed} file(s) failed — {result.Error}");
            else
                DevLogService.Info($"PatchWatcher auto-reapply for '{slug}': {result.Applied} applied, {result.Skipped} skipped.");

            ClearDirty(slug);
        }
    }
}
