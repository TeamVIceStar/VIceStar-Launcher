using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;

namespace GTAVILoader;

public partial class MainWindow : Window
{
    // Folder containing GrandTheftAutoVI.exe and nvidia-sdk etc.
    static readonly string RepoRoot = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, ".."));
    static readonly string? TestShortcutPath = GetArgumentValue("--test-shortcut");

    // The game and engine paths can be supplied by the launcher. If omitted,
    // retain the standalone loader's environment and drive-scan behavior.
    static string? GameExe;
    static string? EngineExe;

    public MainWindow()
    {
        InitializeComponent();
        GameExe = TestShortcutPath is null ? FindGameExe() : null;
        EngineExe = TestShortcutPath is null ? FindGta6Exe() : null;
        LoadImages();
        Loaded += (_, _) => _ = RunAsync();
        SourceInitialized += (_, _) => LockPosition();
    }

    // ── Position lock ─────────────────────────────────────────────────────────

    // Intercept WM_MOVING at the Win32 level and snap the window back to center.
    // Prevents Alt+Space+M keyboard move and any external tool from dragging it.
    const int WM_MOVING = 0x0216;

    void LockPosition()
    {
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        source?.AddHook(LockWndProc);
    }

    IntPtr LockWndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_MOVING)
        {
            // Recalculate center of primary screen work area and hold position
            var area = SystemParameters.WorkArea;
            Left     = area.Left + (area.Width  - Width)  / 2;
            Top      = area.Top  + (area.Height - Height) / 2;
            handled  = true;
        }
        return IntPtr.Zero;
    }

    // ── Images ────────────────────────────────────────────────────────────────

    // Project folder (where .csproj lives) — images sit here during dev,
    // copied to output dir by the build (Resource items in .csproj).
    static readonly string AssetDir = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", ".."));

    void LoadImages()
    {
        SetImg(BgImage,   "bg.jpg");
        SetImg(IconImage, "logo.png");
    }

    void SetImg(System.Windows.Controls.Image img, string file)
    {
        // 1. beside the exe (published / release)
        // 2. project source folder (dev run from bin\Debug or bin\Release)
        foreach (var dir in new[] { AppContext.BaseDirectory, AssetDir })
        {
            var path = Path.Combine(dir, file);
            if (!File.Exists(path)) continue;
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource   = new Uri(path, UriKind.Absolute);
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                img.Source = bmp;
                return;
            }
            catch { /* try next */ }
        }
    }

    // ── Progress helpers ──────────────────────────────────────────────────────

    void SetStatus(string status, string detail = "")
    {
        Dispatcher.Invoke(() =>
        {
            StatusText.Text = status;
            DetailText.Text = detail;
        });
    }

    void SetProgress(double fraction)
    {
        Dispatcher.Invoke(() =>
        {
            double target = ActualWidth * Math.Clamp(fraction, 0, 1);
            var anim = new DoubleAnimation(target, TimeSpan.FromMilliseconds(300));
            ProgressFill.BeginAnimation(WidthProperty, anim);
        });
    }

    // ── Background steps ──────────────────────────────────────────────────────

    async Task RunAsync()
    {
        try
        {
            SetStatus("INITIALIZING ...", "Starting up");
            SetProgress(0.05);
            await Task.Delay(300);

            // Step 1 — check / fetch NVIDIA files
            SetStatus("INITIALIZING ...", "Checking NVIDIA DLSS files");
            SetProgress(0.15);
            await RunHiddenScriptIfPresent("get-nvidia-sdks.ps1");
            SetProgress(0.40);

            // Step 2 — optional: get AMD FSR if wanted (best-effort, ignore failure)
            SetStatus("INITIALIZING ...", "Checking AMD FSR files");
            await RunHiddenScriptIfPresent("get-amd-fsr.ps1");
            SetProgress(0.60);

            // Step 3 — locate game
            SetStatus("LOADING GAME ...", "Locating game files");
            SetProgress(0.75);
            await Task.Delay(200);

            // Temporary local testing route. The desktop shortcut owns the
            // target executable and arguments until the final engine path is set.
            if (!string.IsNullOrWhiteSpace(TestShortcutPath))
            {
                if (!File.Exists(TestShortcutPath))
                    throw new FileNotFoundException("The configured GTA VI test shortcut was not found.", TestShortcutPath);

                SetStatus("LOADING GAME ...", "Opening test shortcut");
                LaunchShortcut(TestShortcutPath);
                SetProgress(1.0);
                SetStatus("LAUNCHING ...", "Grand Theft Auto VI Opened");
                await Task.Delay(1200);
                Application.Current.Shutdown();
                return;
            }

            if (GameExe == null)
            {
                SetStatus("ERROR", "game_scarlett_master.exe not found. Set RAGE_GAME_DIR.");
                SetProgress(1.0);
                await Task.Delay(4000);
                Application.Current.Shutdown();
                return;
            }

            // Step 4 — launch GrandTheftAutoVI.exe hidden console, game window appears on its own
            SetStatus("LOADING GAME ...", "Launching");
            SetProgress(0.90);
            await Task.Delay(300);

            LaunchGame(GameExe);
            SetProgress(1.0);

            SetStatus("LAUNCHING ...", "");
            await Task.Delay(1500);
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            SetStatus("ERROR", ex.Message);
            SetProgress(1.0);
            await Task.Delay(5000);
            Application.Current.Shutdown();
        }
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    Task RunHiddenScript(string scriptName) =>
        RunHidden("powershell.exe",
            $"-NoProfile -ExecutionPolicy Bypass -File \"{ScriptPath(scriptName)}\"");

    Task RunHiddenScriptIfPresent(string scriptName) =>
        File.Exists(ScriptPath(scriptName)) ? RunHiddenScript(scriptName) : Task.CompletedTask;

    async Task RunHiddenScriptBestEffort(string scriptName)
    {
        try { await RunHiddenScript(scriptName); }
        catch { /* optional step */ }
    }

    static async Task RunHidden(string exe, string args)
    {
        var psi = new ProcessStartInfo(exe, args)
        {
            CreateNoWindow  = true,
            WindowStyle     = ProcessWindowStyle.Hidden,
            UseShellExecute = false,
        };
        using var proc = Process.Start(psi) ?? throw new Exception($"Could not start {exe}");
        await proc.WaitForExitAsync();
    }

    static void LaunchGame(string gameExe)
    {
        var gta6Exe = EngineExe;
        if (gta6Exe == null) throw new Exception("GrandTheftAutoVI.exe not found beside loader.");

        var psi = new ProcessStartInfo(gta6Exe)
        {
            CreateNoWindow   = false,
            WindowStyle      = ProcessWindowStyle.Normal,
            UseShellExecute  = false,
            WorkingDirectory = Path.GetDirectoryName(gta6Exe)!,
        };
        psi.ArgumentList.Add("play");
        psi.ArgumentList.Add(gameExe);
        // Set env var so forks that read RAGE_GAME_DIR instead of parsing args also work
        psi.EnvironmentVariables["RAGE_GAME_DIR"] = Path.GetDirectoryName(gameExe)!;
        Process.Start(psi);
    }

    static void LaunchShortcut(string shortcutPath)
    {
        var psi = new ProcessStartInfo
        {
            FileName = Path.GetFullPath(shortcutPath),
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(shortcutPath))!,
            UseShellExecute = true
        };
        _ = Process.Start(psi) ?? throw new InvalidOperationException("Windows could not open the GTA VI test shortcut.");
    }

    static string ScriptPath(string name) =>
        Path.Combine(RepoRoot, "scripts", name);

    static string? FindGta6Exe()
    {
        var explicitEngine = GetArgumentValue("--engine");
        if (!string.IsNullOrWhiteSpace(explicitEngine) && File.Exists(explicitEngine))
            return Path.GetFullPath(explicitEngine);

        // Look beside this loader first, then in the repo's target\release
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "GrandTheftAutoVI.exe"),
            Path.Combine(RepoRoot, "target", "release", "GrandTheftAutoVI.exe"),
            Path.Combine(RepoRoot, "..", "Grand Theft Auto VI", "target", "release", "GrandTheftAutoVI.exe"),
        };
        foreach (var c in candidates)
            if (File.Exists(c)) return Path.GetFullPath(c);
        return null;
    }

    static string? FindGameExe()
    {
        var explicitGame = GetArgumentValue("--game");
        var explicitGameDir = GetArgumentValue("--game-dir");
        var explicitResult = FindGameExeAtPath(explicitGame) ?? FindGameExeAtPath(explicitGameDir);
        if (explicitResult is not null) return explicitResult;

        // Resolve the loader's launch directory before searching other drives.
        // This supports portable layouts where the game folder sits beside the
        // launcher/loader or one directory below it.
        foreach (var startDirectory in new[]
        {
            Environment.CurrentDirectory,
            AppContext.BaseDirectory,
            Path.GetDirectoryName(AppContext.BaseDirectory)
        }.Where(path => !string.IsNullOrWhiteSpace(path)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var found = FindGameExeUnderDirectory(startDirectory!, maxDepth: 2);
            if (found is not null) return found;
        }

        // Environment override (may be a folder or the executable itself).
        var envDir = Environment.GetEnvironmentVariable("RAGE_GAME_DIR");
        if (!string.IsNullOrEmpty(envDir))
        {
            var found = FindGameExeAtPath(envDir);
            if (found is not null) return found;
        }

        // Final fallback: check the known portable dump-folder layouts on drives.
        var names = new[] { "GTA6.Xbox.v1.0.2.1-CYBERLEEK", "GTAVI.Xbox.v1.0.2.1" };
        foreach (var drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable) continue;
            try
            {
                foreach (var name in names)
                {
                    var candidate = Path.Combine(drive.RootDirectory.FullName, name, "game_scarlett_master.exe");
                    if (File.Exists(candidate)) return Path.GetFullPath(candidate);
                }
            }
            catch { /* drive not ready */ }
        }
        return null;
    }

    static string? FindGameExeAtPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try
        {
            var fullPath = Path.GetFullPath(path);
            if (File.Exists(fullPath))
                return string.Equals(Path.GetFileName(fullPath), "game_scarlett_master.exe", StringComparison.OrdinalIgnoreCase)
                    ? fullPath
                    : null;

            var candidate = Path.Combine(fullPath, "game_scarlett_master.exe");
            return File.Exists(candidate) ? Path.GetFullPath(candidate) : null;
        }
        catch { return null; }
    }

    static string? FindGameExeUnderDirectory(string root, int maxDepth)
    {
        var pending = new Stack<(string Path, int Depth)>();
        pending.Push((Path.GetFullPath(root), 0));
        while (pending.Count > 0)
        {
            var (directory, depth) = pending.Pop();
            try
            {
                var candidate = Path.Combine(directory, "game_scarlett_master.exe");
                if (File.Exists(candidate)) return Path.GetFullPath(candidate);
                if (depth >= maxDepth) continue;

                foreach (var child in Directory.EnumerateDirectories(directory))
                {
                    try
                    {
                        if ((File.GetAttributes(child) & FileAttributes.ReparsePoint) == 0)
                            pending.Push((child, depth + 1));
                    }
                    catch { /* inaccessible or stale directory */ }
                }
            }
            catch { /* inaccessible or stale directory */ }
        }
        return null;
    }

    static string? GetArgumentValue(string name)
    {
        var args = Environment.GetCommandLineArgs();
        for (var i = 1; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                return args[i + 1];
        return null;
    }
}
