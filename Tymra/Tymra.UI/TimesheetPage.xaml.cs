using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using Tymra.Core;

namespace Tymra.UI
{
    public class TimesheetRowViewModel : INotifyPropertyChanged
    {
        public Guid? ProjectId { get; set; }
        public string ProjectName { get; set; } = "General";
        public string ClientNameSubtitle { get; set; } = "";
        public Brush ProjectColorBrush { get; set; } = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
        public Visibility BillableIconVisibility { get; set; } = Visibility.Visible;

        public string Day0Text { get; set; } = "-";
        public string Day1Text { get; set; } = "-";
        public string Day2Text { get; set; } = "-";
        public string Day3Text { get; set; } = "-";
        public string Day4Text { get; set; } = "-";
        public string Day5Text { get; set; } = "-";
        public string Day6Text { get; set; } = "-";

        private string _formattedRowTotal = "0:00:00";
        public string FormattedRowTotal
        {
            get => _formattedRowTotal;
            set { _formattedRowTotal = value; OnPropertyChanged(nameof(FormattedRowTotal)); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        public void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed partial class TimesheetPage : Page
    {
        private DateTime _currentWeekReferenceDate = DateTime.Now.Date;
        private readonly ObservableCollection<TimesheetRowViewModel> _rowViewModels = new();
        private WorkTrackingRepository? _repository;
        private TimesheetMatrix? _currentMatrix;

        public TimesheetPage()
        {
            this.InitializeComponent();

            TimesheetRowsItemsControl.ItemsSource = _rowViewModels;

            string dbPath = Path.Combine(AppContext.BaseDirectory, "tymra.db");
            _repository = new WorkTrackingRepository(dbPath);

            TopTrackerBar.OnTimerStateChanged += isRunning =>
            {
                DispatcherQueue.TryEnqueue(RefreshTimesheet);
            };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            TopTrackerBar.RefreshProjects();
            TopTrackerBar.CheckAndRestoreActiveEntry();
            RefreshTimesheet();
        }

        private void PrevWeek_Click(object sender, RoutedEventArgs e)
        {
            _currentWeekReferenceDate = _currentWeekReferenceDate.AddDays(-7);
            RefreshTimesheet();
        }

        private void NextWeek_Click(object sender, RoutedEventArgs e)
        {
            _currentWeekReferenceDate = _currentWeekReferenceDate.AddDays(7);
            RefreshTimesheet();
        }

        private void RefreshTimesheet()
        {
            if (_repository == null) return;

            var allProjects = _repository.GetAllProjects();

            // Query wide 14-day window around reference date
            long startUnix = new DateTimeOffset(_currentWeekReferenceDate.AddDays(-14)).ToUnixTimeSeconds();
            long endUnix = new DateTimeOffset(_currentWeekReferenceDate.AddDays(14)).ToUnixTimeSeconds();

            var entries = _repository.GetEntriesByRange(startUnix, endUnix);
            _currentMatrix = WorkAnalyticsEngine.ComputeTimesheetMatrix(entries, allProjects, _currentWeekReferenceDate, DayOfWeek.Saturday);

            // 1. Header & Week Title
            int currentWeekNum = ISOWeek.GetWeekOfYear(DateTime.Now);
            string weekPrefix = _currentMatrix.WeekNumber == currentWeekNum ? "This week" : $"{_currentMatrix.WeekStartDate:MMM d} - {_currentMatrix.WeekEndDate:MMM d}";
            WeekRangeHeader.Text = $"{weekPrefix} · W{_currentMatrix.WeekNumber}";
            WeekGrandTotalText.Text = _currentMatrix.FormattedGrandTotal;
            FooterGrandTotalText.Text = _currentMatrix.FormattedGrandTotal;

            // 2. Set 7 Day Column Headers
            if (_currentMatrix.DayTotals.Count >= 7)
            {
                DayHeader0.Text = _currentMatrix.DayTotals[0].DayHeader;
                DayHeader1.Text = _currentMatrix.DayTotals[1].DayHeader;
                DayHeader2.Text = _currentMatrix.DayTotals[2].DayHeader;
                DayHeader3.Text = _currentMatrix.DayTotals[3].DayHeader;
                DayHeader4.Text = _currentMatrix.DayTotals[4].DayHeader;
                DayHeader5.Text = _currentMatrix.DayTotals[5].DayHeader;
                DayHeader6.Text = _currentMatrix.DayTotals[6].DayHeader;

                ColTotal0.Text = _currentMatrix.DayTotals[0].FormattedDuration;
                ColTotal1.Text = _currentMatrix.DayTotals[1].FormattedDuration;
                ColTotal2.Text = _currentMatrix.DayTotals[2].FormattedDuration;
                ColTotal3.Text = _currentMatrix.DayTotals[3].FormattedDuration;
                ColTotal4.Text = _currentMatrix.DayTotals[4].FormattedDuration;
                ColTotal5.Text = _currentMatrix.DayTotals[5].FormattedDuration;
                ColTotal6.Text = _currentMatrix.DayTotals[6].FormattedDuration;
            }

            // 3. Populate Rows
            _rowViewModels.Clear();
            foreach (var r in _currentMatrix.Rows)
            {
                var brush = new SolidColorBrush(ParseHexColor(r.ProjectColorHex));
                string clientText = string.IsNullOrEmpty(r.ClientName) ? "" : $"• {r.ClientName}";

                _rowViewModels.Add(new TimesheetRowViewModel
                {
                    ProjectId = r.ProjectId,
                    ProjectName = r.ProjectName,
                    ClientNameSubtitle = clientText,
                    ProjectColorBrush = brush,
                    BillableIconVisibility = r.IsBillable ? Visibility.Visible : Visibility.Collapsed,
                    Day0Text = FormatCellDuration(r.DayDurations[0]),
                    Day1Text = FormatCellDuration(r.DayDurations[1]),
                    Day2Text = FormatCellDuration(r.DayDurations[2]),
                    Day3Text = FormatCellDuration(r.DayDurations[3]),
                    Day4Text = FormatCellDuration(r.DayDurations[4]),
                    Day5Text = FormatCellDuration(r.DayDurations[5]),
                    Day6Text = FormatCellDuration(r.DayDurations[6]),
                    FormattedRowTotal = r.FormattedRowTotal
                });
            }
        }

        private static string FormatCellDuration(TimeSpan span)
        {
            if (span == TimeSpan.Zero) return "-";
            return $"{(int)span.TotalHours:D1}:{span.Minutes:D2}:{span.Seconds:D2}";
        }

        private void Cell_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb && tb.DataContext is TimesheetRowViewModel rowVm && int.TryParse(tb.Tag?.ToString(), out int dayIndex))
            {
                if (_currentMatrix == null || _repository == null) return;

                DateTime targetDate = _currentMatrix.WeekStartDate.AddDays(dayIndex);
                TimeSpan newDuration = ParseTimeInput(tb.Text);

                // Update or create manual entry in SQLite
                long startOfDayUnix = new DateTimeOffset(targetDate.Date.AddHours(9)).ToUnixTimeSeconds();
                long endOfDayUnix = startOfDayUnix + (long)newDuration.TotalSeconds;

                // Query existing entries for this project on this date
                long searchStart = new DateTimeOffset(targetDate.Date).ToUnixTimeSeconds();
                long searchEnd = searchStart + 86400;

                var existing = _repository.GetEntriesByRange(searchStart, searchEnd)
                    .Where(x => x.ProjectId == rowVm.ProjectId)
                    .ToList();

                if (newDuration > TimeSpan.Zero)
                {
                    if (existing.Count > 0)
                    {
                        var first = existing[0];
                        _repository.UpdateEntry(first with { StartTimestampUnix = startOfDayUnix, EndTimestampUnix = endOfDayUnix });
                    }
                    else
                    {
                        _repository.CreateManualEntry(new WorkTimeEntry(
                            Id: 0,
                            ProjectId: rowVm.ProjectId,
                            ProjectName: rowVm.ProjectName,
                            ProjectColorHex: "#0078D4",
                            ClientName: "",
                            TaskDescription: "Timesheet Log",
                            StartTimestampUnix: startOfDayUnix,
                            EndTimestampUnix: endOfDayUnix,
                            HourlyRate: 0.0m,
                            IsBillable: true,
                            Tags: "",
                            SourceApp: "Timesheet"
                        ));
                    }
                }
                else if (existing.Count > 0)
                {
                    foreach (var entry in existing)
                    {
                        _repository.DeleteEntry(entry.Id);
                    }
                }

                RefreshTimesheet();
            }
        }

        private static TimeSpan ParseTimeInput(string input)
        {
            if (string.IsNullOrWhiteSpace(input) || input.Trim() == "-") return TimeSpan.Zero;

            string text = input.Trim().ToLowerInvariant();

            // Format 1: 1.5 (decimal hours)
            if (double.TryParse(text, NumberStyles.Any, CultureInfo.InvariantCulture, out double hoursDecimal))
            {
                return TimeSpan.FromHours(hoursDecimal);
            }

            // Format 2: 45m or 2h
            if (text.EndsWith("m") && double.TryParse(text[..^1], out double mins))
            {
                return TimeSpan.FromMinutes(mins);
            }
            if (text.EndsWith("h") && double.TryParse(text[..^1], out double hrs))
            {
                return TimeSpan.FromHours(hrs);
            }

            // Format 3: hh:mm:ss or hh:mm
            if (TimeSpan.TryParse(text, out TimeSpan parsedSpan))
            {
                return parsedSpan;
            }

            string[] parts = text.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], out int h) && int.TryParse(parts[1], out int m))
            {
                return new TimeSpan(h, m, 0);
            }

