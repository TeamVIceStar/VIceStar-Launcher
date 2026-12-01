// ViceStarBridge.cpp
// Implementation of the ViceStarBridge DLL.
//
// Architecture overview:
//   HTTP  : WinHTTP (built-in Windows, no external deps)
//   ZIP   : PowerShell Expand-Archive subprocess (hidden, synchronous wait)
//   Files : C++ std::filesystem + Win32 file I/O
//   JSON  : Minimal string-search parser (LuaTools responses are predictable)

#define WIN32_LEAN_AND_MEAN
#define NOMINMAX
#include <windows.h>
#include <winhttp.h>
#include <tlhelp32.h>
#include <psapi.h>

#include <algorithm>
#include <cstdint>
#include <filesystem>
#include <fstream>
#include <mutex>
#include <sstream>
#include <string>
#include <vector>

#pragma comment(lib, "winhttp.lib")
#pragma comment(lib, "psapi.lib")

#include "ViceStarBridge.h"

// ===========================================================================
// 0. DLL entry point — capture our own HMODULE so VS_DeployCore can resolve
//    sibling files (ViceStarCore.dll, ViceStarPayload.dll, xinput1_4.dll)
//    relative to this DLL.
// ===========================================================================

static HMODULE g_hModule = nullptr;

BOOL WINAPI DllMain(HINSTANCE hInst, DWORD reason, LPVOID) {
    if (reason == DLL_PROCESS_ATTACH)
        g_hModule = hInst;
    return TRUE;
}

// ===========================================================================
// 1. Error state
// ===========================================================================

static std::mutex  s_errMutex;
static std::string s_lastError;

static void SetError(std::string msg) {
    std::lock_guard<std::mutex> lk(s_errMutex);
    s_lastError = std::move(msg);
}

static void ClearError() {
    std::lock_guard<std::mutex> lk(s_errMutex);
    s_lastError.clear();
}

// ===========================================================================
// 2. String utilities
// ===========================================================================

static std::wstring Utf8ToWide(const std::string& s) {
    if (s.empty()) return {};
    int n = MultiByteToWideChar(CP_UTF8, 0, s.c_str(), (int)s.size(), nullptr, 0);
    std::wstring w(n, L'\0');
    MultiByteToWideChar(CP_UTF8, 0, s.c_str(), (int)s.size(), w.data(), n);
    return w;
}

static std::string WideToUtf8(const std::wstring& w) {
    if (w.empty()) return {};
    int n = WideCharToMultiByte(CP_UTF8, 0, w.c_str(), (int)w.size(),
                                nullptr, 0, nullptr, nullptr);
    std::string s(n, '\0');
    WideCharToMultiByte(CP_UTF8, 0, w.c_str(), (int)w.size(),
                        s.data(), n, nullptr, nullptr);
    return s;
}

// ===========================================================================
// 3. File utilities
// ===========================================================================

