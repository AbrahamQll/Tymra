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

            string dbPath = Path.Combine(AppContext.BaseDirectory, "tymra.db");
            _repository = new WorkTrackingRepository(dbPath);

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
            RefreshDailyGroups();
        }

        private void RefreshDailyGroups()
        {
            if (_repository == null) return;

            // Query past 90 days of work activity
            long endUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86400;
            long startUnix = endUnix - (90L * 86400);

            var groups = _repository.GetDailyGroupedEntries(startUnix, endUnix);

            _dailyGroups.Clear();
            foreach (var g in groups)
            {
                var entryItems = new ObservableCollection<TrackerEntryDisplayItem>();

                foreach (var e in g.Entries)
                {
                    var brush = new SolidColorBrush(ParseHexColor(e.ProjectColorHex));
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
                _repository?.DeleteEntry(id);
                RefreshDailyGroups();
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