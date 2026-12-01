using System.IO;
using System.Runtime.InteropServices;

namespace RockstarGamesLauncher.Services
{
    internal static class ViceStarBridgeClient
    {
        private const string DllName = "ViceStarBridge.dll";

        [DllImport(DllName, EntryPoint = "VS_IsActive", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool IsActiveNative();

        public static Task<bool> IsActiveAsync() => Task.Run(() =>
        {
            try { return IsActiveNative(); }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
            catch (BadImageFormatException) { return false; }
        });

        [DllImport(DllName, EntryPoint = "VS_FetchAndInstall", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool FetchAndInstallNative(
            uint appId,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string accessToken,
            [MarshalAs(UnmanagedType.LPUTF8Str)] string steamPath);

        [DllImport(DllName, EntryPoint = "VS_DeployCore", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool DeployCoreNative(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string steamPath);

        public static Task<(bool Success, string Error)> DeployCoreAsync(string steamPath) =>
            Task.Run(() =>
            {
                try
                {
                    if (DeployCoreNative(steamPath))
                        return (true, string.Empty);
                    var errorPointer = GetLastErrorNative();
                    var nativeError = Marshal.PtrToStringUTF8(errorPointer);
                    return (false, string.IsNullOrWhiteSpace(nativeError)
                        ? "Could not deploy ViceStar core files to the Steam directory."
                        : nativeError);
                }
                catch (DllNotFoundException) { return (false, "ViceStarBridge.dll is missing."); }
                catch (EntryPointNotFoundException) { return (false, "ViceStarBridge.dll does not export VS_DeployCore — rebuild the native component."); }
                catch (Exception ex) { return (false, ex.Message); }
            });

        [DllImport(DllName, EntryPoint = "VS_RemoveCore", CallingConvention = CallingConvention.Cdecl)]
        [return: MarshalAs(UnmanagedType.I1)]
        private static extern bool RemoveCoreNative(
            [MarshalAs(UnmanagedType.LPUTF8Str)] string steamPath);

        public static Task<(bool Success, string Error)> RemoveCoreAsync(string steamPath) =>
            Task.Run(() =>
            {
                try
                {
                    if (RemoveCoreNative(steamPath))
                        return (true, string.Empty);
                    var errorPointer = GetLastErrorNative();
                    var nativeError = Marshal.PtrToStringUTF8(errorPointer);
                    return (false, string.IsNullOrWhiteSpace(nativeError)
                        ? "Could not remove ViceStar core files from the Steam directory."
                        : nativeError);
                }
                catch (DllNotFoundException) { return (false, "ViceStarBridge.dll is missing."); }
                catch (EntryPointNotFoundException) { return (false, "ViceStarBridge.dll does not export VS_RemoveCore — rebuild the native component."); }
                catch (Exception ex) { return (false, ex.Message); }
            });

        [DllImport(DllName, EntryPoint = "VS_GetLastError", CallingConvention = CallingConvention.Cdecl)]
        private static extern nint GetLastErrorNative();

        public static Task<InstallResult> InstallAsync(uint appId, string token, string steamPath) =>
            Task.Run(() =>
            {
                try
                {
                    if (FetchAndInstallNative(appId, token, steamPath))
                    {
                        var pluginDirectory = Path.Combine(steamPath, "config", "stplug-in");
                        var luaPath = Path.Combine(pluginDirectory, $"{appId}.lua");
                        var markerPath = Path.Combine(pluginDirectory, $"{appId}.vicestar");
                        var luaExists = File.Exists(luaPath);
                        var markerExists = File.Exists(markerPath);
                        DevLogService.Info($"Bridge wrote package files: lua='{luaPath}' exists={luaExists}; marker='{markerPath}' exists={markerExists}.");
                        if (!luaExists || !markerExists)
                        {
                            var presentFiles = Directory.Exists(pluginDirectory)
                                ? string.Join(", ", Directory.EnumerateFiles(pluginDirectory).Select(Path.GetFileName))
                                : "<plugin directory missing>";
                            var missingFileError = $"ViceStar reported success, but the library package files for App {appId} are missing. Found in '{pluginDirectory}': {presentFiles}";
                            DevLogService.Error(missingFileError);
                            return new InstallResult(false, missingFileError);
                        }

                        return new InstallResult(true, string.Empty);
                    }

                    var errorPointer = GetLastErrorNative();
                    var nativeError = Marshal.PtrToStringUTF8(errorPointer);
                    var details = string.IsNullOrWhiteSpace(nativeError) ? "ViceStar could not install the selected pack." : nativeError;
                    DevLogService.Error($"ViceStar native install failed for App {appId} into '{steamPath}': {details}");
                    return new InstallResult(false, details);
                }
                catch (DllNotFoundException)
                {
                    const string error = "ViceStarBridge.dll is missing. Rebuild or reinstall the launcher with its native component.";
                    DevLogService.Error(error);
                    return new InstallResult(false, error);
                }
                catch (EntryPointNotFoundException ex)
                {
                    var error = $"The bundled ViceStarBridge.dll is incompatible: {ex.Message}";
                    DevLogService.Error(error, ex);
                    return new InstallResult(false, error);
                }
                catch (BadImageFormatException)
                {
                    const string error = "The bundled ViceStarBridge.dll architecture does not match the launcher.";
                    DevLogService.Error(error);
                    return new InstallResult(false, error);
                }
                catch (Exception ex)
                {
                    DevLogService.Error($"Unexpected bridge failure while installing App {appId} into '{steamPath}'.", ex);
                    return new InstallResult(false, ex.Message);
                }
            });

        internal sealed record InstallResult(bool Success, string Error);
    }
}
