using System;
using System.Collections.Generic;
using System.Linq;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class WorkAnalyticsEngineTests
{
    private static long LocalToUnix(DateTime localDateTime)
    {
        var dt = DateTime.SpecifyKind(localDateTime, DateTimeKind.Unspecified);
        return new DateTimeOffset(dt, TimeZoneInfo.Local.GetUtcOffset(dt)).ToUnixTimeSeconds();
    }

    [Fact]
    public void ComputeDashboardMetrics_SplitsOvernightSessionAcrossLocalDaysAndPopulates16WeekHeatmap()
    {
        // Choose a Saturday-start week: Sat 2026-08-15 .. Fri 2026-08-21
        // Session from Sun 2026-08-16 22:00 to Mon 2026-08-17 03:00 -> 2h on Sun, 3h on Mon
        DateTime refDate = new(2026, 8, 17, 15, 0, 0, DateTimeKind.Local);
        long startUnix = LocalToUnix(new DateTime(2026, 8, 16, 22, 0, 0));
        long endUnix = LocalToUnix(new DateTime(2026, 8, 17, 3, 0, 0));

        var entries = new List<WorkTimeEntry>
        {
            new(1, Guid.NewGuid(), "Backend", "#0078D4", "Acme", "Night Deploy", startUnix, endUnix, 100m, true, "ops", "")
        };

        var metrics = WorkAnalyticsEngine.ComputeDashboardMetrics(entries, "$", refDate, DayOfWeek.Saturday);

        Assert.Equal(TimeSpan.FromHours(5), metrics.TotalSpentTime);
        Assert.Equal(TimeSpan.FromHours(5), metrics.TotalBillableTime);
        Assert.Equal(500.00m, metrics.TotalBillableAmount);

        // Weekly bar chart: 7 days starting Saturday 2026-08-15
        Assert.Equal(7, metrics.DailyWorkloadPoints.Count);
        var sunPoint = metrics.DailyWorkloadPoints.Single(p => p.Date == new DateTime(2026, 8, 16));
        var monPoint = metrics.DailyWorkloadPoints.Single(p => p.Date == new DateTime(2026, 8, 17));
        Assert.Equal(2.0, sunPoint.TotalHours);
        Assert.Equal(3.0, monPoint.TotalHours);

        // 16-week heatmap = 112 days ending on today (2026-08-17)
        Assert.Equal(112, metrics.HeatmapSlots.Count);
        Assert.Equal(new DateTime(2026, 8, 17), metrics.HeatmapSlots[^1].Date);
        var sunSlot = metrics.HeatmapSlots.Single(s => s.Date == new DateTime(2026, 8, 16));
        var monSlot = metrics.HeatmapSlots.Single(s => s.Date == new DateTime(2026, 8, 17));
        Assert.Equal(TimeSpan.FromHours(2), sunSlot.Duration);
        Assert.Equal(2, sunSlot.IntensityLevel); // >= 2h
        Assert.Equal(TimeSpan.FromHours(3), monSlot.Duration);
        Assert.Equal(2, monSlot.IntensityLevel);
    }

    [Fact]
    public void ComputeDashboardMetrics_ActiveEntrySnapshotConsistency_NeverExceedsTotalOr100Percent()
    {
        DateTime refLocal = new(2026, 8, 17, 14, 0, 0, DateTimeKind.Local);
        long refUnix = LocalToUnix(refLocal);

        var entries = new List<WorkTimeEntry>
        {
            // Active billable entry started 2 hours before refLocal
            new(1, Guid.NewGuid(), "ActiveProj", "#0078D4", "Client", "Live Work", refUnix - 7200, null, 150m, true, "", ""),
            // Completed non-billable entry of 1 hour
            new(2, Guid.NewGuid(), "Internal", "#107C41", "", "Sync", refUnix - 10800, refUnix - 7200, 0m, false, "", "")
        };

        var metrics = WorkAnalyticsEngine.ComputeDashboardMetrics(entries, "$", refLocal);

        Assert.Equal(TimeSpan.FromHours(3), metrics.TotalSpentTime);
        Assert.Equal(TimeSpan.FromHours(2), metrics.TotalBillableTime);
        Assert.True(metrics.TotalBillableTime <= metrics.TotalSpentTime);
        Assert.Equal(300.00m, metrics.TotalBillableAmount);
        Assert.All(metrics.ProjectSummaries, s => Assert.InRange(s.Percentage, 0.0, 100.0));
        Assert.Equal(100.0, metrics.ProjectSummaries.Sum(s => s.Percentage), precision: 1);
    }

    [Fact]
    public void ComputeTimesheetMatrix_SaturdayStartIsoWeek_ReportsAccurateWeekNumber()
    {
        // Sat Dec 28, 2024 – Fri Jan 3, 2025: midweek is Tue Dec 31 / Wed Jan 1, 2025 -> ISO Week 1 (NOT Week 52!)
        var satDec28 = new DateTime(2024, 12, 28);
        var matrix = WorkAnalyticsEngine.ComputeTimesheetMatrix(
            Array.Empty<WorkTimeEntry>(),
            Array.Empty<ProjectItem>(),
            satDec28,
            DayOfWeek.Saturday);

        Assert.Equal(new DateTime(2024, 12, 28), matrix.WeekStartDate);
        Assert.Equal(new DateTime(2025, 1, 3), matrix.WeekEndDate);
        Assert.Equal(1, matrix.WeekNumber);
    }

    [Fact]
    public void ComputeTimesheetMatrix_SplitsOvernightEntriesAndPreservesDeletedOrUnlinkedProjectMetadata()
    {
        // Week: Sat 2026-08-15 (day 0) .. Fri 2026-08-21 (day 6)
        Guid deletedProjId = Guid.NewGuid();
        long startUnix = LocalToUnix(new DateTime(2026, 8, 15, 23, 0, 0)); // Sat 23:00
        long endUnix = LocalToUnix(new DateTime(2026, 8, 16, 2, 0, 0));    // Sun 02:00 (1h Sat + 2h Sun)

        var entries = new List<WorkTimeEntry>
        {
            // Deleted project (ProjectId not in availableProjects): should retain name, IsBillable=false, and tags
            new(1, deletedProjId, "Legacy App", "#FF5500", "Old Client", "Maintenance", startUnix, endUnix, 0m, false, "backend, urgent", ""),
            // Unlinked entry (ProjectId == null): retains its name & tags
            new(2, null, "Ad-hoc Research", "#888888", "", "Reading", LocalToUnix(new DateTime(2026, 8, 17, 10, 0, 0)), LocalToUnix(new DateTime(2026, 8, 17, 11, 30, 0)), 0m, false, "research", "")
        };

        var matrix = WorkAnalyticsEngine.ComputeTimesheetMatrix(
            entries,
            Array.Empty<ProjectItem>(),
            new DateTime(2026, 8, 17),
            DayOfWeek.Saturday);

        Assert.Equal(2, matrix.Rows.Count);

        var deletedRow = matrix.Rows.Single(r => r.ProjectId == deletedProjId);
        Assert.Equal("Legacy App", deletedRow.ProjectName);
        Assert.False(deletedRow.IsBillable);
        Assert.Contains("backend", deletedRow.Tags);
        Assert.Contains("urgent", deletedRow.Tags);
        Assert.Equal(TimeSpan.FromHours(1), deletedRow.DayDurations[0]); // Saturday
        Assert.Equal(TimeSpan.FromHours(2), deletedRow.DayDurations[1]); // Sunday
        Assert.Equal(TimeSpan.FromHours(3), deletedRow.RowTotalDuration);

        var unlinkedRow = matrix.Rows.Single(r => r.ProjectId == null);
        Assert.Equal("Ad-hoc Research", unlinkedRow.ProjectName);
        Assert.False(unlinkedRow.IsBillable);
        Assert.Equal("research", unlinkedRow.Tags);
        Assert.Equal(TimeSpan.FromMinutes(90), unlinkedRow.DayDurations[2]); // Monday

        Assert.Equal(TimeSpan.FromHours(4.5), matrix.GrandTotalDuration);
    }

    [Fact]
    public void ComputeProjectBreakdown_SeparatesDistinctProjectIdsWithIdenticalNames()
    {
        Guid projA = Guid.NewGuid();
        Guid projB = Guid.NewGuid();
        long start = 1_700_000_000;

        var entries = new List<WorkTimeEntry>
        {
            new(1, projA, "Website Redesign", "#0078D4", "Client Alpha", "Header", start, start + 3600, 100m, true, "", ""),
            new(2, projB, "Website Redesign", "#107C41", "Client Beta", "Footer", start, start + 7200, 200m, true, "", ""),
            // Two unlinked entries differing only in case should merge
            new(3, null, "consulting", "#888888", "", "Call 1", start, start + 1800, 0m, false, "", ""),
            new(4, null, "Consulting", "#888888", "", "Call 2", start, start + 1800, 0m, false, "", "")
        };

        var breakdown = WorkAnalyticsEngine.ComputeProjectBreakdown(entries);

        Assert.Equal(3, breakdown.Count);
        var itemB = breakdown.Single(b => b.ProjectId == projB);
        var itemA = breakdown.Single(b => b.ProjectId == projA);
        var unlinked = breakdown.Single(b => b.ProjectId == null);

        Assert.Equal("Client Beta", itemB.ClientName);
        Assert.Equal(400.00m, itemB.TotalAmount);
        Assert.Equal(50.0, itemB.Percentage);

        Assert.Equal("Client Alpha", itemA.ClientName);
        Assert.Equal(100.00m, itemA.TotalAmount);
        Assert.Equal(25.0, itemA.Percentage);

        Assert.Equal(TimeSpan.FromHours(1), unlinked.TotalDuration);
        Assert.Equal(25.0, unlinked.Percentage);
    }

    [Fact]
    public void HeatmapIntensityLevels_ClassifyAllFiveBucketsAccurately()
    {
        DateTime refDate = new(2026, 8, 20, 12, 0, 0, DateTimeKind.Local);
        var entries = new List<WorkTimeEntry>
        {
            // Day -4: 3 mins -> Level 0 (<= 5m)
            new(1, null, "P", "#0078D4", "", "T", LocalToUnix(refDate.Date.AddDays(-4).AddHours(9)), LocalToUnix(refDate.Date.AddDays(-4).AddHours(9).AddMinutes(3)), 0m, false, "", ""),
            // Day -3: 30 mins -> Level 1 (> 5m, < 2h)
            new(2, null, "P", "#0078D4", "", "T", LocalToUnix(refDate.Date.AddDays(-3).AddHours(9)), LocalToUnix(refDate.Date.AddDays(-3).AddHours(9).AddMinutes(30)), 0m, false, "", ""),
            // Day -2: 2.5 hours -> Level 2 (2h..5h)
            new(3, null, "P", "#0078D4", "", "T", LocalToUnix(refDate.Date.AddDays(-2).AddHours(9)), LocalToUnix(refDate.Date.AddDays(-2).AddHours(11).AddMinutes(30)), 0m, false, "", ""),
            // Day -1: 6 hours -> Level 3 (5h..8h)
            new(4, null, "P", "#0078D4", "", "T", LocalToUnix(refDate.Date.AddDays(-1).AddHours(9)), LocalToUnix(refDate.Date.AddDays(-1).AddHours(15)), 0m, false, "", ""),
            // Day 0: 8.5 hours -> Level 4 (>= 8h)
            new(5, null, "P", "#0078D4", "", "T", LocalToUnix(refDate.Date.AddHours(1)), LocalToUnix(refDate.Date.AddHours(9).AddMinutes(30)), 0m, false, "", "")
        };

        var metrics = WorkAnalyticsEngine.ComputeDashboardMetrics(entries, "$", refDate);

        Assert.Equal(0, metrics.HeatmapSlots.Single(s => s.Date == refDate.Date.AddDays(-4)).IntensityLevel);
        Assert.Equal(1, metrics.HeatmapSlots.Single(s => s.Date == refDate.Date.AddDays(-3)).IntensityLevel);
        Assert.Equal(2, metrics.HeatmapSlots.Single(s => s.Date == refDate.Date.AddDays(-2)).IntensityLevel);
        Assert.Equal(3, metrics.HeatmapSlots.Single(s => s.Date == refDate.Date.AddDays(-1)).IntensityLevel);
        Assert.Equal(4, metrics.HeatmapSlots.Single(s => s.Date == refDate.Date).IntensityLevel);
    }
}

