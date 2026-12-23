using System;
using System.Collections.Generic;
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
        DateTime? referenceDate = null)
    {
        var entryList = entries.ToList();
        DateTime now = referenceDate ?? DateTime.Now;
        DateTime today = now.Date;

        // 1. Global Totals
        long totalSpentSec = entryList.Sum(e => (long)e.Duration.TotalSeconds);
        long totalBillableSec = entryList.Where(e => e.IsBillable).Sum(e => (long)e.Duration.TotalSeconds);
        decimal totalEarned = entryList.Where(e => e.IsBillable).Sum(e => e.EarnedAmount);

        TimeSpan spentSpan = TimeSpan.FromSeconds(totalSpentSec);
        TimeSpan billableSpan = TimeSpan.FromSeconds(totalBillableSec);

        // 2. Project Breakdown & Donut Chart
        var projectSummaries = ComputeProjectBreakdown(entryList);

        // 3. Weekly Workload Bar Chart Points (Current Week: Sat to Fri or Mon to Sun)
        DateTime weekStart = GetWeekStartDate(today, DayOfWeek.Saturday);
        var weeklyBarPoints = new List<DailyBarChartPoint>();

        for (int i = 0; i < 7; i++)
        {
            DateTime day = weekStart.AddDays(i);
            long daySec = entryList
                .Where(e => DateTimeOffset.FromUnixTimeSeconds(e.StartTimestampUnix).ToLocalTime().Date == day)
                .Sum(e => (long)e.Duration.TotalSeconds);

            TimeSpan dayDuration = TimeSpan.FromSeconds(daySec);
            string label = day.ToString("ddd"); // Sat, Sun, Mon...

            weeklyBarPoints.Add(new DailyBarChartPoint(
                Date: day,
                DateLabel: label,
                TotalHours: Math.Round(dayDuration.TotalHours, 2),
                FormattedDuration: $"{(int)dayDuration.TotalHours:D1}:{dayDuration.Minutes:D2}:{dayDuration.Seconds:D2}"
            ));
        }

        // 4. GitHub-Style Activity Heatmap Grid (Past 16 Weeks = 112 Days)
        var heatmapSlots = new List<HeatmapDaySlot>();
        DateTime heatmapStart = today.AddDays(-111);

        var entriesByDay = entryList
            .GroupBy(e => DateTimeOffset.FromUnixTimeSeconds(e.StartTimestampUnix).ToLocalTime().Date)
            .ToDictionary(g => g.Key, g => g.Sum(e => (long)e.Duration.TotalSeconds));

        for (int i = 0; i < 112; i++)
        {
            DateTime slotDate = heatmapStart.AddDays(i);
            long sec = entriesByDay.TryGetValue(slotDate, out long s) ? s : 0;
            TimeSpan duration = TimeSpan.FromSeconds(sec);

            // Intensity Level: 0 (<=5m), 1 (>5m to <2h), 2 (2h to <5h), 3 (5h to <8h), 4 (8h+)
            int level = 0;
            if (duration.TotalMinutes > 5) level = 1;
            if (duration.TotalHours >= 2.0) level = 2;
            if (duration.TotalHours >= 5.0) level = 3;
            if (duration.TotalHours >= 8.0) level = 4;

            string tooltip = $"{slotDate:MMM d, yyyy}: {(int)duration.TotalHours}h {duration.Minutes}m logged";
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
            FormattedSpentTime: $"{(int)spentSpan.TotalHours:D1}:{spentSpan.Minutes:D2}:{spentSpan.Seconds:D2}",
            TotalBillableTime: billableSpan,
            FormattedBillableTime: $"{(int)billableSpan.TotalHours:D1}:{billableSpan.Minutes:D2}:{billableSpan.Seconds:D2}",
            TotalBillableAmount: totalEarned,
            CurrencySymbol: currencySymbol,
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
        var entryList = entries.ToList();
        var projectList = availableProjects.ToList();

        DateTime weekStart = GetWeekStartDate(weekReferenceDate.Date, weekStartDay);
        DateTime weekEnd = weekStart.AddDays(6);
        int weekNum = System.Globalization.ISOWeek.GetWeekOfYear(weekStart);

        // Group entries by project within this 7-day window
        var weekEntries = entryList
            .Where(e =>
            {
                DateTime d = DateTimeOffset.FromUnixTimeSeconds(e.StartTimestampUnix).ToLocalTime().Date;
                return d >= weekStart && d <= weekEnd;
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
            string projName = project?.Name ?? (projId.HasValue ? "Unnamed Project" : "General");
            string color = project?.ColorHex ?? "#0078D4";
            string client = project?.ClientName ?? "";
            bool isBillable = project?.IsBillable ?? true;

            var projEntries = weekEntries.Where(e => e.ProjectId == projId).ToList();
            if (projEntries.Count == 0 && project == null) continue;

            var dayDurations = new TimeSpan[7];
            long rowTotalSec = 0;

            for (int d = 0; d < 7; d++)
            {
                DateTime dayDate = weekStart.AddDays(d);
                long daySec = projEntries
                    .Where(e => DateTimeOffset.FromUnixTimeSeconds(e.StartTimestampUnix).ToLocalTime().Date == dayDate)
                    .Sum(e => (long)e.Duration.TotalSeconds);

                dayDurations[d] = TimeSpan.FromSeconds(daySec);
                rowTotalSec += daySec;
                daySecondsTotal[d] += daySec;
            }

            TimeSpan rowTotal = TimeSpan.FromSeconds(rowTotalSec);
            string formattedRowTotal = $"{(int)rowTotal.TotalHours:D1}:{rowTotal.Minutes:D2}:{rowTotal.Seconds:D2}";

            rows.Add(new TimesheetRowItem(
                ProjectId: projId,
                ProjectName: projName,
                ProjectColorHex: color,
                ClientName: client,
                Tags: "",
                IsBillable: isBillable,
                DayDurations: dayDurations,
                RowTotalDuration: rowTotal,
                FormattedRowTotal: formattedRowTotal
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
            string dayHeader = $"{dayDate:ddd} {dayDate.Day}"; // e.g. "Sat 29"
            string formatted = sec > 0 ? $"{(int)span.TotalHours:D1}:{span.Minutes:D2}:{span.Seconds:D2}" : "-";

            dayTotals.Add(new TimesheetDayTotalItem(dayDate, dayHeader, span, formatted));
        }

        TimeSpan grandTotal = TimeSpan.FromSeconds(grandTotalSec);
        string formattedGrand = $"{(int)grandTotal.TotalHours:D1}:{grandTotal.Minutes:D2}:{grandTotal.Seconds:D2}";

        return new TimesheetMatrix(
            WeekStartDate: weekStart,
            WeekEndDate: weekEnd,
            WeekNumber: weekNum,
            GrandTotalDuration: grandTotal,
            FormattedGrandTotal: formattedGrand,
            Rows: rows,
            DayTotals: dayTotals
        );
    }

    // ---------------------------------------------------------
    // 3. Project Distribution Helper
    // ---------------------------------------------------------
    public static IReadOnlyList<ProjectBreakdownReportItem> ComputeProjectBreakdown(IEnumerable<WorkTimeEntry> entries)
    {
        var entryList = entries.ToList();
        long totalSec = entryList.Sum(e => (long)e.Duration.TotalSeconds);
        var result = new List<ProjectBreakdownReportItem>();

        if (totalSec == 0) return result;

        var grouped = entryList.GroupBy(e => string.IsNullOrWhiteSpace(e.ProjectName) ? "General" : e.ProjectName);

        foreach (var group in grouped.OrderByDescending(g => g.Sum(e => (long)e.Duration.TotalSeconds)))
        {
            string projName = group.Key;
            var sample = group.First();
            long groupSec = group.Sum(e => (long)e.Duration.TotalSeconds);
            decimal groupEarned = group.Where(e => e.IsBillable).Sum(e => e.EarnedAmount);

            TimeSpan duration = TimeSpan.FromSeconds(groupSec);
            double pct = Math.Round(((double)groupSec / totalSec) * 100.0, 1);

            result.Add(new ProjectBreakdownReportItem(
                ProjectName: projName,
                ClientName: sample.ClientName,
                ColorHex: sample.ProjectColorHex,
                TotalDuration: duration,
                FormattedDuration: $"{(int)duration.TotalHours:D1}:{duration.Minutes:D2}:{duration.Seconds:D2}",
                TotalAmount: groupEarned,
                Percentage: pct
            ));
        }

        return result;
    }

    private static DateTime GetWeekStartDate(DateTime date, DayOfWeek startDay)
    {
        int diff = (7 + (date.DayOfWeek - startDay)) % 7;
        return date.AddDays(-1 * diff).Date;
    }
}