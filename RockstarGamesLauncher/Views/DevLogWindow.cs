using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using RockstarGamesLauncher.Services;

namespace RockstarGamesLauncher.Views;

public sealed class DevLogWindow : Window
{
    private readonly TextBox _logText;
    private readonly DispatcherTimer _refreshTimer;

    public DevLogWindow()
    {
        Title = "ViceStar Developer Log";
        Width = 900;
        Height = 560;
        MinWidth = 640;
        MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.FromRgb(19, 21, 24));
        Foreground = Brushes.White;

        var root = new DockPanel { Margin = new Thickness(14) };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
        DockPanel.SetDock(header, Dock.Top);

        var title = new TextBlock
        {
            Text = $"Developer log  ·  {DevLogService.LogPath}",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = Brushes.White,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        header.Children.Add(title);

        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var openButton = MakeButton("OPEN LOG FILE");
        openButton.Click += (_, _) => OpenLogFile();
        actions.Children.Add(openButton);
        var refreshButton = MakeButton("REFRESH");
        refreshButton.Margin = new Thickness(8, 0, 0, 0);
        refreshButton.Click += (_, _) => RefreshLog();
        actions.Children.Add(refreshButton);
        var closeButton = MakeButton("CLOSE");
        closeButton.Margin = new Thickness(8, 0, 0, 0);
        closeButton.Click += (_, _) => Close();
        actions.Children.Add(closeButton);
        DockPanel.SetDock(actions, Dock.Right);
        header.Children.Add(actions);
        root.Children.Add(header);

        _logText = new TextBox
        {
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            FontFamily = new FontFamily("Consolas"),
            FontSize = 12,
            Padding = new Thickness(10),
            Background = new SolidColorBrush(Color.FromRgb(9, 10, 12)),
            Foreground = new SolidColorBrush(Color.FromRgb(225, 225, 225)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(55, 58, 62))
        };
        root.Children.Add(_logText);
        Content = root;

        _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _refreshTimer.Tick += (_, _) => RefreshLog();
        Loaded += (_, _) => { RefreshLog(); _refreshTimer.Start(); };
        Closed += (_, _) => _refreshTimer.Stop();
    }

    private static Button MakeButton(string text) => new()
    {
        Content = text,
        MinWidth = 94,
        Padding = new Thickness(12, 7, 12, 7),
        Foreground = Brushes.White,
        Background = new SolidColorBrush(Color.FromRgb(30, 32, 36)),
        BorderBrush = new SolidColorBrush(Color.FromRgb(75, 78, 82)),
        BorderThickness = new Thickness(1),
        Cursor = System.Windows.Input.Cursors.Hand
    };

    private void RefreshLog()
    {
        try
        {
            _logText.Text = File.Exists(DevLogService.LogPath)
                ? File.ReadAllText(DevLogService.LogPath)
                : "No log entries yet. Use the launcher with the ~dev argument, then reproduce the issue.";
            _logText.CaretIndex = _logText.Text.Length;
            _logText.ScrollToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logText.Text = $"Could not read the log file: {ex.Message}";
        }
    }

    private void OpenLogFile()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(DevLogService.LogPath)!);
            if (!File.Exists(DevLogService.LogPath))
                File.WriteAllText(DevLogService.LogPath, "ViceStar developer log\n");
            Process.Start(new ProcessStartInfo(DevLogService.LogPath) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            MessageBox.Show(this, ex.Message, "Could not open log file", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
