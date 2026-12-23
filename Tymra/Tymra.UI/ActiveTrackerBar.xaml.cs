using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Tymra.Core;

namespace Tymra.UI
{
    public record ProjectDisplayItem(
        Guid Id,
        string Name,
        string ClientSubtitle,
        string ColorHex,
        decimal HourlyRate,
        bool IsBillable,
        Brush ColorBrush
    );

    public sealed partial class ActiveTrackerBar : UserControl
    {
        private readonly DispatcherTimer _timer;
        private readonly ObservableCollection<ProjectDisplayItem> _projects = new();
        private readonly Win32WindowTracker _windowTracker;
        private WorkTrackingRepository? _repository;
        private long _activeStartUnix;
        private bool _suppressProjectSelectionSideEffects;

        public event Action<bool>? OnTimerStateChanged;

        public bool IsRunning { get; private set; }

        public ActiveTrackerBar()
        {
            this.InitializeComponent();

            ProjectComboBox.ItemsSource = _projects;

            _repository = MainWindow.Current?.WorkRepository;
            _windowTracker = MainWindow.Current?.WindowTracker ?? new Win32WindowTracker();

            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += Timer_Tick;

            this.Loaded += ActiveTrackerBar_Loaded;
            this.Unloaded += ActiveTrackerBar_Unloaded;

            RefreshProjects();
            CheckAndRestoreActiveEntry();
        }

        private void ActiveTrackerBar_Loaded(object sender, RoutedEventArgs e)
        {
            if (MainWindow.Current != null)
            {
                MainWindow.Current.OnActiveEntryExternallyChanged += HandleExternalActiveEntryChange;
            }
            if (IsRunning) _timer.Start();
        }

        private void ActiveTrackerBar_Unloaded(object sender, RoutedEventArgs e)
        {
            if (MainWindow.Current != null)
            {
                MainWindow.Current.OnActiveEntryExternallyChanged -= HandleExternalActiveEntryChange;
            }
            _timer.Stop();
        }

