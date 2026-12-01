using System.IO;
using System.Text.Json;

namespace RockstarGamesLauncher.Services;

public sealed record GameMonitorTelemetry(DateTimeOffset UpdatedAtUtc, double? Fps, double? FrameTimeMs, double? CpuPercent)
{
    // The producer can briefly publish partial/initial counter values. Do not
    // expose those to Discord: FPS and frame time must be positive and finite,
    // while CPU may legitimately be zero but must stay within its percentage range.
    public bool HasMetrics
    {
        get
        {
            if (!IsFiniteInRange(Fps, 0.1, 1000) ||
                !IsFiniteInRange(FrameTimeMs, 0.1, 1000) ||
                !IsFiniteInRange(CpuPercent, 0, 100))
                return false;

            // Frame rate and frame time should approximately describe the same
            // cadence. This wide band allows normal frame pacing variation but
            // rejects mismatched startup/reset counters.
            double cadence = Fps!.Value * FrameTimeMs!.Value;
            return cadence is >= 250 and <= 4000;
        }
    }

    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViceStar", "Telemetry");
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static GameMonitorTelemetry? ReadForProcess(int processId)
    {
        if (processId <= 0) return null;
        try
        {
            string path = Path.Combine(DirectoryPath, $"game-{processId}.json");
            if (!File.Exists(path)) return null;
            var telemetry = JsonSerializer.Deserialize<GameMonitorTelemetry>(File.ReadAllText(path), JsonOptions);
            if (telemetry is null)
                return null;

            var sampleAge = DateTimeOffset.UtcNow - telemetry.UpdatedAtUtc;
            return sampleAge >= TimeSpan.FromSeconds(-2) && sampleAge <= TimeSpan.FromSeconds(8)
                ? telemetry
                : null;
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
        catch (JsonException) { return null; }
    }

    public string ToDiscordState()
    {
        string fps = Fps is > 0 ? $"{Fps.Value:0}" : "—";
        string frameTime = FrameTimeMs is > 0 ? $"{FrameTimeMs.Value:0.0}" : "—";
        string cpu = CpuPercent is >= 0 ? $"{CpuPercent.Value:0}" : "—";
        return $"{fps} FPS | {frameTime} ms | CPU {cpu}%";
    }

    private static bool IsFiniteInRange(double? value, double minimum, double maximum) =>
        value is double number && double.IsFinite(number) && number >= minimum && number <= maximum;
}
