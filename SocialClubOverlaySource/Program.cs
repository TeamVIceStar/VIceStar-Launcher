using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SocialClubOverlay;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new OverlayForm(OverlayLaunchOptions.Parse(args)));
    }
}

public sealed record OverlayLaunchOptions(string? GameId, int ProcessId, bool NativeFrame = false)
{
    public static OverlayLaunchOptions Parse(string[] args)
    {
        string? game=null;int pid=0;
        for(int i=0;i<args.Length;i++)
        {
            if(args[i].Equals("--game",StringComparison.OrdinalIgnoreCase)&&i+1<args.Length)game=args[++i];
            else if(args[i].Equals("--pid",StringComparison.OrdinalIgnoreCase)&&i+1<args.Length&&int.TryParse(args[++i],out int parsed))pid=parsed;
        }
        return new OverlayLaunchOptions(game,pid,args.Any(a => a.Equals("--native-frame", StringComparison.OrdinalIgnoreCase)));
    }
}

public sealed class UserProfile
{
    public string DisplayName { get; set; } = "ViceStar";
    public string Status { get; set; } = "Online";
    public int Avatar { get; set; }
    public string Privacy { get; set; } = "Friends only";
    public string GameSettings { get; set; } = "Default";
    public bool DiscordRpcEnabled { get; set; } = true;
    public bool DiscordRpcSettingLinked { get; set; }
    public int DiscordRpcUpdateIntervalSeconds { get; set; } = 5;
    public string AvatarCategory { get; set; } = "Rockstar";
    public string? CustomAvatarPath { get; set; }
    public bool[] ModOptions { get; set; } = [false, false, false, false, false];
    public string CurrentGame { get; set; } = "GTAVI";
    public string? SelectedAvatarFile { get; set; }
    public DateTimeOffset AvatarUpdatedUtc { get; set; }
}

public sealed class GameOverlayProfile
{
    public bool ModsAvailable { get; set; }
    public string ModsEmptyMessage { get; set; } = "No mods available.";
}

public sealed class GameHomeConfig
{
    public string GameName { get; set; } = "Grand Theft Auto VI";
    public string Description { get; set; } = "Add your currently running game description here.";
    public string Image { get; set; } = "home.png";
    public string ArticleTitle { get; set; } = "Game information";
    public string ArticleText { get; set; } = "Add game notes or current status here.";
    public string Logo { get; set; } = "";
}

 #if !TEST_HARNESS
internal sealed class LauncherDimmer : Form
{
    protected override CreateParams CreateParams { get { var cp=base.CreateParams;cp.ExStyle|=0x20|0x80|0x80000;return cp; } }
    public LauncherDimmer(){FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;BackColor=Color.Black;Opacity=.62;StartPosition=FormStartPosition.Manual;}
}
#endif

public sealed class OverlayForm : Form
{
    const int HotkeyId = 0x734;
    const int WM_HOTKEY = 0x0312;
    const int WH_KEYBOARD_LL = 13;
    const int WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    const int VK_INSERT = 0x2D;
    const int VK_ESCAPE = 0x1B;
    const int VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_SHIFT = 0x10, VK_S = 0x53;
    const int EscapeHotkeyId = 0x735;
    const int WM_COPYDATA = 0x004A;
    const int GAME_SELECT_MESSAGE = 0x802A;
    const int WM_VS_MOUSEMOVE = 0x8050, WM_VS_LBUTTON = 0x8051, WM_VS_RBUTTON = 0x8052, WM_VS_MOUSEWHEEL = 0x8053;
    [StructLayout(LayoutKind.Sequential)] struct CopyDataStruct { public IntPtr dwData; public int cbData; public IntPtr lpData; }
    readonly string dataRoot = AppContext.BaseDirectory;
    readonly string userDataRoot;
    readonly string configPath;
    readonly int targetProcessId;
    readonly bool nativeFrameMode;
    OverlayFrameBridge? frameBridge;
    Bitmap? bridgeBitmap;
    readonly System.Windows.Forms.Timer bridgeFrameTimer = new() { Interval = 33 };
    readonly System.Windows.Forms.Timer monitorTimer = new() { Interval = 1000 };
    MonitorService? monitorService;
    MonitorService.Snapshot monitorSnapshot;
    bool monitorSampled;
    bool monitorFrameBaselineReady;
    uint previousMonitorFrameCount;
    long previousMonitorSampleAt;
    int monitorSampleInProgress;
    bool bridgeFrameDirty = true;
    bool bridgeTargetAvailable;
    Bitmap? animationPageBitmap;
    bool animationPageReady;
    long openAnimationStartedAt;
    const int OpenAnimationDurationMs = 210;
    long openAnimationLastTickAt;
    float openAnimationElapsedMs;
    int openAnimationFramesPublished;
    const int OpenAnimationMinimumPublishedFrames = 7;
    IntPtr trackedGameWindow;
#if !TEST_HARNESS
    readonly LauncherDimmer dimmer = new();
    readonly System.Windows.Forms.Timer targetTracker = new() { Interval=100 };
#endif
    // Social Club uses a tall, condensed sans-serif; Arial Narrow is available
    // on a clean Windows install and stays much closer than the default UI font.
    // Start from a heavier face and scale only a little: scaling Arial Narrow
    // too far made the letters look pinched instead of the original's smooth,
    // compact bold lettering.
    Font condensed = null!;
    Font accountFont = null!;
    Font small = null!;
    readonly Dictionary<(string Family, float Size, FontStyle Style), Font> fontCache = new();
    readonly Font body = new("Segoe UI", 10);
    readonly Color orange = Color.FromArgb(255, 168, 25);
    UserProfile profile = new();
    Image? logo;
    Image? pencilIcon;
    Image? settingsMenuSettingsIcon;
    Image? settingsMenuBackIcon;
    Image? settingsMenuQuitIcon;
    readonly Dictionary<string, Image> imageCache = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, GameHomeConfig> homeConfigCache = new(StringComparer.OrdinalIgnoreCase);
    readonly PrivateFontCollection uiFonts = new();
    readonly ToolTip hints = new();
    string[] availableAvatars = [];
    int avatarScrollRow;
    string pendingAvatarCategory = "Rockstar";
    int pendingAvatarIndex;
    string? pendingAvatarFile;
    string? pendingCustomAvatarPath;
    const int MaxCustomAvatars = 10;
    readonly TextBox logBox = new() { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Font = new Font("Consolas", 10), BackColor = Color.FromArgb(30,30,31), ForeColor = Color.Gainsboro, BorderStyle = BorderStyle.None, Text = "[Overlay] Test harness initialized\r\n[Info] Insert toggles overlay\r\n[Info] Log output will appear here." };
    readonly System.Windows.Forms.Timer openAnimation = new() { Interval = 16 };
    readonly TextBox nameEditor = new() { Visible=false, BorderStyle=BorderStyle.FixedSingle, Font=new Font("Arial Narrow",11,FontStyle.Bold), BackColor=Color.FromArgb(51,51,53), ForeColor=Color.White, MaxLength=24 };
    bool nameEditing;
    delegate IntPtr LowLevelKeyboardProc(int code, IntPtr wParam, IntPtr lParam);
    LowLevelKeyboardProc? keyboardHookProc;
    IntPtr keyboardHook;
    bool insertKeyDown;
    bool escapeKeyDown;
#if TEST_HARNESS
    bool overlayVisible = true;
#else
    bool overlayVisible = false;
#endif
    bool settingsOpen, statusMenu, categoryMenu, insertHotkeyRegistered;
    bool clickThrough;
    bool settingsMenuOpen, settingsGearHover;
    int settingsMenuHover = -1;
    int selectedSection = 2, activeNav, hoveredNav = -1, achievementScroll;
    int canvasWidth = 1293, canvasHeight = 615;
    float openProgress = 1f;

    [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left, Top, Right, Bottom; }

#if !TEST_HARNESS
    // Keep the chroma key just above black so any antialiased edge blend is
    // neutral and nearly invisible on the dark game surface, never magenta.
    static readonly Color OverlayTransparencyKey = Color.FromArgb(1, 1, 1);
#endif

    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, uint modifiers, uint key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr dpiContext);
    [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int hookType, LowLevelKeyboardProc callback, IntPtr module, uint threadId);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int virtualKey);
    [DllImport("kernel32.dll", CharSet = CharSet.Auto)] static extern IntPtr GetModuleHandle(string? moduleName);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr hWnd, out NativeRect rect);
#if !TEST_HARNESS
    static readonly IntPtr DpiAwarenessContextPerMonitorV2 = new(-4);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hWnd, ref Point point);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    delegate bool EnumWindowsCallback(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsCallback callback, IntPtr lParam);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool IsChild(IntPtr hWndParent, IntPtr hWnd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hWnd, int index, int value);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);
    static readonly IntPtr HWND_TOPMOST=new(-1);
    const int GWL_EXSTYLE=-20, WS_EX_TRANSPARENT=0x20;
    const uint SWP_NOACTIVATE=0x10, SWP_SHOWWINDOW=0x40;
#endif

    public OverlayForm(OverlayLaunchOptions launchOptions)
    {
        userDataRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViceStar", "SocialClubOverlay");
        configPath = Path.Combine(userDataRoot, "profile.json");
        targetProcessId = launchOptions.ProcessId;
        if (targetProcessId > 0) monitorService = new MonitorService(targetProcessId);
        nativeFrameMode = launchOptions.NativeFrame && targetProcessId > 0;
        OverlayTextRenderer.UseAlphaSafeRendering = nativeFrameMode;
#if TEST_HARNESS
        Text = "Social Club Overlay — Test Harness";
#else
        Text = nativeFrameMode ? $"ViceStarOverlayBridge-{targetProcessId}" : "Social Club Overlay";
#endif
        ClientSize = new Size(1293, 615);
#if TEST_HARNESS
        MinimumSize = new Size(1000, 650);
        StartPosition = FormStartPosition.CenterScreen;
#else
        FormBorderStyle=FormBorderStyle.None;ShowInTaskbar=false;TopMost=true;StartPosition=FormStartPosition.Manual;
        BackColor=OverlayTransparencyKey;
        TransparencyKey=OverlayTransparencyKey;
        Bounds=Screen.PrimaryScreen?.Bounds ?? new Rectangle(0,0,1280,720);
#endif
        DoubleBuffered = true;
        // Avoid WinForms applying a second coordinate scale after the window is
        // maximised; rendering uses native client pixels below.
        AutoScaleMode = AutoScaleMode.None;
        KeyPreview = true;
#if TEST_HARNESS
        BackColor = Color.FromArgb(27, 31, 32);
#endif
        Controls.Add(logBox); logBox.Visible = false;
        Controls.Add(nameEditor);
        nameEditor.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress=true; CommitNameEdit(); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress=true; CancelNameEdit(); }
        };
        LoadUiFont();
        try { logo = Image.FromFile(Path.Combine(AppContext.BaseDirectory, "social-club-logo.png")); } catch { }
        try { pencilIcon = Image.FromFile(Path.Combine(AppContext.BaseDirectory, "pencil-icon.png")); } catch { }
        try { settingsMenuSettingsIcon = Image.FromFile(Path.Combine(AppContext.BaseDirectory, "settings-menu-settings.png")); } catch { }
        try { settingsMenuBackIcon = Image.FromFile(Path.Combine(AppContext.BaseDirectory, "settings-menu-back.png")); } catch { }
        try { settingsMenuQuitIcon = Image.FromFile(Path.Combine(AppContext.BaseDirectory, "settings-menu-quit.png")); } catch { }
        PrepareContentFolders(); LoadProfile(); ResetPendingAvatarSelection();
        if(!string.IsNullOrWhiteSpace(launchOptions.GameId)){profile.CurrentGame=ResolveGameFolder(launchOptions.GameId);SaveProfile();}
        openAnimation.Tick += (_, _) =>
        {
            long now = Environment.TickCount64;
            long delta = Math.Max(0, now - openAnimationLastTickAt);
            openAnimationLastTickAt = now;
            // Advance by at most one render frame. If WinForms stalls, hold the
            // animation position and catch up slowly instead of jumping home.
            openAnimationElapsedMs = Math.Min(OpenAnimationDurationMs,
                openAnimationElapsedMs + Math.Min(delta, 34));
            bool readyToFinish = openAnimationElapsedMs >= OpenAnimationDurationMs
                && openAnimationFramesPublished >= OpenAnimationMinimumPublishedFrames;
            openProgress = readyToFinish ? 1f : Math.Min(.98f, openAnimationElapsedMs / OpenAnimationDurationMs);
            if (readyToFinish) openAnimation.Stop();
            if (nativeFrameMode) bridgeFrameDirty = true; else Invalidate();
        };
        FormClosed += (_, _) => openAnimation.Stop();
        monitorTimer.Tick += async (_, _) => await SampleMonitorAsync();
