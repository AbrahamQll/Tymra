using Microsoft.UI.Xaml.Controls;
using System;

namespace Tymra.UI
{
    public sealed partial class SettingsPage : Page
    {
        private bool _isInitializing = true;

        public SettingsPage()
        {
            this.InitializeComponent();
            LoadSavedSettings();
        }

        private void LoadSavedSettings()
        {
            var repo = MainWindow.Current?.SettingsRepository;
            if (repo != null)
            {
                int savedTheme = repo.GetIntSetting("SelectedThemeIndex", 0);
                int savedColorMode = repo.GetIntSetting("SelectedColorMode", 0);

                ThemeComboBox.SelectedIndex = Math.Clamp(savedTheme, 0, ThemeComboBox.Items.Count - 1);
                ColorModeComboBox.SelectedIndex = Math.Clamp(savedColorMode, 0, ColorModeComboBox.Items.Count - 1);
            }
            else
            {
                ThemeComboBox.SelectedIndex = 0;
                ColorModeComboBox.SelectedIndex = 0;
            }

            _isInitializing = false;
        }

        private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || MainWindow.Current == null) return;

            int themeIndex = ThemeComboBox.SelectedIndex;
            int colorModeIndex = ColorModeComboBox.SelectedIndex;

            MainWindow.Current.SettingsRepository.SetIntSetting("SelectedThemeIndex", themeIndex);
            MainWindow.Current.ApplyTheme(themeIndex, colorModeIndex);
        }

        private void ColorModeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || MainWindow.Current == null) return;

            int themeIndex = ThemeComboBox.SelectedIndex;
            int colorModeIndex = ColorModeComboBox.SelectedIndex;

            MainWindow.Current.SettingsRepository.SetIntSetting("SelectedColorMode", colorModeIndex);
            MainWindow.Current.ApplyTheme(themeIndex, colorModeIndex);
        }
    }
}