using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using Tymra.Core;

namespace Tymra.UI
{
    public class TrackerEntryDisplayItem : INotifyPropertyChanged
    {
        public long Id { get; init; }
        public string TaskDescription { get; init; } = "";
        public string ProjectName { get; init; } = "";
        public string ClientSubtitle { get; init; } = "";
        public Brush ProjectColorBrush { get; init; } = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
        public Visibility BillableIconVisibility { get; init; } = Visibility.Collapsed;
        public Visibility TagIconVisibility { get; init; } = Visibility.Collapsed;
        public string TagsTooltip { get; init; } = "";
        public Visibility ContinueButtonVisibility { get; init; } = Visibility.Visible;
        public string FormattedTimeRange { get; init; } = "";
        public WorkTimeEntry OriginalEntry { get; init; } = null!;

        private string _formattedDuration = "0:00:00";
        public string FormattedDuration
        {
            get => _formattedDuration;
            set
            {
                if (_formattedDuration != value)
                {
                    _formattedDuration = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FormattedDuration)));
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class DailyGroupDisplayItem : INotifyPropertyChanged
    {
        public DateTime Date { get; init; }
        public string FormattedDateHeader { get; init; } = "";
        public ObservableCollection<TrackerEntryDisplayItem> Entries { get; init; } = new();

        private string _formattedTotalDuration = "0:00:00";
        public string FormattedTotalDuration
        {
            get => _formattedTotalDuration;
            set
            {
                if (_formattedTotalDuration != value)
                {
                    _formattedTotalDuration = value;
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FormattedTotalDuration)));
                }
            }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public sealed partial class TrackerPage : Page
    {
        private readonly ObservableCollection<DailyGroupDisplayItem> _dailyGroups = new();
        private WorkTrackingRepository? _repository;
        private DispatcherTimer? _liveTickTimer;
        private bool _isNavigatedTo;
        private bool _isDialogOpen;

        public TrackerPage()
        {
            this.InitializeComponent();

            DailyGroupsItemsControl.ItemsSource = _dailyGroups;

            _repository = MainWindow.Current?.WorkRepository;

            TopTrackerBar.OnTimerStateChanged += isRunning =>
            {
                DispatcherQueue.TryEnqueue(RefreshDailyGroups);
            };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            _isNavigatedTo = true;
            TopTrackerBar.RefreshProjects();
            TopTrackerBar.CheckAndRestoreActiveEntry();

            if (MainWindow.Current?.PendingResumeEntry is WorkTimeEntry pending)
            {
                MainWindow.Current.PendingResumeEntry = null;
                TopTrackerBar.ResumeEntry(pending);
            }

            RefreshDailyGroups();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            _isNavigatedTo = false;
            StopLiveTickTimer();
        }

        private void EnsureLiveTickTimerState(bool hasActiveEntry)
        {
            if (_isNavigatedTo && hasActiveEntry)
            {
                if (_liveTickTimer == null)
                {
                    _liveTickTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                    _liveTickTimer.Tick += LiveTickTimer_Tick;
                }
                if (!_liveTickTimer.IsEnabled)
                {
                    _liveTickTimer.Start();
                }
            }
            else
            {
                StopLiveTickTimer();
            }
        }

        private void StopLiveTickTimer()
        {
            if (_liveTickTimer != null && _liveTickTimer.IsEnabled)
            {
                _liveTickTimer.Stop();
            }
        }

        private void LiveTickTimer_Tick(object? sender, object e)
        {
            bool foundActive = false;
            foreach (var group in _dailyGroups)
            {
                bool groupHasActive = false;
                long groupTotalSec = 0;

                foreach (var entry in group.Entries)
                {
                    TimeSpan dur = entry.OriginalEntry.Duration;
                    groupTotalSec += (long)dur.TotalSeconds;
                    if (!entry.OriginalEntry.EndTimestampUnix.HasValue)
                    {
                        foundActive = true;
                        groupHasActive = true;
                        entry.FormattedDuration = FormatDuration(dur);
                    }
                }

                if (groupHasActive)
                {
                    group.FormattedTotalDuration = FormatDuration(TimeSpan.FromSeconds(groupTotalSec));
                }
            }

            if (!foundActive)
            {
                StopLiveTickTimer();
            }
        }

        private static string FormatDuration(TimeSpan span)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalHours:D1}:{span.Minutes:D2}:{span.Seconds:D2}");
        }

        private void RefreshDailyGroups()
        {
            if (_repository == null) return;

            // Query past 90 days through +14 days ahead so future-dated Timesheet entries stay visible
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long startUnix = nowUnix - (90L * 86400);
            long endUnix = nowUnix + (14L * 86400);

            var groups = _repository.GetDailyGroupedEntries(startUnix, endUnix);

            // Always keep the active running entry visible even if it started before the 90-day cutoff
            var activeEntry = _repository.GetActiveEntry();
            if (activeEntry != null && !groups.Any(g => g.Entries.Any(e => e.Id == activeEntry.Id)))
            {
                DateTime activeDate = DateTimeOffset.FromUnixTimeSeconds(activeEntry.StartTimestampUnix).ToLocalTime().Date;
                int existingIdx = groups.FindIndex(g => g.Date.Date == activeDate);
                if (existingIdx >= 0)
                {
                    var existingGroup = groups[existingIdx];
                    var mergedEntries = existingGroup.Entries
                        .Append(activeEntry)
                        .OrderByDescending(e => e.StartTimestampUnix)
                        .ToList();
                    var mergedSpan = TimeSpan.FromSeconds(mergedEntries.Sum(e => (long)e.Duration.TotalSeconds));
                    groups[existingIdx] = existingGroup with
                    {
                        TotalDailyDuration = mergedSpan,
                        FormattedTotalDuration = FormatDuration(mergedSpan),
                        Entries = mergedEntries
                    };
                }
                else
                {
                    var activeSpan = activeEntry.Duration;
                    groups.Add(new DailyGroupedTimeEntries(
                        activeDate,
                        activeDate.ToString("dddd dd/MM/yyyy", CultureInfo.InvariantCulture),
                        activeSpan,
                        FormatDuration(activeSpan),
                        new List<WorkTimeEntry> { activeEntry }
                    ));
                    groups = groups.OrderByDescending(g => g.Date).ToList();
                }
            }

            _dailyGroups.Clear();
            bool hasActiveEntry = false;

            foreach (var g in groups)
            {
                var entryItems = new ObservableCollection<TrackerEntryDisplayItem>();

                foreach (var e in g.Entries)
                {
                    bool isActive = !e.EndTimestampUnix.HasValue;
                    if (isActive) hasActiveEntry = true;

                    var brush = new SolidColorBrush(ColorHelper.ParseHexColor(e.ProjectColorHex));
                    string clientText = string.IsNullOrEmpty(e.ClientName) ? "" : $"• {e.ClientName}";
                    var billableVis = e.IsBillable ? Visibility.Visible : Visibility.Collapsed;
                    bool hasTags = !string.IsNullOrWhiteSpace(e.Tags);
                    var tagVis = hasTags ? Visibility.Visible : Visibility.Collapsed;
                    string tagsTooltip = hasTags ? $"Tags: {e.Tags.Trim()}" : "";

                    entryItems.Add(new TrackerEntryDisplayItem
                    {
                        Id = e.Id,
                        TaskDescription = e.TaskDescription,
                        ProjectName = e.ProjectName,
                        ClientSubtitle = clientText,
                        ProjectColorBrush = brush,
                        BillableIconVisibility = billableVis,
                        TagIconVisibility = tagVis,
                        TagsTooltip = tagsTooltip,
                        ContinueButtonVisibility = isActive ? Visibility.Collapsed : Visibility.Visible,
                        FormattedTimeRange = e.FormattedTimeRange,
                        FormattedDuration = e.FormattedDuration,
                        OriginalEntry = e
                    });
                }

                _dailyGroups.Add(new DailyGroupDisplayItem
                {
                    Date = g.Date,
                    FormattedDateHeader = g.FormattedDateHeader,
                    FormattedTotalDuration = g.FormattedTotalDuration,
                    Entries = entryItems
                });
            }

            EnsureLiveTickTimerState(hasActiveEntry);

            if (EmptyEntriesText != null)
            {
                EmptyEntriesText.Visibility = _dailyGroups.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void ContinueEntry_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is long id)
            {
                foreach (var group in _dailyGroups)
                {
                    var match = group.Entries.FirstOrDefault(entry => entry.Id == id);
                    if (match != null)
                    {
                        if (!match.OriginalEntry.EndTimestampUnix.HasValue) return;
                        TopTrackerBar.ResumeEntry(match.OriginalEntry);
                        break;
                    }
                }
            }
        }

        private async void DeleteEntry_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || _isDialogOpen || this.XamlRoot == null) return;
            if (sender is not Button btn || btn.Tag is not long id) return;

            TrackerEntryDisplayItem? targetItem = null;
            foreach (var group in _dailyGroups)
            {
                targetItem = group.Entries.FirstOrDefault(entry => entry.Id == id);
                if (targetItem != null) break;
            }

            string taskLabel = string.IsNullOrWhiteSpace(targetItem?.TaskDescription)
                ? "this time entry"
                : $"'{targetItem.TaskDescription}'";
            string durationNote = targetItem != null ? $" ({targetItem.FormattedDuration})" : "";

            _isDialogOpen = true;
            try
            {
                var confirm = new ContentDialog
                {
                    Title = "Delete Time Entry?",
                    Content = $"Permanently delete {taskLabel}{durationNote}?",
                    PrimaryButtonText = "Delete",
                    CloseButtonText = "Cancel",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.XamlRoot
                };

                if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

                var active = _repository.GetActiveEntry();
                _repository.DeleteEntry(id);
                if (active != null && active.Id == id)
                {
                    MainWindow.Current?.NotifyActiveEntryChanged();
                }
                RefreshDailyGroups();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("TrackerPage", $"DeleteEntry_Click failed: {ex}");
            }
            finally
            {
                _isDialogOpen = false;
            }
        }
    }
}