#if !TEST_HARNESS
        targetTracker.Tick += (_, _) => TrackTargetWindow();
        FormClosed += (_, _) => { targetTracker.Stop();dimmer.Close(); };
        if (nativeFrameMode)
        {
            frameBridge = new OverlayFrameBridge(targetProcessId);
            Invalidated += (_, _) => bridgeFrameDirty = true;
            bridgeFrameTimer.Tick += (_, _) => { TrackTargetWindow(); if (bridgeFrameDirty) PublishNativeFrame(); };
        }
#endif
        Shown += (_, _) =>
        {
            UpdateMonitorTimer();
            keyboardHookProc = GlobalKeyboardHook;
            keyboardHook = SetWindowsHookEx(WH_KEYBOARD_LL, keyboardHookProc, GetModuleHandle(null), 0);
            // If the low-level hook cannot be installed, retain the registered
            // system hotkey fallback. The hook handles Insert while another
            // window or monitor has focus, independent of game focus changes.
            if (keyboardHook == IntPtr.Zero)
                insertHotkeyRegistered = RegisterHotKey(Handle, HotkeyId, 0x4000, VK_INSERT);
#if !TEST_HARNESS
            SetClickThrough(true);targetTracker.Start();TrackTargetWindow();
            if (nativeFrameMode)
            {
                bridgeFrameTimer.Start();
                StartNativeHook();
                BeginInvoke((Action)Hide);
            }
#endif
        };
        FormClosed += (_, _) =>
        {
            MonitorTelemetryPublisher.Clear(targetProcessId);
            if (insertHotkeyRegistered) UnregisterHotKey(Handle, HotkeyId);
            if (keyboardHook != IntPtr.Zero) UnhookWindowsHookEx(keyboardHook);
            keyboardHook = IntPtr.Zero; keyboardHookProc = null;
            bridgeFrameTimer.Stop(); frameBridge?.Dispose(); frameBridge = null; bridgeBitmap?.Dispose(); bridgeBitmap = null;
            monitorTimer.Stop(); monitorTimer.Dispose(); monitorService?.Dispose(); monitorService = null;
            animationPageBitmap?.Dispose(); animationPageBitmap = null;
            foreach (var cachedFont in fontCache.Values) cachedFont.Dispose();
            fontCache.Clear();
            logo?.Dispose(); pencilIcon?.Dispose();
            settingsMenuSettingsIcon?.Dispose(); settingsMenuBackIcon?.Dispose(); settingsMenuQuitIcon?.Dispose();
            foreach (var cachedImage in imageCache.Values) cachedImage.Dispose();
            imageCache.Clear();
        };
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Insert && !insertHotkeyRegistered && keyboardHook == IntPtr.Zero) ToggleOverlay(); if (e.KeyCode == Keys.Escape && overlayVisible) { e.SuppressKeyPress = true; CloseOverlayFromEscape(); } };
        MouseMove += OverlayMouseMove;
        MouseWheel += OverlayMouseWheel;
    }

    void LoadUiFont()
    {
        var fontFile = Path.Combine(AppContext.BaseDirectory, "Boheld-Five.ttf");
        if (File.Exists(fontFile))
        {
            uiFonts.AddFontFile(fontFile);
            // User-supplied Boheld Five is intentionally used at its native
            // Regular face; its design already has the needed dense weight.
            condensed = new Font(uiFonts.Families[0], 12, FontStyle.Regular);
            // The profile label keeps the original mixed-case UI treatment;
            // Boheld's all-caps character design is reserved for nav buttons.
            accountFont = new Font("Arial Narrow", 11, FontStyle.Bold);
            small = new Font(uiFonts.Families[0], 12, FontStyle.Regular);
        }
        else
        {
            condensed = new Font("Arial Narrow", 14, FontStyle.Bold);
            accountFont = new Font("Arial Narrow", 12, FontStyle.Bold);
            small = new Font("Arial Narrow", 12, FontStyle.Bold);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (nativeFrameMode && m.Msg is >= WM_VS_MOUSEMOVE and <= WM_VS_MOUSEWHEEL)
        {
            int x = unchecked((short)(long)m.LParam);
            int y = unchecked((short)((long)m.LParam >> 16));
            if (m.Msg == WM_VS_MOUSEMOVE)
                OverlayMouseMove(this, new MouseEventArgs(MouseButtons.None, 0, x, y, 0));
            else if (m.Msg == WM_VS_LBUTTON && m.WParam == IntPtr.Zero)
                OnMouseClick(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
            else if (m.Msg == WM_VS_RBUTTON && m.WParam == IntPtr.Zero)
                OnMouseClick(new MouseEventArgs(MouseButtons.Right, 1, x, y, 0));
            else if (m.Msg == WM_VS_MOUSEWHEEL)
                OverlayMouseWheel(this, new MouseEventArgs(MouseButtons.None, 0, x, y, unchecked((short)(long)m.WParam)));
            m.Result = IntPtr.Zero;
            return;
        }
        if(m.Msg==WM_COPYDATA && m.LParam!=IntPtr.Zero)
        {
            var cds=Marshal.PtrToStructure<CopyDataStruct>(m.LParam);
            if(cds.dwData.ToInt32()==GAME_SELECT_MESSAGE && cds.lpData!=IntPtr.Zero)
            {
                string? requested=Marshal.PtrToStringUni(cds.lpData);
                if(!string.IsNullOrWhiteSpace(requested)){profile.CurrentGame=ResolveGameFolder(requested);monitorFrameBaselineReady=false;SaveProfile();Invalidate();m.Result=(IntPtr)1;return;}
            }
        }
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == HotkeyId) { ToggleOverlay(); m.Result = IntPtr.Zero; return; }
        if (m.Msg == WM_HOTKEY && m.WParam.ToInt32() == EscapeHotkeyId) { CloseOverlayFromEscape(); m.Result = IntPtr.Zero; return; }
        base.WndProc(ref m);
    }

    IntPtr GlobalKeyboardHook(int code, IntPtr message, IntPtr data)
    {
        if (code >= 0)
        {
            int key = Marshal.ReadInt32(data);
            int msg = message.ToInt32();
            if (key == VK_S && (msg is WM_KEYDOWN or WM_SYSKEYDOWN) &&
                (GetAsyncKeyState(VK_LWIN) < 0 || GetAsyncKeyState(VK_RWIN) < 0) &&
                GetAsyncKeyState(VK_SHIFT) < 0)
            {
                // Let Windows' screen capture shortcut pass through unchanged.
                return CallNextHookEx(keyboardHook, code, message, data);
            }
            if (key == VK_INSERT)
            {
                if (msg is WM_KEYDOWN or WM_SYSKEYDOWN)
                {
                    if (!insertKeyDown)
                    {
                        insertKeyDown = true;
                        BeginInvoke((Action)ToggleOverlay);
                    }
                    return (IntPtr)1;
                }
                if (msg is WM_KEYUP or WM_SYSKEYUP)
                {
                    insertKeyDown = false;
                    return (IntPtr)1;
                }
            }
            if (key == VK_ESCAPE)
            {
                if (msg is WM_KEYUP or WM_SYSKEYUP)
                {
                    bool handled = escapeKeyDown;
                    escapeKeyDown = false;
                    if (handled) return (IntPtr)1;
                }
                else if (overlayVisible && (msg is WM_KEYDOWN or WM_SYSKEYDOWN))
                {
                    if (!escapeKeyDown)
                    {
                        escapeKeyDown = true;
                        if (IsHandleCreated && !IsDisposed)
                        {
                            try { BeginInvoke((Action)CloseOverlayFromEscape); }
                            catch (InvalidOperationException) { }
                        }
                    }
                    return (IntPtr)1;
                }
            }
        }
        return CallNextHookEx(keyboardHook, code, message, data);
    }

    void ToggleOverlay()
    {
        if(nameEditing)CommitNameEdit();
        overlayVisible = !overlayVisible;
        statusMenu = false; categoryMenu = false; settingsMenuOpen = false; settingsMenuHover = -1;
        if(overlayVisible)
        {
            openProgress=0f;animationPageReady=false;openAnimationStartedAt=Environment.TickCount64;
            openAnimationLastTickAt=openAnimationStartedAt;openAnimationElapsedMs=0;openAnimationFramesPublished=0;
            if (keyboardHook == IntPtr.Zero) RegisterHotKey(Handle, EscapeHotkeyId, 0, VK_ESCAPE);
            openAnimation.Start();
#if !TEST_HARNESS
            // Attach first: on an early Insert press the game may not have
            // created its HWND yet. Never dim or intercept the whole desktop
            // while we wait for that window to appear.
            TrackTargetWindow();
#endif
        }
        else
        {
            openAnimation.Stop();openProgress=1f;logBox.Visible=false;nameEditor.Visible=false;
            UnregisterHotKey(Handle, EscapeHotkeyId);
#if !TEST_HARNESS
            dimmer.Hide();SetClickThrough(true);
#endif
        }
        UpdateMonitorTimer();
        Invalidate();
    }

    void UpdateMonitorTimer()
    {
        bool shouldRun = monitorService?.Available == true;
        if (!shouldRun)
            MonitorTelemetryPublisher.Clear(targetProcessId);
        if (shouldRun && !monitorTimer.Enabled)
        {
            monitorFrameBaselineReady = false;
            monitorTimer.Start();
        }
        else if (!shouldRun && monitorTimer.Enabled)
            monitorTimer.Stop();
    }

    void CloseOverlayFromEscape()
    {
        if (!overlayVisible) return;
        if (nameEditing) CancelNameEdit();
        settingsOpen=false;statusMenu=false;settingsMenuOpen=false;categoryMenu=false;
        ToggleOverlay();
    }

    async Task SampleMonitorAsync()
    {
        if (monitorService is null) return;
        RefreshDiscordRpcPreference();
        if (!profile.DiscordRpcEnabled)
        {
            MonitorTelemetryPublisher.Clear(targetProcessId);
            return;
        }
        if (Interlocked.Exchange(ref monitorSampleInProgress, 1) != 0)
            return;

        try
        {
            long now = Environment.TickCount64;
            uint frameCount = frameBridge?.ReadGameFrameCount() ?? 0;
            bool hasFps = monitorFrameBaselineReady;
            double fps = 0;
            if (hasFps)
            {
                long elapsed = Math.Max(1, now - previousMonitorSampleAt);
                uint frames = unchecked(frameCount - previousMonitorFrameCount);
                fps = Math.Clamp(frames * 1000.0 / elapsed, 0, 1000);
            }
            previousMonitorFrameCount = frameCount;
            previousMonitorSampleAt = now;
            monitorFrameBaselineReady = true;

            MonitorService service = monitorService;
            var sampled = await Task.Run(() => service.TrySample(fps, hasFps, out var snapshot)
                ? (Success: true, Snapshot: snapshot)
                : (Success: false, Snapshot: default(MonitorService.Snapshot)));
            if (IsDisposed || !sampled.Success) return;
            monitorSnapshot = sampled.Snapshot;
            monitorSampled = true;
            MonitorTelemetryPublisher.Publish(targetProcessId, monitorSnapshot);
            if (nativeFrameMode) bridgeFrameDirty = true; else Invalidate();
        }
        catch { }
        finally { Interlocked.Exchange(ref monitorSampleInProgress, 0); }
    }

    void RefreshDiscordRpcPreference()
    {
        try
        {
            if (!File.Exists(configPath)) return;
            using var document = JsonDocument.Parse(File.ReadAllText(configPath));
            if (document.RootElement.TryGetProperty(nameof(UserProfile.DiscordRpcEnabled), out var enabled) &&
                (enabled.ValueKind == JsonValueKind.True || enabled.ValueKind == JsonValueKind.False))
                profile.DiscordRpcEnabled = enabled.GetBoolean();
            if (document.RootElement.TryGetProperty(nameof(UserProfile.DiscordRpcUpdateIntervalSeconds), out var interval) &&
                interval.TryGetInt32(out int seconds))
                profile.DiscordRpcUpdateIntervalSeconds = Math.Clamp(seconds, 1, 20);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
    }

    void QuitTargetGame()
    {
        // The launcher supplies the exact game process ID when it starts this
        // companion, so QUIT GAME is scoped to that game instance only.
        try
        {
            if (targetProcessId > 0)
            {
                using var process = Process.GetProcessById(targetProcessId);
                if (!process.HasExited)
                {
                    process.CloseMainWindow();
                    if (!process.WaitForExit(1800) && !process.HasExited)
                        process.Kill();
                }
            }
        }
        catch (ArgumentException) { }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception ex) { System.Diagnostics.Debug.WriteLine($"Could not close game process {targetProcessId}: {ex.Message}"); }
        Close();
    }

#if !TEST_HARNESS
    void SetClickThrough(bool enabled)
    {
        if(!IsHandleCreated || clickThrough == enabled)return;
        int style=GetWindowLong(Handle,GWL_EXSTYLE);
        SetWindowLong(Handle,GWL_EXSTYLE,enabled?style|WS_EX_TRANSPARENT:style&~WS_EX_TRANSPARENT);
        clickThrough = enabled;
    }
    void TrackTargetWindow()
    {
        if(targetProcessId<=0)return;
        try
        {
            var process=Process.GetProcessById(targetProcessId);
            if(process.HasExited){Close();return;}
            process.Refresh();
            IntPtr game=FindTargetWindow(process);
            if(game==IntPtr.Zero)
            {
                if (nativeFrameMode && bridgeTargetAvailable)
                {
                    bridgeTargetAvailable = false;
                    if (bridgeBitmap is not null) frameBridge?.Publish(bridgeBitmap, false);
                }
                if(overlayVisible)
                {
                    if(dimmer.Visible)dimmer.Hide();
                    SetClickThrough(true);
                }
                return;
            }
            if(IsIconic(game))
            {
                if (nativeFrameMode && bridgeTargetAvailable)
                {
                    bridgeTargetAvailable = false;
                    if (bridgeBitmap is not null) frameBridge?.Publish(bridgeBitmap, false);
                }
                if(dimmer.Visible)dimmer.Hide();SetClickThrough(true);return;
            }
            NativeRect rect = default;
            var origin = Point.Empty;
            IntPtr previousDpiContext = SetThreadDpiAwarenessContext(DpiAwarenessContextPerMonitorV2);
            try
            {
                if (!GetClientRect(game, out rect)) return;
                origin = new Point(rect.Left, rect.Top);
                if (!ClientToScreen(game, ref origin)) return;
            }
            finally
            {
                if (previousDpiContext != IntPtr.Zero)
                    SetThreadDpiAwarenessContext(previousDpiContext);
            }
            var target=new Rectangle(origin.X,origin.Y,Math.Max(1,rect.Right-rect.Left),Math.Max(1,rect.Bottom-rect.Top));
            trackedGameWindow=game;
            if (nativeFrameMode)
            {
                if (!bridgeTargetAvailable) { bridgeTargetAvailable = true; bridgeFrameDirty = true; }
                if (canvasWidth != target.Width || canvasHeight != target.Height)
                {
                    canvasWidth = target.Width; canvasHeight = target.Height;
                    ClientSize = new Size(canvasWidth, canvasHeight);
                    bridgeFrameDirty = true;
                }
                return;
            }
            bool targetChanged = Bounds != target;
            if(targetChanged)Bounds=target;
            if(!overlayVisible){if(dimmer.Visible)dimmer.Hide();SetClickThrough(true);return;}
            bool dimmerWasHidden = !dimmer.Visible;
            if(dimmer.Bounds!=target)dimmer.Bounds=target;
            if(dimmerWasHidden)dimmer.Show();
            if(targetChanged || dimmerWasHidden)
            {
                SetWindowPos(dimmer.Handle,HWND_TOPMOST,target.X,target.Y,target.Width,target.Height,SWP_NOACTIVATE|SWP_SHOWWINDOW);
                SetWindowPos(Handle,HWND_TOPMOST,target.X,target.Y,target.Width,target.Height,SWP_NOACTIVATE|SWP_SHOWWINDOW);
            }
            else
            {
                IntPtr foreground = GetForegroundWindow();
                if (foreground == game || IsChild(game, foreground))
                    SetWindowPos(Handle,HWND_TOPMOST,target.X,target.Y,target.Width,target.Height,SWP_NOACTIVATE|SWP_SHOWWINDOW);
            }
            SetClickThrough(false);
        }
        catch(ArgumentException){Close();}
        catch(InvalidOperationException){Close();}
    }

    static IntPtr FindTargetWindow(Process process)
    {
        IntPtr main = process.MainWindowHandle;
        if (main != IntPtr.Zero && IsWindowVisible(main)) return main;

        IntPtr match = IntPtr.Zero;
        int processId = process.Id;
        EnumWindows((window, _) =>
        {
            GetWindowThreadProcessId(window, out uint ownerPid);
            if (ownerPid != (uint)processId || !IsWindowVisible(window)) return true;
            if (!GetClientRect(window, out var client) || client.Right <= client.Left || client.Bottom <= client.Top) return true;
            match = window;
            return false;
        }, IntPtr.Zero);
        return match;
    }
#endif

    void PublishNativeFrame()
    {
#if !TEST_HARNESS
        if (!nativeFrameMode || frameBridge is null || IsDisposed || canvasWidth <= 0 || canvasHeight <= 0)
            return;
        if (bridgeBitmap is null || bridgeBitmap.Width != canvasWidth || bridgeBitmap.Height != canvasHeight)
        {
            bridgeBitmap?.Dispose();
            bridgeBitmap = new Bitmap(canvasWidth, canvasHeight, PixelFormat.Format32bppArgb);
        }
        using var g = Graphics.FromImage(bridgeBitmap);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(OverlayTransparencyKey);
        if (overlayVisible)
        {
            bool animating = openProgress < 1f;
            if (animating)
            {
                if (animationPageBitmap is null || animationPageBitmap.Width != canvasWidth || animationPageBitmap.Height != canvasHeight)
                {
                    animationPageBitmap?.Dispose();
                    animationPageBitmap = new Bitmap(canvasWidth, canvasHeight, PixelFormat.Format32bppArgb);
                    animationPageReady = false;
                }
                if (!animationPageReady)
                {
                    using var pg = Graphics.FromImage(animationPageBitmap);
                    pg.Clear(OverlayTransparencyKey);
                    pg.SmoothingMode = SmoothingMode.AntiAlias;
                    DrawCurrentPage(pg);
                    animationPageReady = true;
                }
                var state = g.Save();
                g.TranslateTransform(0, -(1f - openProgress) * 540f);
                g.DrawImageUnscaled(animationPageBitmap, 0, 0);
                g.Restore(state);
            }
            else DrawCurrentPage(g);
            DrawNav(g);
            if (statusMenu) DrawStatusMenu(g);
            if (settingsMenuOpen) DrawSettingsDropdown(g);
            if (nameEditor.Visible)
            {
                using var controlImage = new Bitmap(nameEditor.Width, nameEditor.Height);
                nameEditor.DrawToBitmap(controlImage, new Rectangle(Point.Empty, controlImage.Size));
                g.DrawImageUnscaled(controlImage, nameEditor.Location);
            }
            if (logBox.Visible)
            {
                using var controlImage = new Bitmap(logBox.Width, logBox.Height);
                logBox.DrawToBitmap(controlImage, new Rectangle(Point.Empty, controlImage.Size));
                g.DrawImageUnscaled(controlImage, logBox.Location);
            }
        }
        frameBridge.Publish(bridgeBitmap, overlayVisible && bridgeTargetAvailable);
        if (overlayVisible && openProgress < 1f)
            openAnimationFramesPublished++;
        bridgeFrameDirty = false;
#endif
    }

    Font GetCachedFont(string family, float size, FontStyle style = FontStyle.Regular)
    {
        var key = (family, size, style);
        if (!fontCache.TryGetValue(key, out var font))
            fontCache[key] = font = new Font(family, size, style);
        return font;
    }

    void StartNativeHook()
    {
#if !TEST_HARNESS
        if (!nativeFrameMode || targetProcessId <= 0) return;
        _ = NativeOverlayBootstrap.InjectAsync(targetProcessId, AppContext.BaseDirectory);
#endif
    }

    void LoadProfile()
    {
        string profileToLoad=configPath;
        try
        {
            if(!File.Exists(profileToLoad))
            {
                string adjacent=Path.Combine(dataRoot,"profile.json");
                if(File.Exists(adjacent))profileToLoad=adjacent;
                else
                {
                    string? outputRoot=Directory.GetParent(dataRoot)?.FullName;
                    if(Directory.Exists(outputRoot))
                        profileToLoad=Directory.GetDirectories(outputRoot)
                            .Select(d=>Path.Combine(d,"profile.json"))
                            .Where(File.Exists)
                            .OrderByDescending(File.GetLastWriteTimeUtc)
                            .FirstOrDefault() ?? configPath;
                }
            }
            if (File.Exists(profileToLoad)) profile = JsonSerializer.Deserialize<UserProfile>(File.ReadAllText(profileToLoad), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        }
        catch { profile = new(); }
        if (string.IsNullOrWhiteSpace(profile.DisplayName)) profile.DisplayName = "ViceStar";
        if(profile.AvatarCategory=="Custom"&&!string.IsNullOrWhiteSpace(profile.CustomAvatarPath))
        {
            string oldPath=Path.IsPathRooted(profile.CustomAvatarPath)?profile.CustomAvatarPath:Path.Combine(dataRoot,profile.CustomAvatarPath);
            if(File.Exists(oldPath)&&!oldPath.StartsWith(userDataRoot,StringComparison.OrdinalIgnoreCase))
            {
                try{profile.CustomAvatarPath=ImportCustomAvatar(oldPath);profile.SelectedAvatarFile=null;}catch{}
            }
        }
        else
        {
            var files=GetAvatarFiles(profile.AvatarCategory);
            if(files.Length>0)
            {
                string? oldName=Path.GetFileName(profile.SelectedAvatarFile??string.Empty);
                profile.SelectedAvatarFile=files.FirstOrDefault(f=>Path.GetFileName(f).Equals(oldName,StringComparison.OrdinalIgnoreCase))??files[Math.Clamp(profile.Avatar,0,files.Length-1)];
                profile.Avatar=Array.IndexOf(files,profile.SelectedAvatarFile);
            }
        }
        if(!File.Exists(configPath)||!string.Equals(profileToLoad,configPath,StringComparison.OrdinalIgnoreCase))SaveProfile();
    }
    void ResetPendingAvatarSelection()
    {
        pendingAvatarCategory = profile.AvatarCategory;
        pendingAvatarIndex = profile.Avatar;
        pendingAvatarFile = profile.SelectedAvatarFile;
        pendingCustomAvatarPath = profile.CustomAvatarPath;
        if (pendingAvatarCategory == "Custom")
        {
            var customFiles = GetAvatarFiles("Custom");
            if (string.IsNullOrWhiteSpace(pendingCustomAvatarPath) || !File.Exists(ResolveAvatarPath(pendingCustomAvatarPath)))
                pendingCustomAvatarPath = customFiles.LastOrDefault();
        }
        else
        {
            var files = GetAvatarFiles(pendingAvatarCategory);
            if (files.Length > 0)
            {
                pendingAvatarIndex = Math.Clamp(pendingAvatarIndex, 0, files.Length - 1);
                pendingAvatarFile ??= files[pendingAvatarIndex];
            }
        }
        avatarScrollRow = 0;
    }
    void SetPendingAvatarCategory(string category)
    {
        pendingAvatarCategory = category;
        avatarScrollRow = 0;
        if (category == "Custom")
        {
            var customFiles=GetAvatarFiles("Custom");
            if(string.IsNullOrWhiteSpace(pendingCustomAvatarPath))pendingCustomAvatarPath=customFiles.LastOrDefault();
            return;
        }
        var files = GetAvatarFiles(category);
        pendingAvatarIndex = 0;
        pendingAvatarFile = files.Length > 0 ? files[0] : null;
    }
    void SaveProfile()
    {
        Directory.CreateDirectory(userDataRoot);
        File.WriteAllText(configPath, JsonSerializer.Serialize(profile, new JsonSerializerOptions { WriteIndented = true }));
    }

    GameOverlayProfile LoadGameProfile()
    {
        try
        {
            string path = Path.Combine(dataRoot, "GameProfiles", $"{ResolveGameFolder(profile.CurrentGame)}.json");
            if (File.Exists(path))
                return JsonSerializer.Deserialize<GameOverlayProfile>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new();
        }
        catch { }
        return new GameOverlayProfile();
    }

    bool HasAvailableMods()
    {
        if (LoadGameProfile().ModsAvailable) return true;
        string folder = ResolveGameFolder(profile.CurrentGame);
        string directory = Path.Combine(dataRoot, "Mods", folder);
        if (!Directory.Exists(directory)) directory = Path.Combine(dataRoot, "R8", "Mods", folder);
        if (!Directory.Exists(directory)) return false;
        try
        {
            return Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
                .Any(file => !Path.GetFileName(file).Equals("README.txt", StringComparison.OrdinalIgnoreCase)
                    && !Path.GetFileName(file).Equals(".gitkeep", StringComparison.OrdinalIgnoreCase));
        }
        catch { return false; }
    }
    void CommitNameEdit()
    {
        var name=nameEditor.Text.Trim();
        if (!string.IsNullOrWhiteSpace(name)) { profile.DisplayName=name; SaveProfile(); }
        nameEditing=false; nameEditor.Visible=false; Invalidate(); Focus();
    }
    void CancelNameEdit()
    {
        nameEditing=false; nameEditor.Visible=false; Invalidate(); Focus();
    }

    static readonly (string Folder, string Name)[] GameFolders =
    [
        ("GTAVI", "Grand Theft Auto VI"), ("RDR2", "Red Dead Redemption 2"),
        ("GTA-DE-III", "Grand Theft Auto: III Definitive Edition"), ("GTA-DE-SA", "Grand Theft Auto: San Andreas Definitive Edition"), ("GTA-DE-VICE", "Grand Theft Auto: Vice City Definitive Edition"),
        ("V", "Grand Theft Auto V"), ("IV", "Grand Theft Auto IV")
    ];

    void PrepareContentFolders()
    {
        foreach (var (folder, name) in GameFolders)
        {
            string dir = Path.Combine(dataRoot, "Games", folder); Directory.CreateDirectory(dir);
            Directory.CreateDirectory(Path.Combine(dataRoot, "Mods", folder));
            string r8Dir = Path.Combine(dataRoot, "R8", "Games", folder);
            if (Directory.Exists(r8Dir)) dir = r8Dir;
            string config = Path.Combine(dir, "home.json");
            if (!File.Exists(config))
            {
                var defaults = new GameHomeConfig { GameName=name, Description=$"Currently running: {name}. Edit this description in this folder's home.json.", Image="home.png", ArticleTitle="Game information", ArticleText=$"Add the {name} article text here." };
                File.WriteAllText(config, JsonSerializer.Serialize(defaults, new JsonSerializerOptions { WriteIndented=true }));
            }
        }
        foreach (string category in new[] { "Rockstar", "Grand Theft Auto VI", "Grand Theft Auto V", "Grand Theft Auto IV" })
            Directory.CreateDirectory(Path.Combine(dataRoot,"Avatars",category));
        Directory.CreateDirectory(Path.Combine(userDataRoot,"Avatars","Custom"));
    }

    GameHomeConfig LoadGameHome()
    {
        string folder=ResolveGameFolder(profile.CurrentGame);
        if (homeConfigCache.TryGetValue(folder, out var cached)) return cached;
        string path=Path.Combine(dataRoot,"Games",folder,"home.json");
        if(!File.Exists(path)) path=Path.Combine(dataRoot,"R8","Games",folder,"home.json");
        GameHomeConfig config;
        try { config = JsonSerializer.Deserialize<GameHomeConfig>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? new(); }
        catch { config = new GameHomeConfig { GameName=profile.CurrentGame }; }
        homeConfigCache[folder] = config;
        return config;
    }
    Image? GetCachedImage(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path)) return null;
        if (imageCache.TryGetValue(path, out var cached)) return cached;
        try
        {
            using var source = Image.FromFile(path);
            var detached = new Bitmap(source);
            imageCache[path] = detached;
            return detached;
        }
        catch { return null; }
    }
    static string ResolveGameFolder(string value) => value.ToUpperInvariant() switch { "GTA3" or "GTAIII" or "GTA-DE-III" => "GTA-DE-III", "GTASA" or "GTA-SA" or "GTA-DE-SA" => "GTA-DE-SA", "VICE" or "GTAVC" or "GTA-DE-VICE" => "GTA-DE-VICE", "RDR2" => "RDR2", "V" or "GTAV" => "V", "IV" or "GTAIV" => "IV", _ => "GTAVI" };

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        UpdateCanvasSize();
        var g = e.Graphics; g.SmoothingMode = SmoothingMode.AntiAlias;
