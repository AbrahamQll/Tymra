using System;
using System.Collections.Generic;
using System.Globalization;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class CsvExporterTests
{
    [Fact]
    public void ExportToCsv_FormatsFieldsAndEscapesQuotesAndCommas()
    {
        var entries = new List<TimeEntry>
        {
            new(
                Id: 1,
                ProjectName: "Client, Inc.",
                TaskName: "UI \"Mica\" Polish",
                StartTimestampUnix: 1700000000,
                EndTimestampUnix: 1700003600, // 1 hour
                HourlyRate: 100.0,
                IsBillable: true
            )
        };

        string csv = CsvExporter.ExportToCsv(entries);

        Assert.Contains("Id,Project,Task,Start (UTC),End (UTC),Billable Hours,Hourly Rate ($),Is Billable,Total Amount ($)", csv);
        Assert.Contains("\"Client, Inc.\"", csv);
        Assert.Contains("\"UI \"\"Mica\"\" Polish\"", csv);
        Assert.Contains("100.00", csv);
    }

    [Fact]
    public void ExportToCsv_NeutralizesAllFormulaInjectionPrefixesIncludingPipeAndUnicodeWhitespace()
    {
        var entries = new List<TimeEntry>
        {
            new(1, "=CMD|' /C calc'!A0", "+SUM(A1:A2)", 1700000000, 1700003600, 50.0, true),
            new(2, "|calc", "@SUM(1+1)", 1700000000, 1700003600, 50.0, true),
            new(3, "\u00A0=HYPERLINK(\"http://evil\")", "-2+3", 1700000000, 1700003600, 50.0, true),
            new(4, "\t=1+1", "\v+2", 1700000000, 1700003600, 50.0, true)
        };

        string csv = CsvExporter.ExportToCsv(entries);

        Assert.Contains("'=CMD|' /C calc'!A0", csv);
        Assert.Contains("'+SUM(A1:A2)", csv);
        Assert.Contains("'|calc", csv);
        Assert.Contains("'@SUM(1+1)", csv);
        Assert.Contains("'\u00A0=HYPERLINK", csv);
        Assert.Contains("'-2+3", csv);
        Assert.Contains("'\t=1+1", csv);
        Assert.Contains("'\v+2", csv);
    }

    [Fact]
    public void ExportToCsv_EscapesSpecialCharactersInCurrencyHeaderAndFormatsInvariantDates()
    {
        var entries = new List<WorkTimeEntry>
        {
            // 20 minutes @ $300/hr == exact $100.00
            new(7, null, "Core", "#0078D4", "", "Billing", 1700000000, 1700001200, 300.00m, true, "", "")
        };

        var prevCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa-IR");
            string csv = CsvExporter.ExportToCsv(entries, RoundingRule.Exact, 15, currencySymbol: "USD, \"$\"");

            // Currency header with comma and quotes must be RFC 4180 escaped
            Assert.Contains("\"Hourly Rate (USD, \"\"$\"\")\"", csv);
            Assert.Contains("\"Total Amount (USD, \"\"$\"\")\"", csv);
            // Invariant Gregorian UTC date (1700000000 = 2023-11-14 22:13:20 UTC)
            Assert.Contains("2023-11-14 22:13:20", csv);
            Assert.Contains("100.00", csv);
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
        }
    }

    [Fact]
    public void ExportToCsv_NonBillableAndActiveEntries_FormatCorrectly()
    {
        var entries = new List<WorkTimeEntry>
        {
            new(10, null, "Internal", "#107C41", "", "Standup", 1700000000, null, 120m, false, "", "")
        };

        string csv = CsvExporter.ExportToCsv(entries, currencySymbol: "€");

        Assert.Contains("Hourly Rate (€)", csv);
        Assert.Contains(",Active,0.00,120.00,No,0.00", csv);
    }
}