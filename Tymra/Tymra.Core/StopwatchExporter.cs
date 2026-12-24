using System;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Tymra.Core;

public static class StopwatchExporter
{
    public static string ExportToCsv(StopwatchSessionItem session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var sb = new StringBuilder();
        sb.AppendLine(FormatCsvCommentLine($"# Session: {SanitizeCommentValue(session.Name)}"));
        if (session.Metadata != null)
        {
            foreach (var kvp in session.Metadata)
            {
                sb.AppendLine(FormatCsvCommentLine($"# {SanitizeCommentValue(kvp.Key)}: {SanitizeCommentValue(kvp.Value)}"));
            }
        }
        sb.AppendLine("Lap Number,Lap Duration (s),Total Duration (s),Is Fastest,Is Slowest");

        foreach (var lap in session.Laps)
        {
            sb.Append(lap.LapNumber).Append(',');
            sb.Append(lap.LapDuration.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture)).Append(',');
            sb.Append(lap.TotalDuration.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture)).Append(',');
            sb.Append(lap.IsFastest ? "Yes" : "No").Append(',');
            sb.AppendLine(lap.IsSlowest ? "Yes" : "No");
        }

        return sb.ToString();
    }

    public static string ExportToJson(StopwatchSessionItem session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var options = new JsonSerializerOptions { WriteIndented = true };
        return JsonSerializer.Serialize(session, options);
    }

    public static string ExportToTcx(StopwatchSessionItem session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var sb = new StringBuilder();
        TimeSpan safeTotal = session.TotalElapsed > TimeSpan.Zero ? session.TotalElapsed : TimeSpan.Zero;
        DateTime activityStart = DateTime.UtcNow - safeTotal;
        string startTimeIso = activityStart.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);

        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine("<TrainingCenterDatabase xmlns=\"http://www.garmin.com/xmlschemas/TrainingCenterDatabase/v2\">");
        sb.AppendLine("  <Activities>");
        sb.AppendLine("    <Activity Sport=\"Other\">");
        sb.AppendLine($"      <Id>{startTimeIso}</Id>");

        if (session.Laps.Count == 0)
        {
            string durationSec = safeTotal.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture);
            AppendTcxLap(sb, startTimeIso, durationSec);
        }
        else
        {
            DateTime lapCursor = activityStart;
            long previousLapStartMs = long.MinValue;

            foreach (var lap in session.Laps)
            {
                long currentLapMs = lapCursor.Ticks / TimeSpan.TicksPerMillisecond;
                if (currentLapMs <= previousLapStartMs)
                {
                    // Ensure strictly unique millisecond StartTime even for sub-millisecond laps
                    currentLapMs = previousLapStartMs + 1;
                    lapCursor = new DateTime(currentLapMs * TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
                }

                string lapStartIso = lapCursor.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
                TimeSpan safeLapDuration = lap.LapDuration > TimeSpan.Zero ? lap.LapDuration : TimeSpan.Zero;
                string durationSec = safeLapDuration.TotalSeconds.ToString("F3", CultureInfo.InvariantCulture);
                AppendTcxLap(sb, lapStartIso, durationSec);

                previousLapStartMs = currentLapMs;
                lapCursor += safeLapDuration;
            }
        }

        sb.AppendLine("    </Activity>");
        sb.AppendLine("  </Activities>");
        sb.AppendLine("</TrainingCenterDatabase>");

        return sb.ToString();
    }

    private static void AppendTcxLap(StringBuilder sb, string lapStartIso, string durationSec)
    {
        sb.AppendLine($"      <Lap StartTime=\"{lapStartIso}\">");
        sb.AppendLine($"        <TotalTimeSeconds>{durationSec}</TotalTimeSeconds>");
        sb.AppendLine("        <DistanceMeters>0.0</DistanceMeters>");
        sb.AppendLine("        <Calories>0</Calories>");
        sb.AppendLine("        <Intensity>Active</Intensity>");
        sb.AppendLine("        <TriggerMethod>Manual</TriggerMethod>");
        sb.AppendLine("      </Lap>");
    }

    public static string ExportToHtmlReport(StopwatchSessionItem session)
    {
        ArgumentNullException.ThrowIfNull(session);

        var metadataHtml = new StringBuilder();
        if (session.Metadata != null)
        {
            foreach (var kvp in session.Metadata)
            {
                metadataHtml.Append($"<div><strong>{System.Net.WebUtility.HtmlEncode(kvp.Key)}:</strong> {System.Net.WebUtility.HtmlEncode(kvp.Value)}</div>");
            }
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

            string pctStr = pct.ToString("F1", CultureInfo.InvariantCulture);
            string secStr = lap.LapDuration.TotalSeconds.ToString("F2", CultureInfo.InvariantCulture);

            chartBars.Append($$"""
    <div style="display:flex; align-items:center; gap:8px; margin:4px 0;">
        <span style="width:60px; flex-shrink:0; font-size:12px;">Lap {{lap.LapNumber}}</span>
        <div style="flex:1; height:20px; background:#eaeaea; border-radius:4px; overflow:hidden;">
            <div style="width:{{pctStr}}%; height:100%; background:{{color}}; border-radius:4px; transition:width 0.3s;"></div>
        </div>
        <span style="min-width:56px; flex-shrink:0; text-align:right; font-size:12px; font-weight:bold;">{{secStr}}s</span>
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
        bool isNegative = span < TimeSpan.Zero;
        TimeSpan abs = span == TimeSpan.MinValue ? TimeSpan.MaxValue : span.Duration();
        string prefix = isNegative ? "-" : "";
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{prefix}{(int)abs.TotalHours:D2}:{abs.Minutes:D2}:{abs.Seconds:D2}.{abs.Milliseconds / 10:D2}");
    }

    private static string SanitizeCommentValue(string? val)
    {
        if (string.IsNullOrEmpty(val)) return "";
        return val.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ');
    }

    private static string FormatCsvCommentLine(string singleLineComment)
    {
        // Wrap as a single RFC 4180 CSV field if it contains commas or quotes so it never splits columns
        if (singleLineComment.Contains(',') || singleLineComment.Contains('"'))
        {
            return $"\"{singleLineComment.Replace("\"", "\"\"")}\"";
        }

        return singleLineComment;
    }
}
