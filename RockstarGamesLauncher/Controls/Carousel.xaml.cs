using System.Collections;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace RockstarGamesLauncher.Controls
{
    public partial class Carousel : System.Windows.Controls.UserControl
    {
        #region Dependency properties
        public IEnumerable? Feed
        {
            get { return (IEnumerable?)GetValue(FeedProperty); }
            set { SetValue(FeedProperty, value); }
        }
        public static readonly DependencyProperty FeedProperty =
            DependencyProperty.Register("Feed", typeof(IEnumerable), typeof(Carousel), new PropertyMetadata(null, new PropertyChangedCallback(FeedPropertyChanged)));
        #endregion

        int currentElement = 0;
        int feedItemCount = 0;

        public event Action<int>? PageIndexChanged;
        public event Action<Uri>? InternalLinkRequested;

        //TBD Get this from XAML
        readonly double cardWidth = 250;
        readonly double cardMargin = 10;

        public Carousel()
        {
            InitializeComponent();
        }

        private void NextButtonClick(object sender, RoutedEventArgs e)
        {
            if (currentElement < feedItemCount - 1)
            {
                currentElement++;
                UpdateCarousel();
                PageIndexChanged?.Invoke(currentElement);
            }
        }

        private void PrevButtonClick(object sender, RoutedEventArgs e)
        {
            if (currentElement > 0)
            {
                currentElement--;
                UpdateCarousel();
                PageIndexChanged?.Invoke(currentElement);
            }
        }

        private void OpenFeedPost(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: Uri link })
                return;

            if (!link.IsAbsoluteUri)
            {
                InternalLinkRequested?.Invoke(link);
                return;
            }

            Process.Start(new ProcessStartInfo(link.ToString()) //Open link in browser
            {
                UseShellExecute = true
            });
        }

        private void UpdateCarousel(bool animate = true)
        {
            UpdateNavigationButtons();

            if (Resources["CarouselStoryboard"] is not Storyboard storyboard ||
                storyboard.Children.FirstOrDefault() is not DoubleAnimation animation)
                return;

            animation.Duration = TimeSpan.FromSeconds(animate ? 0.2 : 0);
            QuadraticEase easingFunction = new()
            {
                EasingMode = EasingMode.EaseInOut
            };
            animation.EasingFunction = easingFunction;
            animation.To = -(cardWidth + cardMargin) * currentElement;
            storyboard.Begin();
        }

        private void UpdateNavigationButtons()
        {
            var hasMultipleItems = feedItemCount > 1;
            PrevButton.Visibility = hasMultipleItems && currentElement > 0
                ? Visibility.Visible
                : Visibility.Collapsed;
            NextButton.Visibility = hasMultipleItems && currentElement < feedItemCount - 1
                ? Visibility.Visible
                : Visibility.Collapsed;
        }

        private void Carousel_Loaded(object sender, RoutedEventArgs e)
        {
            RefreshFeedCount();
            UpdateNavigationButtons();
        }

        private void RefreshFeedCount()
        {
            feedItemCount = Feed?.Cast<object>().Count() ?? 0;
            currentElement = Math.Clamp(currentElement, 0, Math.Max(0, feedItemCount - 1));
        }

        private static void FeedPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            Carousel carousel = (Carousel)d;
            carousel.currentElement = 0;
            carousel.feedItemCount = e.NewValue is IEnumerable feed
                ? feed.Cast<object>().Count()
                : 0;
            carousel.UpdateNavigationButtons();
            carousel.PageIndexChanged?.Invoke(0);
            carousel.Dispatcher.BeginInvoke(
                new Action(() => carousel.UpdateCarousel(false)),
                DispatcherPriority.Loaded);
        }
    }
}
