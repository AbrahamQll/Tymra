using System;
using System.Collections.Generic;
using System.Globalization;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class InvoiceExporterTests
{
    [Fact]
    public void GenerateHtmlInvoice_CalculatesSubtotalTaxAndTotalDue()
    {
        var lineItems = new List<TimeEntry>
        {
            new(
                Id: 1,
                ProjectName: "Acme Corp",
                TaskName: "Backend Architecture",
                StartTimestampUnix: 1700000000,
                EndTimestampUnix: 1700007200, // 2 hours
                HourlyRate: 150.0,
                IsBillable: true
            )
        };

        var invoiceData = new InvoiceData(
            InvoiceNumber: "INV-2026-001",
            ClientName: "Acme Corp",
            ClientAddress: "123 Tech Blvd\nSuite 400",
            ProviderName: "Dev Studio",
            ProviderAddress: "456 Code Ave",
            InvoiceDate: new DateTime(2026, 8, 1),
            DueDate: new DateTime(2026, 8, 15),
            LineItems: lineItems,
            Rule: RoundingRule.Exact,
            RoundingIntervalMinutes: 15,
            TaxRatePercent: 10.0m
        );

        string html = InvoiceExporter.GenerateHtmlInvoice(invoiceData);

        Assert.Contains("INVOICE", html);
        Assert.Contains("INV-2026-001", html);
        Assert.Contains("Acme Corp", html);
        Assert.Contains("Tax (10.0%):", html);
        Assert.Contains("$300.00", html); // Subtotal (2h * $150)
        Assert.Contains("$30.00", html);  // Tax (10% of $300)
        Assert.Contains("$330.00", html); // Grand Total
    }

    [Fact]
    public void GenerateHtmlInvoice_FormatsFractionalTaxRateAccuratelyAndUsesExactWorkLineItems()
    {
        var workItems = new List<WorkTimeEntry>
        {
            // 20 minutes @ $300/hr == exact $100.00
            new(1, null, "Exact Client", "#0078D4", "Exact Client", "Consulting", 1700000000, 1700001200, 300.00m, true, "", ""),
            // Non-billable item must be excluded from invoice
            new(2, null, "Internal", "#888888", "", "Unbilled", 1700000000, 1700003600, 200.00m, false, "", "")
        };

        var invoiceData = new InvoiceData(
            InvoiceNumber: "INV-TAX-825",
            ClientName: "Exact Client",
            ClientAddress: "Line 1\r\nLine 2",
            ProviderName: "Studio",
            ProviderAddress: "Addr 1\r\nAddr 2",
            InvoiceDate: new DateTime(2026, 8, 1),
            DueDate: new DateTime(2026, 8, 15),
            LineItems: Array.Empty<TimeEntry>(),
            Rule: RoundingRule.Exact,
            RoundingIntervalMinutes: 15,
            TaxRatePercent: 8.25m,
            CurrencySymbol: "€",
            WorkLineItems: workItems
        );

        var prevCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fa-IR");
            string html = InvoiceExporter.GenerateHtmlInvoice(invoiceData);

            // Must preserve 8.25% precision (not rounded to 8.3%)
            Assert.Contains("Tax (8.25%):", html);
            Assert.DoesNotContain("Tax (8.3%):", html);
            Assert.Contains("€100.00", html);
            Assert.Contains("€8.25", html);
            Assert.Contains("€108.25", html);
            Assert.DoesNotContain("Unbilled", html);

            // \r\n must become clean <br> with zero stray \r before <br>
            Assert.Contains("Line 1<br>Line 2", html);
            Assert.DoesNotContain("\r<br>", html);

            // Invariant Gregorian dates even under fa-IR culture
            Assert.Contains("2026-08-01", html);
            Assert.Contains("2026-08-15", html);
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
        }
    }

    [Fact]
    public void GenerateHtmlInvoice_EscapesXssPayloadsAndClampsNegativeTax()
    {
        var lineItems = new List<TimeEntry>
        {
            new(1, "<script>p()</script>", "<img src=x onerror=alert(1)>", 1700000000, 1700003600, 100.0, true)
        };

        var invoiceData = new InvoiceData(
            InvoiceNumber: "<b>INV</b>",
            ClientName: "<svg onload=x>",
            ClientAddress: "123 <script>a</script>\r\nSuite 2",
            ProviderName: "Dev & <Co>",
            ProviderAddress: "456 Ave",
            InvoiceDate: new DateTime(2026, 8, 1),
            DueDate: new DateTime(2026, 8, 15),
            LineItems: lineItems,
            Rule: RoundingRule.Exact,
            RoundingIntervalMinutes: 15,
            TaxRatePercent: -15.0m,
            CurrencySymbol: "<$>"
        );

        string html = InvoiceExporter.GenerateHtmlInvoice(invoiceData);

        Assert.DoesNotContain("<script>", html);
        Assert.DoesNotContain("<svg onload=x>", html);
        Assert.DoesNotContain("<img src=x", html);
        Assert.Contains("&lt;script&gt;p()&lt;/script&gt;", html);
        Assert.Contains("&lt;$&gt;100.00", html);
        Assert.Contains("Tax (0.0%):", html);
    }
}