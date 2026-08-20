using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Tymra.Core;

public static class CsvExporter
{
    public static string ExportToCsv(IEnumerable<TimeEntry> entries, RoundingRule rule = RoundingRule.Exact, int intervalMinutes = 15)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Id,Project,Task,Start (UTC),End (UTC),Billable Hours,Hourly Rate ($),Is Billable,Total Amount ($)");

        foreach (var entry in entries)
        {
            long endUnix = entry.EndTimestampUnix ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            double billableHours = entry.IsBillable
                ? BillingCalculator.CalculateBillableHours(entry.StartTimestampUnix, endUnix, rule, intervalMinutes)
                : 0.0;

            decimal totalAmount = entry.IsBillable
                ? BillingCalculator.CalculateTotalAmount(billableHours, entry.HourlyRate)
                : 0.00m;

            string startTimeIso = DateTimeOffset.FromUnixTimeSeconds(entry.StartTimestampUnix).ToString("yyyy-MM-dd HH:mm:ss");
            string endTimeIso = entry.EndTimestampUnix.HasValue
                ? DateTimeOffset.FromUnixTimeSeconds(entry.EndTimestampUnix.Value).ToString("yyyy-MM-dd HH:mm:ss")
                : "Active";

            sb.Append(entry.Id).Append(',');
            sb.Append(EscapeCsvField(entry.ProjectName)).Append(',');
            sb.Append(EscapeCsvField(entry.TaskName)).Append(',');
            sb.Append(startTimeIso).Append(',');
            sb.Append(endTimeIso).Append(',');
            sb.Append(billableHours.ToString("F2")).Append(',');
            sb.Append(entry.HourlyRate.ToString("F2")).Append(',');
            sb.Append(entry.IsBillable ? "Yes" : "No").Append(',');
            sb.AppendLine(totalAmount.ToString("F2"));
        }

        return sb.ToString();
    }

    public static void ExportToCsvFile(string filePath, IEnumerable<TimeEntry> entries, RoundingRule rule = RoundingRule.Exact, int intervalMinutes = 15)
    {
        string csvContent = ExportToCsv(entries, rule, intervalMinutes);
        File.WriteAllText(filePath, csvContent, Encoding.UTF8);
    }

    private static string EscapeCsvField(string field)
    {
        if (string.IsNullOrEmpty(field)) return "";

        if (field.Contains(',') || field.Contains('"') || field.Contains('\n') || field.Contains('\r'))
        {
            return $"\"{field.Replace("\"", "\"\"")}\"";
        }

        return field;
    }
}