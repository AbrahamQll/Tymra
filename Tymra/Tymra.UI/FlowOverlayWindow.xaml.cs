using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System;

namespace Tymra.UI
{
    public sealed partial class FlowOverlayWindow : Window
    {
        private readonly DispatcherTimer _timer;

        public FlowOverlayWindow()
        {
            this.InitializeComponent();

            this.SystemBackdrop = new MicaBackdrop();

            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
            appWindow.Resize(new Windows.Graphics.SizeInt32(280, 140));

            string iconPath = System.IO.Path.Combine(System.AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (System.IO.File.Exists(iconPath))
            {
                appWindow.SetIcon(iconPath);
            }


            if (appWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
            {
                presenter.IsAlwaysOnTop = true;
                presenter.IsResizable = false;
            }

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _timer.Tick += Timer_Tick;
            _timer.Start();
        }

        private void Timer_Tick(object? sender, object e)
        {
            var manager = MainWindow.Current?.TimerManager;
            if (manager != null && manager.IsRunning)
            {
                OverlayTimerText.Text = manager.GetElapsedDuration().ToString(@"hh\:mm\:ss");
                OverlayTaskText.Text = $"{manager.CurrentProject} - {manager.CurrentTask}";
            }
            else
            {
                OverlayTimerText.Text = "00:00:00";
                OverlayTaskText.Text = "No active session";
            }
        }
    }
}