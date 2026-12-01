using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Diagnostics;

namespace RockstarGamesLauncher.Services;

public static class DevLogService
{
    private static readonly object Gate = new();
    private static bool _initialized;

    public static bool IsEnabled { get; private set; }
    public static string LogPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ViceStarLauncher", "logs", "launcher.log");

    public static void Initialize(IEnumerable<string> arguments)
    {
        IsEnabled = arguments.Any(argument =>
            string.Equals(argument, "~dev", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(argument, "--dev", StringComparison.OrdinalIgnoreCase));

        if (_initialized)
            return;
        _initialized = true;

        if (!IsEnabled)
            return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
            PresentationTraceSources.DataBindingSource.Listeners.Add(new WpfBindingLogListener());
            Write("INFO", "Developer logging enabled.");
            Write("INFO", $"Log file: {LogPath}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Could not initialize ViceStar dev log: {ex}");
        }
    }

    public static void Info(string message) => Write("INFO", message);
    public static void Warning(string message) => Write("WARN", message);
    public static void Error(string message, Exception? exception = null) =>
        Write("ERROR", exception is null ? message : $"{message}{Environment.NewLine}{exception}");

    private static void Write(string level, string message)
    {
        if (!IsEnabled && level != "ERROR")
            return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            lock (Gate)
                File.AppendAllText(LogPath, $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss.fff zzz}] [{level}] {message}{Environment.NewLine}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Could not write ViceStar log: {ex}");
        }
    }

    private sealed class WpfBindingLogListener : TraceListener
    {
        public override void Write(string? message)
        {
            if (!string.IsNullOrWhiteSpace(message))
                DevLogService.Warning($"WPF binding: {message.Trim()}");
        }

        public override void WriteLine(string? message) => Write(message);
    }
}
