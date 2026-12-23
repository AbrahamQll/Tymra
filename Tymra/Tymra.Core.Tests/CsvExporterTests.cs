using System;
using System.Collections.Generic;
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
            new TimeEntry(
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
    public void ExportToCsv_NeutralizesFormulaInjection()
    {
        var entries = new List<TimeEntry>
        {
            new TimeEntry(
                Id: 2,
                ProjectName: "=CMD|' /C calc'!A0",
                TaskName: "+SUM(A1:A2)",
                StartTimestampUnix: 1700000000,
                EndTimestampUnix: 1700003600,
                HourlyRate: 50.0,
                IsBillable: true
            )
        };

        string csv = CsvExporter.ExportToCsv(entries);

        Assert.Contains("'=CMD|' /C calc'!A0", csv);
        Assert.Contains("'+SUM(A1:A2)", csv);
    }

    [Fact]
    public void ExportToCsv_NeutralizesWhitespacePrefixedFormulaAndCustomCurrency()
    {
        var entries = new List<TimeEntry>
        {
            new TimeEntry(3, "  =HYPERLINK(\"http://evil\")", "Normal", 1700000000, 1700003600, 80.0, true)
        };

        string csv = CsvExporter.ExportToCsv(entries, currencySymbol: "€");

        Assert.Contains("Hourly Rate (€)", csv);
        Assert.Contains("'  =HYPERLINK", csv);
    }
}