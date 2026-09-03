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
        private readonly Win32WindowTracker _windowTracker = new();
        private WorkTrackingRepository? _repository;

        public event Action<bool>? OnTimerStateChanged;

        public bool IsRunning { get; private set; }

        public ActiveTrackerBar()
        {
            this.InitializeComponent();

            ProjectComboBox.ItemsSource = _projects;

            string dbPath = Path.Combine(AppContext.BaseDirectory, "tymra.db");
            _repository = new WorkTrackingRepository(dbPath);

            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _timer.Tick += Timer_Tick;

            RefreshProjects();
            CheckAndRestoreActiveEntry();
        }

        public void RefreshProjects()
        {
            if (_repository == null) return;

            var currentSelectedId = (ProjectComboBox.SelectedItem as ProjectDisplayItem)?.Id;
            var list = _repository.GetAllProjects();

            _projects.Clear();
            foreach (var p in list)
            {
                var brush = new SolidColorBrush(ParseHexColor(p.ColorHex));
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
                TaskDescriptionInput.Text = active.TaskDescription;
                BillableToggle.IsChecked = active.IsBillable;

                if (active.ProjectId.HasValue)
                {
                    var match = _projects.FirstOrDefault(p => p.Id == active.ProjectId.Value);
                    if (match != null) ProjectComboBox.SelectedItem = match;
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
            BillableToggle.IsChecked = entry.IsBillable;

            if (entry.ProjectId.HasValue)
            {
                var match = _projects.FirstOrDefault(p => p.Id == entry.ProjectId.Value);
                if (match != null) ProjectComboBox.SelectedItem = match;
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
            _timer.Stop();
            SetRunningUI(false);
            TimerDisplayText.Text = "00:00:00";

            OnTimerStateChanged?.Invoke(false);
        }

        private void Timer_Tick(object? sender, object e)
        {
            if (_repository == null) return;

            var active = _repository.GetActiveEntry();
            if (active != null)
            {
                TimerDisplayText.Text = active.FormattedDuration;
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
            var windowInfo = _windowTracker.GetActiveWindow();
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
            if (ProjectComboBox.SelectedItem is ProjectDisplayItem selected)
            {
                BillableToggle.IsChecked = selected.IsBillable;
            }
        }

        private static Windows.UI.Color ParseHexColor(string hex)
        {
            hex = hex.Replace("#", "");
            byte a = 255;
            byte r = 0, g = 120, b = 212;

            if (hex.Length == 6)
            {
                r = Convert.ToByte(hex[..2], 16);
                g = Convert.ToByte(hex.Substring(2, 2), 16);
                b = Convert.ToByte(hex.Substring(4, 2), 16);
            }

            return Windows.UI.Color.FromArgb(a, r, g, b);
        }
    }
}