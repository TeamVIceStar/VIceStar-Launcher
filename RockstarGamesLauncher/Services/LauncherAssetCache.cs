using System.Collections.Concurrent;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media.Imaging;
using RockstarGamesLauncher.Models;

namespace RockstarGamesLauncher.Services;

/// <summary>
/// Keeps launcher artwork decoded in memory for the lifetime of the process.
/// Network assets are never written to a disk cache.
/// </summary>
public static class LauncherAssetCache
{
    private static readonly ConcurrentDictionary<string, BitmapSource> Images = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(8) };
    private static readonly string[] BuiltInImages =
    [
        "/Resources/Icons/MinimizeIcon.png", "/Resources/Icons/MaximizeIcon.png", "/Resources/Icons/CloseIcon.png",
        "/Resources/Icons/Sidebar.png", "/Resources/Icons/LeftIcon.png", "/Resources/Icons/RightIcon.png",
        "/Resources/Images/DefaultAvatar.png", "/Resources/Images/GTATrilogyGTAIII.png",
        "/Resources/Images/GTATrilogyViceCity.png", "/Resources/Images/GTATrilogySanAndreas.png"
    ];

    public static async Task PreloadAsync(IEnumerable<GameModel> games)
    {
        var assets = new Dictionary<string, Uri?>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in BuiltInImages)
            assets.TryAdd(source, null);

        foreach (var game in games)
        {
            AddLocal(assets, game.Icon);
            AddLocal(assets, game.Logo);
            AddLocal(assets, game.BackgroundImage);
            foreach (var post in game.Feed ?? [])
                if (post.Image is { IsAbsoluteUri: true } image && (image.Scheme == Uri.UriSchemeHttps || image.Scheme == Uri.UriSchemeHttp))
                    assets.TryAdd(image.AbsoluteUri, image);
        }

        var failed = new ConcurrentBag<string>();
        await Task.WhenAll(assets.Select(async asset =>
        {
            try
            {
                var bitmap = asset.Value is null
                    ? await LoadPackImageAsync(asset.Key)
                    : await LoadRemoteImageAsync(asset.Value);
                if (bitmap is not null)
                    Images[asset.Key] = bitmap;
                else
                    failed.Add(asset.Key);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                failed.Add(asset.Key);
                DevLogService.Warning($"Asset preload skipped '{asset.Key}': {ex.Message}");
            }
        }));

        DevLogService.Info($"Asset preload complete: {Images.Count} decoded in-memory image(s), {failed.Count} unavailable.");
    }

    public static BitmapSource? GetImage(string? source)
    {
        if (string.IsNullOrWhiteSpace(source))
            return null;
        return Images.TryGetValue(source, out var image) ? image : null;
    }

    public static BitmapSource? GetImage(Uri? source) => source is null ? null : GetImage(source.IsAbsoluteUri ? source.AbsoluteUri : source.OriginalString);

    public static void Clear()
    {
        Images.Clear();
        Http.Dispose();
    }

    private static void AddLocal(Dictionary<string, Uri?> assets, string? source)
    {
        if (!string.IsNullOrWhiteSpace(source) && source.StartsWith("/Resources/", StringComparison.OrdinalIgnoreCase))
            assets.TryAdd(source, null);
    }

    private static async Task<BitmapSource?> LoadPackImageAsync(string source)
    {
        var uri = new Uri($"pack://application:,,,{source}", UriKind.Absolute);
        var resource = Application.GetResourceStream(uri);
        if (resource is null)
            return null;

        using (resource.Stream)
        using (var memory = new MemoryStream())
        {
            await resource.Stream.CopyToAsync(memory).ConfigureAwait(false);
            return Decode(memory.ToArray());
        }
    }

    private static async Task<BitmapSource?> LoadRemoteImageAsync(Uri uri)
    {
        var bytes = await Http.GetByteArrayAsync(uri).ConfigureAwait(false);
        return Decode(bytes);
    }

    private static BitmapSource Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var bitmap = new BitmapImage();
        bitmap.BeginInit();
        bitmap.CacheOption = BitmapCacheOption.OnLoad;
        bitmap.CreateOptions = BitmapCreateOptions.PreservePixelFormat;
        bitmap.StreamSource = stream;
        bitmap.EndInit();
        bitmap.Freeze();
        return bitmap;
    }
}
