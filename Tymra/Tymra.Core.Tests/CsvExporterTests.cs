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
}