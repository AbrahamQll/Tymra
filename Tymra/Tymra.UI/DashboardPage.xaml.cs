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
    public record RecentEntryDisplayItem(
        long Id,
        string TaskDescription,
        string ProjectName,
        Brush ProjectColorBrush,
        WorkTimeEntry OriginalEntry
    );

    public record Last7DayDisplayItem(
        string DayLabel,
        double PercentageOfMax,
        string FormattedDuration
    );

    public record HeatmapCellDisplayItem(
        DateTime Date,
        Brush CellBrush,
        string TooltipText
    );

    public record WeeklyBarChartDisplayItem(
        string DayLabel,
        double BarHeightPixels,
        string FormattedDuration,
        string Tooltip
    );

    public record ProjectBreakdownDisplayItem(
        string ProjectName,
        string FormattedCost,
        string FormattedDuration,
        double Percentage,
        string FormattedPercentage,
        Brush ColorBrush
    );

    public sealed partial class DashboardPage : Page
    {
        private readonly ObservableCollection<RecentEntryDisplayItem> _recentEntries = new();
        private readonly ObservableCollection<Last7DayDisplayItem> _last7Days = new();
        private readonly ObservableCollection<HeatmapCellDisplayItem> _heatmapCells = new();
        private readonly ObservableCollection<WeeklyBarChartDisplayItem> _weeklyBarChart = new();
        private readonly ObservableCollection<ProjectBreakdownDisplayItem> _projectBreakdowns = new();

        public DashboardPage()
        {
            this.InitializeComponent();

            RecentEntriesListView.ItemsSource = _recentEntries;
            Last7DaysListView.ItemsSource = _last7Days;
            HeatmapGridView.ItemsSource = _heatmapCells;
            WeeklyBarChartControl.ItemsSource = _weeklyBarChart;
            ProjectBreakdownListView.ItemsSource = _projectBreakdowns;

            TopTrackerBar.OnTimerStateChanged += isRunning =>
            {
                DispatcherQueue.TryEnqueue(RefreshDashboard);
            };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            TopTrackerBar.RefreshProjects();
            TopTrackerBar.CheckAndRestoreActiveEntry();
            RefreshDashboard();
        }

        private void RefreshDashboard()
        {
            var repo = MainWindow.Current?.WorkRepository;
            if (repo == null) return;

            long endUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86400;
            long startUnix = endUnix - (120L * 86400);

            var clients = repo.GetAllClients().ToDictionary(c => c.Id, c => string.IsNullOrWhiteSpace(c.CurrencySymbol) ? "$" : c.CurrencySymbol);
            var projCurrencies = repo.GetAllProjects().ToDictionary(
                p => p.Id,
                p => (p.ClientId.HasValue && clients.TryGetValue(p.ClientId.Value, out var sym)) ? sym : "$");

            var entries = repo.GetEntriesByRange(startUnix, endUnix);
            var metrics = WorkAnalyticsEngine.ComputeDashboardMetrics(entries, "$");

            var currencyTotals = new Dictionary<string, decimal>();
            foreach (var entry in entries.Where(e => e.IsBillable))
            {
                string sym = (entry.ProjectId.HasValue && projCurrencies.TryGetValue(entry.ProjectId.Value, out var c)) ? c : "$";
                currencyTotals[sym] = currencyTotals.GetValueOrDefault(sym) + entry.EarnedAmount;
            }
            string formattedEarnedTotal = currencyTotals.Count == 0
                ? "$0.00"
                : string.Join(" · ", currencyTotals.Select(kvp => $"{kvp.Key}{kvp.Value:N2}"));

            // 1. Metric Badges
            SpentTimeMetricText.Text = metrics.FormattedSpentTime;
            BillableTimeMetricText.Text = metrics.FormattedBillableTime;
            BillableAmountMetricText.Text = formattedEarnedTotal;

            // 2. Recent Entries (1-Click Resume)
            _recentEntries.Clear();
            foreach (var r in metrics.RecentEntries)
            {
                var brush = new SolidColorBrush(ColorHelper.ParseHexColor(r.ProjectColorHex));
                _recentEntries.Add(new RecentEntryDisplayItem(r.Id, r.TaskDescription, r.ProjectName, brush, r));
            }
            EmptyRecentEntriesText.Visibility = _recentEntries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

            // 3. Last 7 Days Mini-Series
            _last7Days.Clear();
            DateTime today = DateTime.Now.Date;
            var last7Entries = entries.Where(e => DateTimeOffset.FromUnixTimeSeconds(e.StartTimestampUnix).ToLocalTime().Date >= today.AddDays(-6)).ToList();

            double maxDaySec = 1.0;
            var dayDurations = new Dictionary<DateTime, double>();
            for (int i = 0; i < 7; i++)
            {
                DateTime d = today.AddDays(-i);
                double sec = last7Entries
                    .Where(e => DateTimeOffset.FromUnixTimeSeconds(e.StartTimestampUnix).ToLocalTime().Date == d)
                    .Sum(e => e.Duration.TotalSeconds);
                dayDurations[d] = sec;
                if (sec > maxDaySec) maxDaySec = sec;
            }

            for (int i = 0; i < 7; i++)
            {
                DateTime d = today.AddDays(-i);
                double sec = dayDurations[d];
                TimeSpan span = TimeSpan.FromSeconds(sec);
                double pct = Math.Clamp((sec / maxDaySec) * 100.0, 5.0, 100.0);

                string label = i switch
                {
                    0 => "Today",
                    1 => "Yesterday",
                    _ => $"{i} days ago"
                };

                _last7Days.Add(new Last7DayDisplayItem(label, sec > 0 ? pct : 0, $"{(int)span.TotalHours:D1}:{span.Minutes:D2}:{span.Seconds:D2}"));
            }

            // 4. GitHub-Style Activity Heatmap Grid
            _heatmapCells.Clear();
            bool isDark = ActualTheme == ElementTheme.Dark || (ActualTheme == ElementTheme.Default && Application.Current.RequestedTheme == ApplicationTheme.Dark);
            Brush emptyCellBrush = new SolidColorBrush(isDark
                ? Windows.UI.Color.FromArgb(24, 255, 255, 255)
                : Windows.UI.Color.FromArgb(24, 0, 0, 0));
            foreach (var slot in metrics.HeatmapSlots)
            {
                Brush brush = slot.IntensityLevel switch
                {
                    1 => new SolidColorBrush(Windows.UI.Color.FromArgb(90, 0, 120, 212)),
                    2 => new SolidColorBrush(Windows.UI.Color.FromArgb(160, 0, 120, 212)),
                    3 => new SolidColorBrush(Windows.UI.Color.FromArgb(215, 0, 120, 212)),
                    4 => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 150, 255)),
                    _ => emptyCellBrush
                };

                _heatmapCells.Add(new HeatmapCellDisplayItem(slot.Date, brush, slot.TooltipText));
            }

            // 5. Weekly Workload Bar Chart
            _weeklyBarChart.Clear();
            double maxHours = metrics.DailyWorkloadPoints.Max(p => p.TotalHours);
            if (maxHours < 1.0) maxHours = 1.0;

            foreach (var pt in metrics.DailyWorkloadPoints)
            {
                double barHeight = Math.Clamp((pt.TotalHours / maxHours) * 135.0, 4.0, 135.0);
                string tooltip = $"{pt.Date:dddd, MMM d}: {pt.FormattedDuration} logged";
                _weeklyBarChart.Add(new WeeklyBarChartDisplayItem(pt.DateLabel, barHeight, pt.FormattedDuration, tooltip));
            }

            // 6. Project Breakdown
            _projectBreakdowns.Clear();
            foreach (var p in metrics.ProjectSummaries)
            {
                var sample = entries.FirstOrDefault(e => (string.IsNullOrWhiteSpace(e.ProjectName) ? "General" : e.ProjectName) == p.ProjectName);
                string sym = (sample?.ProjectId.HasValue == true && projCurrencies.TryGetValue(sample.ProjectId.Value, out var c)) ? c : "$";
                var brush = new SolidColorBrush(ColorHelper.ParseHexColor(p.ColorHex));
                string cost = p.TotalAmount > 0 ? $"{sym}{p.TotalAmount:N2}" : "--";
                _projectBreakdowns.Add(new ProjectBreakdownDisplayItem(p.ProjectName, cost, p.FormattedDuration, p.Percentage, $"{p.Percentage:F1}%", brush));
            }
            EmptyProjectsBreakdownText.Visibility = _projectBreakdowns.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ResumeRecentEntry_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is long id)
            {
                var item = _recentEntries.FirstOrDefault(r => r.Id == id);
                if (item != null)
                {
                    TopTrackerBar.ResumeEntry(item.OriginalEntry);
                }
            }
        }

    }
}