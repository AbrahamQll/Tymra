using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.IO;
using System.Runtime.InteropServices;
using Tymra.Core;

namespace Tymra.UI
{
    public sealed partial class FlowOverlayWindow : Window
    {
        private const int BaseDipWidth = 280;
        private const int BaseDipHeight = 140;

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        private readonly DispatcherTimer _timer;
        private readonly WorkTrackingRepository _repository;
        private readonly MainWindow? _ownerMainWindow;

        public FlowOverlayWindow()
        {
            this.InitializeComponent();

            _ownerMainWindow = MainWindow.Current;
            AppSettingsRepository settingsRepo;
            if (_ownerMainWindow != null)
            {
                _repository = _ownerMainWindow.WorkRepository;
                settingsRepo = _ownerMainWindow.SettingsRepository;
            }
            else
            {
                DatabaseInitializer.Initialize(App.DatabasePath);
                _repository = new WorkTrackingRepository(App.DatabasePath);
                settingsRepo = new AppSettingsRepository(App.DatabasePath);
            }

            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);

            // Set app icon matching MainWindow
            string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(iconPath))
            {
                appWindow.SetIcon(iconPath);
            }

            // DPI-aware physical pixel sizing (280x140 DIPs scaled by window DPI)
            uint dpi = 96;
            try { dpi = GetDpiForWindow(hwnd); } catch { }
            if (dpi == 0) dpi = 96;
            double scale = dpi / 96.0;
            appWindow.Resize(new Windows.Graphics.SizeInt32(
                (int)Math.Round(BaseDipWidth * scale),
                (int)Math.Round(BaseDipHeight * scale)));

            if (appWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
            {
                presenter.IsAlwaysOnTop = true;
                presenter.IsResizable = false;
            }

            // Apply user's saved theme/backdrop and keep synced with MainWindow
            int savedTheme = _ownerMainWindow?.CurrentThemeIndex ?? settingsRepo.GetIntSetting("SelectedThemeIndex", 0);
            int savedColorMode = _ownerMainWindow?.CurrentColorModeIndex ?? settingsRepo.GetIntSetting("SelectedColorMode", 0);
            ApplyOverlayTheme(savedTheme, savedColorMode);

            if (_ownerMainWindow != null)
            {
                _ownerMainWindow.OnThemeChanged += HandleMainWindowThemeChanged;
            }
            MainWindow.OnMainWindowClosing += HandleMainWindowClosing;

            // Populate immediately so the overlay does not flash placeholder text for the first second
            UpdateOverlayDisplay();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += Timer_Tick;
            _timer.Start();

            this.Closed += FlowOverlayWindow_Closed;
        }

        private void HandleMainWindowThemeChanged(int themeIndex, int colorModeIndex)
        {
            DispatcherQueue?.TryEnqueue(() => ApplyOverlayTheme(themeIndex, colorModeIndex));
        }

        private void HandleMainWindowClosing()
        {
            var dq = DispatcherQueue;
            if (dq != null && !dq.HasThreadAccess)
            {
                dq.TryEnqueue(() =>
                {
                    try { this.Close(); } catch { }
                });
            }
            else
            {
                try { this.Close(); } catch { }
            }
        }

        private void FlowOverlayWindow_Closed(object sender, WindowEventArgs args)
        {
            _timer.Stop();
            MainWindow.OnMainWindowClosing -= HandleMainWindowClosing;
            if (_ownerMainWindow != null)
            {
                _ownerMainWindow.OnThemeChanged -= HandleMainWindowThemeChanged;
            }
        }

        private void ApplyOverlayTheme(int themeIndex, int colorModeIndex)
        {
            var elementTheme = colorModeIndex switch
            {
                1 => ElementTheme.Dark,
                2 => ElementTheme.Light,
                _ => ElementTheme.Default
            };

            if (Content is FrameworkElement rootElement)
            {
                rootElement.RequestedTheme = elementTheme;
            }

            bool isDark = elementTheme switch
            {
                ElementTheme.Dark => true,
                ElementTheme.Light => false,
                _ => (Content is FrameworkElement fe && fe.ActualTheme != ElementTheme.Default)
                    ? fe.ActualTheme == ElementTheme.Dark
                    : Application.Current.RequestedTheme == ApplicationTheme.Dark
            };

            switch (themeIndex)
            {
                case 0:
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
                    break;
                case 1:
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
                    break;
                case 2:
                case 3:
                    this.SystemBackdrop = new DesktopAcrylicBackdrop();
                    break;
                case 4:
                    this.SystemBackdrop = null;
                    if (Content is FrameworkElement oledRoot) oledRoot.RequestedTheme = ElementTheme.Dark;
                    if (Content is Panel oledPanel) oledPanel.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 0, 0));
                    break;
                case 5:
                    this.SystemBackdrop = null;
                    if (Content is FrameworkElement cyberRoot) cyberRoot.RequestedTheme = ElementTheme.Dark;
                    if (Content is Panel cyberPanel) cyberPanel.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 11, 13, 22));
                    break;
                case 6:
                    this.SystemBackdrop = null;
                    if (Content is FrameworkElement studioRoot) studioRoot.RequestedTheme = ElementTheme.Light;
                    if (Content is Panel studioPanel) studioPanel.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 245, 246, 248));
                    break;
                default:
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
                    break;
            }

            if (themeIndex is 0 or 1 or 2 or 3 && Content is Panel backdropPanel)
            {
                backdropPanel.ClearValue(Panel.BackgroundProperty);
            }

            bool effectiveDark = themeIndex is 4 or 5 || (themeIndex != 6 && isDark);
            MainWindow.ApplyTitleBarThemeColors(this.AppWindow.TitleBar, themeIndex, effectiveDark);
        }

        private void Timer_Tick(object? sender, object e)
        {
            UpdateOverlayDisplay();
        }

        private void UpdateOverlayDisplay()
        {
            try
            {
                var active = _repository.GetActiveEntry();
                if (active != null)
                {
                    OverlayTimerText.Text = active.FormattedDuration;
                    OverlayTaskText.Text = $"{active.ProjectName} • {active.TaskDescription}";
                }
                else
                {
                    OverlayTimerText.Text = "00:00:00";
                    OverlayTaskText.Text = "No active session";
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogWarning("FLOW_OVERLAY", $"Failed to poll active entry: {ex.Message}");
            }
        }
    }
}