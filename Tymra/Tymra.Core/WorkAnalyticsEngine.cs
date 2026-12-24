using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Tymra.Core;

public static class WorkAnalyticsEngine
{
    // ---------------------------------------------------------
    // 1. Executive Workspace Dashboard Analytics
    // ---------------------------------------------------------
    public static WorkDashboardMetrics ComputeDashboardMetrics(
        IEnumerable<WorkTimeEntry> entries,
        string currencySymbol = "$",
        DateTime? referenceDate = null,
        DayOfWeek weekStartDay = DayOfWeek.Saturday)
    {
        ArgumentNullException.ThrowIfNull(entries);

        var entryList = entries.ToList();

        // Snapshot clock ONCE so active entries produce consistent totals across all sections.
        long nowUnix = referenceDate.HasValue
            ? ToUnixTimeSecondsSafe(referenceDate.Value)
            : DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        DateTime today = referenceDate.HasValue
            ? (referenceDate.Value.Kind == DateTimeKind.Utc ? referenceDate.Value.ToLocalTime().Date : referenceDate.Value.Date)
            : DateTimeOffset.FromUnixTimeSeconds(nowUnix).ToLocalTime().Date;

        // 1. Global Totals (computed from single nowUnix snapshot)
        long totalSpentSec = 0;
        long totalBillableSec = 0;
        decimal totalEarned = 0.00m;
        var secondsByLocalDay = new Dictionary<DateTime, long>();

        foreach (var e in entryList)
        {
            long durSec = GetEntryDurationSeconds(e, nowUnix);
            totalSpentSec += durSec;

            if (e.IsBillable)
            {
                totalBillableSec += durSec;
                totalEarned += GetEntryEarnedAmount(e, nowUnix);
            }

            AccumulateDailySeconds(e, nowUnix, secondsByLocalDay);
        }

        TimeSpan spentSpan = TimeSpan.FromSeconds(totalSpentSec);
        TimeSpan billableSpan = TimeSpan.FromSeconds(totalBillableSec);

        // 2. Project Breakdown & Donut Chart (using same nowUnix snapshot)
        var projectSummaries = ComputeProjectBreakdownInternal(entryList, nowUnix);

        // 3. Weekly Workload Bar Chart Points (splits overnight / multi-day sessions across local days)
        DateTime weekStart = GetWeekStartDate(today, weekStartDay);
        var weeklyBarPoints = new List<DailyBarChartPoint>();

        for (int i = 0; i < 7; i++)
        {
            DateTime day = weekStart.AddDays(i);
            long daySec = secondsByLocalDay.TryGetValue(day, out long s) ? s : 0;

            TimeSpan dayDuration = TimeSpan.FromSeconds(daySec);
            string label = day.ToString("ddd", CultureInfo.InvariantCulture);

            weeklyBarPoints.Add(new DailyBarChartPoint(
                Date: day,
                DateLabel: label,
                TotalHours: Math.Round(dayDuration.TotalHours, 2, MidpointRounding.AwayFromZero),
                FormattedDuration: FormatDuration(dayDuration)
            ));
        }

        // 4. GitHub-Style Activity Heatmap Grid (Past 16 Weeks = 112 Days)
        var heatmapSlots = new List<HeatmapDaySlot>();
        DateTime heatmapStart = today.AddDays(-111);

        for (int i = 0; i < 112; i++)
        {
            DateTime slotDate = heatmapStart.AddDays(i);
            long sec = secondsByLocalDay.TryGetValue(slotDate, out long s) ? s : 0;
            TimeSpan duration = TimeSpan.FromSeconds(sec);

            // Intensity Level: 0 (<=5m), 1 (>5m to <2h), 2 (2h to <5h), 3 (5h to <8h), 4 (8h+)
            int level = 0;
            if (duration.TotalMinutes > 5) level = 1;
            if (duration.TotalHours >= 2.0) level = 2;
            if (duration.TotalHours >= 5.0) level = 3;
            if (duration.TotalHours >= 8.0) level = 4;

            string tooltip = string.Create(
                CultureInfo.InvariantCulture,
                $"{slotDate:MMM d, yyyy}: {(int)duration.TotalHours}h {duration.Minutes}m logged");
            heatmapSlots.Add(new HeatmapDaySlot(slotDate, level, duration, tooltip));
        }

        // 5. Recent Completed Entries
        var recent = entryList
            .Where(e => e.EndTimestampUnix.HasValue)
            .OrderByDescending(e => e.StartTimestampUnix)
            .Take(6)
            .ToList();

        return new WorkDashboardMetrics(
            TotalSpentTime: spentSpan,
            FormattedSpentTime: FormatDuration(spentSpan),
            TotalBillableTime: billableSpan,
            FormattedBillableTime: FormatDuration(billableSpan),
            TotalBillableAmount: totalEarned,
            CurrencySymbol: string.IsNullOrWhiteSpace(currencySymbol) ? "$" : currencySymbol,
            ProjectSummaries: projectSummaries,
            DailyWorkloadPoints: weeklyBarPoints,
            HeatmapSlots: heatmapSlots,
            RecentEntries: recent
        );
    }