#if TEST_HARNESS
        DrawTestGame(g);
        if (!overlayVisible) { logBox.Visible=false;nameEditor.Visible=false;DrawHint(g);return; }
        using var dim = new SolidBrush(Color.FromArgb(178, 0, 0, 0));
        g.FillRectangle(dim, 0, 0, canvasWidth, canvasHeight);
#else
        g.Clear(OverlayTransparencyKey);
        if(!overlayVisible){logBox.Visible=false;nameEditor.Visible=false;return;}
#endif
        bool animating=openProgress<1f;
        logBox.Visible = !animating && !settingsOpen && activeNav == 3;
        if(animating)
        {
            using var page=new Bitmap(canvasWidth,canvasHeight,System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using(var pg=Graphics.FromImage(page))
            {
                pg.Clear(
#if TEST_HARNESS
                    Color.Transparent
#else
                    OverlayTransparencyKey
#endif
                );
                pg.SmoothingMode=SmoothingMode.AntiAlias;
                DrawCurrentPage(pg);
            }
            var state=g.Save();
            g.TranslateTransform(0,-(1f-openProgress)*540f);
            g.DrawImageUnscaled(page,0,0);
            g.Restore(state);
        }
        else DrawCurrentPage(g);
        DrawNav(g);
#if TEST_HARNESS
        if (animating) openAnimationFramesPublished++;
#endif
        if (statusMenu) DrawStatusMenu(g);
        if (settingsMenuOpen) DrawSettingsDropdown(g);
    }

    void DrawCurrentPage(Graphics g)
    {
        if(settingsOpen)DrawSettings(g);
        else if(activeNav==0)DrawHome(g);
        else DrawNavPage(g);
    }

    protected override void OnResize(EventArgs e) { base.OnResize(e); UpdateCanvasSize(); Invalidate(); }
    void UpdateCanvasSize()
    {
        if (IsHandleCreated && GetClientRect(Handle, out var native))
        {
            canvasWidth = Math.Max(1, native.Right - native.Left);
            canvasHeight = Math.Max(1, native.Bottom - native.Top);
        }
    }
    float SettingsScale => Math.Min(1f, Math.Min((canvasWidth - 32) / 760f, (canvasHeight - 108) / 405f));

