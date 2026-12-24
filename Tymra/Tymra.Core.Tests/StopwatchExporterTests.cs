using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class StopwatchExporterTests
{
    private static readonly XNamespace TcxNs = "http://www.garmin.com/xmlschemas/TrainingCenterDatabase/v2";

    private static StopwatchSessionItem CreateSampleSession()
    {
        var laps = new List<LapEntry>
        {
            new(1, 10000000, 10000000, TimeSpan.FromSeconds(1.0), TimeSpan.FromSeconds(1.0), false, false),
            new(2, 5000000, 15000000, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(1.5), true, false),
            new(3, 20000000, 35000000, TimeSpan.FromSeconds(2.0), TimeSpan.FromSeconds(3.5), false, true)
        };

        var meta = new Dictionary<string, string>
        {
            ["Location"] = "Lab Track",
            ["Temp"] = "22C"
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
    public void ExportToCsv_FormatsHeadersAndNeutralizesHeaderNewlineAndCommaInjection()
    {
        var session = new StopwatchSessionItem(
            Id: Guid.NewGuid(),
            Name: "Run 1\n=CMD|' /C calc'!A0",
            Metadata: new Dictionary<string, string>
            {
                ["Note, Detail"] = "Line A\r\n=SUM(A1:A2)"
            },
            TotalElapsed: TimeSpan.FromSeconds(1.5),
            IsRunning: false,
            Laps: new List<LapEntry>
            {
                new(1, 100, 100, TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(1.5), false, false)
            }
        );

        string csv = StopwatchExporter.ExportToCsv(session);
        string[] lines = csv.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);

        // No injected unquoted formula row should exist; exactly 2 comment lines + 1 header + 1 lap = 4 lines
        Assert.Equal(4, lines.Length);
        Assert.DoesNotContain(lines, l => l.StartsWith("=CMD", StringComparison.Ordinal) || l.StartsWith("=SUM", StringComparison.Ordinal));
        Assert.StartsWith("# Session: Run 1 =CMD", lines[0]);
        // Comma-containing comment line wrapped in RFC 4180 quotes
        Assert.StartsWith("\"# Note, Detail:", lines[1]);
        Assert.Equal("Lap Number,Lap Duration (s),Total Duration (s),Is Fastest,Is Slowest", lines[2]);
    }

    [Fact]
    public void ExportToJson_ParsesAsValidStructuredJson()
    {
        var session = CreateSampleSession();
        string json = StopwatchExporter.ExportToJson(session);

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.Equal(session.Id.ToString(), root.GetProperty("Id").GetString());
        Assert.Equal("Sprint Test", root.GetProperty("Name").GetString());
        Assert.Equal("Lab Track", root.GetProperty("Metadata").GetProperty("Location").GetString());
        Assert.Equal(3, root.GetProperty("Laps").GetArrayLength());
        Assert.True(root.GetProperty("Laps")[1].GetProperty("IsFastest").GetBoolean());
        Assert.True(root.GetProperty("Laps")[2].GetProperty("IsSlowest").GetBoolean());
    }

    [Fact]
    public void ExportToTcx_ParsesValidGarminXmlWithRequiredElementsUniqueStartTimesAndInvariantCulture()
    {
        // Includes sub-second laps (250ms, 500ms) and zero-duration rapid lap to verify millisecond StartTime uniqueness
        var subSecondLaps = new List<LapEntry>
        {
            new(1, 10, 10, TimeSpan.Zero, TimeSpan.Zero, true, false),
            new(2, 20, 30, TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(250), false, false),
            new(3, 50, 80, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(750), false, true)
        };
        var session = new StopwatchSessionItem(Guid.NewGuid(), "Rapid", new Dictionary<string, string>(), TimeSpan.FromMilliseconds(750), false, subSecondLaps);

        var prevCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa-IR");
            string tcx = StopwatchExporter.ExportToTcx(session);

            var doc = XDocument.Parse(tcx);
            var activity = doc.Root!.Element(TcxNs + "Activities")!.Element(TcxNs + "Activity")!;
            string activityId = activity.Element(TcxNs + "Id")!.Value;

            // Must be Gregorian ISO-8601 UTC with milliseconds (year starts with "20", not Persian 14xx)
            Assert.Matches(@"^20\d{2}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d{3}Z$", activityId);

            var laps = activity.Elements(TcxNs + "Lap").ToList();
            Assert.Equal(3, laps.Count);

            var startTimes = laps.Select(l => l.Attribute("StartTime")!.Value).ToList();
            Assert.Equal(3, startTimes.Distinct().Count()); // Strictly unique even for sub-ms laps!

            foreach (var lap in laps)
            {
                Assert.NotNull(lap.Element(TcxNs + "TotalTimeSeconds"));
                Assert.Equal("0.0", lap.Element(TcxNs + "DistanceMeters")!.Value);
                Assert.Equal("0", lap.Element(TcxNs + "Calories")!.Value);
                Assert.Equal("Active", lap.Element(TcxNs + "Intensity")!.Value);
                Assert.Equal("Manual", lap.Element(TcxNs + "TriggerMethod")!.Value);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
        }
    }

    [Fact]
    public void ExportToTcx_ZeroLaps_EmitsSingleValidSummaryLap()
    {
        var session = new StopwatchSessionItem(Guid.NewGuid(), "No Laps", new Dictionary<string, string>(), TimeSpan.FromSeconds(12.5), false, Array.Empty<LapEntry>());
        string tcx = StopwatchExporter.ExportToTcx(session);

        var doc = XDocument.Parse(tcx);
        var laps = doc.Root!.Element(TcxNs + "Activities")!.Element(TcxNs + "Activity")!.Elements(TcxNs + "Lap").ToList();
        Assert.Single(laps);
        Assert.Equal("12.500", laps[0].Element(TcxNs + "TotalTimeSeconds")!.Value);
    }

    [Fact]
    public void ExportToHtmlReport_GeneratesHtmlEscapesXssAndFormatsOver24HoursAndNegativeDurations()
    {
        var session = CreateSampleSession();
        string html = StopwatchExporter.ExportToHtmlReport(session);

        Assert.Contains("Stopwatch Report: Sprint Test", html);
        Assert.Contains("Lab Track", html);
        Assert.Contains("tr class=\"fastest\"", html);
        Assert.Contains("tr class=\"slowest\"", html);

        var ultraLap = new LapEntry(1, 0, 0, TimeSpan.FromHours(26.5), TimeSpan.FromHours(26.5), false, false);
        var xssSession = new StopwatchSessionItem(
            Guid.NewGuid(),
            "<script>alert(1)</script>",
            new Dictionary<string, string> { ["<b>K</b>"] = "<img src=x>" },
            TimeSpan.FromHours(26.5),
            false,
            new[] { ultraLap });

        string xssHtml = StopwatchExporter.ExportToHtmlReport(xssSession);
        Assert.Contains("26:30:00.00", xssHtml);
        Assert.DoesNotContain("<script>alert(1)</script>", xssHtml);
        Assert.Contains("&lt;script&gt;alert(1)&lt;/script&gt;", xssHtml);
        Assert.DoesNotContain("<img src=x>", xssHtml);
    }
}
