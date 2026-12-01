#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <imgui.h>
#include <imgui_internal.h>
#include "uih.h"

#include <cstdint>
#include <cstdio>
#include <iterator>
#include <mutex>
#include <string>
#include <vector>

namespace {
constexpr uint32_t kMagic = 0x56534652; // VSFR
constexpr size_t kHeaderSize = 64;
constexpr size_t kMappingSize = 64ull * 1024 * 1024;
constexpr UINT kMouseMove = 0x0200;
constexpr UINT kLeftDown = 0x0201;
constexpr UINT kLeftUp = 0x0202;
constexpr UINT kRightDown = 0x0204;
constexpr UINT kRightUp = 0x0205;
constexpr UINT kWheel = 0x020A;
constexpr UINT kOverlayMouseMove = WM_APP + 0x50;
constexpr UINT kOverlayLeftButton = WM_APP + 0x51;
constexpr UINT kOverlayRightButton = WM_APP + 0x52;
constexpr UINT kOverlayMouseWheel = WM_APP + 0x53;
const DPI_AWARENESS_CONTEXT kPerMonitorV2 = reinterpret_cast<DPI_AWARENESS_CONTEXT>(-4);

#pragma pack(push, 4)
struct FrameHeader {
    uint32_t magic;
    uint32_t version;
    volatile LONG sequence;
    LONG width;
    LONG height;
    LONG visible;
    LONG hostPid;
    volatile LONG inputSequence;
    LONG inputType;
    LONG inputX;
    LONG inputY;
    LONG inputWheel;
    volatile LONG gameFrameCount;
};
#pragma pack(pop)

bool GetBridgeMousePosition(int frameWidth, int frameHeight, ImVec2 fallbackSize,
                            const ImVec2& fallbackPos, int& x, int& y) {
    ImGuiViewport* viewport = ImGui::GetMainViewport();
    HWND gameWindow = viewport ? static_cast<HWND>(viewport->PlatformHandleRaw) : nullptr;
    if (!gameWindow || !IsWindow(gameWindow))
        gameWindow = GetForegroundWindow();

    using SetDpiContextFn = DPI_AWARENESS_CONTEXT(WINAPI*)(DPI_AWARENESS_CONTEXT);
    static auto setDpiContext = reinterpret_cast<SetDpiContextFn>(
        GetProcAddress(GetModuleHandleW(L"user32.dll"), "SetThreadDpiAwarenessContext"));
    DPI_AWARENESS_CONTEXT previousContext = setDpiContext ? setDpiContext(kPerMonitorV2) : nullptr;

    RECT client{};
    CURSORINFO cursorInfo{ sizeof(CURSORINFO) };
    POINT cursor{};
    const bool haveScreenCursor = GetCursorInfo(&cursorInfo) != FALSE;
    if (haveScreenCursor)
        cursor = cursorInfo.ptScreenPos;
    bool havePhysicalClientPosition = gameWindow && GetClientRect(gameWindow, &client) &&
        client.right > client.left && client.bottom > client.top && haveScreenCursor &&
        ScreenToClient(gameWindow, &cursor);

    if (setDpiContext && previousContext)
        setDpiContext(previousContext);

    if (havePhysicalClientPosition) {
        const int clientWidth = client.right - client.left;
        const int clientHeight = client.bottom - client.top;
        x = static_cast<int>((static_cast<int64_t>(cursor.x) * frameWidth) / clientWidth);
        y = static_cast<int>((static_cast<int64_t>(cursor.y) * frameHeight) / clientHeight);
        return true;
    }

    if (fallbackSize.x <= 0 || fallbackSize.y <= 0)
        return false;
    x = static_cast<int>((fallbackPos.x * frameWidth) / fallbackSize.x);
    y = static_cast<int>((fallbackPos.y * frameHeight) / fallbackSize.y);
    return true;
}

HANDLE g_mapping = nullptr;
uint8_t* g_view = nullptr;
FrameHeader* g_header = nullptr;
ImTextureData* g_texture = nullptr;
int g_textureWidth = 0, g_textureHeight = 0;
uint32_t g_lastFrame = 0;
bool g_wasVisible = false;
bool g_cursorStateCaptured = false;
bool g_cursorWasShowing = false;
int g_inputType = 0;
std::mutex g_openMutex;
HMODULE g_module = nullptr;

void UpdateOverlayCursor(bool visible) {
    if (!visible) {
        if (g_cursorStateCaptured) {
            if (!g_cursorWasShowing) ShowCursor(FALSE);
            g_cursorStateCaptured = false;
        }
        return;
    }

    CURSORINFO info{ sizeof(CURSORINFO) };
    GetCursorInfo(&info);
    if (!g_cursorStateCaptured) {
        g_cursorWasShowing = (info.flags & CURSOR_SHOWING) != 0;
        g_cursorStateCaptured = true;
    }
    // Games often hide the system pointer while capturing mouse input. Restore
    // that same OS cursor only while the overlay is visible; no second pointer
    // is drawn into the game frame.
    for (int attempt = 0; attempt < 16 && (info.flags & CURSOR_SHOWING) == 0; ++attempt) {
        ShowCursor(TRUE);
        info = { sizeof(CURSORINFO) };
        GetCursorInfo(&info);
    }
}

bool OpenFrame() {
    if (g_view) return true;
    std::lock_guard<std::mutex> guard(g_openMutex);
    if (g_view) return true;
    wchar_t name[96]{};
    swprintf_s(name, L"Local\\ViceStarOverlayFrame_%lu", GetCurrentProcessId());
    g_mapping = OpenFileMappingW(FILE_MAP_READ | FILE_MAP_WRITE, FALSE, name);
    if (!g_mapping) return false;
    g_view = static_cast<uint8_t*>(MapViewOfFile(g_mapping, FILE_MAP_READ | FILE_MAP_WRITE, 0, 0, kMappingSize));
    if (!g_view) { CloseHandle(g_mapping); g_mapping = nullptr; return false; }
    g_header = reinterpret_cast<FrameHeader*>(g_view);
    return g_header->magic == kMagic && g_header->version == 1;
}

HWND FindHostWindow(DWORD pid) {
    struct Search { DWORD pid; HWND found; } search{pid, nullptr};
    EnumWindows([](HWND hwnd, LPARAM data) -> BOOL {
        auto* s = reinterpret_cast<Search*>(data);
        DWORD owner = 0;
        GetWindowThreadProcessId(hwnd, &owner);
        wchar_t title[128]{};
        GetWindowTextW(hwnd, title, static_cast<int>(std::size(title)));
        wchar_t expected[96]{};
        swprintf_s(expected, L"ViceStarOverlayBridge-%lu", GetCurrentProcessId());
        if (owner == s->pid && _wcsicmp(title, expected) == 0) { s->found = hwnd; return FALSE; }
        return TRUE;
    }, reinterpret_cast<LPARAM>(&search));
    return search.found;
}

void SendInput(HWND hwnd, UINT message, int x, int y, int wheel = 0) {
    if (!hwnd) return;
    const LPARAM position = MAKELPARAM(static_cast<short>(x), static_cast<short>(y));
    if (message == kMouseMove) PostMessageW(hwnd, kOverlayMouseMove, 0, position);
    else if (message == kLeftDown || message == kLeftUp)
        PostMessageW(hwnd, kOverlayLeftButton, message == kLeftDown ? 1 : 0, position);
    else if (message == kRightDown || message == kRightUp)
        PostMessageW(hwnd, kOverlayRightButton, message == kRightDown ? 1 : 0, position);
    else if (message == kWheel)
        PostMessageW(hwnd, kOverlayMouseWheel, static_cast<WPARAM>(static_cast<short>(wheel)), position);
}

void DrawFrame() {
    if (!OpenFrame() || !g_header || g_header->magic != kMagic) { UpdateOverlayCursor(false); return; }
    InterlockedIncrement(&g_header->gameFrameCount);
    // Keep the real OS pointer as the only cursor. Dear ImGui's software
    // pointer trails the game's cursor in hooked render paths.
    ImGui::GetIO().MouseDrawCursor = false;
    LONG headerSequence = InterlockedCompareExchange(&g_header->sequence, 0, 0);
    bool headerStable = (headerSequence & 1) == 0;
    LONG visible = 0, width = 0, height = 0;
    if (headerStable) {
        visible = InterlockedCompareExchange(&g_header->visible, 0, 0);
        width = InterlockedCompareExchange(&g_header->width, 0, 0);
        height = InterlockedCompareExchange(&g_header->height, 0, 0);
        LONG check = InterlockedCompareExchange(&g_header->sequence, 0, 0);
        headerStable = headerSequence == check && (check & 1) == 0;
    }
    if (headerStable && (!visible || width <= 0 || height <= 0 || width > 8192 || height > 8192 || kHeaderSize + static_cast<size_t>(width) * height * 4 > kMappingSize)) {
        if (g_wasVisible) uih::SetMenuOpen(false);
        g_wasVisible = false;
        UpdateOverlayCursor(false);
        return;
    }
    // The producer may be writing its next frame while this game presents.
    // Keep drawing the last complete frame instead of dropping this present.
    if (!headerStable) {
        if (!g_wasVisible || !g_texture) { UpdateOverlayCursor(false); return; }
        width = g_textureWidth;
        height = g_textureHeight;
    } else if (!visible) {
        if (g_wasVisible) uih::SetMenuOpen(false);
        g_wasVisible = false;
        UpdateOverlayCursor(false);
        return;
    }
    g_wasVisible = true;
    UpdateOverlayCursor(true);
    uih::SetMenuOpen(true);

    LONG before = InterlockedCompareExchange(&g_header->sequence, 0, 0);
    if (headerStable && !(before & 1) && static_cast<uint32_t>(before) != g_lastFrame) {
        static std::vector<uint8_t> snapshot;
        const size_t bytes = static_cast<size_t>(width) * height * 4;
        snapshot.resize(bytes);
        memcpy(snapshot.data(), g_view + kHeaderSize, bytes);
        LONG after = InterlockedCompareExchange(&g_header->sequence, 0, 0);
        if (before == after && !(after & 1)) {
            if (!g_texture || width != g_textureWidth || height != g_textureHeight) {
                if (g_texture) uih::DestroyTexture(g_texture);
                g_texture = uih::CreateTexture(snapshot.data(), width, height);
                g_textureWidth = width; g_textureHeight = height;
            } else {
                uih::UpdateTexture(g_texture, snapshot.data(), width, height);
            }
            g_lastFrame = static_cast<uint32_t>(after);
        }
    }
    if (!g_texture) return;

    ImGuiIO& io = ImGui::GetIO();
    const ImVec2 previousDisplaySize = io.DisplaySize;
    // Keep the platform's logical client coordinates here. The render backend
    // scales ImGui draw data to the physical back buffer, while the bridge
    // texture and forwarded mouse coordinates stay in this same logical space.
    if (io.DisplaySize.x <= 0 || io.DisplaySize.y <= 0) {
        io.DisplaySize = ImVec2(static_cast<float>(width), static_cast<float>(height));
        io.DisplayFramebufferScale = ImVec2(1.0f, 1.0f);
    }
    ImGuiViewport* viewport = ImGui::GetMainViewport();
    viewport->Pos = ImVec2(0, 0);
    viewport->Size = io.DisplaySize;
    viewport->WorkPos = viewport->Pos;
    viewport->WorkSize = viewport->Size;
    static int loggedViewportWidth = 0;
    static int loggedViewportHeight = 0;
    if ((static_cast<int>(previousDisplaySize.x) != width || static_cast<int>(previousDisplaySize.y) != height) &&
        (loggedViewportWidth != width || loggedViewportHeight != height)) {
        char message[160]{};
        std::snprintf(message, sizeof(message), "ViceStar overlay frame %ldx%ld drawn to game viewport %.0fx%.0f\n",
            width, height, io.DisplaySize.x, io.DisplaySize.y);
        OutputDebugStringA(message);
        loggedViewportWidth = width;
        loggedViewportHeight = height;
    }
    const ImVec2 size = io.DisplaySize;
    const ImVec2 origin = viewport->Pos;
    const ImVec2 bottomRight{origin.x + size.x, origin.y + size.y};
    ImGui::SetNextWindowPos(origin);
    ImGui::SetNextWindowSize(size);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowPadding, ImVec2(0, 0));
    ImGui::PushStyleVar(ImGuiStyleVar_WindowBorderSize, 0.0f);
    ImGui::PushStyleVar(ImGuiStyleVar_WindowRounding, 0.0f);
    ImGui::Begin("##ViceStarOverlaySurface", nullptr,
        ImGuiWindowFlags_NoDecoration | ImGuiWindowFlags_NoMove | ImGuiWindowFlags_NoSavedSettings |
        ImGuiWindowFlags_NoBringToFrontOnFocus | ImGuiWindowFlags_NoBackground | ImGuiWindowFlags_NoNav);
    ImGui::GetWindowDrawList()->AddRectFilled(origin, bottomRight, IM_COL32(0, 0, 0, 158));
    ImGui::InvisibleButton("##capture", size);
    ImGui::GetWindowDrawList()->AddImage(g_texture->GetTexID(), origin, bottomRight);
    ImGui::End();

