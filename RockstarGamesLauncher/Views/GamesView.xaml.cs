using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Data;
using RockstarGamesLauncher.ViewModels;
using RockstarGamesLauncher.Services;

namespace RockstarGamesLauncher.Views
{
    public partial class GamesView : Page
    {
        private bool _sidebarCollapsedForNews;
        private bool _initialContentReadySignaled;
        private EventHandler? _initialVisualReadyHandler;

        public event EventHandler? InitialContentReady;
        public event EventHandler? InitialContentAnimationCompleted;

        public GamesView()
        {
            InitializeComponent();
            DataContext = new GamesViewModel();
            if (DataContext is GamesViewModel viewModel)
            {
                viewModel.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(GamesViewModel.SelectedGameButtonText))
                    {
                        Dispatcher.BeginInvoke(() =>
                        {
                            BindingOperations.GetBindingExpression(PrimaryActionButton, ContentControl.ContentProperty)?.UpdateTarget();
                            if (DevLogService.IsEnabled)
                                DevLogService.Info($"Primary game button rendered content='{PrimaryActionButton.Content}'.");
                        });
                    }
                    else if (args.PropertyName == nameof(GamesViewModel.IsExpanded))
                    {
                        Dispatcher.BeginInvoke(() => AnimateSidebar(viewModel.IsExpanded));
                    }
                };
            }
            NewsCarousel.PageIndexChanged += OnNewsPageIndexChanged;
            NewsCarousel.InternalLinkRequested += HandleInternalNewsLink;
        }

        private void HandleInternalNewsLink(Uri link)
        {
            var route = Uri.UnescapeDataString(link.OriginalString).Trim('/');
            if (!string.Equals(route, "settings/Patches", StringComparison.OrdinalIgnoreCase))
                return;

            if (Window.GetWindow(this)?.DataContext is MainViewModel mainViewModel)
                mainViewModel.NavigateToSettingsPage(3);
        }

        private void OnNewsPageIndexChanged(int pageIndex)
        {
            if (DataContext is not GamesViewModel viewModel)
                return;

            if (pageIndex > 0 && viewModel.IsExpanded)
            {
                _sidebarCollapsedForNews = true;
                viewModel.IsExpanded = false;
            }
            else if (pageIndex == 0 && _sidebarCollapsedForNews)
            {
                _sidebarCollapsedForNews = false;
                viewModel.IsExpanded = true;
            }
        }

        private void GameContent_Loaded(object sender, RoutedEventArgs e)
        {
            if (DataContext is GamesViewModel viewModel)
                viewModel.RefreshSelectedGameInstall();

            if (!_initialContentReadySignaled)
            {
                WaitForInitialVisualsToRender();
                return;
            }

            AnimateGameContent();
        }

        public void AnimateInitialContent() => AnimateGameContent(signalInitialCompletion: true);

        private void WaitForInitialVisualsToRender()
        {
            if (_initialVisualReadyHandler is not null)
                return;

            _initialVisualReadyHandler = (_, _) =>
            {
                if (!GameContent.IsLoaded || GameContent.ActualWidth <= 0 || GameContent.ActualHeight <= 0 ||
                    !PrimaryActionButton.IsLoaded || PrimaryActionButton.ActualWidth <= 0 || PrimaryActionButton.ActualHeight <= 0 ||
                    DataContext is not GamesViewModel viewModel || viewModel.SelectedGame?.LogoSource is null ||
                    viewModel.SelectedGame.BackgroundSource is null)
                    return;

                CompositionTarget.Rendering -= _initialVisualReadyHandler;
                _initialVisualReadyHandler = null;
                if (_initialContentReadySignaled)
                    return;

                _initialContentReadySignaled = true;
                InitialContentReady?.Invoke(this, EventArgs.Empty);
            };

            CompositionTarget.Rendering += _initialVisualReadyHandler;
        }

        public void SignalInitialContentReadyForFallback()
        {
            if (_initialVisualReadyHandler is not null)
            {
                CompositionTarget.Rendering -= _initialVisualReadyHandler;
                _initialVisualReadyHandler = null;
            }

            if (_initialContentReadySignaled)
                return;

            _initialContentReadySignaled = true;
            InitialContentReady?.Invoke(this, EventArgs.Empty);
        }

        private void AnimateSidebar(bool expanded)
        {
            var targetWidth = expanded ? 270d : 110d;
            var currentWidth = Aside.ActualWidth > 0 ? Aside.ActualWidth : (expanded ? 110d : 270d);
            if (Math.Abs(currentWidth - targetWidth) < 0.5)
                return;

            Aside.BeginAnimation(FrameworkElement.WidthProperty, null);
            Aside.BeginAnimation(
                FrameworkElement.WidthProperty,
                new DoubleAnimation(currentWidth, targetWidth, TimeSpan.FromMilliseconds(250))
                {
                    EasingFunction = new ExponentialEase { EasingMode = EasingMode.EaseOut }
                });
        }

        private void GamesList_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (e.RemovedItems.Count > 0 && e.AddedItems.Count > 0 && GameContent.IsLoaded)
                AnimateGameContent();
        }

        private void AnimateGameContent(bool signalInitialCompletion = false)
        {
            GameContent.BeginAnimation(UIElement.OpacityProperty, null);
            GameContent.Opacity = 0;

            var slide = (TranslateTransform)GameContent.RenderTransform;
            slide.BeginAnimation(TranslateTransform.XProperty, null);
            slide.X = 42;

            var duration = TimeSpan.FromMilliseconds(380);
            var easing = new QuadraticEase { EasingMode = EasingMode.EaseOut };

            var fadeIn = new DoubleAnimation(0, 1, duration) { EasingFunction = easing };
            if (signalInitialCompletion)
            {
                fadeIn.Completed += (_, _) => InitialContentAnimationCompleted?.Invoke(this, EventArgs.Empty);
            }

            GameContent.BeginAnimation(UIElement.OpacityProperty, fadeIn);
            slide.BeginAnimation(
                TranslateTransform.XProperty,
                new DoubleAnimation(42, 0, duration) { EasingFunction = easing });
        }
    }
}
