using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace Tymra.Core;

public static class StopwatchExporter
{
    public static string ExportToCsv(StopwatchSessionItem session)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Session: {EscapeCsv(session.Name)}");
        foreach (var kvp in session.Metadata)
        {
            sb.AppendLine($"# {EscapeCsv(kvp.Key)}: {EscapeCsv(kvp.Value)}");
        }
        sb.AppendLine("Lap Number,Lap Duration (s),Total Duration (s),Is Fastest,Is Slowest");

        foreach (var lap in session.Laps)
        {
            sb.Append(lap.LapNumber).Append(',');
            sb.Append(lap.LapDuration.TotalSeconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
            sb.Append(lap.TotalDuration.TotalSeconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture)).Append(',');
            sb.Append(lap.IsFastest ? "Yes" : "No").Append(',');
            sb.AppendLine(lap.IsSlowest ? "Yes" : "No");
        }

        return sb.ToString();
    }

    public static string ExportToJson(StopwatchSessionItem session)
    {
        var options = new JsonSerializerOptions { WriteIndented = true };
        return JsonSerializer.Serialize(session, options);
    }

    public static string ExportToTcx(StopwatchSessionItem session)
    {
        var sb = new StringBuilder();
        DateTime activityStart = DateTime.UtcNow - session.TotalElapsed;
        string startTimeIso = activityStart.ToString("yyyy-MM-ddTHH:mm:ssZ");

        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine("<TrainingCenterDatabase xmlns=\"http://www.garmin.com/xmlschemas/TrainingCenterDatabase/v2\">");
        sb.AppendLine("  <Activities>");
        sb.AppendLine("    <Activity Sport=\"Other\">");
        sb.AppendLine($"      <Id>{startTimeIso}</Id>");

        DateTime lapCursor = activityStart;
        foreach (var lap in session.Laps)
        {
            string lapStartIso = lapCursor.ToString("yyyy-MM-ddTHH:mm:ssZ");
            sb.AppendLine($"      <Lap StartTime=\"{lapStartIso}\">");
            string durationSec = lap.LapDuration.TotalSeconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
            sb.AppendLine($"        <TotalTimeSeconds>{durationSec}</TotalTimeSeconds>");
            sb.AppendLine("        <Intensity>Active</Intensity>");
            sb.AppendLine("        <TriggerMethod>Manual</TriggerMethod>");
            sb.AppendLine("      </Lap>");
            lapCursor += lap.LapDuration;
        }

        sb.AppendLine("    </Activity>");
        sb.AppendLine("  </Activities>");
        sb.AppendLine("</TrainingCenterDatabase>");

        return sb.ToString();
    }

    public static string ExportToHtmlReport(StopwatchSessionItem session)
    {
        var metadataHtml = new StringBuilder();
        foreach (var kvp in session.Metadata)
        {
            metadataHtml.Append($"<div><strong>{System.Net.WebUtility.HtmlEncode(kvp.Key)}:</strong> {System.Net.WebUtility.HtmlEncode(kvp.Value)}</div>");
        }

        double maxLapSeconds = 0.001;
        foreach (var lap in session.Laps)
        {
            if (lap.LapDuration.TotalSeconds > maxLapSeconds) maxLapSeconds = lap.LapDuration.TotalSeconds;
        }

        var chartBars = new StringBuilder();
        var lapRows = new StringBuilder();

        foreach (var lap in session.Laps)
        {
            double pct = Math.Clamp((lap.LapDuration.TotalSeconds / maxLapSeconds) * 100.0, 5.0, 100.0);
            string color = lap.IsFastest ? "#107c41" : (lap.IsSlowest ? "#d13438" : "#0078d4");

            string pctStr = pct.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
            string secStr = lap.LapDuration.TotalSeconds.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

            chartBars.Append($$"""
    <div style="display:flex; align-items:center; margin:4px 0;">
        <span style="width:60px; font-size:12px;">Lap {{lap.LapNumber}}</span>
        <div style="width:{{pctStr}}%; height:20px; background:{{color}}; border-radius:4px; transition:width 0.3s;"></div>
        <span style="margin-left:8px; font-size:12px; font-weight:bold;">{{secStr}}s</span>
    </div>
    """);

            string highlightClass = lap.IsFastest ? "fastest" : (lap.IsSlowest ? "slowest" : "");

            lapRows.Append($$"""
                <tr class="{{highlightClass}}">
                    <td>Lap {{lap.LapNumber}}</td>
                    <td>{{FormatDuration(lap.LapDuration)}}</td>
                    <td>{{FormatDuration(lap.TotalDuration)}}</td>
                </tr>
                """);
        }

        return $$"""
            <!DOCTYPE html>
            <html>
            <head>
                <meta charset="UTF-8">
                <title>Stopwatch Report - {{System.Net.WebUtility.HtmlEncode(session.Name)}}</title>
                <style>
                    body { font-family: 'Segoe UI', sans-serif; margin: 30px; color: #1a1a1a; }
                    .header { border-bottom: 2px solid #0078d4; padding-bottom: 10px; margin-bottom: 20px; }
                    .metadata { background: #f3f3f3; padding: 12px; border-radius: 6px; margin-bottom: 20px; }
                    table { width: 100%; border-collapse: collapse; margin-top: 20px; }
                    th, td { padding: 10px; border-bottom: 1px solid #ddd; text-align: left; }
                    th { background: #0078d4; color: #fff; }
                    tr.fastest { background: #dff6dd; font-weight: bold; }
                    tr.slowest { background: #fde7e9; }
                </style>
            </head>
            <body>
                <div class="header">
                    <h2>Stopwatch Report: {{System.Net.WebUtility.HtmlEncode(session.Name)}}</h2>
                    <div>Total Duration: <strong>{{FormatDuration(session.TotalElapsed)}}</strong></div>
                </div>

                <div class="metadata">
                    <h4>Session Metadata</h4>
                    {{metadataHtml}}
                </div>

                <h3>Lap Comparison Visual Chart</h3>
                <div style="background:#fafafa; padding:16px; border-radius:6px; border:1px solid #eee;">
                    {{chartBars}}
                </div>

                <h3>Lap Details</h3>
                <table>
                    <thead>
                        <tr>
                            <th>Lap</th>
                            <th>Split Duration</th>
                            <th>Total Elapsed</th>
                        </tr>
                    </thead>
                    <tbody>
                        {{lapRows}}
                    </tbody>
                </table>
            </body>
            </html>
            """;
    }

    private static string FormatDuration(TimeSpan span)
    {
        return $"{(int)span.TotalHours:D2}:{span.Minutes:D2}:{span.Seconds:D2}.{span.Milliseconds / 10:D2}";
    }

    private static string EscapeCsv(string val) => CsvExporter.EscapeCsvField(val);
}