    // ---------------------------------------------------------
    // 2. Weekly Timesheet Matrix Engine
    // ---------------------------------------------------------
    public static TimesheetMatrix ComputeTimesheetMatrix(
        IEnumerable<WorkTimeEntry> entries,
        IEnumerable<ProjectItem> availableProjects,
        DateTime weekReferenceDate,
        DayOfWeek weekStartDay = DayOfWeek.Saturday)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(availableProjects);

        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var entryList = entries.ToList();
        var projectList = availableProjects.ToList();

        DateTime weekStart = GetWeekStartDate(weekReferenceDate.Date, weekStartDay);
        DateTime weekEnd = weekStart.AddDays(6);
        // Use midweek (+3 days) so Saturday- or Sunday-start weeks align with their actual Mon-Fri ISO week.
        int weekNum = ISOWeek.GetWeekOfYear(weekStart.AddDays(3));

        // Precompute exact UTC Unix boundaries for each of the 7 local calendar days in this week.
        var dayBoundsUnix = new long[8];
        for (int d = 0; d <= 7; d++)
        {
            dayBoundsUnix[d] = GetLocalDayStartUnix(weekStart.AddDays(d));
        }

        long weekStartUnix = dayBoundsUnix[0];
        long weekEndExclusiveUnix = dayBoundsUnix[7];

        // Include any entry overlapping [weekStartUnix, weekEndExclusiveUnix) (handles midnight-crossing entries).
        var weekEntries = entryList
            .Where(e =>
            {
                long eStart = e.StartTimestampUnix;
                long eEnd = Math.Max(eStart, e.EndTimestampUnix ?? nowUnix);
                if (eEnd == eStart)
                {
                    return eStart >= weekStartUnix && eStart < weekEndExclusiveUnix;
                }
                return eStart < weekEndExclusiveUnix && eEnd > weekStartUnix;
            })
            .ToList();

        var distinctProjectIds = weekEntries
            .Select(e => e.ProjectId)
            .Union(projectList.Select(p => (Guid?)p.Id))
            .Distinct()
            .ToList();

        var rows = new List<TimesheetRowItem>();
        var daySecondsTotal = new long[7];

