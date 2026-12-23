using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using Tymra.Core;

namespace Tymra.UI
{
    public record TrackerEntryDisplayItem(
        long Id,
        string TaskDescription,
        string ProjectName,
        string ClientSubtitle,
        Brush ProjectColorBrush,
        Visibility BillableIconVisibility,
        Visibility TagIconVisibility,
        string FormattedTimeRange,
        string FormattedDuration,
        WorkTimeEntry OriginalEntry
    );

    public record DailyGroupDisplayItem(
        DateTime Date,
        string FormattedDateHeader,
        string FormattedTotalDuration,
        ObservableCollection<TrackerEntryDisplayItem> Entries
    );

    public sealed partial class TrackerPage : Page
    {
        private readonly ObservableCollection<DailyGroupDisplayItem> _dailyGroups = new();
        private WorkTrackingRepository? _repository;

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
            TopTrackerBar.RefreshProjects();
            TopTrackerBar.CheckAndRestoreActiveEntry();

            if (MainWindow.Current?.PendingResumeEntry is WorkTimeEntry pending)
            {
                MainWindow.Current.PendingResumeEntry = null;
                TopTrackerBar.ResumeEntry(pending);
            }

            RefreshDailyGroups();
        }

        private void RefreshDailyGroups()
        {
            if (_repository == null) return;

            // Query past 90 days of work activity
            long endUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86400;
            long startUnix = endUnix - (90L * 86400);

            var groups = _repository.GetDailyGroupedEntries(startUnix, endUnix);

            // Always keep the active running entry visible even if it started more than 90 days ago
            var activeEntry = _repository.GetActiveEntry();
            if (activeEntry != null && !groups.Any(g => g.Entries.Any(e => e.Id == activeEntry.Id)))
            {
                DateTime activeDate = DateTimeOffset.FromUnixTimeSeconds(activeEntry.StartTimestampUnix).ToLocalTime().Date;
                var activeSpan = activeEntry.Duration;
                groups.Add(new DailyGroupedTimeEntries(
                    activeDate,
                    activeDate.ToString("dddd dd/MM/yyyy"),
                    activeSpan,
                    $"{(int)activeSpan.TotalHours:D1}:{activeSpan.Minutes:D2}:{activeSpan.Seconds:D2}",
                    new List<WorkTimeEntry> { activeEntry }
                ));
                groups = groups.OrderByDescending(g => g.Date).ToList();
            }

            _dailyGroups.Clear();
            foreach (var g in groups)
            {
                var entryItems = new ObservableCollection<TrackerEntryDisplayItem>();

                foreach (var e in g.Entries)
                {
                    var brush = new SolidColorBrush(ColorHelper.ParseHexColor(e.ProjectColorHex));
                    string clientText = string.IsNullOrEmpty(e.ClientName) ? "" : $"• {e.ClientName}";
                    var billableVis = e.IsBillable ? Visibility.Visible : Visibility.Collapsed;
                    var tagVis = !string.IsNullOrEmpty(e.Tags) ? Visibility.Visible : Visibility.Collapsed;

                    entryItems.Add(new TrackerEntryDisplayItem(
                        Id: e.Id,
                        TaskDescription: e.TaskDescription,
                        ProjectName: e.ProjectName,
                        ClientSubtitle: clientText,
                        ProjectColorBrush: brush,
                        BillableIconVisibility: billableVis,
                        TagIconVisibility: tagVis,
                        FormattedTimeRange: e.FormattedTimeRange,
                        FormattedDuration: e.FormattedDuration,
                        OriginalEntry: e
                    ));
                }

                _dailyGroups.Add(new DailyGroupDisplayItem(
                    Date: g.Date,
                    FormattedDateHeader: g.FormattedDateHeader,
                    FormattedTotalDuration: g.FormattedTotalDuration,
                    Entries: entryItems
                ));
            }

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
                        TopTrackerBar.ResumeEntry(match.OriginalEntry);
                        break;
                    }
                }
            }
        }

        private void DeleteEntry_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is long id)
            {
                var active = _repository?.GetActiveEntry();
                _repository?.DeleteEntry(id);
                if (active != null && active.Id == id)
                {
                    MainWindow.Current?.NotifyActiveEntryChanged();
                }
                RefreshDailyGroups();
            }
        }

    }
}