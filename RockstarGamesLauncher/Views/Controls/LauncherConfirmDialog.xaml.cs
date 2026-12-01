using System.Windows;

namespace RockstarGamesLauncher.Views.Controls
{
    public partial class LauncherConfirmDialog : Window
    {
        public LauncherConfirmDialog(string title, string message, string confirmText, bool isDestructive = false)
        {
            InitializeComponent();
            DialogTitle.Text = title;
            DialogMessage.Text = message;
            ConfirmButton.Content = confirmText;
            ConfirmButton.Background = isDestructive
                ? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(179, 38, 30))
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 171, 0));
            ConfirmButton.Foreground = isDestructive
                ? System.Windows.Media.Brushes.White
                : new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(15, 16, 18));
        }

        private void Confirm_Click(object sender, RoutedEventArgs e) => DialogResult = true;
        private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
