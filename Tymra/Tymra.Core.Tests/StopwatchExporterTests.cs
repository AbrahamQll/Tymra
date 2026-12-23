using System;
using System.Collections.Generic;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class StopwatchExporterTests
{
    private StopwatchSessionItem CreateSampleSession()
    {
        var laps = new List<LapEntry>
        {
            new LapEntry(1, 10000000, 10000000, TimeSpan.FromSeconds(1.0), TimeSpan.FromSeconds(1.0), false, false),
            new LapEntry(2, 5000000, 15000000, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1.5), true, false),
            new LapEntry(3, 20000000, 35000000, TimeSpan.FromSeconds(2.0), TimeSpan.FromSeconds(3.5), false, true)
        };

        var meta = new Dictionary<string, string>
        {
            { "Location", "Lab Track" },
            { "Temp", "22C" }
        };

        return new StopwatchSessionItem(
            Id: Guid.NewGuid(),
            Name: "Sprint Test",
            Metadata: meta,
            TotalElapsed: TimeSpan.FromSeconds(3.5),
            IsRunning: false,
            Laps: laps
        );
    }

    [Fact]
    public void ExportToCsv_FormatsHeadersAndLaps()
    {
        var session = CreateSampleSession();
        string csv = StopwatchExporter.ExportToCsv(session);

        Assert.Contains("Lap Number,Lap Duration (s),Total Duration (s),Is Fastest,Is Slowest", csv);
        Assert.Contains("Sprint Test", csv);
        Assert.Contains("Lab Track", csv);
    }

    [Fact]
    public void ExportToJson_ProducesValidJson()
    {
        var session = CreateSampleSession();
        string json = StopwatchExporter.ExportToJson(session);

        Assert.Contains("\"Name\": \"Sprint Test\"", json);
        Assert.Contains("\"Location\": \"Lab Track\"", json);
    }

    [Fact]
    public void ExportToTcx_GeneratesGarminTcxXml()
    {
        var session = CreateSampleSession();
        string tcx = StopwatchExporter.ExportToTcx(session);

        Assert.Contains("TrainingCenterDatabase", tcx);
        Assert.Contains("<TotalTimeSeconds>1.000</TotalTimeSeconds>", tcx);
    }

    [Fact]
    public void ExportToHtmlReport_GeneratesHtmlAndChart()
    {
        var session = CreateSampleSession();
        string html = StopwatchExporter.ExportToHtmlReport(session);

        Assert.Contains("Stopwatch Report: Sprint Test", html);
        Assert.Contains("Lab Track", html);
        Assert.Contains("tr class=\"fastest\"", html);
        Assert.Contains("tr class=\"slowest\"", html);
    }

    [Fact]
    public void ExportToTcx_AssignsSequentialLapStartTimes()
    {
        var session = CreateSampleSession();
        string tcx = StopwatchExporter.ExportToTcx(session);

        var matches = System.Text.RegularExpressions.Regex.Matches(tcx, "StartTime=\"([^\"]+)\"");
        Assert.Equal(3, matches.Count);
        Assert.NotEqual(matches[0].Groups[1].Value, matches[1].Groups[1].Value);
    }

    [Fact]
    public void ExportToHtmlReport_FormatsOver24HoursWithoutWrapping()
    {
        var lap = new LapEntry(1, 0, 0, TimeSpan.FromHours(26.5), TimeSpan.FromHours(26.5), false, false);
        var session = new StopwatchSessionItem(Guid.NewGuid(), "Ultra", new Dictionary<string, string>(), TimeSpan.FromHours(26.5), false, new[] { lap });

        string html = StopwatchExporter.ExportToHtmlReport(session);
        Assert.Contains("26:30:00.00", html);
    }
}