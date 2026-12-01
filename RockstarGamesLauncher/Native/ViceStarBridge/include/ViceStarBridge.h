// ViceStarBridge.h
// Public C API for ViceStarBridge.dll.
//
// This DLL is called from C# via P/Invoke. It handles:
//   - Detecting whether AetherCore is active inside steam.exe
//   - Fetching a LuaTools app package and installing it into Steam
//   - Uninstalling a previously installed LuaTools app
//
// All string parameters are UTF-8.
// All functions are __cdecl so P/Invoke default calling convention matches.

#pragma once

#ifdef VICESTAR_EXPORTS
#define VICESTAR_API __declspec(dllexport)
#else
#define VICESTAR_API __declspec(dllimport)
#endif

#ifdef __cplusplus
extern "C" {
#endif

//
// VS_IsActive
//
// Returns true when AetherCore.dll is loaded inside the running steam.exe
// process. Use this to decide whether to prompt the user to install/launch
// AetherCore before calling VS_FetchAndInstall.
//
// Returns:
//   true  - AetherCore is running; safe to install mods.
//   false - AetherCore is not detected; Steam may need a restart after
//           AetherCore setup.
//
VICESTAR_API bool __cdecl VS_IsActive();

//
// VS_FetchAndInstall
//
// Downloads a LuaTools app package for the given app ID and installs it into
// Steam's internal directories so AetherCore picks it up automatically via its
// hot-reload watcher (DirWatch). No Steam restart is required.
//
// Parameters:
//   appId       - LuaTools app ID (e.g. 12210)
//   accessToken - LuaTools Supabase Bearer token; empty selects public/free access
//   steamPath   - Absolute path to the Steam installation directory
//                 (e.g. "C:\\Program Files (x86)\\Steam")
//
// File destinations:
//   .lua files      -> <steamPath>\config\stplug-in\<appId>.lua
//   .manifest files -> <steamPath>\depotcache\<depot>_<gid>.manifest
//   .vicestar file  -> <steamPath>\config\stplug-in\<appId>.vicestar
//                      (sidecar used by VS_Uninstall to track manifest files)
//
// Returns:
//   true  - Package fetched and installed successfully.
//   false - Failed. Call VS_GetLastError() for a human-readable reason.
//
VICESTAR_API bool __cdecl VS_FetchAndInstall(
    unsigned int appId,
    const char*  accessToken,
    const char*  steamPath
);

//
// VS_Uninstall
//
// Removes a previously installed LuaTools app from Steam's directories.
// Reads the .vicestar sidecar written by VS_FetchAndInstall to know which
// manifest files to delete, then removes the .lua, its manifests, and the
// sidecar itself. AetherCore's DirWatch detects the .lua removal and
// de-registers the app automatically.
//
// Parameters:
//   appId     - LuaTools app ID to remove
//   steamPath - Absolute path to the Steam installation directory
//
// Returns:
//   true  - All files removed (or were already absent).
//   false - One or more files could not be deleted. Call VS_GetLastError().
//
VICESTAR_API bool __cdecl VS_Uninstall(
    unsigned int appId,
    const char*  steamPath
);

//
// VS_DeployCore
//
// Copies ViceStarCore.dll and xinput1_4.dll (the ViceStarXInput loader proxy)
// from the directory that contains ViceStarBridge.dll into the Steam root so
// that ViceStarCore is injected the next time Steam starts.
//
// Call this when VS_IsActive() returns false and no compatible core DLL is
// detected. After a successful deploy, prompt the user to restart Steam. Any
// lua packages already installed by VS_FetchAndInstall will be picked up
// automatically once Steam restarts with ViceStarCore injected.
//
// Parameters:
//   steamPath - Absolute path to the Steam installation directory
//
// Returns:
//   true  - Both ViceStarCore.dll and xinput1_4.dll copied to steamPath.
//   false - Source files not found next to ViceStarBridge.dll, or copy
//           failed. Call VS_GetLastError() for a human-readable reason.
//
VICESTAR_API bool __cdecl VS_DeployCore(const char* steamPath);

//
// VS_RemoveCore
//
// Removes ViceStarCore.dll and xinput1_4.dll from the Steam installation
// directory. Call this when the user uninstalls all ViceStar-managed games
// so that no residual files are left in Steam.
//
// Parameters:
//   steamPath - Absolute path to the Steam installation directory
//
// Returns:
//   true  - Both files removed (or were already absent).
//   false - One or more files could not be deleted. Call VS_GetLastError().
//
VICESTAR_API bool __cdecl VS_RemoveCore(const char* steamPath);

//
// VS_GetLastError
//
// Returns a UTF-8 string describing the last error on the calling thread.
// The pointer is valid until the next VS_ call on the same thread.
// Returns an empty string ("") when no error has occurred.
//
// In C# use Marshal.PtrToStringUTF8 or declare the return as
// [return: MarshalAs(UnmanagedType.LPUTF8Str)].
//
VICESTAR_API const char* __cdecl VS_GetLastError();

#ifdef __cplusplus
}
#endif
