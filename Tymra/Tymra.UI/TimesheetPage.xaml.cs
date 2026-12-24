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
using System.Text.RegularExpressions;
using Tymra.Core;

namespace Tymra.UI
{
    public class TimesheetRowViewModel : INotifyPropertyChanged
    {
        public Guid? ProjectId { get; set; }
        public string ProjectName { get; set; } = "General";
        public string ClientNameSubtitle { get; set; } = "";
        public Brush ProjectColorBrush { get; set; } = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));

        private Visibility _billableIconVisibility = Visibility.Visible;
        public Visibility BillableIconVisibility
        {
            get => _billableIconVisibility;
            set
            {
                if (_billableIconVisibility != value)
                {
                    _billableIconVisibility = value;
                    OnPropertyChanged(nameof(BillableIconVisibility));
                }
            }
        }

        private string _day0Text = "-";
        public string Day0Text
        {
            get => _day0Text;
            set { if (_day0Text != value) { _day0Text = value; OnPropertyChanged(nameof(Day0Text)); } }
        }

        private string _day1Text = "-";
        public string Day1Text
        {
            get => _day1Text;
            set { if (_day1Text != value) { _day1Text = value; OnPropertyChanged(nameof(Day1Text)); } }
        }

        private string _day2Text = "-";
        public string Day2Text
        {
            get => _day2Text;
            set { if (_day2Text != value) { _day2Text = value; OnPropertyChanged(nameof(Day2Text)); } }
        }

        private string _day3Text = "-";
        public string Day3Text
        {
            get => _day3Text;
            set { if (_day3Text != value) { _day3Text = value; OnPropertyChanged(nameof(Day3Text)); } }
        }

        private string _day4Text = "-";
        public string Day4Text
        {
            get => _day4Text;
            set { if (_day4Text != value) { _day4Text = value; OnPropertyChanged(nameof(Day4Text)); } }
        }

        private string _day5Text = "-";
        public string Day5Text
        {
            get => _day5Text;
            set { if (_day5Text != value) { _day5Text = value; OnPropertyChanged(nameof(Day5Text)); } }
        }

        private string _day6Text = "-";
        public string Day6Text
        {
            get => _day6Text;
            set { if (_day6Text != value) { _day6Text = value; OnPropertyChanged(nameof(Day6Text)); } }
        }

        private string _formattedRowTotal = "0:00:00";
        public string FormattedRowTotal
        {
            get => _formattedRowTotal;
            set
            {
                if (_formattedRowTotal != value)
                {
                    _formattedRowTotal = value;
                    OnPropertyChanged(nameof(FormattedRowTotal));
                }
            }
        }

        public void SetDayText(int dayIndex, string value)
        {
            switch (dayIndex)
            {
                case 0: Day0Text = value; break;
                case 1: Day1Text = value; break;
                case 2: Day2Text = value; break;
                case 3: Day3Text = value; break;
                case 4: Day4Text = value; break;
                case 5: Day5Text = value; break;
                case 6: Day6Text = value; break;
            }
        }

        public string GetDayText(int dayIndex) => dayIndex switch
        {
            0 => Day0Text,
            1 => Day1Text,
            2 => Day2Text,
            3 => Day3Text,
            4 => Day4Text,
            5 => Day5Text,
            6 => Day6Text,
            _ => "-"
        };

        public event PropertyChangedEventHandler? PropertyChanged;
        public void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed partial class TimesheetPage : Page
    {
        private const long MaxAllowedInputHours = 9999;

        private DateTime _currentWeekReferenceDate = DateTime.Now.Date;
        private readonly ObservableCollection<TimesheetRowViewModel> _rowViewModels = new();
        private WorkTrackingRepository? _repository;
        private TimesheetMatrix? _currentMatrix;
        private readonly System.Runtime.CompilerServices.ConditionalWeakTable<TextBox, string> _cellOriginalTexts = new();
        private bool _isDialogOpen;

        public TimesheetPage()
        {
            this.InitializeComponent();
            this.NavigationCacheMode = NavigationCacheMode.Required;

            TimesheetRowsItemsControl.ItemsSource = _rowViewModels;

            _repository = MainWindow.Current?.WorkRepository;

            TopTrackerBar.OnTimerStateChanged += isRunning =>
            {
                DispatcherQueue.TryEnqueue(() => RefreshTimesheet(inPlaceIfMatching: true));
            };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            TopTrackerBar.RefreshProjects();
            TopTrackerBar.CheckAndRestoreActiveEntry();
            RefreshTimesheet(inPlaceIfMatching: false);
        }

        private static long LocalDateToUnixSeconds(DateTime localTime)
        {
            DateTime safeLocal = AlarmEngine.ResolveValidLocalTime(localTime, DateTimeKind.Local);
            return new DateTimeOffset(safeLocal).ToUnixTimeSeconds();
        }

        private static DateTime GetWeekStartDate(DateTime date, DayOfWeek startDay)
        {
            int diff = (7 + (date.DayOfWeek - startDay)) % 7;
            return date.AddDays(-diff).Date;
        }

        private void PrevWeek_Click(object sender, RoutedEventArgs e)
        {
            _currentWeekReferenceDate = _currentWeekReferenceDate.AddDays(-7);
            RefreshTimesheet(inPlaceIfMatching: false);
        }

        private void NextWeek_Click(object sender, RoutedEventArgs e)
        {
            _currentWeekReferenceDate = _currentWeekReferenceDate.AddDays(7);
            RefreshTimesheet(inPlaceIfMatching: false);
        }

        private void RefreshTimesheet(bool inPlaceIfMatching = false)
        {
            if (_repository == null) return;

            var allProjects = _repository.GetAllProjects();

            // Query wide 14-day window around reference date (DST-safe)
            long startUnix = LocalDateToUnixSeconds(_currentWeekReferenceDate.AddDays(-14));
            long endUnix = LocalDateToUnixSeconds(_currentWeekReferenceDate.AddDays(14));

            var entries = _repository.GetEntriesByRange(startUnix, endUnix);
            _currentMatrix = WorkAnalyticsEngine.ComputeTimesheetMatrix(entries, allProjects, _currentWeekReferenceDate, DayOfWeek.Saturday);

            // 1. Header & Week Title (exact Sat-start week date comparison works 7 days a week and across years)
            DateTime currentWeekStart = GetWeekStartDate(DateTime.Now.Date, DayOfWeek.Saturday);
            string weekPrefix = _currentMatrix.WeekStartDate.Date == currentWeekStart
                ? "This week"
                : $"{_currentMatrix.WeekStartDate:MMM d} - {_currentMatrix.WeekEndDate:MMM d}";
            WeekRangeHeader.Text = $"{weekPrefix} · W{_currentMatrix.WeekNumber}";
            WeekGrandTotalText.Text = _currentMatrix.FormattedGrandTotal;
            FooterGrandTotalText.Text = _currentMatrix.FormattedGrandTotal;

            // 2. Set 7 Day Column Headers & Daily Totals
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

            // 3. Update rows in place when structure matches so Tab focus across TextBoxes is preserved
            if (inPlaceIfMatching && CanUpdateRowsInPlace(_currentMatrix.Rows))
            {
                for (int i = 0; i < _currentMatrix.Rows.Count; i++)
                {
                    var r = _currentMatrix.Rows[i];
                    var vm = _rowViewModels[i];
                    vm.BillableIconVisibility = r.IsBillable ? Visibility.Visible : Visibility.Collapsed;
                    vm.Day0Text = FormatCellDuration(r.DayDurations[0]);
                    vm.Day1Text = FormatCellDuration(r.DayDurations[1]);
                    vm.Day2Text = FormatCellDuration(r.DayDurations[2]);
                    vm.Day3Text = FormatCellDuration(r.DayDurations[3]);
                    vm.Day4Text = FormatCellDuration(r.DayDurations[4]);
                    vm.Day5Text = FormatCellDuration(r.DayDurations[5]);
                    vm.Day6Text = FormatCellDuration(r.DayDurations[6]);
                    vm.FormattedRowTotal = r.FormattedRowTotal;
                }
                return;
            }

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

        private bool CanUpdateRowsInPlace(IReadOnlyList<TimesheetRowItem> newRows)
        {
            if (newRows.Count != _rowViewModels.Count) return false;
            for (int i = 0; i < newRows.Count; i++)
            {
                if (newRows[i].ProjectId != _rowViewModels[i].ProjectId ||
                    !string.Equals(newRows[i].ProjectName, _rowViewModels[i].ProjectName, StringComparison.Ordinal))
                {
                    return false;
                }
            }
            return true;
        }

        private static string FormatCellDuration(TimeSpan span)
        {
            if (span <= TimeSpan.Zero) return "-";
            return string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalHours:D1}:{span.Minutes:D2}:{span.Seconds:D2}");
        }

        private void Cell_GotFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb)
            {
                _cellOriginalTexts.Remove(tb);
                _cellOriginalTexts.Add(tb, tb.Text ?? "-");
            }
        }

        private static void RestoreCellText(TextBox tb, TimesheetRowViewModel rowVm, int dayIndex, string originalText)
        {
            rowVm.SetDayText(dayIndex, originalText);
            tb.Text = originalText;
        }

        private async void Cell_LostFocus(object sender, RoutedEventArgs e)
        {
            try
            {
                if (sender is not TextBox tb || tb.DataContext is not TimesheetRowViewModel rowVm || !int.TryParse(tb.Tag?.ToString(), out int dayIndex))
                {
                    return;
                }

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
                    RestoreCellText(tb, rowVm, dayIndex, originalText);
                    return;
                }

                TimeSpan newDuration = parsedDuration.Value;
                long targetTotalSec = (long)Math.Round(newDuration.TotalSeconds, MidpointRounding.AwayFromZero);

                // Reject non-zero sub-second inputs that round to 0s so entries are never silently wiped or created as 0s ghosts
                if (newDuration > TimeSpan.Zero && targetTotalSec <= 0)
                {
                    RestoreCellText(tb, rowVm, dayIndex, originalText);
                    return;
                }

                long searchStart = LocalDateToUnixSeconds(targetDate.Date);
                long searchEnd = LocalDateToUnixSeconds(targetDate.Date.AddDays(1)) - 1;

                var existing = _repository.GetEntriesByRange(searchStart, searchEnd)
                    .Where(x => x.ProjectId == rowVm.ProjectId && x.StartTimestampUnix >= searchStart && x.StartTimestampUnix <= searchEnd)
                    .OrderBy(x => x.StartTimestampUnix)
                    .ToList();

                bool touchedActiveEntry = false;

                var project = rowVm.ProjectId.HasValue
                    ? _repository.GetAllProjects().FirstOrDefault(p => p.Id == rowVm.ProjectId.Value)
                    : null;

                if (targetTotalSec > 0)
                {
                    if (existing.Count > 0)
                    {
                        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                        long otherSumSec = existing.Skip(1).Sum(x =>
                        {
                            long end = x.EndTimestampUnix ?? nowUnix;
                            return Math.Max(0L, end - x.StartTimestampUnix);
                        });
                        var first = existing[0];
                        long firstTargetSec = targetTotalSec - otherSumSec;

                        if (firstTargetSec > 0)
                        {
                            // Freeze any active secondary entries at nowUnix so the edited cell total remains exact
                            for (int i = 1; i < existing.Count; i++)
                            {
                                if (!existing[i].EndTimestampUnix.HasValue)
                                {
                                    long stoppedEnd = Math.Max(existing[i].StartTimestampUnix, nowUnix);
                                    _repository.UpdateEntry(existing[i] with { EndTimestampUnix = stoppedEnd });
                                    touchedActiveEntry = true;
                                }
                            }

                            long newEnd = first.StartTimestampUnix + firstTargetSec;
                            _repository.UpdateEntry(first with { EndTimestampUnix = newEnd });
                            if (!first.EndTimestampUnix.HasValue) touchedActiveEntry = true;
                        }
                        else
                        {
                            // Reducing below secondary entries requires deleting existing[1..n]: ask for explicit confirmation first
                            if (_isDialogOpen || this.XamlRoot == null)
                            {
                                RestoreCellText(tb, rowVm, dayIndex, originalText);
                                return;
                            }

                            int secondaryCount = existing.Count - 1;
                            _isDialogOpen = true;
                            ContentDialogResult consolidateResult;
                            try
                            {
                                var confirmConsolidate = new ContentDialog
                                {
                                    Title = "Consolidate & Delete Entries?",
                                    Content = $"Reducing this cell to {FormatCellDuration(TimeSpan.FromSeconds(targetTotalSec))} will delete {secondaryCount} secondary {(secondaryCount == 1 ? "entry" : "entries")} for '{rowVm.ProjectName}' on {targetDate:ddd, MMM d} and consolidate into 1 entry. Continue?",
                                    PrimaryButtonText = "Consolidate",
                                    CloseButtonText = "Cancel",
                                    DefaultButton = ContentDialogButton.Close,
                                    XamlRoot = this.XamlRoot
                                };
                                consolidateResult = await confirmConsolidate.ShowAsync();
                            }
                            finally
                            {
                                _isDialogOpen = false;
                            }

                            if (consolidateResult != ContentDialogResult.Primary)
                            {
                                RestoreCellText(tb, rowVm, dayIndex, originalText);
                                return;
                            }

                            for (int i = 1; i < existing.Count; i++)
                            {
                                if (!existing[i].EndTimestampUnix.HasValue) touchedActiveEntry = true;
                                _repository.DeleteEntry(existing[i].Id);
                            }
                            long newEnd = first.StartTimestampUnix + targetTotalSec;
                            _repository.UpdateEntry(first with { EndTimestampUnix = newEnd });
                            if (!first.EndTimestampUnix.HasValue) touchedActiveEntry = true;
                        }

                        if (touchedActiveEntry) MainWindow.Current?.NotifyActiveEntryChanged();
                    }
                    else
                    {
                        long startOfDayUnix = LocalDateToUnixSeconds(targetDate.Date.AddHours(9));
                        long endOfDayUnix = startOfDayUnix + targetTotalSec;
                        bool isBillable = project != null
                            ? project.IsBillable
                            : rowVm.BillableIconVisibility == Visibility.Visible;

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
                            IsBillable: isBillable,
                            Tags: "",
                            SourceApp: "Timesheet"
                        ));
                    }
                }
                else if (existing.Count > 0)
                {
                    if (_isDialogOpen || this.XamlRoot == null)
                    {
                        RestoreCellText(tb, rowVm, dayIndex, originalText);
                        return;
                    }

                    _isDialogOpen = true;
                    ContentDialogResult clearResult;
                    try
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
                        clearResult = await dialog.ShowAsync();
                    }
                    finally
                    {
                        _isDialogOpen = false;
                    }

                    if (clearResult != ContentDialogResult.Primary)
                    {
                        RestoreCellText(tb, rowVm, dayIndex, originalText);
                        return;
                    }

                    foreach (var entry in existing)
                    {
                        if (!entry.EndTimestampUnix.HasValue) touchedActiveEntry = true;
                        _repository.DeleteEntry(entry.Id);
                    }
                    if (touchedActiveEntry) MainWindow.Current?.NotifyActiveEntryChanged();
                }

                // Update grid in place so Tab focus stays on the next TextBox without rebuilding the visual tree
                RefreshTimesheet(inPlaceIfMatching: true);
                _cellOriginalTexts.Remove(tb);
                _cellOriginalTexts.Add(tb, rowVm.GetDayText(dayIndex));
            }
            catch (Exception ex)
            {
                AppLogger.LogError("TimesheetPage", $"Cell_LostFocus failed: {ex}");
            }
        }

        internal static TimeSpan? ParseTimeInput(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return TimeSpan.Zero;

            string text = input.Trim().ToLowerInvariant();
            if (text == "-" || text == "0") return TimeSpan.Zero;
            if (text.StartsWith("-", StringComparison.Ordinal)) return null;

            // Format 1: Explicit colon-separated H:M or H:M:S FIRST (never TimeSpan.TryParse, which turns "24:00:00" into 24 days!)
            if (text.Contains(':'))
            {
                string[] parts = text.Split(':');
                if (parts.Length is 2 or 3 &&
                    long.TryParse(parts[0].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long h) &&
                    int.TryParse(parts[1].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int m) &&
                    h >= 0 && h <= MaxAllowedInputHours && m >= 0 && m < 60)
                {
                    int s = 0;
                    if (parts.Length == 3)
                    {
                        if (!int.TryParse(parts[2].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out s) || s < 0 || s >= 60)
                        {
                            return null;
                        }
                    }

                    return TimeSpan.FromSeconds(h * 3600L + m * 60L + s);
                }

                return null;
            }

            // Format 2: Compound "1h 30m" / "1h30m" / "1.5h" / "45m"
            var compound = Regex.Match(text, @"^(?:(\d+(?:[.,]\d+)?)\s*h)?\s*(?:(\d+(?:[.,]\d+)?)\s*m)?$");
            if (compound.Success && (compound.Groups[1].Success || compound.Groups[2].Success))
            {
                double hVal = 0.0;
                double mVal = 0.0;

                if (compound.Groups[1].Success)
                {
                    string hRaw = compound.Groups[1].Value.Replace(',', '.');
                    if (!double.TryParse(hRaw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out hVal) ||
                        !double.IsFinite(hVal) || hVal < 0)
                    {
                        return null;
                    }
                }

                if (compound.Groups[2].Success)
                {
                    string mRaw = compound.Groups[2].Value.Replace(',', '.');
                    if (!double.TryParse(mRaw, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out mVal) ||
                        !double.IsFinite(mVal) || mVal < 0)
                    {
                        return null;
                    }
                }

                double totalHours = hVal + (mVal / 60.0);
                if (!double.IsFinite(totalHours) || totalHours < 0 || totalHours > MaxAllowedInputHours)
                {
                    return null;
                }

                long totalSec = (long)Math.Round(totalHours * 3600.0, MidpointRounding.AwayFromZero);
                if (totalHours > 0 && totalSec == 0) return null;
                return TimeSpan.FromSeconds(totalSec);
            }

            // Format 3: Decimal hours ("1.5" or locale "1,5") without AllowThousands / scientific / NaN / Infinity
            const NumberStyles DecimalStyle = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;
            bool parsedDecimal = double.TryParse(text, DecimalStyle, CultureInfo.CurrentCulture, out double hoursDecimal);
            if (!parsedDecimal && !text.Contains(','))
            {
                parsedDecimal = double.TryParse(text, DecimalStyle, CultureInfo.InvariantCulture, out hoursDecimal);
            }

            if (parsedDecimal)
            {
                if (!double.IsFinite(hoursDecimal) || hoursDecimal < 0 || hoursDecimal > MaxAllowedInputHours)
                {
                    return null;
                }

                long totalSec = (long)Math.Round(hoursDecimal * 3600.0, MidpointRounding.AwayFromZero);
                if (hoursDecimal > 0 && totalSec == 0) return null;
                return TimeSpan.FromSeconds(totalSec);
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
            if (_repository == null || _currentMatrix == null || _isDialogOpen || this.XamlRoot == null) return;

            try
            {
                DateTime prevWeekStart = _currentMatrix.WeekStartDate.AddDays(-7);
                long startUnix = LocalDateToUnixSeconds(prevWeekStart);
                long endUnix = LocalDateToUnixSeconds(prevWeekStart.AddDays(7)) - 1;

                // Query previous week FIRST (excluding active entries & entries whose start date is outside last week)
                var copyablePrevEntries = _repository.GetEntriesByRange(startUnix, endUnix)
                    .Where(pe =>
                    {
                        if (!pe.EndTimestampUnix.HasValue) return false;
                        DateTime prevLocalDate = DateTimeOffset.FromUnixTimeSeconds(pe.StartTimestampUnix).ToLocalTime().Date;
                        int offset = (int)(prevLocalDate - prevWeekStart.Date).TotalDays;
                        return offset >= 0 && offset <= 6;
                    })
                    .ToList();

                if (copyablePrevEntries.Count == 0)
                {
                    _isDialogOpen = true;
                    try
                    {
                        var emptyInfo = new ContentDialog
                        {
                            Title = "Nothing to Copy",
                            Content = "There are no completed entries from the previous week to copy.",
                            CloseButtonText = "OK",
                            XamlRoot = this.XamlRoot
                        };
                        await emptyInfo.ShowAsync();
                    }
                    finally
                    {
                        _isDialogOpen = false;
                    }
                    return;
                }

                long targetStart = LocalDateToUnixSeconds(_currentMatrix.WeekStartDate);
                long targetEnd = LocalDateToUnixSeconds(_currentMatrix.WeekStartDate.AddDays(7)) - 1;
                var existingTarget = _repository.GetEntriesByRange(targetStart, targetEnd);
                if (existingTarget.Count > 0)
                {
                    _isDialogOpen = true;
                    ContentDialogResult confirmResult;
                    try
                    {
                        var confirm = new ContentDialog
                        {
                            Title = "Week Already Has Entries",
                            Content = $"This week already contains {existingTarget.Count} {(existingTarget.Count == 1 ? "entry" : "entries")}. Copy {copyablePrevEntries.Count} {(copyablePrevEntries.Count == 1 ? "entry" : "entries")} from last week anyway?",
                            PrimaryButtonText = "Copy Anyway",
                            CloseButtonText = "Cancel",
                            DefaultButton = ContentDialogButton.Close,
                            XamlRoot = this.XamlRoot
                        };
                        confirmResult = await confirm.ShowAsync();
                    }
                    finally
                    {
                        _isDialogOpen = false;
                    }

                    if (confirmResult != ContentDialogResult.Primary) return;
                }

                foreach (var pe in copyablePrevEntries)
                {
                    DateTime prevLocal = DateTimeOffset.FromUnixTimeSeconds(pe.StartTimestampUnix).ToLocalTime().DateTime;
                    int dayOffset = (int)(prevLocal.Date - prevWeekStart.Date).TotalDays;
                    if (dayOffset < 0 || dayOffset > 6) continue;

                    DateTime targetDate = _currentMatrix.WeekStartDate.AddDays(dayOffset);
                    DateTime newStartLocal = targetDate.Date.Add(prevLocal.TimeOfDay);
                    long newStart = LocalDateToUnixSeconds(newStartLocal);
                    long newEnd = newStart + (long)pe.Duration.TotalSeconds;

                    _repository.CreateManualEntry(pe with { Id = 0, StartTimestampUnix = newStart, EndTimestampUnix = newEnd });
                }

                RefreshTimesheet(inPlaceIfMatching: false);
            }
            catch (Exception ex)
            {
                AppLogger.LogError("TimesheetPage", $"CopyLastWeek_Click failed: {ex}");
            }
        }
    }
}