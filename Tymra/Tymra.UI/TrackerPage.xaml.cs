using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using Tymra.Core;

namespace Tymra.UI
{
    public sealed partial class TrackerPage : Page
    {
        private readonly DispatcherTimer _uiTimer;
        private readonly DispatcherTimer _windowTrackerTimer;
        private readonly Win32WindowTracker _windowTracker;
        private TaskMappingResult? _lastMapping;
        private FlowOverlayWindow? _overlayWindow;

        public TrackerPage()
        {
            this.InitializeComponent();

            _windowTracker = new Win32WindowTracker();

            _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _uiTimer.Tick += UiTimer_Tick;

            _windowTrackerTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _windowTrackerTimer.Tick += WindowTrackerTimer_Tick;
            _windowTrackerTimer.Start();
        }

        private void OverlayButton_Click(object sender, RoutedEventArgs e)
        {
            if (_overlayWindow == null)
            {
                _overlayWindow = new FlowOverlayWindow();
                _overlayWindow.Closed += (s, args) => _overlayWindow = null;
                _overlayWindow.Activate();
            }
            else
            {
                _overlayWindow.Activate();
            }
        }

        private void WindowTrackerTimer_Tick(object? sender, object e)
        {
            var info = _windowTracker.GetActiveWindow();
            if (info != null)
            {
                _lastMapping = HeuristicTaskMapper.Map(info);
                ActiveWindowText.Text = $"Active App: {info.ProcessName} ({info.WindowTitle})";
                MappedTaskText.Text = $"Auto-Tag: Project '{_lastMapping.ProjectName}' | Task '{_lastMapping.TaskName}'";
            }
            else
            {
                ActiveWindowText.Text = "Active App: System / Idle";
                MappedTaskText.Text = "Auto-Tag: None";
            }
        }

        private void UseAutoTagButton_Click(object sender, RoutedEventArgs e)
        {
            if (_lastMapping != null)
            {
                ProjectInput.Text = _lastMapping.ProjectName;
                TaskInput.Text = _lastMapping.TaskName;
            }
        }

        private void UiTimer_Tick(object? sender, object e)
        {
            var manager = MainWindow.Current?.TimerManager;
            if (manager != null && manager.IsRunning)
            {
                TimeSpan elapsed = manager.GetElapsedDuration();
                TimerDisplay.Text = elapsed.ToString(@"hh\:mm\:ss");
            }
        }

        private void StartStopButton_Click(object sender, RoutedEventArgs e)
        {
            var manager = MainWindow.Current?.TimerManager;
            if (manager == null) return;

            if (!manager.IsRunning)
            {
                string project = string.IsNullOrWhiteSpace(ProjectInput.Text) ? "General" : ProjectInput.Text;
                string task = string.IsNullOrWhiteSpace(TaskInput.Text) ? "Active Session" : TaskInput.Text;
                double rate = double.IsNaN(RateInput.Value) ? 0.0 : RateInput.Value;

                manager.Start(project, task, rate, true);
                StartStopButton.Content = "Stop Session";
                ActiveTaskText.Text = $"Active: {project} - {task}";
                _uiTimer.Start();
            }
            else
            {
                manager.Stop();
                _uiTimer.Stop();
                StartStopButton.Content = "Start Session";
                ActiveTaskText.Text = "Session Saved to Local Database";
                TimerDisplay.Text = "00:00:00";
            }
        }
    }
}