    static HWND host = nullptr;
    if (!host || !IsWindow(host)) host = FindHostWindow(static_cast<DWORD>(g_header->hostPid));
    int x = 0, y = 0;
    const bool haveMousePosition = GetBridgeMousePosition(width, height, size, io.MousePos, x, y);
    static int previousX = -1, previousY = -1;
    if (haveMousePosition && (x != previousX || y != previousY)) {
        SendInput(host, kMouseMove, x, y);
        previousX = x; previousY = y;
    }
    if (haveMousePosition && io.MouseClicked[0]) { g_inputType = kLeftDown; SendInput(host, kLeftDown, x, y); }
    if (haveMousePosition && io.MouseReleased[0]) { g_inputType = kLeftUp; SendInput(host, kLeftUp, x, y); }
    if (haveMousePosition && io.MouseClicked[1]) SendInput(host, kRightDown, x, y);
    if (haveMousePosition && io.MouseReleased[1]) SendInput(host, kRightUp, x, y);
    if (haveMousePosition && io.MouseWheel != 0) SendInput(host, kWheel, x, y, static_cast<int>(io.MouseWheel * 120));
    ImGui::PopStyleVar(3);
}

DWORD WINAPI StartHook(void*) {
    uih::Config config;
    config.backend = uih::Backend::None;
    config.menuKey = 0;
    config.unloadKey = 0;
    config.menuButtons = 0;
    config.remoteControl = false;
    config.remoteMemory = false;
    config.aiAdvancedFeatures = false;
    config.render = DrawFrame;
    uih::Start(config);
    for (;;) {
        if (!OpenFrame() || !g_header) { Sleep(1000); continue; }
        const DWORD hostPid = static_cast<DWORD>(g_header->hostPid);
        HANDLE host = hostPid ? OpenProcess(SYNCHRONIZE | PROCESS_QUERY_LIMITED_INFORMATION, FALSE, hostPid) : nullptr;
        if (!host || WaitForSingleObject(host, 1000) == WAIT_OBJECT_0) {
            if (host) CloseHandle(host);
            uih::SetMenuOpen(false);
            uih::Stop();
            FreeLibraryAndExitThread(g_module, 0);
        }
        CloseHandle(host);
    }
}
}

BOOL WINAPI DllMain(HINSTANCE instance, DWORD reason, LPVOID) {
    if (reason == DLL_PROCESS_ATTACH) {
        g_module = instance;
        DisableThreadLibraryCalls(instance);
        HANDLE thread = CreateThread(nullptr, 0, StartHook, nullptr, 0, nullptr);
        if (thread) CloseHandle(thread);
    } else if (reason == DLL_PROCESS_DETACH) {
        if (g_view) UnmapViewOfFile(g_view);
        if (g_mapping) CloseHandle(g_mapping);
    }
    return TRUE;
}
