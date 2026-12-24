using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Tymra.Core;

public static class CsvExporter
{
    public static string ExportToCsv(IEnumerable<TimeEntry> entries, RoundingRule rule = RoundingRule.Exact, int intervalMinutes = 15, string currencySymbol = "$")
    {
        ArgumentNullException.ThrowIfNull(entries);

        string sym = string.IsNullOrWhiteSpace(currencySymbol) ? "$" : currencySymbol;
        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var sb = new StringBuilder();

        AppendHeader(sb, sym);

        foreach (var entry in entries)
        {
            if (entry == null) continue;

            long endUnix = entry.EndTimestampUnix ?? nowUnix;
            double billableHours = entry.IsBillable
                ? BillingCalculator.CalculateBillableHours(entry.StartTimestampUnix, endUnix, rule, intervalMinutes)
                : 0.0;

            decimal totalAmount = entry.IsBillable
                ? BillingCalculator.CalculateExactAmount(entry.StartTimestampUnix, endUnix, entry.HourlyRate, rule, intervalMinutes)
                : 0.00m;

            double safeRate = double.IsFinite(entry.HourlyRate) ? entry.HourlyRate : 0.0;

            AppendRow(
                sb,
                entry.Id,
                entry.ProjectName,
                entry.TaskName,
                entry.StartTimestampUnix,
                entry.EndTimestampUnix,
                billableHours,
                safeRate.ToString("F2", CultureInfo.InvariantCulture),
                entry.IsBillable,
                totalAmount);
        }

        return sb.ToString();
    }

    public static string ExportToCsv(IEnumerable<WorkTimeEntry> entries, RoundingRule rule = RoundingRule.Exact, int intervalMinutes = 15, string currencySymbol = "$")
    {
        ArgumentNullException.ThrowIfNull(entries);

        string sym = string.IsNullOrWhiteSpace(currencySymbol) ? "$" : currencySymbol;
        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var sb = new StringBuilder();

        AppendHeader(sb, sym);

        foreach (var entry in entries)
        {
            if (entry == null) continue;

            long endUnix = entry.EndTimestampUnix ?? nowUnix;
            double billableHours = entry.IsBillable
                ? BillingCalculator.CalculateBillableHours(entry.StartTimestampUnix, endUnix, rule, intervalMinutes)
                : 0.0;

            decimal totalAmount = entry.IsBillable
                ? BillingCalculator.CalculateExactAmount(entry.StartTimestampUnix, endUnix, entry.HourlyRate, rule, intervalMinutes)
                : 0.00m;

            AppendRow(
                sb,
                entry.Id,
                entry.ProjectName,
                entry.TaskDescription,
                entry.StartTimestampUnix,
                entry.EndTimestampUnix,
                billableHours,
                entry.HourlyRate.ToString("F2", CultureInfo.InvariantCulture),
                entry.IsBillable,
                totalAmount);
        }

        return sb.ToString();
    }

    public static void ExportToCsvFile(string filePath, IEnumerable<TimeEntry> entries, RoundingRule rule = RoundingRule.Exact, int intervalMinutes = 15, string currencySymbol = "$")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        string csvContent = ExportToCsv(entries, rule, intervalMinutes, currencySymbol);
        File.WriteAllText(filePath, csvContent, Encoding.UTF8);
    }

    public static void ExportToCsvFile(string filePath, IEnumerable<WorkTimeEntry> entries, RoundingRule rule = RoundingRule.Exact, int intervalMinutes = 15, string currencySymbol = "$")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        string csvContent = ExportToCsv(entries, rule, intervalMinutes, currencySymbol);
        File.WriteAllText(filePath, csvContent, Encoding.UTF8);
    }

    private static void AppendHeader(StringBuilder sb, string currencySymbol)
    {
        string rateHeader = EscapeCsvField($"Hourly Rate ({currencySymbol})");
        string amountHeader = EscapeCsvField($"Total Amount ({currencySymbol})");
        sb.AppendLine($"Id,Project,Task,Start (UTC),End (UTC),Billable Hours,{rateHeader},Is Billable,{amountHeader}");
    }

    private static void AppendRow(
        StringBuilder sb,
        long id,
        string? projectName,
        string? taskName,
        long startUnix,
        long? endUnix,
        double billableHours,
        string formattedRate,
        bool isBillable,
        decimal totalAmount)
    {
        string startTimeIso = DateTimeOffset.FromUnixTimeSeconds(startUnix)
            .ToUniversalTime()
            .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

        string endTimeIso = endUnix.HasValue
            ? DateTimeOffset.FromUnixTimeSeconds(endUnix.Value)
                .ToUniversalTime()
                .ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            : "Active";

        sb.Append(id.ToString(CultureInfo.InvariantCulture)).Append(',');
        sb.Append(EscapeCsvField(projectName)).Append(',');
        sb.Append(EscapeCsvField(taskName)).Append(',');
        sb.Append(startTimeIso).Append(',');
        sb.Append(endTimeIso).Append(',');
        sb.Append(billableHours.ToString("0.00##", CultureInfo.InvariantCulture)).Append(',');
        sb.Append(formattedRate).Append(',');
        sb.Append(isBillable ? "Yes" : "No").Append(',');
        sb.AppendLine(totalAmount.ToString("F2", CultureInfo.InvariantCulture));
    }

    internal static string EscapeCsvField(string? field)
    {
        if (string.IsNullOrEmpty(field)) return "";

        // Neutralize spreadsheet formula injection (including all Unicode/ASCII whitespace prefixes and LibreOffice '|').
        string trimmedStart = field.TrimStart();
        if (field[0] is '=' or '+' or '-' or '@' or '|' or '\t' or '\r' or '\n' ||
            (trimmedStart.Length > 0 && trimmedStart[0] is '=' or '+' or '-' or '@' or '|'))
        {
            field = "'" + field;
        }

        if (field.Contains(',') || field.Contains('"') || field.Contains('\n') || field.Contains('\r'))
        {
            return $"\"{field.Replace("\"", "\"\"")}\"";
        }

        return field;
    }
}
