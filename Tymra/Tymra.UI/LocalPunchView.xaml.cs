using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Tymra.Core;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Tymra.UI
{
    public sealed partial class LocalPunchView : UserControl
    {
        private TimeEntryRepository? _repository;
        public Window? ParentWindow { get; set; }

        public LocalPunchView()
        {
            this.InitializeComponent();
        }

        public void InitializeRepository(TimeEntryRepository repository)
        {
            _repository = repository;
            LoadEntries();
        }

        private void RefreshButton_Click(object sender, RoutedEventArgs e)
        {
            LoadEntries();
        }

        private void LoadEntries()
        {
            if (_repository == null) return;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var entries = _repository.GetEntriesByRange(now - 2592000, now + 86400); // Past 30 days
            EntriesListView.ItemsSource = entries;
        }

        private async void ExportCsvButton_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || ParentWindow == null) return;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var entries = _repository.GetEntriesByRange(now - 2592000, now + 86400);

            var savePicker = new FileSavePicker();
            IntPtr hwnd = WindowNative.GetWindowHandle(ParentWindow);
            InitializeWithWindow.Initialize(savePicker, hwnd);

            savePicker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            savePicker.FileTypeChoices.Add("CSV File", new List<string> { ".csv" });
            savePicker.SuggestedFileName = $"Tymra_Report_{DateTime.Now:yyyyMMdd}.csv";

            var file = await savePicker.PickSaveFileAsync();
            if (file != null)
            {
                CsvExporter.ExportToCsvFile(file.Path, entries);
            }
        }

        private async void ExportInvoiceButton_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || ParentWindow == null) return;

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var entries = _repository.GetEntriesByRange(now - 2592000, now + 86400);

            var invoiceData = new InvoiceData(
                InvoiceNumber: $"INV-{DateTime.Now:yyyyMMdd}-01",
                ClientName: "Client Corporation",
                ClientAddress: "100 Innovation Way\nSan Francisco, CA",
                ProviderName: "Software Studio",
                ProviderAddress: "500 Developer Lane",
                InvoiceDate: DateTime.Now,
                DueDate: DateTime.Now.AddDays(14),
                LineItems: entries,
                Rule: RoundingRule.RoundUp,
                RoundingIntervalMinutes: 15,
                TaxRatePercent: 8.5m
            );

            var savePicker = new FileSavePicker();
            IntPtr hwnd = WindowNative.GetWindowHandle(ParentWindow);
            InitializeWithWindow.Initialize(savePicker, hwnd);

            savePicker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            savePicker.FileTypeChoices.Add("HTML Document", new List<string> { ".html" });
            savePicker.SuggestedFileName = $"Invoice_{invoiceData.InvoiceNumber}.html";

            var file = await savePicker.PickSaveFileAsync();
            if (file != null)
            {
                InvoiceExporter.ExportHtmlInvoiceFile(file.Path, invoiceData);
            }
        }
    }
}