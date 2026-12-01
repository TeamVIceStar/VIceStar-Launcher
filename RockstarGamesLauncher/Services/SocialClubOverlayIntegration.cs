using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace RockstarGamesLauncher.Services;

/// <summary>Shares the selected profile picture between ViceStar and its overlay companion.</summary>
public static class SocialClubOverlayIntegration
{
    private static readonly string OverlayDataDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ViceStar", "SocialClubOverlay");
    private static readonly string OverlayProfilePath = Path.Combine(OverlayDataDirectory, "profile.json");
    private static readonly string LauncherProfileDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "RockstarGamesLauncher");
    private static readonly string LauncherPicturePath = Path.Combine(LauncherProfileDirectory, "profile.png");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    /// <summary>The overlay profile is the shared source of truth for Discord activity sharing.</summary>
    public static bool GetDiscordRpcEnabled()
    {
        try
        {
            var profile = ReadProfile() ?? new JsonObject();
            if (profile["DiscordRpcSettingLinked"]?.GetValue<bool>() == true &&
                profile["DiscordRpcEnabled"] is JsonValue linkedValue && linkedValue.TryGetValue<bool>(out var linkedEnabled))
                return linkedEnabled;

            // Migrate the launcher's existing preference once, then keep the
            // overlay profile authoritative for both settings surfaces.
            bool legacyValue = LauncherSettings.GetString("discordRichPresenceEnabled") is not null
                ? LauncherSettings.GetBoolean("discordRichPresenceEnabled")
                : profile["DiscordRpcEnabled"]?.GetValue<bool>() ?? true;
            profile["DiscordRpcEnabled"] = legacyValue;
            profile["DiscordRpcSettingLinked"] = true;
            WriteProfile(profile);
            return legacyValue;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return LauncherSettings.GetBoolean("discordRichPresenceEnabled");
        }
    }

    public static int GetDiscordRpcUpdateIntervalSeconds()
    {
        try
        {
            int value = ReadProfile()?["DiscordRpcUpdateIntervalSeconds"]?.GetValue<int>() ?? 5;
            return Math.Clamp(value, 1, 20);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidOperationException or FormatException)
        {
            return 5;
        }
    }

    public static void SetDiscordRpcEnabled(bool enabled)
    {
        try
        {
            var profile = ReadProfile() ?? new JsonObject();
            profile["DiscordRpcEnabled"] = enabled;
            profile["DiscordRpcSettingLinked"] = true;
            WriteProfile(profile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            DevLogService.Error("Could not save the Discord sharing preference to the overlay profile.", ex);
        }
    }

    public static void ReconcileProfilePicture()
    {
        try
        {
            if (!File.Exists(LauncherPicturePath))
                return;

            var profile = ReadProfile();
            var launcherUpdated = File.GetLastWriteTimeUtc(LauncherPicturePath);
            if (profile is null || launcherUpdated >= ReadTimestamp(profile).UtcDateTime)
                SyncLauncherPictureToOverlay(LauncherPicturePath, launcherUpdated);
            else
                SyncOverlayPictureToLauncher(profile, ReadTimestamp(profile));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            DevLogService.Error("Could not reconcile the shared overlay profile picture.", ex);
        }
    }

    public static void SyncLauncherPictureToOverlay(string launcherPicturePath, DateTime? updatedUtc = null)
    {
        try
        {
            if (!File.Exists(launcherPicturePath))
                return;

            Directory.CreateDirectory(Path.Combine(OverlayDataDirectory, "Avatars", "Custom"));
            var sharedPicturePath = Path.Combine(OverlayDataDirectory, "Avatars", "Custom", "launcher-profile.png");
            File.Copy(launcherPicturePath, sharedPicturePath, overwrite: true);
            var timestamp = updatedUtc ?? File.GetLastWriteTimeUtc(launcherPicturePath);
            File.SetLastWriteTimeUtc(sharedPicturePath, timestamp);

            var profile = ReadProfile() ?? new JsonObject();
            profile["AvatarCategory"] = "Custom";
            profile["CustomAvatarPath"] = sharedPicturePath;
            profile["SelectedAvatarFile"] = null;
            profile["Avatar"] = 0;
            profile["AvatarUpdatedUtc"] = new DateTimeOffset(timestamp, TimeSpan.Zero);
            WriteProfile(profile);
            DevLogService.Info("Shared the launcher profile picture with the Social Club overlay.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            DevLogService.Error("Could not sync the launcher profile picture to the Social Club overlay.", ex);
        }
    }

    public static void SyncOverlayProfilePictureToLauncher()
    {
        try
        {
            var profile = ReadProfile();
            if (profile is null)
                return;
            var updated = ReadTimestamp(profile);
            if (updated == DateTimeOffset.MinValue || updated.UtcDateTime <= File.GetLastWriteTimeUtc(LauncherPicturePath))
                return;
            SyncOverlayPictureToLauncher(profile, updated);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            DevLogService.Error("Could not sync the Social Club overlay profile picture to the launcher.", ex);
        }
    }

    private static void SyncOverlayPictureToLauncher(JsonObject profile, DateTimeOffset updated)
    {
        var category = profile["AvatarCategory"]?.GetValue<string>();
        var sourcePath = string.Equals(category, "Custom", StringComparison.OrdinalIgnoreCase)
            ? profile["CustomAvatarPath"]?.GetValue<string>()
            : profile["SelectedAvatarFile"]?.GetValue<string>();
        if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
            return;

        Directory.CreateDirectory(LauncherProfileDirectory);
        var temporaryPath = LauncherPicturePath + ".tmp";
        using (var image = System.Drawing.Image.FromFile(sourcePath))
            image.Save(temporaryPath, System.Drawing.Imaging.ImageFormat.Png);
        File.Move(temporaryPath, LauncherPicturePath, overwrite: true);
        File.SetLastWriteTimeUtc(LauncherPicturePath, updated.UtcDateTime);
        LauncherSettings.SetString("profilePicture", "profile.png");
        DevLogService.Info("Updated the launcher profile picture from the Social Club overlay.");
    }

    private static JsonObject? ReadProfile()
    {
        if (!File.Exists(OverlayProfilePath))
            return null;
        return JsonNode.Parse(File.ReadAllText(OverlayProfilePath)) as JsonObject;
    }

    private static DateTimeOffset ReadTimestamp(JsonObject profile)
    {
        var value = profile["AvatarUpdatedUtc"]?.ToString();
        return DateTimeOffset.TryParse(value, out var timestamp) ? timestamp : DateTimeOffset.MinValue;
    }

    private static void WriteProfile(JsonObject profile)
    {
        Directory.CreateDirectory(OverlayDataDirectory);
        var temporaryPath = OverlayProfilePath + ".tmp";
        File.WriteAllText(temporaryPath, profile.ToJsonString(JsonOptions));
        File.Move(temporaryPath, OverlayProfilePath, overwrite: true);
    }
}