            return TimeSpan.Zero;
        }

        private void AddRow_Click(object sender, RoutedEventArgs e)
        {
            if (MainWindow.Current != null)
            {
                MainWindow.Current.NavigateToTag("Projects");
            }
        }

        private void CopyLastWeek_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || _currentMatrix == null) return;

            DateTime prevWeekStart = _currentMatrix.WeekStartDate.AddDays(-7);
            long startUnix = new DateTimeOffset(prevWeekStart).ToUnixTimeSeconds();
            long endUnix = startUnix + (7L * 86400);

            var prevEntries = _repository.GetEntriesByRange(startUnix, endUnix);

            foreach (var pe in prevEntries)
            {
                DateTime prevDate = DateTimeOffset.FromUnixTimeSeconds(pe.StartTimestampUnix).ToLocalTime().Date;
                int dayOffset = (int)(prevDate - prevWeekStart).TotalDays;

                DateTime targetDate = _currentMatrix.WeekStartDate.AddDays(dayOffset);
                long newStart = new DateTimeOffset(targetDate.Add(DateTimeOffset.FromUnixTimeSeconds(pe.StartTimestampUnix).ToLocalTime().TimeOfDay)).ToUnixTimeSeconds();
                long newEnd = newStart + (long)pe.Duration.TotalSeconds;

                _repository.CreateManualEntry(pe with { Id = 0, StartTimestampUnix = newStart, EndTimestampUnix = newEnd });
            }

            RefreshTimesheet();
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