        private void HandleExternalActiveEntryChange()
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                CheckAndRestoreActiveEntry();
                OnTimerStateChanged?.Invoke(IsRunning);
            });
        }

        public void RefreshProjects()
        {
            if (_repository == null) return;

            var currentSelectedId = (ProjectComboBox.SelectedItem as ProjectDisplayItem)?.Id;
            var list = _repository.GetAllProjects();

            _projects.Clear();
            foreach (var p in list)
            {
                var brush = new SolidColorBrush(ColorHelper.ParseHexColor(p.ColorHex));
                string clientText = string.IsNullOrEmpty(p.ClientName) ? "" : $"• {p.ClientName}";
                _projects.Add(new ProjectDisplayItem(p.Id, p.Name, clientText, p.ColorHex, p.HourlyRate, p.IsBillable, brush));
            }

            if (_projects.Count > 0)
            {
                var match = _projects.FirstOrDefault(p => p.Id == currentSelectedId) ?? _projects[0];
                ProjectComboBox.SelectedItem = match;
            }
        }

        public void CheckAndRestoreActiveEntry()
        {
            if (_repository == null) return;

            var active = _repository.GetActiveEntry();
            if (active != null)
            {
                IsRunning = true;
                _activeStartUnix = active.StartTimestampUnix;
                TaskDescriptionInput.Text = active.TaskDescription;

                _suppressProjectSelectionSideEffects = true;
                try
                {
                    if (active.ProjectId.HasValue)
                    {
                        var match = _projects.FirstOrDefault(p => p.Id == active.ProjectId.Value);
                        if (match != null) ProjectComboBox.SelectedItem = match;
                    }
                    // Restore entry's exact billable flag AFTER selecting the project
                    BillableToggle.IsChecked = active.IsBillable;
                }
                finally
                {
                    _suppressProjectSelectionSideEffects = false;
                }

                SetRunningUI(true);
                _timer.Start();
            }
            else
            {
                IsRunning = false;
                SetRunningUI(false);
                TimerDisplayText.Text = "00:00:00";
            }
        }

        public void ResumeEntry(WorkTimeEntry entry)
        {
            if (IsRunning)
            {
                StopTracking();
            }

            TaskDescriptionInput.Text = entry.TaskDescription;

            _suppressProjectSelectionSideEffects = true;
            try
            {
                if (entry.ProjectId.HasValue)
                {
                    var match = _projects.FirstOrDefault(p => p.Id == entry.ProjectId.Value);
                    if (match != null) ProjectComboBox.SelectedItem = match;
                }
                BillableToggle.IsChecked = entry.IsBillable;
            }
            finally
            {
                _suppressProjectSelectionSideEffects = false;
            }

            StartTracking();
        }

        private void StartStopButton_Click(object sender, RoutedEventArgs e)
        {
            if (!IsRunning)
            {
                StartTracking();
            }
            else
            {
                StopTracking();
            }
        }

        private void StartTracking()
        {
            if (_repository == null) return;

            var selectedProject = ProjectComboBox.SelectedItem as ProjectDisplayItem;
            Guid? projId = selectedProject?.Id;
            string projName = selectedProject?.Name ?? "General";
            decimal rate = selectedProject?.HourlyRate ?? 0.0m;
            bool isBillable = BillableToggle.IsChecked == true;
            string taskName = string.IsNullOrWhiteSpace(TaskDescriptionInput.Text) ? "Active Task" : TaskDescriptionInput.Text.Trim();
            _activeStartUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _repository.StartTimeEntry(projId, projName, taskName, rate, isBillable);

            IsRunning = true;
            SetRunningUI(true);
            _timer.Start();

            OnTimerStateChanged?.Invoke(true);
        }

        private void StopTracking()
        {
            if (_repository == null) return;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            _repository.StopActiveEntry(now);

            IsRunning = false;
            _activeStartUnix = 0;
            _timer.Stop();
            SetRunningUI(false);
            TimerDisplayText.Text = "00:00:00";

            OnTimerStateChanged?.Invoke(false);
        }

        private void Timer_Tick(object? sender, object e)
        {
            if (IsRunning && _activeStartUnix > 0)
            {
                long elapsed = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - _activeStartUnix;
                TimeSpan span = TimeSpan.FromSeconds(Math.Max(0, elapsed));
                TimerDisplayText.Text = $"{(int)span.TotalHours:D2}:{span.Minutes:D2}:{span.Seconds:D2}";
            }
            else
            {
                TimerDisplayText.Text = "00:00:00";
            }
        }

        private void SetRunningUI(bool running)
        {
            if (running)
            {
                // Active Red Stop Button
                StartStopButton.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));
                StartStopGlyph.Glyph = "\uE71A"; // Stop square glyph
                TimerDisplayText.Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));
            }
            else
            {
                // Play Accent Button
                StartStopButton.Background = (Brush)Application.Current.Resources["AccentFillColorDefaultBrush"];
                StartStopGlyph.Glyph = "\uE768"; // Play glyph
                TimerDisplayText.Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"];
            }
        }

        private void AutoDetectButton_Click(object sender, RoutedEventArgs e)
        {
            var windowInfo = _windowTracker.GetLastExternalWindow() ?? _windowTracker.GetActiveWindow();
            if (windowInfo != null)
            {
                var mapping = HeuristicTaskMapper.Map(windowInfo);
                TaskDescriptionInput.Text = mapping.TaskName;

                // Match or auto-select project
                var match = _projects.FirstOrDefault(p => p.Name.Equals(mapping.ProjectName, StringComparison.OrdinalIgnoreCase));
                if (match != null)
                {
                    ProjectComboBox.SelectedItem = match;
                }
            }
        }

        private void TaskDescriptionInput_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter && !IsRunning)
            {
                StartTracking();
            }
        }

        private void ProjectComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressProjectSelectionSideEffects) return;
            if (ProjectComboBox.SelectedItem is ProjectDisplayItem selected)
            {
                BillableToggle.IsChecked = selected.IsBillable;
            }
        }

    }
}