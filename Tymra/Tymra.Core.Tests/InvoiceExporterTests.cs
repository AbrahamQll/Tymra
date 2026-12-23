using System;
using System.Collections.Generic;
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
            new TimeEntry(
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
        Assert.Contains("$300.00", html); // Subtotal (2h * $150)
        Assert.Contains("$30.00", html);  // Tax (10% of $300)
        Assert.Contains("$330.00", html); // Grand Total
    }

    [Fact]
    public void GenerateHtmlInvoice_UsesCustomCurrencySymbol()
    {
        var lineItems = new List<TimeEntry>
        {
            new TimeEntry(1, "EU Client", "Consulting", 1700000000, 1700003600, 100.0, true)
        };

        var invoiceData = new InvoiceData(
            "INV-EU-1", "EU Client", "Berlin", "Dev Studio", "Remote",
            new DateTime(2026, 8, 1), new DateTime(2026, 8, 15),
            lineItems, RoundingRule.Exact, 15, 0.0m, CurrencySymbol: "€"
        );

        string html = InvoiceExporter.GenerateHtmlInvoice(invoiceData);
        Assert.Contains("€100.00", html);
        Assert.DoesNotContain("$100.00", html);
    }
}