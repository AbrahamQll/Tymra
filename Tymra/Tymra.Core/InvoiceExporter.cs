using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Tymra.Core;

public record InvoiceData(
    string InvoiceNumber,
    string ClientName,
    string ClientAddress,
    string ProviderName,
    string ProviderAddress,
    DateTime InvoiceDate,
    DateTime DueDate,
    IReadOnlyList<TimeEntry> LineItems,
    RoundingRule Rule = RoundingRule.RoundUp,
    int RoundingIntervalMinutes = 15,
    decimal TaxRatePercent = 0.0m,
    string CurrencySymbol = "$"
);

public static class InvoiceExporter
{
    public static string GenerateHtmlInvoice(InvoiceData invoice)
    {
        var sb = new StringBuilder();
        string currencyEscaped = System.Net.WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(invoice.CurrencySymbol) ? "$" : invoice.CurrencySymbol);

        decimal subtotal = 0.00m;
        var lineItemHtml = new StringBuilder();

        foreach (var entry in invoice.LineItems)
        {
            if (!entry.IsBillable) continue;

            long endUnix = entry.EndTimestampUnix ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            double hours = BillingCalculator.CalculateBillableHours(entry.StartTimestampUnix, endUnix, invoice.Rule, invoice.RoundingIntervalMinutes);
            decimal lineTotal = BillingCalculator.CalculateTotalAmount(hours, entry.HourlyRate);
            subtotal += lineTotal;

            string projectNameEscaped = System.Net.WebUtility.HtmlEncode(entry.ProjectName);
            string taskNameEscaped = System.Net.WebUtility.HtmlEncode(entry.TaskName);

            string hoursStr = hours.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            string rateStr = entry.HourlyRate.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
            string lineTotalStr = lineTotal.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

            lineItemHtml.Append($$"""
                <tr>
                    <td><strong>{{projectNameEscaped}}</strong> - {{taskNameEscaped}}</td>
                    <td class="text-right">{{hoursStr}} hrs</td>
                    <td class="text-right">{{currencyEscaped}}{{rateStr}}</td>
                    <td class="text-right">{{currencyEscaped}}{{lineTotalStr}}</td>
                </tr>
                """);
        }

        decimal taxAmount = Math.Round(subtotal * (invoice.TaxRatePercent / 100.0m), 2);
        decimal grandTotal = subtotal + taxAmount;

        string subtotalStr = subtotal.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        string taxRateStr = invoice.TaxRatePercent.ToString("F1", System.Globalization.CultureInfo.InvariantCulture);
        string taxAmountStr = taxAmount.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
        string grandTotalStr = grandTotal.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);

        string invNumberEscaped = System.Net.WebUtility.HtmlEncode(invoice.InvoiceNumber);
        string providerNameEscaped = System.Net.WebUtility.HtmlEncode(invoice.ProviderName);
        string providerAddressEscaped = System.Net.WebUtility.HtmlEncode(invoice.ProviderAddress ?? "").Replace("\n", "<br>");
        string clientNameEscaped = System.Net.WebUtility.HtmlEncode(invoice.ClientName);
        string clientAddressEscaped = System.Net.WebUtility.HtmlEncode(invoice.ClientAddress ?? "").Replace("\n", "<br>");

        sb.Append($$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
                <meta charset="UTF-8">
                <title>Invoice {{invNumberEscaped}}</title>
                <style>
                    body { font-family: 'Segoe UI', Tahoma, Geneva, Verdana, sans-serif; margin: 40px; color: #1a1a1a; background: #fff; }
                    .invoice-header { display: flex; justify-content: space-between; border-bottom: 2px solid #0078d4; padding-bottom: 20px; }
                    .invoice-title { font-size: 28px; font-weight: 700; color: #0078d4; }
                    .details-grid { display: flex; justify-content: space-between; margin: 30px 0; }
                    .address-box h4 { margin: 0 0 5px 0; color: #505050; }
                    table { width: 100%; border-collapse: collapse; margin-top: 20px; }
                    th { background: #f3f3f3; text-align: left; padding: 12px; border-bottom: 2px solid #ccc; }
                    td { padding: 12px; border-bottom: 1px solid #eee; }
                    .text-right { text-align: right; }
                    .totals-box { width: 300px; margin-left: auto; margin-top: 20px; }
                    .totals-row { display: flex; justify-content: space-between; padding: 6px 0; }
                    .grand-total { font-size: 18px; font-weight: bold; border-top: 2px solid #0078d4; padding-top: 10px; color: #0078d4; }
                    @media print { body { margin: 0; } }
                </style>
            </head>
            <body>
                <div class="invoice-header">
                    <div>
                        <div class="invoice-title">INVOICE</div>
                        <div>#{{invNumberEscaped}}</div>
                    </div>
                    <div class="text-right">
                        <div><strong>Date:</strong> {{invoice.InvoiceDate:yyyy-MM-dd}}</div>
                        <div><strong>Due Date:</strong> {{invoice.DueDate:yyyy-MM-dd}}</div>
                    </div>
                </div>

                <div class="details-grid">
                    <div class="address-box">
                        <h4>Billed From</h4>
                        <div>{{providerNameEscaped}}</div>
                        <div>{{providerAddressEscaped}}</div>
                    </div>
                    <div class="address-box text-right">
                        <h4>Billed To</h4>
                        <div>{{clientNameEscaped}}</div>
                        <div>{{clientAddressEscaped}}</div>
                    </div>
                </div>

                <table>
                    <thead>
                        <tr>
                            <th>Description</th>
                            <th class="text-right">Hours</th>
                            <th class="text-right">Rate</th>
                            <th class="text-right">Amount</th>
                        </tr>
                    </thead>
                    <tbody>
                        {{lineItemHtml}}
                    </tbody>
                </table>

                <div class="totals-box">
                    <div class="totals-row">
                        <span>Subtotal:</span>
                        <span>{{currencyEscaped}}{{subtotalStr}}</span>
                    </div>
                    <div class="totals-row">
                        <span>Tax ({{taxRateStr}}%):</span>
                        <span>{{currencyEscaped}}{{taxAmountStr}}</span>
                    </div>
                    <div class="totals-row grand-total">
                        <span>Total Due:</span>
                        <span>{{currencyEscaped}}{{grandTotalStr}}</span>
                    </div>
                </div>
            </body>
            </html>
            """);

        return sb.ToString();
    }

    public static void ExportHtmlInvoiceFile(string filePath, InvoiceData invoice)
    {
        string htmlContent = GenerateHtmlInvoice(invoice);
        File.WriteAllText(filePath, htmlContent, Encoding.UTF8);
    }
}