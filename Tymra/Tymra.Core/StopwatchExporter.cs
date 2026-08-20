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
        sb.AppendLine($"# Session: {session.Name}");
        foreach (var kvp in session.Metadata)
        {
            sb.AppendLine($"# {EscapeCsv(kvp.Key)}: {EscapeCsv(kvp.Value)}");
        }
        sb.AppendLine("Lap Number,Lap Duration (s),Total Duration (s),Is Fastest,Is Slowest");

        foreach (var lap in session.Laps)
        {
            sb.Append(lap.LapNumber).Append(',');
            sb.Append(lap.LapDuration.TotalSeconds.ToString("F3")).Append(',');
            sb.Append(lap.TotalDuration.TotalSeconds.ToString("F3")).Append(',');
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
        string startTimeIso = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine("<TrainingCenterDatabase xmlns=\"http://www.garmin.com/xmlschemas/TrainingCenterDatabase/v2\">");
        sb.AppendLine("  <Activities>");
        sb.AppendLine("    <Activity Sport=\"Other\">");
        sb.AppendLine($"      <Id>{startTimeIso}</Id>");

        foreach (var lap in session.Laps)
        {
            sb.AppendLine($"      <Lap StartTime=\"{startTimeIso}\">");
            sb.AppendLine($"        <TotalTimeSeconds>{lap.LapDuration.TotalSeconds:F3}</TotalTimeSeconds>");
            sb.AppendLine("        <Intensity>Active</Intensity>");
            sb.AppendLine("        <TriggerMethod>Manual</TriggerMethod>");
            sb.AppendLine("      </Lap>");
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

            chartBars.Append($$"""
                <div style="display:flex; align-items:center; margin:4px 0;">
                    <span style="width:60px; font-size:12px;">Lap {{lap.LapNumber}}</span>
                    <div style="width:{{pct:F1}}%; height:20px; background:{{color}}; border-radius:4px; transition:width 0.3s;"></div>
                    <span style="margin-left:8px; font-size:12px; font-weight:bold;">{{lap.LapDuration.TotalSeconds:F2}}s</span>
                </div>
                """);

            string highlightClass = lap.IsFastest ? "fastest" : (lap.IsSlowest ? "slowest" : "");

            lapRows.Append($$"""
                <tr class="{{highlightClass}}">
                    <td>Lap {{lap.LapNumber}}</td>
                    <td>{{lap.LapDuration:hh\:mm\:ss\.ff}}</td>
                    <td>{{lap.TotalDuration:hh\:mm\:ss\.ff}}</td>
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
                    <div>Total Duration: <strong>{{session.TotalElapsed:hh\:mm\:ss\.ff}}</strong></div>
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

    private static string EscapeCsv(string val)
    {
        if (string.IsNullOrEmpty(val)) return "";
        if (val.Contains(',') || val.Contains('"')) return $"\"{val.Replace("\"", "\"\"")}\"";
        return val;
    }
}