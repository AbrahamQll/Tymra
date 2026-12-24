using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using System.Diagnostics;
using System.IO;

namespace Tymra.UI
{
    public sealed partial class SettingsPage : Page
    {
        private bool _isInitializing = true;
        private bool _isDialogOpen;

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


                // Load Alert Preferences
                bool flashScreen = repo.GetIntSetting("FlashScreenOnAlert", 1) == 1;
                bool notifyMissed = repo.GetIntSetting("NotifyMissedAlerts", 1) == 1;
                int activeGraceSec = repo.GetIntSetting("StartupActiveRingGraceSec", 120);
                int missedGraceSec = repo.GetIntSetting("StartupMissedGraceSec", 1800);

                FlashScreenToggle.IsOn = flashScreen;
                NotifyMissedToggle.IsOn = notifyMissed;

                ActiveGraceComboBox.SelectedIndex = activeGraceSec switch
                {
                    30 => 0,
                    60 => 1,
                    300 => 3,
                    _ => 2 // 120s
                };

                MissedGraceComboBox.SelectedIndex = missedGraceSec switch
                {
                    300 => 0,
                    900 => 1,
                    3600 => 3,
                    _ => 2 // 1800s
                };


                ThemeComboBox.SelectedIndex = Math.Clamp(savedTheme, 0, ThemeComboBox.Items.Count - 1);
                ColorModeComboBox.SelectedIndex = Math.Clamp(savedColorMode, 0, ColorModeComboBox.Items.Count - 1);

                // Load Diagnostic Logging Level (0 = Off, 1 = Error, 2 = Warn, 3 = Info, 4 = Debug, 5 = Trace)
                int savedLogLevel = Math.Clamp(repo.GetIntSetting("DiagnosticLogLevel", (int)LogLevel.Debug), 0, 5);
                AppLogger.CurrentLevel = (LogLevel)savedLogLevel;

                LoggingToggle.IsOn = savedLogLevel > 0;
                LogLevelPanel.Visibility = LoggingToggle.IsOn ? Visibility.Visible : Visibility.Collapsed;

                int comboIndex = Math.Clamp(savedLogLevel - 1, 0, 4);
                LogLevelComboBox.SelectedIndex = comboIndex;
            }
            else
            {
                ThemeComboBox.SelectedIndex = 0;
                ColorModeComboBox.SelectedIndex = 0;
                LoggingToggle.IsOn = true;
                LogLevelComboBox.SelectedIndex = 3; // Default to Level 4 - Debug
            }

            LogPathTextBlock.Text = $"File: {AppLogger.FilePath}";
            UpdateColorModeAvailability(ThemeComboBox.SelectedIndex);
            _isInitializing = false;
        }

        private void UpdateColorModeAvailability(int themeIndex)
        {
            bool forcedTheme = themeIndex is 4 or 5 or 6;
            ColorModeComboBox.IsEnabled = !forcedTheme;
            if (ColorModeOverrideHint != null)
            {
                ColorModeOverrideHint.Visibility = forcedTheme ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void ThemeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || MainWindow.Current == null) return;

            int themeIndex = ThemeComboBox.SelectedIndex;
            int colorModeIndex = ColorModeComboBox.SelectedIndex;

            UpdateColorModeAvailability(themeIndex);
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


        private void FlashScreenToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || MainWindow.Current == null) return;
            MainWindow.Current.SettingsRepository.SetIntSetting("FlashScreenOnAlert", FlashScreenToggle.IsOn ? 1 : 0);
        }

        private void NotifyMissedToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || MainWindow.Current == null) return;
            MainWindow.Current.SettingsRepository.SetIntSetting("NotifyMissedAlerts", NotifyMissedToggle.IsOn ? 1 : 0);
        }

        private void ActiveGraceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || MainWindow.Current == null) return;
            int seconds = ActiveGraceComboBox.SelectedIndex switch
            {
                0 => 30,
                1 => 60,
                3 => 300,
                _ => 120
            };
            MainWindow.Current.SettingsRepository.SetIntSetting("StartupActiveRingGraceSec", seconds);
        }

        private void MissedGraceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || MainWindow.Current == null) return;
            int seconds = MissedGraceComboBox.SelectedIndex switch
            {
                0 => 300,
                1 => 900,
                3 => 3600,
                _ => 1800
            };
            MainWindow.Current.SettingsRepository.SetIntSetting("StartupMissedGraceSec", seconds);
        }

        private void LoggingToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isInitializing || MainWindow.Current == null) return;

            LogLevelPanel.Visibility = LoggingToggle.IsOn ? Visibility.Visible : Visibility.Collapsed;

            LogLevel newLevel = LoggingToggle.IsOn ? (LogLevel)(LogLevelComboBox.SelectedIndex + 1) : LogLevel.Off;
            AppLogger.CurrentLevel = newLevel;
            MainWindow.Current.SettingsRepository.SetIntSetting("DiagnosticLogLevel", (int)newLevel);
            AppLogger.LogInfo("SETTINGS", $"Diagnostic logging toggled. New level: {newLevel}");
        }

        private void LogLevelComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing || MainWindow.Current == null || LogLevelComboBox.SelectedIndex < 0) return;

            if (LoggingToggle.IsOn)
            {
                LogLevel newLevel = (LogLevel)(LogLevelComboBox.SelectedIndex + 1);
                AppLogger.CurrentLevel = newLevel;
                MainWindow.Current.SettingsRepository.SetIntSetting("DiagnosticLogLevel", (int)newLevel);
                var levelLabel = (LogLevelComboBox.SelectedItem as ComboBoxItem)?.Content ?? LogLevelComboBox.SelectedItem;
                AppLogger.LogInfo("SETTINGS", $"Diagnostic verbosity level changed to: {newLevel} ({levelLabel})");
            }
        }

        private async void OpenLogButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (!File.Exists(AppLogger.FilePath))
                {
                    using var stream = new FileStream(AppLogger.FilePath, FileMode.OpenOrCreate, FileAccess.Write, FileShare.ReadWrite);
                    using var writer = new StreamWriter(stream);
                    writer.WriteLine("--- Tymra Diagnostics Log Initialized ---");
                }
                using var proc = Process.Start(new ProcessStartInfo { FileName = AppLogger.FilePath, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                AppLogger.LogError("SETTINGS", $"Failed to open log file: {ex.Message}");
                if (_isDialogOpen || this.XamlRoot == null) return;

                _isDialogOpen = true;
                try
                {
                    var dialog = new ContentDialog
                    {
                        Title = "Could Not Open Log File",
                        Content = ex.Message,
                        CloseButtonText = "OK",
                        XamlRoot = this.XamlRoot
                    };
                    await dialog.ShowAsync();
                }
                catch (Exception dialogEx)
                {
                    AppLogger.LogError("SETTINGS", $"Failed to display log error dialog: {dialogEx.Message}");
                }
                finally
                {
                    _isDialogOpen = false;
                }
            }
        }

        private void ClearLogButton_Click(object sender, RoutedEventArgs e)
        {
            AppLogger.ClearLog();
            AppLogger.LogInfo("SETTINGS", "Log file cleared by user.");
        }
    }
}