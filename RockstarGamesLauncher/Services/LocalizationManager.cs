using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using System.Windows.Threading;

namespace RockstarGamesLauncher.Services
{
    public sealed record LanguageOption(string Code, string DisplayName);

    public static class LocalizationManager
    {
        private static readonly LanguageOption[] Options =
        [
            new("de", "Deutsch"), new("en", "English"), new("es", "Español"),
            new("es-419", "Español Latinoamérica"), new("fr", "Français"),
            new("it", "Italiano"), new("ja", "日本語"), new("ko", "한국어"),
            new("pl", "Polski"), new("pt-BR", "Português"), new("ru", "Русский"),
            new("zh-CN", "中文 (简体)"), new("zh-TW", "中文 (繁體)")
        ];

        private static readonly Dictionary<string, string> EnglishDefaults = new(StringComparer.Ordinal)
        {
            ["GAMES"] = "GAMES", ["SETTINGS"] = "SETTINGS", ["General"] = "General",
            ["Installed"] = "Installed", ["SecuroServ"] = "SecuroServ", ["Patches"] = "Patches", ["Legal"] = "Legal",
            ["Language"] = "Language", ["Load when computer starts"] = "Load when computer starts",
            ["Load the Rockstar Games Launcher when you start your computer"] = "Load ViceStar when you start your computer",
            ["Hibernate when running a game"] = "Hibernate when running a game",
            ["When selected, the Rockstar Games Launcher will hibernate in the background whilst a game is running"] = "When selected, ViceStar will minimize to the taskbar while a game is running",
            ["Minimize on close"] = "Minimize on close",
            ["Send the Rockstar Games Launcher to the system tray when closing the active window"] = "Send ViceStar to the system tray when you close the window",
            ["Discord Rich Presence"] = "Discord Rich Presence",
            ["Share your current game activity on Discord while a supported game is running."] = "Share your current game activity on Discord while a supported game is running.",
            ["Scan PC for supported installs"] = "Scan PC for supported installs",
            ["Scan your computer for supported games and add detected installs to your library."] = "Scan your computer for supported games and add detected installs to your library.",
            ["Select each game’s install folder. The launcher will use it when detected games are opened."] = "Select each game’s install folder. The launcher will use it when detected games are opened.",
            ["SELECT FOLDER"] = "SELECT FOLDER", ["SCAN NOW"] = "SCAN NOW", ["PLAY NOW"] = "PLAY NOW", ["BUY NOW"] = "BUY NOW", ["INJECT STEAM"] = "INJECT STEAM",
            ["Steam install folder"] = "Steam install folder", ["SecuroServ Discord OAuth"] = "SecuroServ Discord OAuth",
            ["Game Settings"] = "Game Settings", ["GAME SETTINGS"] = "GAME SETTINGS",
            ["Rockstar Launcher fix"] = "Rockstar Launcher fix", ["Disable update for title"] = "Disable update for title",
            ["Manage your key at"] = "Manage your key at",
            ["Hubcap API Key..."] = "Hubcap API Key...", ["Ryuu API Key..."] = "Ryuu API Key...",
            ["Not currently logged in. Log in to your SecuroServ account to download from its available manifest sources."] = "Not currently logged in. Log in to your SecuroServ account to download from its available manifest sources.",
            ["LOGIN"] = "LOGIN", ["LOGOUT"] = "LOGOUT", ["ViceStar library"] = "ViceStar library",
            ["UNINSTALL"] = "UNINSTALL", ["UNINSTALL SECUROSERV"] = "UNINSTALL SECUROSERV",
            ["Terms of Service"] = "Terms of Service", ["Privacy Policy"] = "Privacy Policy",
            ["End User License Agreement"] = "End User License Agreement", ["Third-Party Licenses"] = "Third-Party Licenses",
            ["Manifest settings"] = "Manifest settings", ["MANUAL"] = "MANUAL", ["AUTOMATIC"] = "AUTOMATIC",
            ["DEPOT ID"] = "DEPOT ID", ["MANIFEST GID"] = "MANIFEST GID", ["ENABLED"] = "ENABLED",
            ["No manifest entries found"] = "No manifest entries found", ["USE LATEST VERSION"] = "USE LATEST VERSION",
            ["OPEN STEAMDB"] = "OPEN STEAMDB", ["APPLY CHANGES"] = "APPLY CHANGES", ["CANCEL"] = "CANCEL",
            ["Community patches and compatibility options. These WIP switches are UI placeholders and do not currently modify game files."] = "Community patches and compatibility options. These WIP switches are UI placeholders and do not currently modify game files.",
            ["Not selected"] = "Not selected", ["Now available"] = "Now available", ["NOT DETECTED"] = "NOT DETECTED",
            ["Open"] = "Open", ["Exit"] = "Exit",
            ["Choose the folder containing this game. Automatic detection is also enabled."] = "Choose the folder containing this game. Automatic detection is also enabled.",
            ["Choose your Steam installation folder for SecuroServ configuration."] = "Choose your Steam installation folder for SecuroServ configuration.",
            ["No ViceStar-managed games found in the selected Steam folder."] = "No ViceStar-managed games found in the selected Steam folder.",
            ["{0} Lua game managed by ViceStar."] = "{0} Lua game managed by ViceStar.",
            ["{0} Lua games managed by ViceStar."] = "{0} Lua games managed by ViceStar.",
            ["Logged in as {0}"] = "Logged in as {0}", ["Discord user"] = "Discord user",
            ["Not currently Logged in, Login to your SecuroServ account to download from its available manifest sources."] = "Not currently logged in. Log in to your SecuroServ account to download from its available manifest sources.",
            ["Scanning the selected Steam folder…"] = "Scanning the selected Steam folder…",
            ["Remove all ViceStar-managed Lua packages from the selected Steam folder."] = "Remove all ViceStar-managed Lua packages from the selected Steam folder.",
            ["Enable 60 FPS Grand Theft Auto VI Patch [WIP]"] = "Enable 60 FPS Grand Theft Auto VI Patch [WIP]",
            ["Enables the community-made 60 FPS patch, which fixes in-game physics and speed for a full 60 FPS playable experience."] = "Enables the community-made 60 FPS patch, which fixes in-game physics and speed for a full 60 FPS playable experience.",
            ["Enable Grand Theft Auto VI LITE [WIP]"] = "Enable Grand Theft Auto VI LITE [WIP]",
            ["LITE turns off shaders and ray tracing, plus other quick workarounds to help the game run on lower-end hardware."] = "LITE turns off shaders and ray tracing, plus other quick workarounds to help the game run on lower-end hardware.",
            ["Disable Shaders [VI, WIP]"] = "Disable Shaders [VI, WIP]", ["Disables shaders in Grand Theft Auto VI."] = "Disables shaders in Grand Theft Auto VI.",
            ["Disable RayTracing [VI, WIP]"] = "Disable RayTracing [VI, WIP]", ["Disables the demanding ray tracing effects in Grand Theft Auto VI."] = "Disables the demanding ray tracing effects in Grand Theft Auto VI.",
            ["Play GTAVI on pc early and easily with ViceStar Launcher"] = "Play GTAVI on pc early and easily with ViceStar Launcher",
            ["60 Fps Patch (WIP), Enable it in settings!"] = "60 Fps Patch (WIP), Enable it in settings!",
            ["Grand Theft Auto VI: Visit the official site"] = "Grand Theft Auto VI: Visit the official site",
            ["Find Out More on the Rockstar Newswire"] = "Find Out More on the Rockstar Newswire",
            ["Grand Theft Auto Trilogy Now Available on Netflix, Ios and Android"] = "Grand Theft Auto Trilogy Now Available on Netflix, Ios and Android",
            ["2X GTA$ and RP on Project Overthrow Missions"] = "2X GTA$ and RP on Project Overthrow Missions",
            ["Get the Galaxy Livery for the Mammoth Avenger"] = "Get the Galaxy Livery for the Mammoth Avenger",
            ["Grand Theft Auto V: Visit the official site"] = "Grand Theft Auto V: Visit the official site",
            ["Grand Theft Auto IV: Visit the official site"] = "Grand Theft Auto IV: Visit the official site",
            ["Paste each depot’s manifest ID from SteamDB to select a specific game build. Leave a row disabled to let Steam update that depot normally."] = "Paste each depot’s manifest ID from SteamDB to select a specific game build. Leave a row disabled to let Steam update that depot normally.",
            ["DEPOT MANIFESTS"] = "DEPOT MANIFESTS", ["LATEST VERSION"] = "LATEST VERSION", ["STEAMDB MANIFEST ID"] = "STEAMDB MANIFEST ID",
            ["App {0}"] = "App {0}"
            ,["ViceStar — TERMS OF SERVICE"] = "ViceStar — TERMS OF SERVICE", ["ViceStar — PRIVACY POLICY"] = "ViceStar — PRIVACY POLICY"
            ,["ViceStar — END USER LICENSE AGREEMENT"] = "ViceStar — END USER LICENSE AGREEMENT", ["ViceStar — THIRD-PARTY LICENSES"] = "ViceStar — THIRD-PARTY LICENSES"
            ,["Effective date: November 26, 2026"] = "Effective date: November 26, 2026", ["Operator: ViceStarTeam"] = "Operator: ViceStarTeam"
            ,["Contact: GitHub Issues for the ViceStar project repository"] = "Contact: GitHub Issues for the ViceStar project repository"
            ,["Privacy contact: GitHub Issues for the ViceStar project repository"] = "Privacy contact: GitHub Issues for the ViceStar project repository"
            ,["Licensor: ViceStarTeam"] = "Licensor: ViceStarTeam", ["Project contact: GitHub Issues for the ViceStar project repository"] = "Project contact: GitHub Issues for the ViceStar project repository"
            ,["1. About these terms"] = "1. About these terms", ["2. What the Launcher does"] = "2. What the Launcher does"
            ,["3. Independent project; no Rockstar affiliation"] = "3. Independent project; no Rockstar affiliation"
            ,["4. No game code, file distribution, or access circumvention"] = "4. No game code, file distribution, or access circumvention"
            ,["5. Your games and local copies"] = "5. Your games and local copies", ["6. Acceptable use"] = "6. Acceptable use"
            ,["7. Third-party services and software"] = "7. Third-party services and software", ["8. Changes, suspension, and availability"] = "8. Changes, suspension, and availability"
            ,["9. Disclaimer and liability"] = "9. Disclaimer and liability", ["10. Governing law and contact"] = "10. Governing law and contact"
            ,["1. Scope"] = "1. Scope", ["2. Information stored locally"] = "2. Information stored locally"
            ,["3. LuaTools sign-in and package requests"] = "3. LuaTools sign-in and package requests", ["4. Other network requests"] = "4. Other network requests"
            ,["5. Retention and choices"] = "5. Retention and choices", ["6. Children and sensitive information"] = "6. Children and sensitive information"
            ,["7. Security and changes"] = "7. Security and changes", ["8. Independence and Rockstar-related content"] = "8. Independence and Rockstar-related content"
            ,["9. Contact"] = "9. Contact", ["1. Agreement"] = "1. Agreement", ["2. License to the Launcher Software"] = "2. License to the Launcher Software"
            ,["3. Intended function and independent status"] = "3. Intended function and independent status", ["4. No game code or circumvention"] = "4. No game code or circumvention"
            ,["5. Your copies and third-party agreements"] = "5. Your copies and third-party agreements", ["6. Restrictions"] = "6. Restrictions"
            ,["7. Ownership and third-party materials"] = "7. Ownership and third-party materials", ["8. Termination"] = "8. Termination"
            ,["9. Warranty disclaimer and liability limits"] = "9. Warranty disclaimer and liability limits"
            ,["NOTICE"] = "NOTICE"
        };

