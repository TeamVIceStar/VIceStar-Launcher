using System.Diagnostics;
using System.Runtime.InteropServices;

namespace SocialClubOverlay;

internal static class NativeOverlayBootstrap
{
    const ushort ImageFileMachineI386 = 0x014c;

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool IsWow64Process2(IntPtr process, out ushort processMachine, out ushort nativeMachine);

    public static Task InjectAsync(int processId, string baseDirectory) => Task.Run(() =>
    {
        try
        {
            using var game = Process.GetProcessById(processId);
            if (!IsWow64Process2(game.Handle, out ushort processMachine, out ushort nativeMachine))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Could not determine game process architecture.");

            bool targetIsX86 = processMachine == ImageFileMachineI386 ||
                               (processMachine == 0 && nativeMachine == ImageFileMachineI386);
            string architecture = targetIsX86 ? "x86" : "x64";
            string nativeDirectory = Path.Combine(baseDirectory, "Native", architecture);
            string injector = Path.Combine(nativeDirectory, "ViceStarOverlayInjector.exe");
            string hook = Path.Combine(nativeDirectory, "ViceStarOverlayHook.dll");
            if (!File.Exists(injector) || !File.Exists(hook))
                throw new FileNotFoundException($"Native overlay files for {architecture} were not packaged.", injector);

            using var process = Process.Start(new ProcessStartInfo(injector)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                ArgumentList = { processId.ToString(System.Globalization.CultureInfo.InvariantCulture), hook }
            }) ?? throw new InvalidOperationException("Could not start the native overlay loader.");
            if (!process.WaitForExit(12000) || process.ExitCode != 0)
                throw new InvalidOperationException($"Native overlay loader failed with exit code {(process.HasExited ? process.ExitCode : -1)} ({architecture}).");
            WriteLog($"Render hook loaded into game PID {processId} ({architecture}).");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not attach the ViceStar render hook to PID {processId}: {ex}");
            WriteLog($"Could not attach render hook to PID {processId}: {ex.Message}");
        }
    });

    static void WriteLog(string message)
    {
        try
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViceStar", "SocialClubOverlay");
            Directory.CreateDirectory(root);
            File.AppendAllText(Path.Combine(root, "hook.log"), $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}");
        }
        catch { }
    }
}
