using System;
using System.Collections.Generic;
using System.Globalization;

namespace Tymra.Core;

public record ClientItem(
    Guid Id,
    string Name,
    string CurrencySymbol,
    decimal DefaultHourlyRate,
    long CreatedAtUnix
);

public record ProjectItem(
    Guid Id,
    string Name,
    Guid? ClientId,
    string ClientName,
    string ColorHex,
    decimal HourlyRate,
    bool IsBillable,
    long CreatedAtUnix
);

public record TagItem(
    Guid Id,
    string Name,
    string ColorHex
);

public record WorkTimeEntry(
    long Id,
    Guid? ProjectId,
    string ProjectName,
    string ProjectColorHex,
    string ClientName,
    string TaskDescription,
    long StartTimestampUnix,
    long? EndTimestampUnix,
    decimal HourlyRate,
    bool IsBillable,
    string Tags,
    string SourceApp
)
{
    public TimeSpan Duration
    {
        get
        {
            long end = EndTimestampUnix ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long diffSec = Math.Max(0, end - StartTimestampUnix);
            return TimeSpan.FromSeconds(diffSec);
        }
    }

    public string FormattedDuration
    {
        get
        {
            var d = Duration;
            return string.Create(CultureInfo.InvariantCulture, $"{(int)d.TotalHours:D1}:{d.Minutes:D2}:{d.Seconds:D2}");
        }
    }

    public string FormattedTimeRange
    {
        get
        {
            var start = DateTimeOffset.FromUnixTimeSeconds(StartTimestampUnix).ToLocalTime();
            string startStr = start.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (EndTimestampUnix.HasValue)
            {
                var end = DateTimeOffset.FromUnixTimeSeconds(EndTimestampUnix.Value).ToLocalTime();
                int dayDiff = (end.Date - start.Date).Days;
                string suffix = dayDiff > 0 ? string.Create(CultureInfo.InvariantCulture, $" (+{dayDiff}d)") : "";
                return $"{startStr} - {end.ToString("HH:mm", CultureInfo.InvariantCulture)}{suffix}";
            }
            return $"{startStr} - Active";
        }
    }

    public string FormattedDate => DateTimeOffset.FromUnixTimeSeconds(StartTimestampUnix).ToLocalTime().ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    public decimal EarnedAmount
    {
        get
        {
            if (!IsBillable || HourlyRate <= 0m) return 0.00m;
            long end = EndTimestampUnix ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            return BillingCalculator.CalculateExactAmount(StartTimestampUnix, end, HourlyRate, RoundingRule.Exact, 15);
        }
    }
}

public record DailyGroupedTimeEntries(
    DateTime Date,
    string FormattedDateHeader,
    TimeSpan TotalDailyDuration,
    string FormattedTotalDuration,
    IReadOnlyList<WorkTimeEntry> Entries
);

public record TimesheetDayTotalItem(
    DateTime Date,
    string DayHeader, // e.g. "Sat 29"
    TimeSpan TotalDuration,
    string FormattedDuration
);

public record TimesheetRowItem(
    Guid? ProjectId,
    string ProjectName,
    string ProjectColorHex,
    string ClientName,
    string Tags,
    bool IsBillable,
    TimeSpan[] DayDurations, // Array of 7 daily durations
    TimeSpan RowTotalDuration,
    string FormattedRowTotal
);

public record TimesheetMatrix(
    DateTime WeekStartDate,
    DateTime WeekEndDate,
    int WeekNumber,
    TimeSpan GrandTotalDuration,
    string FormattedGrandTotal,
    IReadOnlyList<TimesheetRowItem> Rows,
    IReadOnlyList<TimesheetDayTotalItem> DayTotals
);

public record ProjectBreakdownReportItem(
    string ProjectName,
    string ClientName,
    string ColorHex,
    TimeSpan TotalDuration,
    string FormattedDuration,
    decimal TotalAmount,
    double Percentage,
    Guid? ProjectId = null
);

public record HeatmapDaySlot(
    DateTime Date,
    int IntensityLevel, // 0 = empty, 1 = light, 2 = medium, 3 = high, 4 = max
    TimeSpan Duration,
    string TooltipText
);

public record DailyBarChartPoint(
    DateTime Date,
    string DateLabel,
    double TotalHours,
    string FormattedDuration
);

public record WorkDashboardMetrics(
    TimeSpan TotalSpentTime,
    string FormattedSpentTime,
    TimeSpan TotalBillableTime,
    string FormattedBillableTime,
    decimal TotalBillableAmount,
    string CurrencySymbol,
    IReadOnlyList<ProjectBreakdownReportItem> ProjectSummaries,
    IReadOnlyList<DailyBarChartPoint> DailyWorkloadPoints,
    IReadOnlyList<HeatmapDaySlot> HeatmapSlots,
    IReadOnlyList<WorkTimeEntry> RecentEntries
);
