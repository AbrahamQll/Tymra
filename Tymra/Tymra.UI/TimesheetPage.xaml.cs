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
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBox, string> _cellOriginalTexts = new();

        public TimesheetPage()
        {
            this.InitializeComponent();

            TimesheetRowsItemsControl.ItemsSource = _rowViewModels;

            _repository = MainWindow.Current?.WorkRepository;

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
                var brush = new SolidColorBrush(ColorHelper.ParseHexColor(r.ProjectColorHex));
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

        private void Cell_GotFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb)
            {
                _cellOriginalTexts.Remove(tb);
                _cellOriginalTexts.Add(tb, tb.Text ?? "-");
            }
        }

        private async void Cell_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb && tb.DataContext is TimesheetRowViewModel rowVm && int.TryParse(tb.Tag?.ToString(), out int dayIndex))
            {
                if (_currentMatrix == null || _repository == null) return;

                string originalText = _cellOriginalTexts.TryGetValue(tb, out var savedText) ? savedText : "-";

                // Skip DB write if user did not change the cell text
                if (string.Equals(originalText.Trim(), (tb.Text ?? "").Trim(), StringComparison.Ordinal))
                {
                    return;
                }

                DateTime targetDate = _currentMatrix.WeekStartDate.AddDays(dayIndex);
                TimeSpan? parsedDuration = ParseTimeInput(tb.Text ?? "");
                if (!parsedDuration.HasValue)
                {
                    // Invalid or negative input: restore this exact cell's previous text (safe on Tab focus shifts).
                    tb.Text = originalText;
                    return;
                }

                TimeSpan newDuration = parsedDuration.Value;

                long searchStart = new DateTimeOffset(targetDate.Date).ToUnixTimeSeconds();
                long searchEnd = new DateTimeOffset(targetDate.Date.AddDays(1)).ToUnixTimeSeconds() - 1;

                var existing = _repository.GetEntriesByRange(searchStart, searchEnd)
                    .Where(x => x.ProjectId == rowVm.ProjectId)
                    .OrderBy(x => x.StartTimestampUnix)
                    .ToList();

                bool touchedActiveEntry = false;

                var project = rowVm.ProjectId.HasValue
                    ? _repository.GetAllProjects().FirstOrDefault(p => p.Id == rowVm.ProjectId.Value)
                    : null;

                if (newDuration > TimeSpan.Zero)
                {
                    if (existing.Count > 0)
                    {
                        // Preserve original start timestamp of the first entry and replace extra entries for this project/day so total equals newDuration
                        long otherSumSec = existing.Skip(1).Sum(x => (long)x.Duration.TotalSeconds);
                        var first = existing[0];
                        long firstTargetSec = (long)newDuration.TotalSeconds - otherSumSec;

                        if (firstTargetSec > 0)
                        {
                            long newEnd = first.StartTimestampUnix + firstTargetSec;
                            _repository.UpdateEntry(first with { EndTimestampUnix = newEnd });
                            if (!first.EndTimestampUnix.HasValue) touchedActiveEntry = true;
                        }
                        else
                        {
                            // New total is smaller than secondary entries alone: consolidate into the first entry keeping its start time
                            for (int i = 1; i < existing.Count; i++)
                            {
                                if (!existing[i].EndTimestampUnix.HasValue) touchedActiveEntry = true;
                                _repository.DeleteEntry(existing[i].Id);
                            }
                            long newEnd = first.StartTimestampUnix + (long)newDuration.TotalSeconds;
                            _repository.UpdateEntry(first with { EndTimestampUnix = newEnd });
                            if (!first.EndTimestampUnix.HasValue) touchedActiveEntry = true;
                        }
                        if (touchedActiveEntry) MainWindow.Current?.NotifyActiveEntryChanged();
                    }
                    else
                    {
                        long startOfDayUnix = new DateTimeOffset(targetDate.Date.AddHours(9)).ToUnixTimeSeconds();
                        long endOfDayUnix = startOfDayUnix + (long)newDuration.TotalSeconds;

                        _repository.CreateManualEntry(new WorkTimeEntry(
                            Id: 0,
                            ProjectId: rowVm.ProjectId,
                            ProjectName: project?.Name ?? rowVm.ProjectName,
                            ProjectColorHex: project?.ColorHex ?? "#0078D4",
                            ClientName: project?.ClientName ?? "",
                            TaskDescription: "Timesheet Log",
                            StartTimestampUnix: startOfDayUnix,
                            EndTimestampUnix: endOfDayUnix,
                            HourlyRate: project?.HourlyRate ?? 0.0m,
                            IsBillable: project?.IsBillable ?? false,
                            Tags: "",
                            SourceApp: "Timesheet"
                        ));
                    }
                }
                else if (existing.Count > 0)
                {
                    var dialog = new ContentDialog
                    {
                        Title = "Clear Day Entries?",
                        Content = $"Delete {existing.Count} time {(existing.Count == 1 ? "entry" : "entries")} for '{rowVm.ProjectName}' on {targetDate:ddd, MMM d}?",
                        PrimaryButtonText = "Delete",
                        CloseButtonText = "Cancel",
                        DefaultButton = ContentDialogButton.Close,
                        XamlRoot = this.XamlRoot
                    };

                    var result = await dialog.ShowAsync();
                    if (result == ContentDialogResult.Primary)
                    {
                        foreach (var entry in existing)
                        {
                            if (!entry.EndTimestampUnix.HasValue) touchedActiveEntry = true;
                            _repository.DeleteEntry(entry.Id);
                        }
                        if (touchedActiveEntry) MainWindow.Current?.NotifyActiveEntryChanged();
                    }
                }

                RefreshTimesheet();
            }
        }

        private static TimeSpan? ParseTimeInput(string input)
        {
            if (string.IsNullOrWhiteSpace(input) || input.Trim() == "-" || input.Trim() == "0") return TimeSpan.Zero;

            string text = input.Trim().ToLowerInvariant();
            if (text.StartsWith("-")) return null;

            // Format 1: 1.5 or locale 1,5 (decimal hours)
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double hoursDecimal) ||
                double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out hoursDecimal))
            {
                return hoursDecimal < 0 ? null : TimeSpan.FromHours(hoursDecimal);
            }

            // Format 2: compound "1h 30m" / "1h30m"
            var compound = System.Text.RegularExpressions.Regex.Match(text, @"^(?:(\d+(?:\.\d+)?)\s*h)?\s*(?:(\d+(?:\.\d+)?)\s*m)?$");
            if (compound.Success && (compound.Groups[1].Success || compound.Groups[2].Success))
            {
                double hVal = compound.Groups[1].Success ? double.Parse(compound.Groups[1].Value, CultureInfo.InvariantCulture) : 0;
                double mVal = compound.Groups[2].Success ? double.Parse(compound.Groups[2].Value, CultureInfo.InvariantCulture) : 0;
                return TimeSpan.FromHours(hVal) + TimeSpan.FromMinutes(mVal);
            }

            // Format 3: hh:mm:ss or hh:mm (including >24h)
            if (TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out TimeSpan parsedSpan))
            {
                return parsedSpan < TimeSpan.Zero ? null : parsedSpan;
            }

            string[] parts = text.Split(':');
            if (parts.Length == 2 && int.TryParse(parts[0], out int h) && int.TryParse(parts[1], out int m) && h >= 0 && m >= 0 && m < 60)
            {
                return new TimeSpan(h, m, 0);
            }

            return null;
        }

        private void AddRow_Click(object sender, RoutedEventArgs e)
        {
            if (MainWindow.Current != null)
            {
                MainWindow.Current.NavigateToTag("Projects");
            }
        }

        private async void CopyLastWeek_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || _currentMatrix == null) return;

            long targetStart = new DateTimeOffset(_currentMatrix.WeekStartDate).ToUnixTimeSeconds();
            long targetEnd = new DateTimeOffset(_currentMatrix.WeekStartDate.AddDays(7)).ToUnixTimeSeconds() - 1;
            var existingTarget = _repository.GetEntriesByRange(targetStart, targetEnd);
            if (existingTarget.Count > 0)
            {
                var confirm = new ContentDialog
                {
                    Title = "Week Already Has Entries",
                    Content = $"This week already contains {existingTarget.Count} {(existingTarget.Count == 1 ? "entry" : "entries")}. Copy last week's entries anyway?",
                    PrimaryButtonText = "Copy Anyway",
                    CloseButtonText = "Cancel",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.XamlRoot
                };
                if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;
            }

            DateTime prevWeekStart = _currentMatrix.WeekStartDate.AddDays(-7);
            long startUnix = new DateTimeOffset(prevWeekStart).ToUnixTimeSeconds();
            long endUnix = new DateTimeOffset(prevWeekStart.AddDays(7)).ToUnixTimeSeconds() - 1;

            var prevEntries = _repository.GetEntriesByRange(startUnix, endUnix);

            foreach (var pe in prevEntries)
            {
                // Skip currently active entries to avoid copying inflated running durations
                if (!pe.EndTimestampUnix.HasValue) continue;

                DateTime prevLocal = DateTimeOffset.FromUnixTimeSeconds(pe.StartTimestampUnix).ToLocalTime().DateTime;
                int dayOffset = (int)(prevLocal.Date - prevWeekStart.Date).TotalDays;
                if (dayOffset < 0 || dayOffset > 6) continue;

                DateTime targetDate = _currentMatrix.WeekStartDate.AddDays(dayOffset);
                DateTime newStartLocal = targetDate.Date.Add(prevLocal.TimeOfDay);
                long newStart = new DateTimeOffset(newStartLocal).ToUnixTimeSeconds();
                long newEnd = newStart + (long)pe.Duration.TotalSeconds;

                _repository.CreateManualEntry(pe with { Id = 0, StartTimestampUnix = newStart, EndTimestampUnix = newEnd });
            }

            RefreshTimesheet();
        }
    }
}