#if TEST_HARNESS
    void DrawTestGame(Graphics g)
    {
        g.Clear(Color.FromArgb(42, 52, 55));
        var canvas = new Rectangle(0, 0, canvasWidth, canvasHeight);
        using var sky = new LinearGradientBrush(canvas, Color.FromArgb(103, 151, 160), Color.FromArgb(42, 59, 56), 90);
        g.FillRectangle(sky, canvas);
        using var floor = new SolidBrush(Color.FromArgb(75, 65, 50)); g.FillRectangle(floor, 0, canvasHeight * 2 / 3, canvasWidth, canvasHeight / 3);
        using var plant = new SolidBrush(Color.FromArgb(28, 73, 41));
        for (int x = 30; x < canvasWidth; x += 185) { g.FillEllipse(plant, x, 130 + (x % 90), 130, 310); }
        OverlayTextRenderer.DrawText(g, "TEST GAME WINDOW", GetCachedFont("Segoe UI", 24, FontStyle.Bold), new Point(28, 90), Color.FromArgb(215, Color.White));
        OverlayTextRenderer.DrawText(g, "Press INSERT to toggle the Social Club overlay", body, new Point(30, 128), Color.White);
    }
    void DrawHint(Graphics g) => OverlayTextRenderer.DrawText(g, "Overlay hidden — press INSERT", GetCachedFont("Segoe UI", 16, FontStyle.Bold), new Point(28, canvasHeight - 60), Color.White);