// Write a byte buffer to disk atomically (write to temp, rename).
static bool VSWriteAllBytes(const std::wstring& path, const void* data, size_t size) {
    std::error_code ec;
    std::filesystem::create_directories(
        std::filesystem::path(path).parent_path(), ec);

    // Write to <path>.tmp first so a crash leaves no partial file.
    std::wstring tmp = path + L".tmp";
    HANDLE hFile = CreateFileW(tmp.c_str(), GENERIC_WRITE, 0, nullptr,
                               CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (hFile == INVALID_HANDLE_VALUE) return false;

    DWORD written = 0;
    bool ok = ::WriteFile(hFile, data, (DWORD)size, &written, nullptr)
              && written == (DWORD)size;
    CloseHandle(hFile);

    if (!ok) {
        DeleteFileW(tmp.c_str());
        return false;
    }
    // Replace destination with temp file.
    if (!MoveFileExW(tmp.c_str(), path.c_str(),
                     MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH)) {
        DeleteFileW(tmp.c_str());
        return false;
    }
    return true;
}

static bool VSWriteAllBytes(const std::wstring& path, const std::vector<uint8_t>& bytes) {
    return VSWriteAllBytes(path, bytes.data(), bytes.size());
}

static bool VSWriteAllBytes(const std::wstring& path, const std::string& text) {
    return VSWriteAllBytes(path, text.data(), text.size());
}

// Read entire file into a string.
static std::string VSReadTextFile(const std::wstring& path) {
    HANDLE hFile = CreateFileW(path.c_str(), GENERIC_READ, FILE_SHARE_READ,
                               nullptr, OPEN_EXISTING, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (hFile == INVALID_HANDLE_VALUE) return {};
    DWORD sz = GetFileSize(hFile, nullptr);
    std::string buf(sz, '\0');
    DWORD read = 0;
    ::ReadFile(hFile, buf.data(), sz, &read, nullptr);
    CloseHandle(hFile);
    buf.resize(read);
    return buf;
}

// ===========================================================================
// 4. HTTP via WinHTTP
// ===========================================================================

struct HttpResult {
    std::vector<uint8_t> body;
    std::string          contentType;
    std::string          retryAfter;
    int                  status       = 0;
    bool                 networkError = false;
};

// Synchronous HTTPS GET to lua.tools.
// path  : e.g. L"/api/manifest/check?appid=12210"
// token : LuaTools Bearer token (ASCII/UTF-8)
static HttpResult LuaToolsGet(const std::wstring& path,
                               const std::string&  token,
                               DWORD               timeoutMs = 300'000) {
    HttpResult result;
    result.networkError = true; // assume failure until we succeed

    HINTERNET hSession = WinHttpOpen(
        L"ViceStarBridge/1.0",
        WINHTTP_ACCESS_TYPE_DEFAULT_PROXY,
        WINHTTP_NO_PROXY_NAME, WINHTTP_NO_PROXY_BYPASS, 0);
    if (!hSession) {
        SetError("WinHttpOpen failed (" + std::to_string(GetLastError()) + ")");
        return result;
    }

    WinHttpSetTimeouts(hSession,
        /*resolve*/  30'000,
        /*connect*/  30'000,
        /*send*/     (int)timeoutMs,
        /*receive*/  (int)timeoutMs);

    HINTERNET hConnect = WinHttpConnect(
        hSession, L"lua.tools", INTERNET_DEFAULT_HTTPS_PORT, 0);
    if (!hConnect) {
        SetError("WinHttpConnect failed (" + std::to_string(GetLastError()) + ")");
        WinHttpCloseHandle(hSession);
        return result;
    }

    HINTERNET hRequest = WinHttpOpenRequest(
        hConnect, L"GET", path.c_str(),
        nullptr, WINHTTP_NO_REFERER,
        WINHTTP_DEFAULT_ACCEPT_TYPES, WINHTTP_FLAG_SECURE);
    if (!hRequest) {
        SetError("WinHttpOpenRequest failed (" + std::to_string(GetLastError()) + ")");
        WinHttpCloseHandle(hConnect);
        WinHttpCloseHandle(hSession);
        return result;
    }

    // Public/free packs may be fetched without a signed-in session.
    if (!token.empty()) {
        std::wstring authHdr = L"Authorization: Bearer " + Utf8ToWide(token);
        WinHttpAddRequestHeaders(hRequest, authHdr.c_str(), (DWORD)-1,
                                 WINHTTP_ADDREQ_FLAG_ADD);
    }

    if (!WinHttpSendRequest(hRequest, WINHTTP_NO_ADDITIONAL_HEADERS, 0,
                            WINHTTP_NO_REQUEST_DATA, 0, 0, 0)
        || !WinHttpReceiveResponse(hRequest, nullptr)) {
        SetError("HTTP request failed (" + std::to_string(GetLastError()) + ")");
        WinHttpCloseHandle(hRequest);
        WinHttpCloseHandle(hConnect);
        WinHttpCloseHandle(hSession);
        return result;
    }

    result.networkError = false;

    // Status code
    DWORD statusCode = 0, statusSize = sizeof(statusCode);
    WinHttpQueryHeaders(hRequest,
        WINHTTP_QUERY_STATUS_CODE | WINHTTP_QUERY_FLAG_NUMBER,
        nullptr, &statusCode, &statusSize, nullptr);
    result.status = (int)statusCode;

    wchar_t retryAfter[128] = {};
    DWORD retryAfterSize = sizeof(retryAfter);
    if (WinHttpQueryHeaders(hRequest, WINHTTP_QUERY_CUSTOM, L"Retry-After",
                            retryAfter, &retryAfterSize, nullptr)) {
        result.retryAfter = WideToUtf8(retryAfter);
    }

    // Content-Type
    wchar_t ctBuf[512] = {};
    DWORD ctSize = sizeof(ctBuf);
    if (WinHttpQueryHeaders(hRequest, WINHTTP_QUERY_CONTENT_TYPE,
                            nullptr, ctBuf, &ctSize, nullptr)) {
        result.contentType = WideToUtf8(ctBuf);
    }

    // Read body in chunks
    DWORD available = 0;
    while (WinHttpQueryDataAvailable(hRequest, &available) && available > 0) {
        std::vector<uint8_t> chunk(available);
        DWORD read = 0;
        if (WinHttpReadData(hRequest, chunk.data(), available, &read) && read > 0)
            result.body.insert(result.body.end(), chunk.begin(), chunk.begin() + read);
    }

    WinHttpCloseHandle(hRequest);
    WinHttpCloseHandle(hConnect);
    WinHttpCloseHandle(hSession);

    if (statusCode < 200 || statusCode >= 300) {
        // Try to extract {"error": "..."} from body
        std::string body(result.body.begin(), result.body.end());
        std::string detail;
        size_t eq = body.find("\"error\"");
        if (eq != std::string::npos) {
            size_t oq = body.find('"', eq + 7);
            if (oq != std::string::npos) {
                size_t cq = body.find('"', oq + 1);
                if (cq != std::string::npos)
                    detail = ": " + body.substr(oq + 1, cq - oq - 1);
            }
        }
        SetError("HTTP " + std::to_string(statusCode) + " from lua.tools" + detail);
    }

    return result;
}

// ===========================================================================
// 5. JSON source ranking
// ===========================================================================
//
// LuaTools /api/manifest/check returns: {"Ryuu": "available", "Luie": "unavailable", ...}
// We pick the best available source using the same preference order as AetherSteam.

static bool SourceIsAvailable(const std::string& json, const std::string& name) {
    std::string key = "\"" + name + "\"";
    size_t kp = json.find(key);
    if (kp == std::string::npos) return false;
    size_t cp = json.find(':', kp + key.size());
    if (cp == std::string::npos) return false;
    size_t oq = json.find('"', cp + 1);
    if (oq == std::string::npos) return false;
    size_t cq = json.find('"', oq + 1);
    if (cq == std::string::npos) return false;
    std::string val = json.substr(oq + 1, cq - oq - 1);
    std::transform(val.begin(), val.end(), val.begin(), ::tolower);
    return val == "available";
}

// Returns the name of the best available source, or empty if none.
static std::string BestSource(const std::string& json) {
    static const char* kPref[] = {
        "Ryuu", "Sushi", "Skyflare", "TwentyTwo Cloud", "Luie", nullptr
    };
    for (int i = 0; kPref[i]; ++i) {
        if (SourceIsAvailable(json, kPref[i]))
            return kPref[i];
    }
    // Fallback: scan for any "available" value
    const std::string needle = "\"available\"";
    size_t pos = 0;
    while ((pos = json.find(needle, pos)) != std::string::npos) {
        size_t col = json.rfind(':', pos);
        if (col != std::string::npos) {
            size_t cq = json.rfind('"', col - 1);
            if (cq != std::string::npos) {
                size_t oq = json.rfind('"', cq - 1);
                if (oq != std::string::npos)
                    return json.substr(oq + 1, cq - oq - 1);
            }
        }
        pos += needle.size();
    }
    return {};
}

// ===========================================================================
// 6. ZIP detection and extraction
// ===========================================================================

// ZIP files begin with PK\x03\x04
static bool IsZipMagic(const std::vector<uint8_t>& data) {
    return data.size() >= 4
        && data[0] == 0x50 && data[1] == 0x4B
        && data[2] == 0x03 && data[3] == 0x04;
}

// Get %TEMP% path with trailing backslash.
static std::wstring WinTempDir() {
    wchar_t buf[MAX_PATH + 1];
    DWORD len = GetTempPathW(MAX_PATH, buf);
    return std::wstring(buf, len);
}

// Escape single-quote chars for use inside a PowerShell '...' string.
static std::wstring EscapePS(std::wstring s) {
    std::wstring out;
    out.reserve(s.size());
    for (wchar_t c : s) {
        if (c == L'\'') out += L"''";
        else             out += c;
    }
    return out;
}

// Run a PowerShell command synchronously with a hidden window.
// Returns true if exit code == 0 within timeoutMs.
static bool RunPS(const std::wstring& psCmd, DWORD timeoutMs = 120'000) {
    std::wstring full = L"powershell.exe -NoProfile -NonInteractive -Command \""
                        + psCmd + L"\"";
    std::vector<wchar_t> buf(full.begin(), full.end());
    buf.push_back(0);

    STARTUPINFOW si = {};
    si.cb        = sizeof(si);
    si.dwFlags   = STARTF_USESHOWWINDOW;
    si.wShowWindow = SW_HIDE;

    PROCESS_INFORMATION pi = {};
    if (!CreateProcessW(nullptr, buf.data(), nullptr, nullptr, FALSE,
                        CREATE_NO_WINDOW | CREATE_UNICODE_ENVIRONMENT,
                        nullptr, nullptr, &si, &pi)) {
        SetError("CreateProcess(powershell) failed (" +
                 std::to_string(GetLastError()) + ")");
        return false;
    }

    DWORD wait = WaitForSingleObject(pi.hProcess, timeoutMs);
    DWORD exit = 1;
    if (wait == WAIT_OBJECT_0)
        GetExitCodeProcess(pi.hProcess, &exit);

    CloseHandle(pi.hProcess);
    CloseHandle(pi.hThread);

    if (exit != 0) {
        SetError("PowerShell extraction failed (exit " +
                 std::to_string(exit) + ")");
        return false;
    }
    return true;
}

// Extract a ZIP byte buffer into destDir using PowerShell Expand-Archive.
// Files are written to a unique temp directory first, then returned as a list.
static std::vector<std::filesystem::path> ExtractZip(
    const std::vector<uint8_t>& zipBytes,
    const std::wstring& destDir)
{
    // Write ZIP to temp file
    std::wstring tmp = WinTempDir()
        + L"vicestar_" + std::to_wstring(GetCurrentProcessId()) + L".zip";
    if (!VSWriteAllBytes(tmp, zipBytes)) {
        SetError("Failed to write temp ZIP file");
        return {};
    }

    // Create a unique extraction directory
    std::wstring extDir = WinTempDir()
        + L"vicestar_ext_" + std::to_wstring(GetCurrentProcessId()) + L"\\";

    std::wstring psCmd = L"Expand-Archive -LiteralPath '" + EscapePS(tmp)
        + L"' -DestinationPath '" + EscapePS(extDir) + L"' -Force";

    bool ok = RunPS(psCmd);
    DeleteFileW(tmp.c_str()); // cleanup regardless

    if (!ok) return {};

    // Ensure destination exists
    std::error_code ec;
    std::filesystem::create_directories(destDir, ec);

    // Collect all .lua and .manifest files from the extraction tree
    std::vector<std::filesystem::path> installed;
    for (const auto& entry
         : std::filesystem::recursive_directory_iterator(extDir, ec)) {
        if (!entry.is_regular_file()) continue;
        auto ext = entry.path().extension().wstring();

        std::wstring dest;
        if      (_wcsicmp(ext.c_str(), L".lua")      == 0) dest = destDir;
        else if (_wcsicmp(ext.c_str(), L".manifest") == 0) dest = destDir;
        else continue;

        std::filesystem::path target =
            std::filesystem::path(dest) / entry.path().filename();

        std::filesystem::copy_file(entry.path(), target,
            std::filesystem::copy_options::overwrite_existing, ec);
        if (!ec) installed.push_back(target);
    }

    std::filesystem::remove_all(extDir, ec);
    return installed;
}

// ===========================================================================
// 7. Sidecar (.vicestar) — tracks which files were installed per app
// ===========================================================================
//
// Written to <stplugDir>\<appId>.vicestar as plain text, one filename per line.
// VS_Uninstall reads this to know which manifest files to delete.

static std::wstring SidecarPath(const std::wstring& stplugDir, unsigned int appId) {
    return stplugDir + L"\\" + std::to_wstring(appId) + L".vicestar";
}

static void WriteSidecar(const std::wstring& stplugDir,
                          unsigned int        appId,
                          const std::vector<std::wstring>& fileNames) {
    std::string content;
    for (const auto& n : fileNames)
        content += WideToUtf8(n) + "\n";
    VSWriteAllBytes(SidecarPath(stplugDir, appId), content);
}

static std::vector<std::wstring> ReadSidecar(const std::wstring& stplugDir,
                                              unsigned int        appId) {
    std::string text = VSReadTextFile(SidecarPath(stplugDir, appId));
    std::vector<std::wstring> names;
    std::istringstream ss(text);
    std::string line;
    while (std::getline(ss, line)) {
        // Strip \r
        if (!line.empty() && line.back() == '\r') line.pop_back();
        if (!line.empty()) names.push_back(Utf8ToWide(line));
    }
    return names;
}

// ===========================================================================
// 8. Process utilities
// ===========================================================================

static DWORD GetSteamPid() {
    HANDLE snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
    if (snap == INVALID_HANDLE_VALUE) return 0;

    PROCESSENTRY32W pe = {};
    pe.dwSize = sizeof(pe);
    DWORD pid = 0;

    if (Process32FirstW(snap, &pe)) {
        do {
            if (_wcsicmp(pe.szExeFile, L"steam.exe") == 0) {
                pid = pe.th32ProcessID;
                break;
            }
        } while (Process32NextW(snap, &pe));
    }
    CloseHandle(snap);
    return pid;
}

static bool IsModuleLoadedIn(DWORD pid, const wchar_t* moduleName) {
    HANDLE hProc = OpenProcess(
        PROCESS_QUERY_INFORMATION | PROCESS_VM_READ, FALSE, pid);
    if (!hProc) return false;

    HMODULE mods[1024];
    DWORD   needed = 0;
    bool    found  = false;

    if (EnumProcessModules(hProc, mods, sizeof(mods), &needed)) {
        DWORD count = needed / sizeof(HMODULE);
        for (DWORD i = 0; i < count && !found; ++i) {
            wchar_t name[MAX_PATH] = {};
            if (GetModuleBaseNameW(hProc, mods[i], name, MAX_PATH))
                found = (_wcsicmp(name, moduleName) == 0);
        }
    }
    CloseHandle(hProc);
    return found;
}

// ===========================================================================
// 9. Exported API
// ===========================================================================

extern "C" {

VICESTAR_API bool __cdecl VS_IsActive() {
    DWORD pid = GetSteamPid();
    if (pid == 0) return false;
    // Accept ViceStarCore (this launcher's native core) as well as AetherCore
    // and LumaCore (AetherSteam's equivalent injection DLLs) so the check
    // works regardless of which Steam mod variant the user has installed.
    return IsModuleLoadedIn(pid, L"ViceStarCore.dll")
        || IsModuleLoadedIn(pid, L"AetherCore.dll")
        || IsModuleLoadedIn(pid, L"LumaCore.dll");
}

VICESTAR_API bool __cdecl VS_FetchAndInstall(
    unsigned int appId,
    const char*  accessToken,
    const char*  steamPath)
{
    ClearError();

    if (appId == 0 || !accessToken || !steamPath || !steamPath[0]) {
        SetError("VS_FetchAndInstall: invalid arguments");
        return false;
    }

    std::wstring steamW   = Utf8ToWide(steamPath);
    std::wstring stplug   = steamW + L"\\config\\stplug-in";
    std::wstring depotCache = steamW + L"\\depotcache";
    std::string  token(accessToken);

    // --- Step 1: check which sources lua.tools has for this app ---
    HttpResult check = LuaToolsGet(
        L"/api/manifest/check?appid=" + std::to_wstring(appId),
        token, 30'000);

    if (check.networkError || check.status == 0) return false; // error already set
    if (check.status != 200) {
        const std::string reason = check.status == 429 ? "LuaTools rate limited the manifest check" : "lua.tools manifest check failed";
        const std::string retry = check.retryAfter.empty() ? "" : "; Retry-After: " + check.retryAfter;
        SetError(reason + " with HTTP " + std::to_string(check.status) +
                 retry +
                 " for app " + std::to_string(appId));
        return false;
    }

    std::string checkJson(check.body.begin(), check.body.end());
    std::string source = BestSource(checkJson);
    if (source.empty()) {
        SetError("No available source on lua.tools for app " + std::to_string(appId));
        return false;
    }

    // --- Step 2: download the package ---
    std::wstring dlPath =
        L"/api/manifest/download?appid=" + std::to_wstring(appId)
        + L"&source=" + Utf8ToWide(source);

    HttpResult dl = LuaToolsGet(dlPath, token, 300'000);
    if (dl.networkError || dl.status == 0) return false;
    if (dl.status != 200) {
        const std::string reason = dl.status == 429 ? "LuaTools rate limited this package download" : "lua.tools package download failed";
        const std::string retry = dl.retryAfter.empty() ? "" : "; Retry-After: " + dl.retryAfter;
        SetError(reason + " with HTTP " + std::to_string(dl.status) +
                 retry +
                 " for app " + std::to_string(appId));
        return false;
    }
    if (dl.body.empty()) {
        SetError("lua.tools returned empty body for app " + std::to_string(appId));
        return false;
    }

    // Ensure target directories exist
    std::error_code ec;
    std::filesystem::create_directories(stplug,      ec);
    std::filesystem::create_directories(depotCache,  ec);

    std::vector<std::wstring> sidecarEntries; // manifest filenames to track

    if (IsZipMagic(dl.body)) {
        // --- ZIP package: contains .lua + .manifest files ---
        // We extract everything into a temp dir, then sort files by extension.

        // Build a combined target-aware extraction: for simplicity, extract to
        // a temp dir then move each file to the right final location.
        std::wstring extDir = WinTempDir()
            + L"vs_ext_" + std::to_wstring(appId) + L"_"
            + std::to_wstring(GetTickCount64()) + L"\\";

        // Write zip and extract
        std::wstring tmpZip = WinTempDir()
            + L"vs_" + std::to_wstring(appId) + L".zip";
        if (!VSWriteAllBytes(tmpZip, dl.body)) {
            SetError("Failed to write temp ZIP");
            return false;
        }

        std::wstring psCmd = L"Expand-Archive -LiteralPath '" + EscapePS(tmpZip)
            + L"' -DestinationPath '" + EscapePS(extDir) + L"' -Force";
        bool psOk = RunPS(psCmd);
        DeleteFileW(tmpZip.c_str());
        if (!psOk) return false;

        // Move .lua -> stplug-in, .manifest -> depotcache
        for (const auto& entry
             : std::filesystem::recursive_directory_iterator(extDir, ec)) {
            if (!entry.is_regular_file()) continue;

            std::wstring ext  = entry.path().extension().wstring();
            std::wstring fname = entry.path().filename().wstring();
            std::filesystem::path dest;

            if      (_wcsicmp(ext.c_str(), L".lua")      == 0) dest = std::filesystem::path(stplug)      / fname;
            else if (_wcsicmp(ext.c_str(), L".manifest") == 0) dest = std::filesystem::path(depotCache)  / fname;
            else continue;

            std::error_code ec2;
            std::filesystem::copy_file(entry.path(), dest,
                std::filesystem::copy_options::overwrite_existing, ec2);
            if (ec2) {
                SetError("Failed to install " + WideToUtf8(fname)
                         + ": " + ec2.message());
                std::filesystem::remove_all(extDir, ec);
                return false;
            }

            if (_wcsicmp(ext.c_str(), L".manifest") == 0)
                sidecarEntries.push_back(fname);
        }
        std::filesystem::remove_all(extDir, ec);

    } else {
        // --- Bare Lua file (e.g. from the Luie source) ---
        std::wstring luaDest = stplug + L"\\" + std::to_wstring(appId) + L".lua";
        if (!VSWriteAllBytes(luaDest, dl.body)) {
            SetError("Failed to write Lua file for app " + std::to_string(appId));
            return false;
        }
    }

    // Write sidecar so VS_Uninstall knows which manifests to remove.
    WriteSidecar(stplug, appId, sidecarEntries);
    return true;
}

VICESTAR_API bool __cdecl VS_Uninstall(
    unsigned int appId,
    const char*  steamPath)
{
    ClearError();

    if (appId == 0 || !steamPath || !steamPath[0]) {
        SetError("VS_Uninstall: invalid arguments");
        return false;
    }

    std::wstring steamW     = Utf8ToWide(steamPath);
    std::wstring stplug     = steamW + L"\\config\\stplug-in";
    std::wstring depotCache = steamW + L"\\depotcache";
    bool anyFail = false;

    // --- 1. Remove .lua file ---
    std::wstring luaPath = stplug + L"\\" + std::to_wstring(appId) + L".lua";
    if (!DeleteFileW(luaPath.c_str())) {
        DWORD err = GetLastError();
        if (err != ERROR_FILE_NOT_FOUND) {
            SetError("Could not delete Lua file (error " + std::to_string(err) + ")");
            anyFail = true;
        }
    }

    // --- 2. Remove manifest files listed in the sidecar ---
    for (const auto& mname : ReadSidecar(stplug, appId)) {
        std::wstring mpath = depotCache + L"\\" + mname;
        if (!DeleteFileW(mpath.c_str())) {
            DWORD err = GetLastError();
            if (err != ERROR_FILE_NOT_FOUND)
                anyFail = true; // log but keep going
        }
    }

    // --- 3. Remove the sidecar itself ---
    DeleteFileW(SidecarPath(stplug, appId).c_str());

    return !anyFail;
}

static const wchar_t* kCoreFiles[] = {
    L"ViceStarCore.dll", L"ViceStarPayload.dll", L"xinput1_4.dll", nullptr
};

VICESTAR_API bool __cdecl VS_DeployCore(const char* steamPath) {
    ClearError();
    if (!steamPath || !steamPath[0]) {
        SetError("VS_DeployCore: steamPath is required");
        return false;
    }

    // Resolve the directory containing ViceStarBridge.dll itself.
    // ViceStarCore.dll, ViceStarPayload.dll, and xinput1_4.dll are expected
    // in that same directory, shipped alongside the launcher.
    wchar_t selfPath[MAX_PATH] = {};
    if (!GetModuleFileNameW(g_hModule, selfPath, MAX_PATH)) {
        SetError("VS_DeployCore: GetModuleFileNameW failed ("
                 + std::to_string(GetLastError()) + ")");
        return false;
    }

    std::filesystem::path selfDir  = std::filesystem::path(selfPath).parent_path();
    std::filesystem::path steamDir = std::filesystem::path(Utf8ToWide(steamPath));

    for (int i = 0; kCoreFiles[i]; ++i) {
        std::filesystem::path src = selfDir / kCoreFiles[i];
        if (!std::filesystem::exists(src)) {
            SetError("VS_DeployCore: required file not found next to ViceStarBridge.dll: "
                     + WideToUtf8(std::wstring(kCoreFiles[i])));
            return false;
        }

        std::filesystem::path dst = steamDir / kCoreFiles[i];
        std::error_code ec;
        std::filesystem::copy_file(src, dst,
            std::filesystem::copy_options::overwrite_existing, ec);
        if (ec) {
            SetError("VS_DeployCore: could not copy "
                     + WideToUtf8(std::wstring(kCoreFiles[i]))
                     + " to Steam directory: " + ec.message());
            return false;
        }
    }

    return true;
}

VICESTAR_API bool __cdecl VS_RemoveCore(const char* steamPath) {
    ClearError();
    if (!steamPath || !steamPath[0]) {
        SetError("VS_RemoveCore: steamPath is required");
        return false;
    }

    std::filesystem::path steamDir = std::filesystem::path(Utf8ToWide(steamPath));
    bool anyFail = false;

    for (int i = 0; kCoreFiles[i]; ++i) {
        std::filesystem::path dst = steamDir / kCoreFiles[i];
        if (!std::filesystem::exists(dst)) continue; // already gone

        std::error_code ec;
        std::filesystem::remove(dst, ec);
        if (ec) {
            SetError("VS_RemoveCore: could not remove "
                     + WideToUtf8(std::wstring(kCoreFiles[i]))
                     + " from Steam directory: " + ec.message());
            anyFail = true;
        }
    }

    return !anyFail;
}

VICESTAR_API const char* __cdecl VS_GetLastError() {
    // Thread-local so the pointer stays valid until the next VS_ call
    // on this thread. C# P/Invoke marshals it to a managed string immediately.
    static thread_local std::string tls;
    {
        std::lock_guard<std::mutex> lk(s_errMutex);
        tls = s_lastError;
    }
    return tls.c_str();
}

} // extern "C"