        foreach (var projId in distinctProjectIds)
        {
            var project = projectList.FirstOrDefault(p => p.Id == projId);
            var projEntries = weekEntries.Where(e => e.ProjectId == projId).ToList();
            if (projEntries.Count == 0 && project == null) continue;

            string projName = project?.Name
                ?? projEntries.Select(e => e.ProjectName?.Trim()).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n))
                ?? (projId.HasValue ? "Unnamed Project" : "General");
            string color = project?.ColorHex
                ?? projEntries.Select(e => e.ProjectColorHex).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))
                ?? "#0078D4";
            string client = project?.ClientName
                ?? projEntries.Select(e => e.ClientName).FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))
                ?? "";
            bool isBillable = project?.IsBillable ?? projEntries.Any(e => e.IsBillable);

            string tags = string.Join(", ", projEntries
                .SelectMany(e => (e.Tags ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                .Distinct(StringComparer.OrdinalIgnoreCase));

            var dayDurations = new TimeSpan[7];
            long rowTotalSec = 0;

            for (int d = 0; d < 7; d++)
            {
                long dayStart = dayBoundsUnix[d];
                long dayEnd = dayBoundsUnix[d + 1];
                long daySec = 0;

                foreach (var e in projEntries)
                {
                    long eStart = e.StartTimestampUnix;
                    long eEnd = Math.Max(eStart, e.EndTimestampUnix ?? nowUnix);
                    long segStart = Math.Max(eStart, dayStart);
                    long segEnd = Math.Min(eEnd, dayEnd);
                    if (segEnd > segStart)
                    {
                        daySec += segEnd - segStart;
                    }
                }

                dayDurations[d] = TimeSpan.FromSeconds(daySec);
                rowTotalSec += daySec;
                daySecondsTotal[d] += daySec;
            }

            TimeSpan rowTotal = TimeSpan.FromSeconds(rowTotalSec);

            rows.Add(new TimesheetRowItem(
                ProjectId: projId,
                ProjectName: projName,
                ProjectColorHex: color,
                ClientName: client,
                Tags: tags,
                IsBillable: isBillable,
                DayDurations: dayDurations,
                RowTotalDuration: rowTotal,
                FormattedRowTotal: FormatDuration(rowTotal)
            ));
        }

        // Calculate Daily Totals
        var dayTotals = new List<TimesheetDayTotalItem>();
        long grandTotalSec = 0;

        for (int d = 0; d < 7; d++)
        {
            DateTime dayDate = weekStart.AddDays(d);
            long sec = daySecondsTotal[d];
            grandTotalSec += sec;

            TimeSpan span = TimeSpan.FromSeconds(sec);
            string dayHeader = string.Create(CultureInfo.InvariantCulture, $"{dayDate:ddd} {dayDate.Day}");
            string formatted = sec > 0 ? FormatDuration(span) : "-";

            dayTotals.Add(new TimesheetDayTotalItem(dayDate, dayHeader, span, formatted));
        }

        TimeSpan grandTotal = TimeSpan.FromSeconds(grandTotalSec);

        return new TimesheetMatrix(
            WeekStartDate: weekStart,
            WeekEndDate: weekEnd,
            WeekNumber: weekNum,
            GrandTotalDuration: grandTotal,
            FormattedGrandTotal: FormatDuration(grandTotal),
            Rows: rows,
            DayTotals: dayTotals
        );
    }

    // ---------------------------------------------------------
    // 3. Project Distribution Helper
    // ---------------------------------------------------------
    public static IReadOnlyList<ProjectBreakdownReportItem> ComputeProjectBreakdown(IEnumerable<WorkTimeEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return ComputeProjectBreakdownInternal(entries.ToList(), DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }

    private static IReadOnlyList<ProjectBreakdownReportItem> ComputeProjectBreakdownInternal(
        IReadOnlyList<WorkTimeEntry> entryList,
        long nowUnix)
    {
        long totalSec = entryList.Sum(e => GetEntryDurationSeconds(e, nowUnix));
        var result = new List<ProjectBreakdownReportItem>();

        if (totalSec == 0) return result;

        // Group by ProjectId when linked so distinct clients with identically named projects never merge;
        // group unlinked entries case-insensitively by normalized ProjectName.
        var grouped = entryList.GroupBy(e => (
            ProjectId: e.ProjectId,
            UnlinkedKey: e.ProjectId.HasValue
                ? string.Empty
                : (string.IsNullOrWhiteSpace(e.ProjectName) ? "GENERAL" : e.ProjectName.Trim().ToUpperInvariant())
        ));

        foreach (var group in grouped.OrderByDescending(g => g.Sum(e => GetEntryDurationSeconds(e, nowUnix))))
        {
            var sample = group.First();
            string projName = string.IsNullOrWhiteSpace(sample.ProjectName) ? "General" : sample.ProjectName.Trim();
            long groupSec = group.Sum(e => GetEntryDurationSeconds(e, nowUnix));
            decimal groupEarned = group.Where(e => e.IsBillable).Sum(e => GetEntryEarnedAmount(e, nowUnix));

            TimeSpan duration = TimeSpan.FromSeconds(groupSec);
            double pct = Math.Clamp(Math.Round(((double)groupSec / totalSec) * 100.0, 1, MidpointRounding.AwayFromZero), 0.0, 100.0);

            result.Add(new ProjectBreakdownReportItem(
                ProjectName: projName,
                ClientName: sample.ClientName,
                ColorHex: sample.ProjectColorHex,
                TotalDuration: duration,
                FormattedDuration: FormatDuration(duration),
                TotalAmount: groupEarned,
                Percentage: pct,
                ProjectId: group.Key.ProjectId
            ));
        }

        return result;
    }

    private static long GetEntryDurationSeconds(WorkTimeEntry entry, long nowUnix)
    {
        long end = entry.EndTimestampUnix ?? nowUnix;
        return Math.Max(0L, end - entry.StartTimestampUnix);
    }

    private static decimal GetEntryEarnedAmount(WorkTimeEntry entry, long nowUnix)
    {
        if (!entry.IsBillable || entry.HourlyRate <= 0m) return 0.00m;
        long end = Math.Max(entry.StartTimestampUnix, entry.EndTimestampUnix ?? nowUnix);
        return BillingCalculator.CalculateExactAmount(entry.StartTimestampUnix, end, entry.HourlyRate, RoundingRule.Exact, 15);
    }

    private static void AccumulateDailySeconds(WorkTimeEntry entry, long nowUnix, Dictionary<DateTime, long> secondsByLocalDay)
    {
        long startUnix = entry.StartTimestampUnix;
        long endUnix = Math.Max(startUnix, entry.EndTimestampUnix ?? nowUnix);
        if (endUnix <= startUnix) return;

        DateTime startDay = DateTimeOffset.FromUnixTimeSeconds(startUnix).ToLocalTime().Date;
        DateTime endDay = DateTimeOffset.FromUnixTimeSeconds(endUnix).ToLocalTime().Date;

        for (DateTime day = startDay; day <= endDay; day = day.AddDays(1))
        {
            long dayStartUnix = GetLocalDayStartUnix(day);
            long nextDayStartUnix = GetLocalDayStartUnix(day.AddDays(1));
            long segStart = Math.Max(startUnix, dayStartUnix);
            long segEnd = Math.Min(endUnix, nextDayStartUnix);

            if (segEnd > segStart)
            {
                secondsByLocalDay[day] = secondsByLocalDay.TryGetValue(day, out long existing)
                    ? existing + (segEnd - segStart)
                    : (segEnd - segStart);
            }
        }
    }

    private static long GetLocalDayStartUnix(DateTime localDate)
    {
        var dt = DateTime.SpecifyKind(localDate.Date, DateTimeKind.Unspecified);
        var tz = TimeZoneInfo.Local;
        if (tz.IsInvalidTime(dt))
        {
            // Midnight falls inside a DST spring-forward gap in certain time zones.
            dt = dt.AddHours(1);
            while (tz.IsInvalidTime(dt))
            {
                dt = dt.AddMinutes(15);
            }
        }

        TimeSpan offset = tz.GetUtcOffset(dt);
        return new DateTimeOffset(dt, offset).ToUnixTimeSeconds();
    }

    private static long ToUnixTimeSecondsSafe(DateTime referenceDate)
    {
        if (referenceDate.Kind == DateTimeKind.Utc)
        {
            return new DateTimeOffset(referenceDate, TimeSpan.Zero).ToUnixTimeSeconds();
        }

        var dt = DateTime.SpecifyKind(referenceDate, DateTimeKind.Unspecified);
        var tz = TimeZoneInfo.Local;
        if (tz.IsInvalidTime(dt))
        {
            dt = dt.AddHours(1);
            while (tz.IsInvalidTime(dt))
            {
                dt = dt.AddMinutes(15);
            }
        }

        return new DateTimeOffset(dt, tz.GetUtcOffset(dt)).ToUnixTimeSeconds();
    }

    private static string FormatDuration(TimeSpan span)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalHours:D1}:{span.Minutes:D2}:{span.Seconds:D2}");
    }

    private static DateTime GetWeekStartDate(DateTime date, DayOfWeek startDay)
    {
        int diff = (7 + (date.DayOfWeek - startDay)) % 7;
        return date.AddDays(-1 * diff).Date;
    }
}
