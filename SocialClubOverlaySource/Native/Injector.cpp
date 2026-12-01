#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <tlhelp32.h>
#include <psapi.h>

#include <array>
#include <cwchar>
#include <string>

static bool IsSupportedTarget(DWORD pid) {
    HANDLE process = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, FALSE, pid);
    if (!process) return false;
    std::array<wchar_t, 32768> path{};
    DWORD length = static_cast<DWORD>(path.size());
    bool ok = QueryFullProcessImageNameW(process, 0, path.data(), &length) != FALSE;
    CloseHandle(process);
    if (!ok) return false;
    const wchar_t* base = wcsrchr(path.data(), L'\\');
    base = base ? base + 1 : path.data();
    static constexpr const wchar_t* allowed[] = {
        L"GTAIV.exe", L"PlayGTAIV.exe", L"GTA5.exe", L"GTA5_Enhanced.exe", L"PlayGTAV.exe",
        L"RDR2.exe", L"PlayRDR2.exe", L"LibertyCity.exe", L"ViceCity.exe", L"SanAndreas.exe",
        L"GTA6.exe", L"PlayGTAVI.exe", L"GrandTheftAutoVI.exe", L"game_scarlett_master.exe", L"GTA3Definitive.exe",
        L"ViceCityDefinitive.exe", L"SanAndreasDefinitive.exe"
    };
    for (const auto* item : allowed)
        if (_wcsicmp(base, item) == 0) return true;
    return false;
}

static uintptr_t RemoteModuleBase(DWORD pid, const wchar_t* moduleName) {
    HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, pid);
    if (snapshot == INVALID_HANDLE_VALUE) return 0;
    MODULEENTRY32W entry{sizeof(entry)};
    uintptr_t base = 0;
    if (Module32FirstW(snapshot, &entry)) {
        do {
            if (_wcsicmp(entry.szModule, moduleName) == 0) {
                base = reinterpret_cast<uintptr_t>(entry.modBaseAddr);
                break;
            }
        } while (Module32NextW(snapshot, &entry));
    }
    CloseHandle(snapshot);
    return base;
}

static bool AlreadyLoaded(DWORD pid, const std::wstring& fullPath) {
    HANDLE snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPMODULE | TH32CS_SNAPMODULE32, pid);
    if (snapshot == INVALID_HANDLE_VALUE) return false;
    MODULEENTRY32W entry{sizeof(entry)};
    bool found = false;
    if (Module32FirstW(snapshot, &entry)) {
        do {
            if (_wcsicmp(entry.szExePath, fullPath.c_str()) == 0) { found = true; break; }
        } while (Module32NextW(snapshot, &entry));
    }
    CloseHandle(snapshot);
    return found;
}

int wmain(int argc, wchar_t** argv) {
    if (argc != 3) return 2;
    wchar_t* end = nullptr;
    const unsigned long pid = wcstoul(argv[1], &end, 10);
    if (!pid || !end || *end || !IsSupportedTarget(pid)) return 3;
    const std::wstring dllPath = argv[2];
    if (dllPath.empty() || GetFileAttributesW(dllPath.c_str()) == INVALID_FILE_ATTRIBUTES) return 4;
    if (AlreadyLoaded(pid, dllPath)) return 0;

    HANDLE process = OpenProcess(PROCESS_CREATE_THREAD | PROCESS_QUERY_INFORMATION | PROCESS_VM_OPERATION |
                                 PROCESS_VM_WRITE | PROCESS_VM_READ, FALSE, pid);
    if (!process) return 5;

    HMODULE localKernel = GetModuleHandleW(L"kernel32.dll");
    FARPROC localLoad = localKernel ? GetProcAddress(localKernel, "LoadLibraryW") : nullptr;
    const uintptr_t remoteKernel = RemoteModuleBase(pid, L"kernel32.dll");
    if (!localLoad || !remoteKernel) { CloseHandle(process); return 6; }
    const uintptr_t remoteLoad = remoteKernel + (reinterpret_cast<uintptr_t>(localLoad) - reinterpret_cast<uintptr_t>(localKernel));

    const SIZE_T bytes = (dllPath.size() + 1) * sizeof(wchar_t);
    void* remotePath = VirtualAllocEx(process, nullptr, bytes, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!remotePath) { CloseHandle(process); return 7; }
    SIZE_T written = 0;
    if (!WriteProcessMemory(process, remotePath, dllPath.c_str(), bytes, &written) || written != bytes) {
        VirtualFreeEx(process, remotePath, 0, MEM_RELEASE); CloseHandle(process); return 8;
    }
    HANDLE thread = CreateRemoteThread(process, nullptr, 0,
        reinterpret_cast<LPTHREAD_START_ROUTINE>(remoteLoad), remotePath, 0, nullptr);
    if (!thread) { VirtualFreeEx(process, remotePath, 0, MEM_RELEASE); CloseHandle(process); return 9; }
    WaitForSingleObject(thread, 10000);
    DWORD result = 0;
    GetExitCodeThread(thread, &result);
    CloseHandle(thread);
    VirtualFreeEx(process, remotePath, 0, MEM_RELEASE);
    CloseHandle(process);
    return result ? 0 : 10;
}