#endif

    void DrawNav(Graphics g)
    {
        g.FillRectangle(Brushes.Black, 0, 0, canvasWidth, 58);
        using var line = new SolidBrush(orange); g.FillRectangle(line, 0, 56, canvasWidth, 3);
        // The original menu is a fixed-width strip centred on screen, not a set
        // of items centred independently. This keeps the nav crisp at any DPI.
        int left = Math.Max(20, (canvasWidth - 805) / 2);
        // The supplied PNG has a square transparent canvas. Draw only its logo
        // band so it is not squashed into a short, wide rectangle.
        g.FillRectangle(Brushes.Black, 0, 0, canvasWidth, 56);
        if (logo != null) g.DrawImage(logo, new Rectangle(left, -2, 137, 51), 14, 160, 484, 184, GraphicsUnit.Pixel);
        string[] nav = ["HOME", "ACCOMPLISHMENTS", "MONITOR", "LOGS"];
        int[] starts = [left + 170, left + 245, left + 400, left + 475];
        int[] widths = [75, 155, 75, 75];
        for (int i = 0; i < nav.Length; i++)
        {
            var r = new Rectangle(starts[i], 0, widths[i], 56);
            // Faint vertical separators are a defining part of the original nav.
            using var divider = new Pen(Color.FromArgb(36, 36, 36));
            g.DrawLine(divider, r.Left, 0, r.Left, 55);
            var textRect = Rectangle.Inflate(r, -2, 0);
            // Do not use NoPadding here: ClearType can clip the leading A/S
            // at scaled DPI values, which was the issue in the earlier build.
            var textColor = activeNav == i ? orange : hoveredNav == i ? Color.FromArgb(197, 126, 32) : Color.FromArgb(215, 215, 215);
            DrawCompressedText(g, nav[i], condensed, textRect, textColor, 1f, StringAlignment.Center);
        }
        using (var divider = new Pen(Color.FromArgb(36, 36, 36))) { foreach (int dividerX in starts) g.DrawLine(divider, dividerX, 0, dividerX, 55); g.DrawLine(divider, starts[^1]+widths[^1], 0, starts[^1]+widths[^1], 55); }
        int px = left + 590;
        var statusColor = profile.Status == "Busy" ? Color.FromArgb(224, 58, 40) : profile.Status == "Away" ? orange : Color.LimeGreen;
        using var dot = new SolidBrush(statusColor); g.FillEllipse(dot, px, 22, 10, 10);
        g.FillRectangle(new SolidBrush(Color.FromArgb(51, 51, 53)), px + 18, 13, 116, 28);
        DrawAvatar(g, new Rectangle(px + 20, 15, 24, 24), profile.Avatar);
        DrawCompressedText(g, profile.DisplayName, accountFont, new Rectangle(px + 49, 14, 83, 26), Color.FromArgb(215, 215, 215), 1f, StringAlignment.Near);
        DrawPencil(g, new Rectangle(px + 114, 17, 16, 18), pencilHover ? orange : Color.Gainsboro);
        nameEditor.Bounds = new Rectangle(px+47,17,68,21);
        nameEditor.Visible = overlayVisible && nameEditing;
        if (nameEditor.Visible) nameEditor.BringToFront();
        var gearBounds = new Rectangle(px + 138, 13, 30, 28);
        var gearBackground = settingsMenuOpen ? Color.FromArgb(155, 155, 155) : settingsGearHover ? Color.FromArgb(105, 105, 105) : Color.FromArgb(72, 72, 74);
        using (var gearFill = new SolidBrush(gearBackground))
            g.FillRectangle(gearFill, gearBounds);
        if (settingsMenuOpen) { using var gearBorder = new Pen(Color.FromArgb(225, 225, 225)); g.DrawRectangle(gearBorder, gearBounds); }
        DrawGear(g, gearBounds, gearBackground);
    }

    void DrawHome(Graphics g)
    {
        const int w = 820, h = 470; int x = (canvasWidth - w) / 2, y = 62;
 #if TEST_HARNESS
        using (var panelShade = new SolidBrush(Color.FromArgb(188, 0, 0, 0)))
#else
        using (var panelShade = new SolidBrush(OverlayTransparencyKey))
#endif
            g.FillRectangle(panelShade, x, y, w, h);
        var left = new Rectangle(x, y, 440, 275);
        var game = LoadGameHome();
        string gameFolder=ResolveGameFolder(profile.CurrentGame);
        string gameDir=Path.Combine(dataRoot,"Games",gameFolder);
        if(!Directory.Exists(gameDir)) gameDir=Path.Combine(dataRoot,"R8","Games",gameFolder);
        string homeImage = Path.Combine(gameDir, game.Image);
        var image = GetCachedImage(homeImage);
        if (image is not null) g.DrawImage(image, left);
        else { using var b = new LinearGradientBrush(left, Color.FromArgb(23, 55, 70), Color.Black, 45); g.FillRectangle(b, left); OverlayTextRenderer.DrawText(g, "REPLACEABLE\nHOME IMAGE", condensed, left, Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak); }
        g.FillRectangle(Brushes.Black, x, y + 275, 440, 195);
        OverlayTextRenderer.DrawText(g, "STORY", condensed, new Point(x + 22, y + 292), orange);
        OverlayTextRenderer.DrawText(g, game.Description, body, new Rectangle(x + 22, y + 318, 395, 130), Color.Gainsboro, TextFormatFlags.WordBreak);
        // Reserved for a future information heading and separator:
        // OverlayTextRenderer.DrawText(g, game.ArticleTitle.ToUpperInvariant(), condensed, new Point(x + 470, y + 33), orange);
        // using var divider = new Pen(Color.Gainsboro); g.DrawLine(divider, x + 470, y + 60, x + w - 22, y + 60);
        string logoPath=string.IsNullOrWhiteSpace(game.Logo)?"":Path.Combine(gameDir,game.Logo);
        var gameLogo = GetCachedImage(logoPath);
        if(gameLogo is not null)
        {
            var whitePanel = new Rectangle(x + 440, y, w - 440, h);
            // Symmetric inset keeps the full logo image centered on the panel's exact midpoint.
            var logoBounds = new Rectangle(whitePanel.X + 24, whitePanel.Y + 24, whitePanel.Width - 48, whitePanel.Height - 48);
            var dest=FitImage(gameLogo,logoBounds);
            // The VI mark is optically a few pixels right-heavy despite a centered PNG canvas.
            if (string.Equals(Path.GetFileName(game.Logo), "GTAVILogo.png", StringComparison.OrdinalIgnoreCase)) dest.Offset(-3, 0);
            g.DrawImage(gameLogo,dest);
        }
    }
    static Rectangle FitImage(Image image, Rectangle bounds)
    {
        float scale=Math.Min((float)bounds.Width/image.Width,(float)bounds.Height/image.Height);
        int w=(int)(image.Width*scale),h=(int)(image.Height*scale);
        return new Rectangle(bounds.X+(bounds.Width-w)/2,bounds.Y+(bounds.Height-h)/2,w,h);
    }

    void DrawNavPage(Graphics g)
    {
        const int w=820, h=470; int x=(canvasWidth-w)/2, y=62;
        using (var page = new SolidBrush(activeNav == 2 ? Color.FromArgb(17, 19, 21) : Color.White))
            g.FillRectangle(page,x,y,w,h);
        if (activeNav == 1)
        {
            using var banner=new SolidBrush(Color.FromArgb(28,31,36));g.FillRectangle(banner,x,y,w,65);
            OverlayTextRenderer.DrawText(g, "PORTWATCH VI", GetCachedFont("Arial Narrow",22,FontStyle.Bold), new Rectangle(x+28,y+10,220,44), Color.White, TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            OverlayTextRenderer.DrawText(g, "COMMUNITY STATUS BOARD", small, new Rectangle(x+260,y+14,300,38), orange, TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            OverlayTextRenderer.DrawText(g, "Unofficial tracker · community reporting marked unverified", body, new Rectangle(x+30,y+72,w-60,24), Color.Gray, TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            using var line=new Pen(Color.Gainsboro); g.DrawLine(line,x+30,y+104,x+w-30,y+104);
            DrawMetric(g, new Rectangle(x+30,y+124,220,94), "AMD", "Former top listing removed\nfrom public tracker", Color.FromArgb(220,65,55));
            DrawMetric(g, new Rectangle(x+270,y+124,220,94), "NVIDIA", "Public-race leader: 90%*\nTracker-reported status", Color.FromArgb(75,170,85));
            DrawMetric(g, new Rectangle(x+510,y+124,280,94), "RELEASE WATCH", "Tracker report: Nov 23, 2026*\nNot independently confirmed", Color.FromArgb(136,82,190));
            OverlayTextRenderer.DrawText(g,"TRACKER NOTES",small,new Point(x+30,y+237),Color.FromArgb(70,70,70));
            var viewport = new Rectangle(x+30,y+259,w-80,134);
            int listY=y+259-achievementScroll;
            string[] rows=["Current tracker summary: its public-race board lists an NVIDIA effort at 90%*", "AMD update: the tracker says its former top AMD listing was removed from GitHub", "Tracker milestone model: executable → first frame → menu → world → playable", "After playable, the tracker scores story, rendering, performance and stability", "The project documents a 3-hour scout refresh and labels reported claims for review", "* PortWatch community reporting; not confirmed by Rockstar or independently verified"];
            for(int i=0;i<rows.Length;i++)
            {
                var rr=new Rectangle(x+30,listY+i*43,w-60,34);
                // TextRenderer does not honour a Graphics clip reliably, so
                // never ask it to paint a row outside the actual viewport.
                if (!viewport.IntersectsWith(rr)) continue;
                var visible=Rectangle.Intersect(viewport,rr);
                g.FillRectangle(new SolidBrush(Color.FromArgb(243,243,243)),visible);
                OverlayTextRenderer.DrawText(g,rows[i],body,new Rectangle(visible.X+12,visible.Y,Math.Max(1,visible.Width-20),visible.Height),Color.DimGray,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
            }
            // Visible clickable scrollbar: track on the right of the build list.
            var track=new Rectangle(x+w-38,y+259,10,134);g.FillRectangle(new SolidBrush(Color.FromArgb(215,215,215)),track);
            int thumbY=track.Y+(int)((track.Height-52)*(achievementScroll/65f));g.FillRectangle(new SolidBrush(Color.FromArgb(80,80,80)),new Rectangle(track.X,thumbY,10,52));
            OverlayTextRenderer.DrawText(g, "* Source: PortWatch VI tracker; claims are not independently verified.", small, new Point(x+30,y+h-42),Color.Gray);
        }
        else if (activeNav == 2)
        {
            DrawMonitorPage(g, x, y, w, h);
        }
        else
        {
            OverlayTextRenderer.DrawText(g,"LOGS",GetCachedFont("Arial Narrow",22,FontStyle.Bold),new Point(x+28,y+25),orange);
            var console=new Rectangle(x+28,y+70,w-56,h-130);g.FillRectangle(new SolidBrush(Color.FromArgb(30,30,31)),console);
            logBox.Bounds = new Rectangle(console.X+8,console.Y+8,console.Width-16,console.Height-16);
            DrawGreyButton(g,new Rectangle(x+w-292,y+h-44,132,28),"CLEAR LOGS"); DrawButton(g,new Rectangle(x+w-150,y+h-44,124,28),"SAVE LOGS");
        }
        OverlayTextRenderer.DrawText(g,"[ESC] to close.",GetCachedFont("Arial Narrow",18,FontStyle.Bold),new Rectangle(x,y+h+7,w,28),Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter);
    }
    void DrawMonitorPage(Graphics g, int x, int y, int w, int h)
    {
        OverlayTextRenderer.DrawText(g, "MONITOR", GetCachedFont("Arial Narrow", 22, FontStyle.Bold),
            new Rectangle(x + 24, y + 13, 180, 34), orange, TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        string gameName = GameFolders.FirstOrDefault(entry => entry.Folder == ResolveGameFolder(profile.CurrentGame)).Name
            ?? profile.CurrentGame;
        OverlayTextRenderer.DrawText(g, gameName.ToUpperInvariant(), small,
            new Rectangle(x + 24, y + 48, w - 48, 19), Color.FromArgb(176, 178, 180),
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        var s = monitorSnapshot;
        string fps = s.Has(0) ? $"{s.Fps:0}" : "—";
        string frameTime = s.Has(1) ? $"{s.MsPerFrame:0.0} ms" : "—";
        string gpu = s.Has(2) ? $"{s.GpuPct:0}%" : "—";
        string cpu = s.Has(3) ? $"{s.CpuPct:0}%" : "—";
        string ram = s.Has(4) ? $"{s.RamPrivate / 1_048_576.0:0} MB" : "—";
        string vram = s.Has(5) && s.Has(6)
            ? $"{s.VramUsed / 1_073_741_824.0:0.0} / {s.VramBudget / 1_073_741_824.0:0.0} GB"
            : "—";
        string uptime = s.Has(7) ? FormatUptime(s.UptimeSeconds) : "—";
        string process = GetTargetProcessName();
        string[] values = [fps, frameTime, gpu, cpu, ram, vram, uptime, process];
        string[] labels = ["FRAME RATE", "FRAME TIME", "GPU 3D LOAD", "CPU LOAD", "PRIVATE MEMORY", "GPU MEMORY", "SESSION TIME", "GAME PROCESS"];
        string[] details = ["Frames presented per second", "Average time per presented frame", "This game’s 3D engine use", "Across all processor cores", "Memory used by this game", "Game VRAM / process budget", "Time since the game started", targetProcessId > 0 ? $"PID {targetProcessId} · running" : "No game process attached"];
        const int gap = 11;
        int cardWidth = (w - 48 - gap * 3) / 4;
        for (int i = 0; i < values.Length; i++)
        {
            int row = i / 4, col = i % 4;
            var r = new Rectangle(x + 24 + col * (cardWidth + gap), y + 76 + row * 103, cardWidth, 91);
            DrawMonitorMetric(g, r, labels[i], values[i], details[i], monitorService?.Available == true);
        }

        var info = new Rectangle(x + 24, y + 287, w - 48, 92);
        using (var fill = new SolidBrush(Color.FromArgb(28, 31, 34))) g.FillRectangle(fill, info);
        using (var border = new Pen(Color.FromArgb(54, 58, 61))) g.DrawRectangle(border, info);
        using (var accent = new SolidBrush(orange)) g.FillRectangle(accent, info.X, info.Y, 3, info.Height);
        string cardName = s.Has(9) && !string.IsNullOrWhiteSpace(s.CardNameText) ? s.CardNameText : "Graphics adapter unavailable";
        string driver = s.Has(10) && !string.IsNullOrWhiteSpace(s.DriverText) ? s.DriverText : "Driver version unavailable";
        string dedicated = s.Has(8) ? $"{s.CardVram / 1_073_741_824.0:0.0} GB dedicated graphics memory" : "Dedicated graphics memory unavailable";
        OverlayTextRenderer.DrawText(g, "GRAPHICS ADAPTER", small, new Rectangle(info.X + 16, info.Y + 11, 260, 19), orange,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
        OverlayTextRenderer.DrawText(g, cardName, GetCachedFont("Segoe UI", 12, FontStyle.Bold),
            new Rectangle(info.X + 16, info.Y + 33, info.Width - 32, 23), Color.Gainsboro,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        OverlayTextRenderer.DrawText(g, $"{dedicated}     ·     Driver {driver}", small,
            new Rectangle(info.X + 16, info.Y + 60, info.Width - 32, 19), Color.FromArgb(166, 169, 172),
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);

        string note = !monitorService?.Available ?? true
            ? "Monitor component is not installed for this build."
            : !monitorSampled ? "Collecting the first reading…"
            : "Frame rate comes from the in-game presentation counter.";
        OverlayTextRenderer.DrawText(g, note, small, new Rectangle(x + 24, y + 394, w - 48, 24),
            Color.FromArgb(150, 153, 156), TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }

    void DrawMonitorMetric(Graphics g, Rectangle r, string label, string value, string detail, bool componentAvailable)
    {
        using (var fill = new SolidBrush(Color.FromArgb(28, 31, 34))) g.FillRectangle(fill, r);
        using (var border = new Pen(Color.FromArgb(54, 58, 61))) g.DrawRectangle(border, r);
        using (var accent = new SolidBrush(orange)) g.FillRectangle(accent, r.X, r.Y, 3, r.Height);
        OverlayTextRenderer.DrawText(g, label, small, new Rectangle(r.X + 12, r.Y + 8, r.Width - 20, 19),
            Color.FromArgb(179, 182, 184), TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        string shownValue = componentAvailable ? value : "—";
        OverlayTextRenderer.DrawText(g, shownValue, GetCachedFont("Segoe UI", 17, FontStyle.Bold),
            new Rectangle(r.X + 12, r.Y + 30, r.Width - 20, 30), Color.Gainsboro,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
        OverlayTextRenderer.DrawText(g, detail, GetCachedFont("Segoe UI", 8),
            new Rectangle(r.X + 12, r.Y + 64, r.Width - 20, 20), Color.FromArgb(146, 149, 152),
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
    }

    static string FormatUptime(ulong seconds)
    {
        ulong hours = seconds / 3600, minutes = seconds / 60 % 60, remainder = seconds % 60;
        return hours == 0 ? $"{minutes}:{remainder:00}" : $"{hours}:{minutes:00}:{remainder:00}";
    }

    string GetTargetProcessName()
    {
        if (targetProcessId <= 0) return "No game process";
        try
        {
            using var process = Process.GetProcessById(targetProcessId);
            return process.HasExited ? "Game closed" : $"{process.ProcessName}.exe";
        }
        catch { return "Game unavailable"; }
    }

    void DrawMetric(Graphics g, Rectangle r, string label, string value, Color labelColor)
    {
        g.FillRectangle(new SolidBrush(Color.FromArgb(238,238,238)),r);
        OverlayTextRenderer.DrawText(g,label,small,new Rectangle(r.X+12,r.Y+8,r.Width-24,22),labelColor,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis);
        OverlayTextRenderer.DrawText(g,value,GetCachedFont("Segoe UI",9),new Rectangle(r.X+12,r.Y+34,r.Width-24,r.Height-40),Color.DimGray,TextFormatFlags.WordBreak|TextFormatFlags.NoPadding);
    }
    void DrawGreyButton(Graphics g, Rectangle r, string text) { using var b=new SolidBrush(Color.FromArgb(100,100,100));g.FillPath(b,Rounded(r,14));OverlayTextRenderer.DrawText(g,text,small,r,Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter); }

    void DrawSettings(Graphics g)
    {
        const int w = 760, h = 405;
        float scale = SettingsScale;
        // TextRenderer deliberately ignores Graphics transforms. At normal and
        // fullscreen sizes draw at final, centred pixel coordinates so text,
        // borders and controls cannot split apart. The transformed path is only
        // retained as a compact fallback for genuinely small windows.
        int x, y;
        GraphicsState? state = null;
        if (scale >= .999f)
        {
            x = (canvasWidth - w) / 2;
            y = 59;
        }
        else
        {
            x = -w / 2; y = 0;
            state = g.Save();
            g.TranslateTransform(canvasWidth / 2f, 59);
            g.ScaleTransform(scale, scale);
        }
        g.FillRectangle(Brushes.White, x, y, w, h);
        string[] sections = ["PRIVACY", "GAME SETTINGS", "CHANGE AVATAR", "NETWORK INFORMATION"];
        int side = 190;
        using var sideBrush = new SolidBrush(Color.FromArgb(247, 247, 247)); g.FillRectangle(sideBrush, x, y, side, h);
        for (int i = 0; i < sections.Length; i++)
        {
            int sy = y + i * 49; var rr = new Rectangle(x, sy, side, 49);
            if (selectedSection == i) g.FillRectangle(Brushes.White, rr);
            using var border = new Pen(Color.FromArgb(220, 220, 220)); g.DrawRectangle(border, rr);
            OverlayTextRenderer.DrawText(g, sections[i], small, new Rectangle(x + 12, sy, side - 15, 49), selectedSection == i ? Color.FromArgb(46,46,46) : Color.Gray, TextFormatFlags.VerticalCenter);
        }
        OverlayTextRenderer.DrawText(g, "287681   1.2.4.1", body, new Point(x + 12, y + h - 24), Color.Silver);
        int cx = x + side + 35;
        DrawNumber(g, "1", new Point(cx - 17, y + 18));
        OverlayTextRenderer.DrawText(g, selectedSection == 2 ? "Select a Category" : sections[selectedSection], GetCachedFont("Arial Narrow", 20, FontStyle.Bold), new Point(cx + 8, y + 16), Color.FromArgb(42,42,42));
        if (selectedSection == 2) DrawAvatarPage(g, x, y, w, h, cx);
        else if (selectedSection == 0) DrawPrivacyPage(g, x, y, w, h, cx);
        else if (selectedSection == 1) DrawGameSettingsPage(g, x, y, w, h, cx);
        else DrawNetworkPage(g, x, y, w, h, cx);
        // The prompt belongs to the overlay, beneath the white content sheet.
        OverlayTextRenderer.DrawText(g, "[ESC] to close.", new Font("Arial Narrow", 18, FontStyle.Bold), new Rectangle(x, y + h + 7, w, 28), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        if (state != null) g.Restore(state);
    }

    void DrawAvatarPage(Graphics g, int x, int y, int w, int h, int cx)
    {
        using var outline = new Pen(Color.LightGray); g.DrawRectangle(outline, cx, y + 54, 337, 30);
        OverlayTextRenderer.DrawText(g, pendingAvatarCategory, body, new Point(cx + 10, y + 61), Color.DimGray);
        OverlayTextRenderer.DrawText(g, "▼", GetCachedFont("Arial", 9, FontStyle.Bold), new Rectangle(cx + 308, y + 54, 28, 30), Color.DimGray, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        DrawNumber(g, "2", new Point(cx - 17, y + 104));
        OverlayTextRenderer.DrawText(g, "Select an Avatar", GetCachedFont("Arial Narrow", 20, FontStyle.Bold), new Point(cx + 8, y + 102), Color.FromArgb(42,42,42));
        if (pendingAvatarCategory == "Custom")
        {
            availableAvatars=GetAvatarFiles("Custom");
            const int columns=6, cellWidth=56, thumbWidth=50, thumbHeight=60, cellHeight=70;
            for(int i=0;i<availableAvatars.Length;i++)
            {
                int col=i%columns,row=i/columns;
                if(row>=2)break;
                var cell=new Rectangle(cx+col*cellWidth,y+142+row*cellHeight,thumbWidth,thumbHeight);
                try{using var img=Image.FromFile(availableAvatars[i]);g.DrawImage(img,FitImage(img,cell));}catch{}
                if(!string.IsNullOrWhiteSpace(pendingCustomAvatarPath)&&string.Equals(Path.GetFullPath(availableAvatars[i]),Path.GetFullPath(ResolveAvatarPath(pendingCustomAvatarPath)),StringComparison.OrdinalIgnoreCase)){using var p=new Pen(orange,3);g.DrawRectangle(p,cell);}
            }
            int plusIndex=Math.Min(availableAvatars.Length,MaxCustomAvatars),plusCol=plusIndex%columns,plusRow=plusIndex/columns;
            var upload=new Rectangle(cx+plusCol*cellWidth,y+142+plusRow*cellHeight,thumbWidth,thumbHeight);
            if(plusRow<2)
            {
                using var p=new Pen(orange,2);g.DrawRectangle(p,upload);
                using var plusFont=new Font("Segoe UI",25,FontStyle.Regular);using var plusBrush=new SolidBrush(orange);using var plusFormat=new StringFormat{Alignment=StringAlignment.Center,LineAlignment=StringAlignment.Center};
                g.DrawString("+",plusFont,plusBrush,new RectangleF(upload.X,upload.Y-1,upload.Width,upload.Height),plusFormat);
            }
        }
        else
        {
            availableAvatars=GetAvatarFiles(pendingAvatarCategory);
            var gallery = new Rectangle(cx, y + 142, 350, 182);
            const int columns = 5, cellWidth = 64, cellHeight = 70, thumbWidth = 54, thumbHeight = 62;
            int rows = (availableAvatars.Length + columns - 1) / columns;
            int visibleRows = Math.Max(1, gallery.Height / cellHeight);
            avatarScrollRow = Math.Clamp(avatarScrollRow, 0, Math.Max(0, rows - visibleRows));
            var clipState = g.Save();
            g.SetClip(gallery);
            int first = avatarScrollRow * columns;
            int last = Math.Min(availableAvatars.Length, first + visibleRows * columns);
            for (int i=first;i<last;i++)
            {
                int col = i % columns, row = i / columns - avatarScrollRow;
                var cell = new Rectangle(cx + col * cellWidth, y + 142 + row * cellHeight, thumbWidth, thumbHeight);
                try
                {
                    using var img=Image.FromFile(availableAvatars[i]);
                    var fit=FitImage(img,cell);
                    g.DrawImage(img,fit);
                }
                catch { DrawAvatar(g,cell,i); }
                if(availableAvatars[i]==pendingAvatarFile){using var p=new Pen(orange,3);g.DrawRectangle(p,cell);}
            }
            g.Restore(clipState);
            if (rows > visibleRows) DrawAvatarScrollbar(g, new Rectangle(cx + 338, y + 142, 10, gallery.Height), rows, visibleRows);
            if(availableAvatars.Length==0) OverlayTextRenderer.DrawText(g,"Add avatar PNGs to the selected Avatars folder.",body,new Rectangle(cx,y+145,300,50),Color.Gray,TextFormatFlags.WordBreak);
        }
        int confirm = x + w - 142;
        DrawNumber(g, "3", new Point(confirm - 17, y + 18)); OverlayTextRenderer.DrawText(g, "Confirm", GetCachedFont("Arial Narrow", 20, FontStyle.Bold), new Point(confirm + 8, y + 16), Color.FromArgb(42,42,42));
        DrawPendingAvatar(g, new Rectangle(confirm, y + 54, 124, 124));
        OverlayTextRenderer.DrawText(g, "SELECTED AVATAR", small, new Rectangle(confirm, y + 183, 124, 20), Color.Gray, TextFormatFlags.HorizontalCenter);
        OverlayTextRenderer.DrawText(g, "Your avatar will\nrepresent you\nthroughout Social\nClub.", body, new Rectangle(confirm, y + 207, 124, 75), Color.Gray, TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak);
        DrawButton(g, new Rectangle(confirm, y + h - 45, 124, 28), "SUBMIT");
        OverlayTextRenderer.DrawText(g, "WHERE'S MY PHOTO?", small, new Point(cx, y + h - 34), Color.Gray, TextFormatFlags.NoPadding);
        DrawHelp(g, new Point(cx + 151, y + h - 31));
        if (categoryMenu) DrawCategoryMenu(g, cx, y + 84);
    }

    void DrawPendingAvatar(Graphics g, Rectangle r)
    {
        string? path = pendingAvatarCategory == "Custom" ? pendingCustomAvatarPath : pendingAvatarFile;
        if (!string.IsNullOrWhiteSpace(path))
        {
            string resolved = ResolveAvatarPath(path);
            var image = GetCachedImage(resolved);
            if (image is not null) { g.DrawImage(image, FitImage(image, r)); return; }
        }
        if (pendingAvatarCategory != "Custom")
        {
            var files=GetAvatarFiles(pendingAvatarCategory);
            if(files.Length>0)
            {
                string first=files[Math.Clamp(pendingAvatarIndex,0,files.Length-1)];
                var image = GetCachedImage(first);
                if (image is not null) { g.DrawImage(image,FitImage(image,r)); return; }
            }
        }
        DrawAvatar(g,r,profile.Avatar);
    }

    void DrawAvatarScrollbar(Graphics g, Rectangle track, int totalRows, int visibleRows)
    {
        using var trackBrush = new SolidBrush(Color.FromArgb(225,225,225));
        using var thumbBrush = new SolidBrush(Color.FromArgb(105,105,105));
        g.FillRectangle(trackBrush, track);
        int thumbHeight = Math.Max(24, track.Height * visibleRows / totalRows);
        int maxScroll = Math.Max(1, totalRows - visibleRows);
        int thumbY = track.Y + (track.Height - thumbHeight) * avatarScrollRow / maxScroll;
        g.FillRectangle(thumbBrush, new Rectangle(track.X, thumbY, track.Width, thumbHeight));
    }

    void OverlayMouseWheel(object? sender, MouseEventArgs e)
    {
        if (!overlayVisible) return;
        if (settingsOpen && selectedSection == 2 && pendingAvatarCategory != "Custom")
        {
            float scale = SettingsScale;
            float localX = (e.X - canvasWidth / 2f) / scale + 380;
            float localY = (e.Y - 59) / scale;
            if (localX >= 225 && localX <= 575 && localY >= 142 && localY <= 324)
            {
                int count = GetAvatarFiles(pendingAvatarCategory).Length;
                int rows = (count + 4) / 5;
                int visibleRows = 182 / 70;
                avatarScrollRow = Math.Clamp(avatarScrollRow - Math.Sign(e.Delta), 0, Math.Max(0, rows - visibleRows));
                Invalidate();
                return;
            }
        }
        if (!settingsOpen && activeNav == 1)
        {
            achievementScroll = Math.Clamp(achievementScroll - e.Delta / 3, 0, 65);
            Invalidate();
        }
    }

    void DrawCategoryMenu(Graphics g, int x, int y)
    {
        string[] categories = ["Rockstar", "Grand Theft Auto VI", "Grand Theft Auto V", "Grand Theft Auto IV", "Custom"];
        g.FillRectangle(new SolidBrush(Color.FromArgb(45,45,47)), x, y, 240, 130);
        for (int i=0;i<categories.Length;i++) OverlayTextRenderer.DrawText(g, categories[i], body, new Rectangle(x + 12, y + i * 26, 220, 25), Color.White, TextFormatFlags.VerticalCenter);
    }
    string[] GetAvatarFiles(string category)
    {
        string dir=category=="Custom"?Path.Combine(userDataRoot,"Avatars","Custom"):Path.Combine(dataRoot,"Avatars",category);
        if(!Directory.Exists(dir)) dir=Path.Combine(dataRoot,"R8","Avatars",category);
        var files=Directory.Exists(dir)?Directory.GetFiles(dir).Where(f=>new[]{".png",".jpg",".jpeg",".bmp"}.Contains(Path.GetExtension(f),StringComparer.OrdinalIgnoreCase)):Enumerable.Empty<string>();
        return files.OrderBy(Path.GetFileName,StringComparer.OrdinalIgnoreCase).ToArray();
    }
    string ResolveAvatarPath(string path) => Path.IsPathRooted(path) ? path : Path.Combine(userDataRoot,path);
    string ImportCustomAvatar(string sourcePath)
    {
        string targetDir=Path.Combine(userDataRoot,"Avatars","Custom");Directory.CreateDirectory(targetDir);
        string extension=Path.GetExtension(sourcePath).ToLowerInvariant();
        string name=$"avatar-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid().ToString("N")[..8]}{extension}";
        string target=Path.Combine(targetDir,name);
        File.Copy(sourcePath,target,false);
        var existing=GetAvatarFiles("Custom");
        while(existing.Length>MaxCustomAvatars){File.Delete(existing[0]);existing=GetAvatarFiles("Custom");}
        return target;
    }

    void DrawPrivacyPage(Graphics g, int x, int y, int w, int h, int cx)
    {
        OverlayTextRenderer.DrawText(g, "DISCORD RICH PRESENCE", GetCachedFont("Arial Narrow", 20, FontStyle.Bold), new Point(cx, y + 92), Color.FromArgb(50,50,50));
        OverlayTextRenderer.DrawText(g, "Shows your current FPS | Frame Time | CPU% in Discord.", body, new Rectangle(cx, y + 125, 420, 34), Color.DimGray, TextFormatFlags.WordBreak);
        DrawToggle(g, new Rectangle(cx, y + 200, 178, 28), profile.DiscordRpcEnabled, "DISPLAY FPS PUBLICLY");
        OverlayTextRenderer.DrawText(g, "RPC UPDATE INTERVAL", small, new Point(cx, y + 252), Color.FromArgb(70,70,70));
        OverlayTextRenderer.DrawText(g, $"{Math.Clamp(profile.DiscordRpcUpdateIntervalSeconds, 1, 20)} SECONDS", small, new Rectangle(cx + 195, y + 248, 100, 22), orange, TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        var track = new Rectangle(cx, y + 282, 280, 4);
        using (var baseTrack = new SolidBrush(Color.FromArgb(200, 200, 200))) g.FillRectangle(baseTrack, track);
        double progress = (Math.Clamp(profile.DiscordRpcUpdateIntervalSeconds, 1, 20) - 1) / 19.0;
        int thumbX = track.X + (int)Math.Round(track.Width * progress);
        using (var activeTrack = new SolidBrush(orange)) g.FillRectangle(activeTrack, new Rectangle(track.X, track.Y, Math.Max(1, thumbX - track.X), track.Height));
        using (var thumb = new SolidBrush(orange)) g.FillEllipse(thumb, thumbX - 7, track.Y - 5, 14, 14);
        OverlayTextRenderer.DrawText(g, "1 SEC", small, new Point(track.X, track.Y + 9), Color.Gray);
        OverlayTextRenderer.DrawText(g, "20 SEC", small, new Rectangle(track.Right - 48, track.Y + 9, 48, 18), Color.Gray, TextFormatFlags.Right);
    }
    void DrawGameSettingsPage(Graphics g, int x, int y, int w, int h, int cx)
    {
        var content = new Rectangle(x + 190, y + 49, w - 190, h - 49);
        if (!HasAvailableMods())
        {
            using var disabled = new SolidBrush(Color.FromArgb(224, 232, 232, 232));
            g.FillRectangle(disabled, content);
            OverlayTextRenderer.DrawText(g, "NO MODS AVAILABLE OR DETECTED", GetCachedFont("Arial Narrow", 18, FontStyle.Bold),
                new Rectangle(content.X + 18, content.Y + content.Height / 2 - 30, content.Width - 36, 30),
                Color.FromArgb(112, 112, 112), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            OverlayTextRenderer.DrawText(g, $"Place supported files in Mods\\{ResolveGameFolder(profile.CurrentGame)} to enable these options.", small,
                new Rectangle(content.X + 20, content.Y + content.Height / 2 + 4, content.Width - 40, 40),
                Color.FromArgb(130, 130, 130), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }
        for (int i=0;i<5;i++) { int row = y + 83 + i * 49; OverlayTextRenderer.DrawText(g, $"MOD OPTION {i + 1}", small, new Point(cx, row + 5), Color.DimGray); DrawToggle(g, new Rectangle(cx + 210, row, 110, 28), profile.ModOptions[i], profile.ModOptions[i] ? "ENABLED" : "DISABLED"); }
        DrawButton(g, new Rectangle(x + w - 142, y + h - 45, 124, 28), "SAVE");
    }
    void DrawNetworkPage(Graphics g, int x, int y, int w, int h, int cx)
    {
        OverlayTextRenderer.DrawText(g, "ONLINE SUPPORT IS A WIP MOD", GetCachedFont("Arial Narrow", 20, FontStyle.Bold), new Point(cx, y + 92), Color.FromArgb(50,50,50));
        OverlayTextRenderer.DrawText(g, "This page will show your ping, server, and the players\nin your current game's lobby when online support is available.", body, new Rectangle(cx, y + 128, 420, 62), Color.DimGray, TextFormatFlags.WordBreak);
        OverlayTextRenderer.DrawText(g, "Ping: — ms     Server: Not connected     Players: —", body, new Point(cx, y + 220), Color.Gray);
    }
    void DrawToggle(Graphics g, Rectangle r, bool enabled, string label)
    {
        using var fill = new SolidBrush(enabled ? orange : Color.Gray); g.FillPath(fill, Rounded(r, 14));
        OverlayTextRenderer.DrawText(g, label, small, r, enabled ? Color.Black : Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }

    void DrawGenericPage(Graphics g, int x, int y, int w, int h, int cx, string title)
    {
        OverlayTextRenderer.DrawText(g, title == "PROFILE" ? $"{profile.DisplayName}'S PROFILE" : $"{title} OPTIONS", GetCachedFont("Arial Narrow", 20, FontStyle.Bold), new Point(cx, y + 82), Color.FromArgb(50,50,50));
        OverlayTextRenderer.DrawText(g, "This test panel mirrors the Social Club settings layout.\nYour saved selection is stored in profile.json.", body, new Rectangle(cx, y + 125, 390, 55), Color.DimGray, TextFormatFlags.WordBreak);
        DrawButton(g, new Rectangle(x + w - 142, y + h - 45, 124, 28), "SAVE");
    }

    void DrawStatusMenu(Graphics g)
    {
        int profileLeft = Math.Max(20, (canvasWidth - 805) / 2) + 608;
        int x = profileLeft, y = 43;
        g.FillRectangle(new SolidBrush(Color.FromArgb(39,39,41)), x, y, 116, 96);
        string[] items = ["Online", "Away", "Busy"]; Color[] colors = [Color.LimeGreen, orange, Color.FromArgb(224,58,40)];
        for (int i = 0; i < 3; i++) { using var b = new SolidBrush(colors[i]); g.FillEllipse(b, x + 12, y + 12 + i * 28, 9, 9); OverlayTextRenderer.DrawText(g, items[i], body, new Point(x + 31, y + 8 + i * 28), Color.White); }
    }

    Rectangle SettingsGearBounds
    {
        get
        {
            int navLeft = Math.Max(20, (canvasWidth - 805) / 2);
            return new Rectangle(navLeft + 728, 13, 30, 28);
        }
    }

    Rectangle SettingsDropdownBounds
    {
        get
        {
            int navLeft = Math.Max(20, (canvasWidth - 805) / 2);
            // Three pixels of breathing room below the account/name strip.
            return new Rectangle(navLeft + 614, 44, 144, 114);
        }
    }

    void DrawSettingsDropdown(Graphics g)
    {
        var bounds = SettingsDropdownBounds;
        using (var background = new SolidBrush(Color.FromArgb(214, 214, 214)))
            g.FillRectangle(background, bounds);
        using (var border = new Pen(Color.FromArgb(164, 164, 164)))
            g.DrawRectangle(border, bounds.X, bounds.Y, bounds.Width - 1, bounds.Height - 1);

        string[] labels = ["SETTINGS", "BACK TO GAME", "QUIT GAME"];
        using var separator = new Pen(Color.FromArgb(190, 190, 190));
        using var font = new Font("Arial", 8.25f, FontStyle.Regular);
        for (int i = 0; i < labels.Length; i++)
        {
            var row = new Rectangle(bounds.X + 1, bounds.Y + i * 38 + 1, bounds.Width - 2, 37);
            if (settingsMenuHover == i)
            {
                using var hover = new SolidBrush(Color.FromArgb(231, 231, 231));
                g.FillRectangle(hover, row);
            }
            DrawSettingsMenuIcon(g, i, new Rectangle(row.X + 6, row.Y + 10, 16, 16));
            OverlayTextRenderer.DrawText(g, labels[i], font, new Rectangle(row.X + 25, row.Y, row.Width - 30, row.Height),
                Color.FromArgb(75, 75, 75), TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.SingleLine);
            if (i < labels.Length - 1)
                g.DrawLine(separator, bounds.X + 1, bounds.Y + (i + 1) * 38, bounds.Right - 2, bounds.Y + (i + 1) * 38);
        }
    }

    void DrawSettingsMenuIcon(Graphics g, int item, Rectangle r)
    {
        Image? icon = item switch { 0 => settingsMenuSettingsIcon, 1 => settingsMenuBackIcon, _ => settingsMenuQuitIcon };
        if (icon is not null)
        {
            g.DrawImage(icon, r);
            return;
        }
        using var pen = new Pen(Color.FromArgb(88, 88, 88), 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        if (item == 0)
        {
            // Crossed tool marks, matching the compact settings glyph in the reference.
            g.DrawLine(pen, r.X + 3, r.Y + 12, r.X + 11, r.Y + 4);
            g.DrawLine(pen, r.X + 4, r.Y + 4, r.X + 12, r.Y + 12);
            g.DrawEllipse(pen, r.X + 1, r.Y + 1, 4, 4);
            g.DrawRectangle(pen, r.X + 10, r.Y + 10, 3, 3);
        }
        else if (item == 1)
        {
            g.DrawLine(pen, r.X + 12, cy, r.X + 3, cy);
            g.DrawLine(pen, r.X + 3, cy, r.X + 7, r.Y + 4);
            g.DrawLine(pen, r.X + 3, cy, r.X + 7, r.Y + 11);
        }
        else
        {
            g.DrawArc(pen, r.X + 2, r.Y + 3, 11, 11, 45, 270);
            g.DrawLine(pen, cx, r.Y + 1, cx, cy + 1);
        }
    }

    void DrawNumber(Graphics g, string text, Point p)
    {
        using var b = new SolidBrush(orange); g.FillEllipse(b, p.X, p.Y, 25, 25);
        using var numberFont = new Font("Arial", 10, FontStyle.Bold);
        using var numberBrush = new SolidBrush(Color.White);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        // GDI+ uses the circle's mathematical centre, avoiding the one-pixel
        // baseline shift produced by TextRenderer at scaled display DPI.
        g.DrawString(text, numberFont, numberBrush, new RectangleF(p.X, p.Y - .5f, 25, 25), format);
    }
    void DrawHelp(Graphics g, Point center)
    {
        using var blue = new SolidBrush(Color.FromArgb(0, 168, 226)); g.FillEllipse(blue, center.X - 11, center.Y - 11, 22, 22);
        using var qFont = new Font("Arial", 13, FontStyle.Bold);
        OverlayTextRenderer.DrawText(g, "?", qFont, new Rectangle(center.X - 11, center.Y - 12, 22, 23), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
    }
    void DrawGear(Graphics g, Rectangle box, Color background)
    {
        var c = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
        using var white = new SolidBrush(Color.FromArgb(238, 238, 238));
        // A small raster-like cog gives the compact white settings mark used here.
        for (int i = 0; i < 8; i++)
        {
            double a = i * Math.PI / 4; int tx = c.X + (int)Math.Round(Math.Cos(a) * 6) - 2; int ty = c.Y + (int)Math.Round(Math.Sin(a) * 6) - 2;
            g.FillRectangle(white, tx, ty, 4, 4);
        }
        g.FillEllipse(white, c.X - 6, c.Y - 6, 12, 12);
        using var hole = new SolidBrush(background); g.FillEllipse(hole, c.X - 2, c.Y - 2, 4, 4);
    }
    bool pencilHover;
    void DrawPencil(Graphics g, Rectangle r, Color color)
    {
        if (pencilIcon != null)
        {
            using var attributes=new ImageAttributes();
            var matrix=new ColorMatrix(new float[][]
            {
                [0,0,0,0,0], [0,0,0,0,0], [0,0,0,0,0], [0,0,0,1,0],
                [color.R/255f,color.G/255f,color.B/255f,0,1]
            });
            attributes.SetColorMatrix(matrix);
            g.DrawImage(pencilIcon,r,0,0,pencilIcon.Width,pencilIcon.Height,GraphicsUnit.Pixel,attributes);
            return;
        }
        using var pen=new Pen(color,2); pen.StartCap=LineCap.Round; pen.EndCap=LineCap.Round;
        g.DrawLine(pen,r.Left+3,r.Bottom-3,r.Right-3,r.Top+3);
        using var tip=new SolidBrush(color); Point[] points=[new(r.Left+1,r.Bottom-1),new(r.Left+4,r.Bottom-2),new(r.Left+2,r.Bottom-5)]; g.FillPolygon(tip,points);
    }
    void DrawCompressedText(Graphics g, string text, Font font, Rectangle box, Color color, float horizontalScale, StringAlignment alignment)
    {
        // The native in-game surface uses grayscale antialiasing so text edges
        // composite correctly over the transparent game frame. The desktop
        // harness keeps the original Windows TextRenderer path.
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
        flags |= alignment == StringAlignment.Center ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left;
        OverlayTextRenderer.DrawText(g, text, font, box, color, flags);
    }
    void DrawButton(Graphics g, Rectangle r, string text) { using var b = new SolidBrush(orange); g.FillPath(b, Rounded(r, 14)); OverlayTextRenderer.DrawText(g, text, small, r, Color.Black, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter); }
    GraphicsPath Rounded(Rectangle r, int radius) { var p = new GraphicsPath(); p.AddArc(r.X,r.Y,radius,radius,180,90); p.AddArc(r.Right-radius,r.Y,radius,radius,270,90); p.AddArc(r.Right-radius,r.Bottom-radius,radius,radius,0,90); p.AddArc(r.X,r.Bottom-radius,radius,radius,90,90); p.CloseFigure(); return p; }
    void DrawAvatar(Graphics g, Rectangle r, int variant)
    {
        if(profile.AvatarCategory=="Custom"&&!string.IsNullOrWhiteSpace(profile.CustomAvatarPath))
        {
            var custom = GetCachedImage(ResolveAvatarPath(profile.CustomAvatarPath));
            if(custom is not null){g.DrawImage(custom,FitImage(custom,r));return;}
        }
        if(!string.IsNullOrWhiteSpace(profile.SelectedAvatarFile)&&File.Exists(profile.SelectedAvatarFile))
        {
            var chosen = GetCachedImage(profile.SelectedAvatarFile);
            if(chosen is not null){g.DrawImage(chosen,FitImage(chosen,r));return;}
        }
        var files=GetAvatarFiles(profile.AvatarCategory);
        if(files.Length>0)
        {
            int index=profile.AvatarCategory=="Custom"?files.Length-1:Math.Clamp(profile.Avatar,0,files.Length-1);
            var selected = GetCachedImage(files[index]);
            if(selected is not null){g.DrawImage(selected,FitImage(selected,r));return;}
        }
        using var bg = new SolidBrush(variant % 2 == 0 ? Color.FromArgb(234, 137, 0) : Color.FromArgb(58, 120, 160)); g.FillRectangle(bg, r);
        float s = r.Width / 60f; using var fur = new SolidBrush(variant % 2 == 0 ? Color.FromArgb(205,150,90) : Color.FromArgb(232,232,232));
        g.FillEllipse(fur, r.X + 11*s, r.Y + 16*s, 38*s, 35*s); PointF[] ears = [new(r.X+13*s,r.Y+22*s),new(r.X+17*s,r.Y+3*s),new(r.X+28*s,r.Y+18*s),new(r.X+33*s,r.Y+18*s),new(r.X+45*s,r.Y+3*s),new(r.X+48*s,r.Y+22*s)]; g.FillPolygon(fur, ears);
        using var white = new SolidBrush(Color.White); g.FillEllipse(white,r.X+17*s,r.Y+25*s,10*s,11*s);g.FillEllipse(white,r.X+34*s,r.Y+25*s,10*s,11*s); using var black = new SolidBrush(Color.FromArgb(35,35,35));g.FillEllipse(black,r.X+21*s,r.Y+28*s,5*s,6*s);g.FillEllipse(black,r.X+36*s,r.Y+28*s,5*s,6*s);g.FillEllipse(black,r.X+27*s,r.Y+37*s,6*s,4*s);
    }
    void OverlayMouseMove(object? sender, MouseEventArgs e)
    {
        int left = Math.Max(20, (canvasWidth - 805) / 2); int[] starts=[left+170,left+245,left+400,left+475]; int[] widths=[75,155,75,75];
        int hover=-1; for(int i=0;i<starts.Length;i++) if(e.Y<56 && e.X>=starts[i] && e.X<starts[i]+widths[i]) hover=i;
        int px=left+590; bool newPencilHover=e.Y>=13&&e.Y<=41&&e.X>=px+112&&e.X<=px+136;
        bool newGearHover = SettingsGearBounds.Contains(e.Location);
        int newMenuHover = settingsMenuOpen && SettingsDropdownBounds.Contains(e.Location)
            ? Math.Clamp((e.Y - SettingsDropdownBounds.Y) / 38, 0, 2) : -1;
        if (hover != hoveredNav || newPencilHover != pencilHover || newGearHover != settingsGearHover || newMenuHover != settingsMenuHover)
        {
            hoveredNav=hover; pencilHover=newPencilHover; settingsGearHover=newGearHover; settingsMenuHover=newMenuHover; Invalidate();
        }
        if (!settingsOpen || selectedSection != 2) { hints.SetToolTip(this, ""); return; }
        float scale = SettingsScale; float localX = (e.X - canvasWidth / 2f) / scale + 380; float localY = (e.Y - 59) / scale;
        hints.SetToolTip(this, localX >= 340 && localX <= 390 && localY >= 360 && localY <= 405 ? "Your photo should update within 30 seconds of you setting a custom avatar." : "");
    }
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e); if (!overlayVisible) return;
        int navLeft = Math.Max(20, (canvasWidth - 805) / 2);
        int px = navLeft + 590;
        // Process the dropdown before the nav hit boxes because it overlaps the
        // right edge of the navigation strip, just like the reference menu.
        if (settingsMenuOpen)
        {
            var menu = SettingsDropdownBounds;
            if (menu.Contains(e.Location))
            {
                int item = Math.Clamp((e.Y - menu.Y) / 38, 0, 2);
                settingsMenuOpen = false; settingsMenuHover = -1; settingsGearHover = false;
                if (item == 0)
                {
                    settingsOpen = true; statusMenu = false; ResetPendingAvatarSelection(); UpdateMonitorTimer(); Invalidate(); return;
                }
                if (item == 1)
                {
                    Invalidate(); ToggleOverlay(); return;
                }
                Invalidate(); QuitTargetGame(); return;
            }
            settingsMenuOpen = false; settingsMenuHover = -1;
            Invalidate();
        }
        if (SettingsGearBounds.Contains(e.Location))
        {
            settingsMenuOpen = !settingsMenuOpen;
            statusMenu = false;
            settingsMenuHover = -1;
            Invalidate(); return;
        }
        int[] navStarts = [navLeft + 170, navLeft + 245, navLeft + 400, navLeft + 475];
        int[] navWidths = [75,155,75,75];
        for (int i=0;i<navStarts.Length;i++) if(e.Y<56 && e.X>=navStarts[i] && e.X<navStarts[i]+navWidths[i]) { activeNav=i; settingsOpen=false; settingsMenuOpen=false; statusMenu=false; monitorFrameBaselineReady=false; UpdateMonitorTimer(); Invalidate(); return; }
        if (e.X >= px + 112 && e.X <= px + 136 && e.Y >= 13 && e.Y <= 42)
        {
            nameEditing=true;nameEditor.Text=profile.DisplayName;nameEditor.Visible=true;nameEditor.Focus();nameEditor.SelectAll();Invalidate();return;
        }
        if (e.X >= px && e.X < px + 135 && e.Y < 52) { settingsMenuOpen=false; statusMenu = !statusMenu; Invalidate(); return; }
        int menuX = px + 18;
        if (statusMenu && e.X >= menuX && e.X <= menuX + 116 && e.Y >= 43 && e.Y <= 139) { profile.Status = new[] { "Online", "Away", "Busy" }[(e.Y - 43) / 28]; SaveProfile(); statusMenu = false; Invalidate(); return; }
        if (!settingsOpen && activeNav == 3)
        {
            int lx=(canvasWidth-820)/2, ly=62;
            if(e.Y>=ly+426 && e.Y<=ly+454 && e.X>=lx+528 && e.X<=lx+660){logBox.Clear();return;}
            if(e.Y>=ly+426 && e.Y<=ly+454 && e.X>=lx+670 && e.X<=lx+794){using var save=new SaveFileDialog{Filter="Text files|*.txt",FileName="overlay-log.txt"};if(save.ShowDialog()==DialogResult.OK)File.WriteAllText(save.FileName,logBox.Text);return;}
        }
        if(!settingsOpen && activeNav==1)
        {
            int lx=(canvasWidth-820)/2, ly=62;
            if(e.X>=lx+782 && e.X<=lx+802 && e.Y>=ly+259 && e.Y<=ly+393){achievementScroll=Math.Clamp((int)((e.Y-(ly+259))*65f/134f),0,65);Invalidate();return;}
        }
        if (settingsOpen)
        {
            float scale = SettingsScale; float localX = (e.X - canvasWidth / 2f) / scale + 380; float localY = (e.Y - 59) / scale;
            if (localX >= 0 && localX <= 190 && localY >= 0 && localY < 196) { selectedSection = (int)localY / 49; categoryMenu=false; Invalidate(); return; }
            if (selectedSection == 2 && localX >= 225 && localX <= 562 && localY >= 54 && localY <= 84) { categoryMenu=!categoryMenu; Invalidate(); return; }
            if (selectedSection == 2 && categoryMenu && localX >= 225 && localX <= 465 && localY >= 84 && localY <= 214) { string[] c=["Rockstar","Grand Theft Auto VI","Grand Theft Auto V","Grand Theft Auto IV","Custom"]; SetPendingAvatarCategory(c[Math.Clamp((int)((localY-84)/26),0,4)]);categoryMenu=false;Invalidate();return; }
            if (selectedSection == 2 && pendingAvatarCategory == "Custom" && localY >= 142 && localY <= 282 && localX >= 225 && localX < 561)
            {
                var customFiles=GetAvatarFiles("Custom");
                int col=(int)((localX-225)/56),row=(int)((localY-142)/70),slot=row*6+col;
                int visibleCount=Math.Min(customFiles.Length,MaxCustomAvatars);
                if(slot<visibleCount) pendingCustomAvatarPath=customFiles[slot];
                else if(slot==visibleCount && visibleCount<=MaxCustomAvatars)
                {
                    using var file = new OpenFileDialog { Filter="Image files|*.png;*.jpg;*.jpeg;*.bmp", Title="Choose a custom avatar" };
                    if(file.ShowDialog()==DialogResult.OK)
                    {
                        try { pendingCustomAvatarPath=ImportCustomAvatar(file.FileName); }
                        catch(Exception ex) { MessageBox.Show(this,$"Could not save that avatar: {ex.Message}","Custom avatar",MessageBoxButtons.OK,MessageBoxIcon.Error); }
                    }
                }
                Invalidate();return;
            }
            if (selectedSection == 2 && pendingAvatarCategory != "Custom" && localY >= 142 && localY <= 324 && localX >= 225 && localX <= 575)
            {
                availableAvatars=GetAvatarFiles(pendingAvatarCategory);
                int rows=(availableAvatars.Length+4)/5, visibleRows=182/70;
                if(localX>=563 && rows>visibleRows)
                {
                    int thumbHeight=Math.Max(24,182*visibleRows/rows);
                    avatarScrollRow=Math.Clamp((int)((localY-142- thumbHeight/2f)*Math.Max(1,rows-visibleRows)/Math.Max(1,182-thumbHeight)),0,Math.Max(0,rows-visibleRows));
                    Invalidate();return;
                }
                if(localX>=545){Invalidate();return;}
                int col=(int)((localX-225)/64), row=(int)((localY-142)/70)+avatarScrollRow;
                int index=row*5+col;
                if(index>=0&&index<availableAvatars.Length){pendingAvatarIndex=index;pendingAvatarFile=availableAvatars[index];}
                Invalidate();return;
            }
            if (selectedSection == 2 && localY >= 360 && localY <= 388 && localX >= 618 && localX <= 742)
            {
                if(pendingAvatarCategory=="Custom" && string.IsNullOrWhiteSpace(pendingCustomAvatarPath))return;
                profile.AvatarCategory=pendingAvatarCategory;
                if(pendingAvatarCategory=="Custom")
                {
                    profile.CustomAvatarPath=pendingCustomAvatarPath;
                    profile.SelectedAvatarFile=null;
                    profile.Avatar=0;
                }
                else
                {
                    profile.Avatar=pendingAvatarIndex;
                    profile.SelectedAvatarFile=pendingAvatarFile;
                }
                profile.AvatarUpdatedUtc = DateTimeOffset.UtcNow;
                SaveProfile();ResetPendingAvatarSelection();Invalidate();return;
            }
            if (selectedSection == 0 && localY >= 200 && localY <= 228 && localX >= 225 && localX <= 403)
            {
                profile.DiscordRpcEnabled = !profile.DiscordRpcEnabled;
                profile.DiscordRpcSettingLinked = true;
                SaveProfile();
                UpdateMonitorTimer();
                Invalidate();
                return;
            }
            if (selectedSection == 0 && localY >= 277 && localY <= 300 && localX >= 225 && localX <= 505)
            {
                double progress = Math.Clamp((localX - 225) / 280.0, 0, 1);
                profile.DiscordRpcUpdateIntervalSeconds = Math.Clamp(1 + (int)Math.Round(progress * 19), 1, 20);
                SaveProfile(); Invalidate(); return;
            }
            if (selectedSection == 1 && HasAvailableMods() && localX >= 435 && localX <= 545 && localY >= 83 && localY <= 83+5*49) { int option=(int)((localY-83)/49); profile.ModOptions[option]=!profile.ModOptions[option];SaveProfile();Invalidate();return; }
            if (localY >= 360 && localX > 550) SaveProfile();
        }
    }
}
