using System.Text.Json;

namespace SocialClubOverlay;

/// <summary>Publishes the overlay's monitor readings for launcher integrations.</summary>
internal static class MonitorTelemetryPublisher
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViceStar", "Telemetry");
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    internal static void Publish(int processId, MonitorService.Snapshot snapshot)
    {
        if (processId <= 0) return;
        try
        {
            Directory.CreateDirectory(DirectoryPath);
            string path = GetPath(processId);
            string temporaryPath = path + ".tmp";
            var payload = new MonitorTelemetry(
                DateTimeOffset.UtcNow,
                snapshot.Has(0) ? snapshot.Fps : null,
                snapshot.Has(1) ? snapshot.MsPerFrame : null,
                snapshot.Has(3) ? snapshot.CpuPct : null);
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(payload, JsonOptions));
            File.Move(temporaryPath, path, overwrite: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    internal static void Clear(int processId)
    {
        if (processId <= 0) return;
        try { File.Delete(GetPath(processId)); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static string GetPath(int processId) => Path.Combine(DirectoryPath, $"game-{processId}.json");
    private sealed record MonitorTelemetry(DateTimeOffset UpdatedAtUtc, double? Fps, double? FrameTimeMs, double? CpuPercent);
}