        private static readonly Dictionary<string, Dictionary<string, string>> Translations = LoadTranslations();
        private static readonly List<FrameworkElement> Roots = [];

        public static IReadOnlyList<LanguageOption> Languages => Options;
        public static event EventHandler? LanguageChanged;

        public static void RegisterRoot(FrameworkElement root)
        {
            if (!Roots.Contains(root)) Roots.Add(root);
            ApplySafely(root);
            root.Unloaded += (_, _) => Roots.Remove(root);
        }

        public static string Translate(string english) =>
            Translations.TryGetValue(LauncherSettings.Language, out var map) && map.TryGetValue(english, out var value)
                ? value : english;

        public static void SetLanguage(string code)
        {
            if (!Options.Any(option => option.Code == code)) code = "en";
            if (LauncherSettings.Language.Equals(code, StringComparison.OrdinalIgnoreCase))
            {
                if (LauncherSettings.GetString("language") is null)
                {
                    try { LauncherSettings.SetString("language", code); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        MessageBox.Show($"The language preference could not be saved.\n\n{ex.Message}", "ViceStar", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
                return;
            }
            try { LauncherSettings.SetString("language", code); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                MessageBox.Show($"The language preference could not be saved.\n\n{ex.Message}", "ViceStar", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            foreach (var root in Roots.ToArray())
                root.Dispatcher.BeginInvoke(() => ApplySafely(root), DispatcherPriority.Loaded);
            LanguageChanged?.Invoke(null, EventArgs.Empty);
        }

        public static void Refresh(FrameworkElement? root)
        {
            if (root is not null) root.Dispatcher.BeginInvoke(() => ApplySafely(root), DispatcherPriority.Loaded);
        }

        private static void ApplySafely(DependencyObject root)
        {
            try { Apply(root, new HashSet<DependencyObject>(ReferenceEqualityComparer.Instance)); }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Localization refresh failed: {ex}");
            }
        }

        private static void Apply(DependencyObject node, HashSet<DependencyObject> visited)
        {
            if (!visited.Add(node)) return;
            // Do not replace template-bound text in a Button/Label/TextBlock.
            // WPF TemplateBinding isn't consistently reported by IsDataBound;
            // replacing it freezes dynamic labels (for example PLAY NOW or LOGOUT)
            // at the value they had during the first localization pass.
            bool isTemplatedText = node is FrameworkElement { TemplatedParent: not null } &&
                                   (node is TextBlock || node is Label || node is Button);
            if (!isTemplatedText)
            {
                var original = node.GetValue(OriginalTextProperty) as string;
                if (original is not null)
                {
                    var translated = Translate(original);
                    if (node is TextBlock textBlock) textBlock.Text = translated;
                    else if (node is Label label) label.Content = translated;
                    else if (node is Button button) button.Content = translated;
                    else if (node is ContentControl contentControl && contentControl.Content is string) contentControl.Content = translated;
                }
                else
                {
                    var content = node switch
                    {
                        TextBlock textBlock when !System.Windows.Data.BindingOperations.IsDataBound(textBlock, TextBlock.TextProperty) => textBlock.Text,
                        Label label when !System.Windows.Data.BindingOperations.IsDataBound(label, ContentControl.ContentProperty) => label.Content as string,
                        Button button when !System.Windows.Data.BindingOperations.IsDataBound(button, ContentControl.ContentProperty) => button.Content as string,
                        _ => null
                    };
                    if (content is not null && EnglishDefaults.ContainsKey(content))
                    {
                        node.SetValue(OriginalTextProperty, content);
                        var translated = Translate(content);
                        if (node is TextBlock textBlock) textBlock.Text = translated;
                        else if (node is Label label) label.Content = translated;
                        else if (node is Button button) button.Content = translated;
                    }
                }
            }

            foreach (var child in LogicalTreeHelper.GetChildren(node).OfType<DependencyObject>()) Apply(child, visited);
            if (node is Visual or Visual3D)
                for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Apply(VisualTreeHelper.GetChild(node, i), visited);
        }

        private static readonly DependencyProperty OriginalTextProperty = DependencyProperty.RegisterAttached(
            "OriginalText", typeof(string), typeof(LocalizationManager), new FrameworkPropertyMetadata(null));

        private static Dictionary<string, Dictionary<string, string>> LoadTranslations()
        {
            var result = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
            var folder = Path.Combine(AppContext.BaseDirectory, "Resources", "Languages");
            foreach (var option in Options)
            {
                try
                {
                    var path = Path.Combine(folder, option.Code + ".json");
                    if (File.Exists(path))
                    {
                        var parsed = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
                        if (parsed is not null) result[option.Code] = parsed;
                    }
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
            }
            result["en"] = EnglishDefaults;
            return result;
        }

    }
}
