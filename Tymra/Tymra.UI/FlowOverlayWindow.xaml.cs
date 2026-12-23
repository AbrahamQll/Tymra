using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using System;
using System.IO;
using Tymra.Core;

namespace Tymra.UI
{
    public sealed partial class FlowOverlayWindow : Window
    {
        private readonly DispatcherTimer _timer;
        private readonly WorkTrackingRepository _repository;

        public FlowOverlayWindow()
        {
            this.InitializeComponent();

            this.SystemBackdrop = new MicaBackdrop();

            _repository = MainWindow.Current?.WorkRepository ?? new WorkTrackingRepository(App.DatabasePath);

            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
            var windowId = Microsoft.UI.Win32Interop.GetWindowIdFromWindow(hwnd);
            var appWindow = Microsoft.UI.Windowing.AppWindow.GetFromWindowId(windowId);
            appWindow.Resize(new Windows.Graphics.SizeInt32(280, 140));

            if (appWindow.Presenter is Microsoft.UI.Windowing.OverlappedPresenter presenter)
            {
                presenter.IsAlwaysOnTop = true;
                presenter.IsResizable = false;
            }

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += Timer_Tick;
            _timer.Start();

            this.Closed += (_, _) => _timer.Stop();
        }

        private void Timer_Tick(object? sender, object e)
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
    }
}