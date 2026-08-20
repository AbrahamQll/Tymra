using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Tymra.UI
{
    public sealed partial class SettingsPage : Page
    {
        public SettingsPage()
        {
            this.InitializeComponent();
            ThemeComboBox.SelectedIndex = 0;
        }

        private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (MainWindow.Current == null) return;

            switch (ThemeComboBox.SelectedIndex)
            {
                case 0:
                    MainWindow.Current.SetBackdropTheme(new MicaBackdrop { Kind = Microsoft.UI.Composition.SystemBackdrops.MicaKind.Base });
                    break;
                case 1:
                    MainWindow.Current.SetBackdropTheme(new MicaBackdrop { Kind = Microsoft.UI.Composition.SystemBackdrops.MicaKind.BaseAlt });
                    break;
                case 2:
                    MainWindow.Current.SetBackdropTheme(new DesktopAcrylicBackdrop());
                    break;
            }
        }
    }
}