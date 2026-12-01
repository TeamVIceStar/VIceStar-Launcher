using System.Text.Json.Serialization;

using System.ComponentModel;
using System.Windows.Media.Imaging;
using RockstarGamesLauncher.Services;

namespace RockstarGamesLauncher.Models
{
    public class GameModel : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler? PropertyChanged;

        [JsonPropertyName("name")]
        public string? Name { get; set; }
        
        [JsonPropertyName("slug")]
        public string? Slug {  get; set; }
        
        [JsonPropertyName("icon")]
        public string? Icon { get; set; }
        
        [JsonPropertyName("logo")]
        public string? Logo { get; set; }

        [JsonPropertyName("bg_image")]
        public string? BackgroundImage{ get; set; }

        public BitmapSource? IconSource => LauncherAssetCache.GetImage(Icon);
        public BitmapSource? LogoSource => LauncherAssetCache.GetImage(Logo);
        public BitmapSource? BackgroundSource => LauncherAssetCache.GetImage(BackgroundImage);

        [JsonPropertyName("feed")]
        public List<Post>? Feed { get; set; }

        [JsonPropertyName("luatools_app_id")]
        public uint LuaToolsAppId { get; set; }

        public void NotifyAssetsLoaded()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IconSource)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LogoSource)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BackgroundSource)));
            foreach (var post in Feed ?? [])
                post.NotifyImageLoaded();
        }

        public class Post : INotifyPropertyChanged
        {
            public event PropertyChangedEventHandler? PropertyChanged;

            public Post() => LocalizationManager.LanguageChanged += (_, _) =>
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(LocalizedTitle)));

            [JsonPropertyName("title")]
            public string? Title { get; set; }

            public string LocalizedTitle => LocalizationManager.Translate(Title ?? string.Empty);

            public BitmapSource? ImageSource => LauncherAssetCache.GetImage(Image);

            public void NotifyImageLoaded() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ImageSource)));

            [JsonPropertyName("image")]
            public Uri? Image { get; set; }

            [JsonPropertyName("link")]
            public Uri? Link { get; set; }
        }
    }
}
