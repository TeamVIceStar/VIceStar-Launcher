using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace RockstarGamesLauncher.Services
{
    /// <summary>
    /// P/Invoke bridge to ViceStarRAGEhandler.dll —
    /// handles Grand Theft Auto VI game detection, settings, and launch.
    /// </summary>
    internal static class ViceStarRAGEhandlerClient
    {
        private const string DllName = "ViceStarRAGEhandler.dll";
        private const int PathBufLen = 2048;
        private const int ValBufLen  = 512;

        // ── Imports ────────────────────────────────────────────────────────────

        [DllImport(DllName, EntryPoint = "RAGE_ScanForGame",     CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ScanForGameNative([MarshalAs(UnmanagedType.LPUTF8Str)] StringBuilder outPath, nuint outLen);

        [DllImport(DllName, EntryPoint = "RAGE_GetGamePath",     CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetGamePathNative([MarshalAs(UnmanagedType.LPUTF8Str)] StringBuilder outPath, nuint outLen);

        [DllImport(DllName, EntryPoint = "RAGE_SetGamePath",     CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetGamePathNative([MarshalAs(UnmanagedType.LPUTF8Str)] string path);

        [DllImport(DllName, EntryPoint = "RAGE_GetHandlerExePath", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetHandlerExePathNative([MarshalAs(UnmanagedType.LPUTF8Str)] StringBuilder outPath, nuint outLen);

        [DllImport(DllName, EntryPoint = "RAGE_SetHandlerExePath", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetHandlerExePathNative([MarshalAs(UnmanagedType.LPUTF8Str)] string path);

        [DllImport(DllName, EntryPoint = "RAGE_LaunchGame",      CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool LaunchGameNative(int mode);

        [DllImport(DllName, EntryPoint = "RAGE_IsGameRunning",   CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool IsGameRunningNative();

        [DllImport(DllName, EntryPoint = "RAGE_GetSetting",      CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetSettingNative(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string key,
            [MarshalAs(UnmanagedType.LPUTF8Str)] StringBuilder outVal, nuint outLen);

        [DllImport(DllName, EntryPoint = "RAGE_SetSetting",      CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SetSettingNative(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string key,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string value);

        [DllImport(DllName, EntryPoint = "RAGE_ReloadSettings",  CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ReloadSettingsNative();

        [DllImport(DllName, EntryPoint = "RAGE_GetLastError",    CallingConvention = CallingConvention.Cdecl)]
        private static extern nint GetLastErrorNative();

        [DllImport(DllName, EntryPoint = "RAGE_GetVersion",      CallingConvention = CallingConvention.Cdecl)]
        private static extern void GetVersionNative([MarshalAs(UnmanagedType.LPUTF8Str)] StringBuilder outStr, nuint outLen);

        [DllImport(DllName, EntryPoint = "RAGE_GetLogPath",      CallingConvention = CallingConvention.Cdecl)]
        private static extern void GetLogPathNative([MarshalAs(UnmanagedType.LPUTF8Str)] StringBuilder outPath, nuint outLen);

        // ── Error helper ───────────────────────────────────────────────────────

        private static string GetNativeError()
        {
            try
            {
                nint ptr = GetLastErrorNative();
                return Marshal.PtrToStringUTF8(ptr) ?? "Unknown error.";
            }
            catch { return "Unknown error."; }
        }

        private static (bool Success, string Error) WrapNative(Func<bool> call, string fallback)
        {
            try
            {
                bool ok = call();
                return ok ? (true, string.Empty) : (false, GetNativeError());
            }
            catch (DllNotFoundException)         { return (false, $"{DllName} is missing — place it beside the launcher."); }
            catch (EntryPointNotFoundException ex){ return (false, $"{DllName} entry point missing: {ex.Message}"); }
            catch (BadImageFormatException)       { return (false, $"{DllName} architecture mismatch."); }
            catch (Exception ex)                  { return (false, ex.Message); }
        }

        private static (bool Success, string Error) WrapNativeStr(Action run)
        {
            try { run(); return (true, string.Empty); }
            catch (DllNotFoundException)          { return (false, $"{DllName} is missing."); }
            catch (Exception ex)                  { return (false, ex.Message); }
        }

        // ── Public API ─────────────────────────────────────────────────────────

        /// <summary>
        /// Scans for the GTA VI game directory (settings → game_dir.txt → drive scan).
        /// Fast, low-impact scan: drives roots + 2 levels deep only.
        /// </summary>
        public static Task<(bool Found, string GamePath, string Error)> ScanForGameAsync() =>
            Task.Run(() =>
            {
                try
                {
                    var buf = new StringBuilder(PathBufLen);
                    bool ok = ScanForGameNative(buf, (nuint)PathBufLen);
                    return ok ? (true, buf.ToString(), string.Empty) : (false, string.Empty, GetNativeError());
                }
                catch (DllNotFoundException)  { return (false, string.Empty, $"{DllName} is missing."); }
                catch (Exception ex)          { return (false, string.Empty, ex.Message); }
            });

        /// <summary>Returns the configured game directory path, or empty if not set.</summary>
        public static Task<string?> GetGamePathAsync() =>
            Task.Run(() =>
            {
                try
                {
                    var buf = new StringBuilder(PathBufLen);
                    return GetGamePathNative(buf, (nuint)PathBufLen) ? buf.ToString() : null;
                }
                catch { return null; }
            });

        /// <summary>Saves the game directory path to rage_settings.ini.</summary>
        public static Task<(bool Success, string Error)> SetGamePathAsync(string path) =>
            Task.Run(() => WrapNative(() => SetGamePathNative(path), "Could not save game path."));

        /// <summary>Returns the configured path to GrandTheftAutoVI.exe, or null.</summary>
        public static Task<string?> GetHandlerExePathAsync() =>
            Task.Run(() =>
            {
                try
                {
                    var buf = new StringBuilder(PathBufLen);
                    return GetHandlerExePathNative(buf, (nuint)PathBufLen) ? buf.ToString() : null;
                }
                catch { return null; }
            });

        /// <summary>Saves the path to GrandTheftAutoVI.exe.</summary>
        public static Task<(bool Success, string Error)> SetHandlerExePathAsync(string path) =>
            Task.Run(() => WrapNative(() => SetHandlerExePathNative(path), "Could not save handler exe path."));

        /// <summary>
        /// Launches Grand Theft Auto VI with the given mode.
        /// mode 0 = use default from settings (recommended from PLAY NOW).
        /// </summary>
        public static Task<(bool Success, string Error)> LaunchGameAsync(int mode = 0) =>
            Task.Run(() =>
            {
                DevLogService.Info($"ViceStarRAGEhandlerClient.LaunchGameAsync: mode={mode}");
                return WrapNative(() => LaunchGameNative(mode), "Could not launch Grand Theft Auto VI.");
            });

        /// <summary>Returns true if a GTA VI process is currently running.</summary>
        public static Task<bool> IsGameRunningAsync() =>
            Task.Run(() =>
            {
                try { return IsGameRunningNative(); }
                catch { return false; }
            });

        /// <summary>Gets a setting from rage_settings.ini (hot-reloads if changed on disk).</summary>
        public static Task<string?> GetSettingAsync(string key) =>
            Task.Run(() =>
            {
                try
                {
                    var buf = new StringBuilder(ValBufLen);
                    return GetSettingNative(key, buf, (nuint)ValBufLen) ? buf.ToString() : null;
                }
                catch { return null; }
            });

        /// <summary>Sets a setting and flushes rage_settings.ini immediately.</summary>
        public static Task<(bool Success, string Error)> SetSettingAsync(string key, string value) =>
            Task.Run(() => WrapNative(() => SetSettingNative(key, value), $"Could not save setting '{key}'."));

        /// <summary>Forces a full reload of rage_settings.ini from disk.</summary>
        public static Task<(bool Success, string Error)> ReloadSettingsAsync() =>
            Task.Run(() => WrapNative(() => ReloadSettingsNative(), "Could not reload settings."));

        /// <summary>Returns the DLL version string.</summary>
        public static string GetVersion()
        {
            try
            {
                var buf = new StringBuilder(128);
                GetVersionNative(buf, (nuint)128);
                return buf.ToString();
            }
            catch { return $"{DllName} not loaded"; }
        }

        /// <summary>Returns the path to the active rage handler log file.</summary>
        public static string? GetLogPath()
        {
            try
            {
                var buf = new StringBuilder(PathBufLen);
                GetLogPathNative(buf, (nuint)PathBufLen);
                return buf.Length > 0 ? buf.ToString() : null;
            }
            catch { return null; }
        }

        /// <summary>Returns true if ViceStarRAGEhandler.dll is available and callable.</summary>
        public static bool IsAvailable()
        {
            try { GetVersion(); return true; }
            catch { return false; }
        }
    }
}
