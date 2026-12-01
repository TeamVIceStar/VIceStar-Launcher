using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.Text;

namespace RockstarGamesLauncher.Services;

/// <summary>Publishes ViceStar and game activity through Discord's Social SDK runtime.</summary>
public static class DiscordRichPresenceService
{
    private static readonly object Gate = new();
    private static Process? _host;
    private static DateTime _nextHostAttemptUtc;
    private static DateTime _lastSentUtc;
    private static string? _lastPayload;

    public static void RefreshConfiguration()
    {
        lock (Gate)
        {
            StopHost();
            _nextHostAttemptUtc = DateTime.MinValue;
            _lastPayload = null;
            if (LauncherSettings.DiscordRichPresenceEnabled)
                EnsureHost();
        }
    }

    public static void SetActivity(string details, string state, string? smallImageKey = null, string? smallImageText = null)
        => SetActivity(details, state, null, null, smallImageKey, smallImageText, "ViceStar");

    public static void SetActivity(
        string details,
        string state,
        string? largeImageKey,
        string? largeImageText,
        string? smallImageKey,
        string? smallImageText,
        string? activityName = null)
    {
        lock (Gate)
        {
            if (!LauncherSettings.DiscordRichPresenceEnabled)
            {
                StopHost();
                return;
            }

            if (!EnsureHost())
                return;

            var fields = new[]
            {
                "SET", Clean(activityName ?? "ViceStar", 128), Clean(details, 128), Clean(state, 128),
                Clean(largeImageKey, 300), Clean(largeImageText, 128),
                Clean(smallImageKey, 300), Clean(smallImageText, 128)
            };
            var payload = string.Join('\t', fields);
            if (payload == _lastPayload && DateTime.UtcNow - _lastSentUtc < TimeSpan.FromSeconds(LauncherSettings.DiscordRpcUpdateIntervalSeconds))
                return;

            try
            {
                _host!.StandardInput.WriteLine(payload);
                _host.StandardInput.Flush();
                _lastPayload = payload;
                _lastSentUtc = DateTime.UtcNow;
                DevLogService.Info($"Discord Social SDK presence queued: name='{fields[1]}', details='{fields[2]}', state='{fields[3]}'.");
            }
            catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
            {
                DevLogService.Warning($"Discord Social SDK presence update failed: {ex.Message}");
                StopHost();
                _nextHostAttemptUtc = DateTime.UtcNow.AddSeconds(5);
            }
        }
    }

    public static void Shutdown()
    {
        lock (Gate)
            StopHost();
    }

    private static bool EnsureHost()
    {
        if (_host is { HasExited: true } exitedHost)
        {
            DevLogService.Warning($"Discord Social SDK host exited with code {exitedHost.ExitCode}; restarting it.");
            exitedHost.Dispose();
            _host = null;
            _lastPayload = null;
            _nextHostAttemptUtc = DateTime.MinValue;
        }

        if (_host is { HasExited: false })
            return true;

        if (DateTime.UtcNow < _nextHostAttemptUtc)
            return false;

        try
        {
            var hostPath = Path.Combine(AppContext.BaseDirectory, "DiscordPresenceHost.exe");
            if (!File.Exists(hostPath))
            {
                DevLogService.Warning($"Discord Social SDK host is missing: {hostPath}");
                _nextHostAttemptUtc = DateTime.UtcNow.AddSeconds(30);
                return false;
            }

            var startInfo = new ProcessStartInfo(hostPath)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = AppContext.BaseDirectory
            };
            startInfo.ArgumentList.Add(LauncherSettings.DiscordApplicationId);
            _host = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            _host.OutputDataReceived += (_, args) =>
            {
                if (!string.IsNullOrWhiteSpace(args.Data) && args.Data != "UPDATED")
                    DevLogService.Info($"Discord Social SDK: {args.Data}");
            };
            _host.ErrorDataReceived += (_, args) =>
            {
                if (!string.IsNullOrWhiteSpace(args.Data))
                    DevLogService.Warning($"Discord Social SDK: {args.Data}");
            };

            if (!_host.Start())
            {
                _host.Dispose();
                _host = null;
                _nextHostAttemptUtc = DateTime.UtcNow.AddSeconds(10);
                return false;
            }

            _host.BeginOutputReadLine();
            _host.BeginErrorReadLine();
            _nextHostAttemptUtc = DateTime.MaxValue;
            DevLogService.Info("Discord Social SDK host started.");
            return true;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or Win32Exception)
        {
            DevLogService.Warning($"Discord Social SDK host failed to start: {ex.Message}");
            _host?.Dispose();
            _host = null;
            _nextHostAttemptUtc = DateTime.UtcNow.AddSeconds(10);
            return false;
        }
    }

    private static string Clean(string? value, int maximumLength)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var normalized = value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
        return normalized.Length <= maximumLength ? normalized : normalized[..maximumLength];
    }

    private static void StopHost()
    {
        if (_host is null)
            return;

        try
        {
            if (!_host.HasExited)
            {
                try
                {
                    _host.StandardInput.WriteLine("CLEAR");
                    _host.StandardInput.WriteLine("EXIT");
                    _host.StandardInput.Flush();
                    _host.StandardInput.Close();
                }
                catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException) { }

                if (!_host.WaitForExit(700))
                    _host.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or ObjectDisposedException)
        {
            DevLogService.Warning($"Discord Social SDK shutdown reported an error: {ex.Message}");
        }
        finally
        {
            _host.Dispose();
            _host = null;
            _lastPayload = null;
            _lastSentUtc = DateTime.MinValue;
            _nextHostAttemptUtc = DateTime.MinValue;
        }
    }
}
