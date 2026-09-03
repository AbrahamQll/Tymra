using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using Tymra.Core;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Tymra.UI
{
    public record ProjectFilterDisplayItem(Guid? Id, string Name);

    public record OverviewProjectRowItem(
        string ProjectName,
        string FormattedCost,
        string FormattedDuration,
        double Percentage,
        string FormattedPercentage,
        Brush ColorBrush
    );

    public class DetailedAuditRowViewModel : INotifyPropertyChanged
    {
        public long Id { get; set; }
        public string TaskDescription { get; set; } = "";
        public string ProjectName { get; set; } = "General Work";
        public string ClientSubtitle { get; set; } = "";
        public Brush ProjectColorBrush { get; set; } = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
        public Visibility BillableIconVisibility { get; set; } = Visibility.Visible;
        public string FormattedTimeRange { get; set; } = "";
        public string FormattedDate { get; set; } = "";
        public string FormattedDuration { get; set; } = "0:00:00";
        public WorkTimeEntry OriginalEntry { get; set; } = null!;

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set { _isSelected = value; OnPropertyChanged(nameof(IsSelected)); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed partial class ReportsPage : Page
    {
        private readonly ObservableCollection<ProjectFilterDisplayItem> _filterProjects = new();
        private readonly ObservableCollection<ClientItem> _availableClients = new();
        private readonly ObservableCollection<DailyBarChartPoint> _dailyBarPoints = new();
        private readonly ObservableCollection<OverviewProjectRowItem> _overviewProjectRows = new();
        private readonly ObservableCollection<DetailedAuditRowViewModel> _detailedAuditRows = new();

        private WorkTrackingRepository? _repository;
        private int _selectedRangeDays = 30;
        private Guid? _selectedFilterProjectId = null;
        private bool _filterBillableOnly = false;

        public ReportsPage()
        {
            this.InitializeComponent();

            ProjectFilterComboBox.ItemsSource = _filterProjects;
            InvoiceClientComboBox.ItemsSource = _availableClients;
            OverviewProjectListView.ItemsSource = _overviewProjectRows;
            DetailedAuditListView.ItemsSource = _detailedAuditRows;

            string dbPath = Path.Combine(AppContext.BaseDirectory, "tymra.db");
            _repository = new WorkTrackingRepository(dbPath);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            LoadFilterProjects();
            LoadInvoiceDefaults();
            RefreshReports();
        }

        private void LoadFilterProjects()
        {
            if (_repository == null) return;

            _filterProjects.Clear();
            _filterProjects.Add(new ProjectFilterDisplayItem(null, "All Projects"));

            foreach (var p in _repository.GetAllProjects())
            {
                _filterProjects.Add(new ProjectFilterDisplayItem(p.Id, p.Name));
            }

            ProjectFilterComboBox.SelectedIndex = 0;
        }

        private void LoadInvoiceDefaults()
        {
            var settings = MainWindow.Current?.SettingsRepository;
            if (settings != null)
            {
                string defaultProvider = settings.GetSetting("Provider_BusinessName", "Software Studio LLC");
                string defaultAddress = settings.GetSetting("Provider_BusinessAddress", "500 Developer Lane\nSan Francisco, CA");

                ProviderNameInput.Text = defaultProvider;
                ProviderAddressInput.Text = defaultAddress;
            }

            InvoiceNumberInput.Text = $"INV-{DateTime.Now:yyyyMMdd}-01";

            if (_repository != null)
            {
                _availableClients.Clear();
                foreach (var c in _repository.GetAllClients())
                {
                    _availableClients.Add(c);
                }
            }
        }

        private void InvoiceClientComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (InvoiceClientComboBox.SelectedItem is ClientItem client)
            {
                ClientNameInput.Text = client.Name;
                ClientAddressInput.Text = $"Client Account\nBilling Currency: {client.CurrencySymbol}";
            }
        }

        private void OverviewTabButton_Click(object sender, RoutedEventArgs e)
        {
            OverviewViewPanel.Visibility = Visibility.Visible;
            DetailedViewPanel.Visibility = Visibility.Collapsed;

            OverviewTabButton.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
            DetailedTabButton.Style = (Style)Application.Current.Resources["DefaultButtonStyle"];

            RefreshReports();
        }

        private void DetailedTabButton_Click(object sender, RoutedEventArgs e)
        {
            OverviewViewPanel.Visibility = Visibility.Collapsed;
            DetailedViewPanel.Visibility = Visibility.Visible;

            DetailedTabButton.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
            OverviewTabButton.Style = (Style)Application.Current.Resources["DefaultButtonStyle"];

            RefreshReports();
        }

        private void Range7Days_Click(object sender, RoutedEventArgs e)
        {
            _selectedRangeDays = 7;
            RefreshReports();
        }

        private void Range30Days_Click(object sender, RoutedEventArgs e)
        {
            _selectedRangeDays = 30;
            RefreshReports();
        }

        private void RangeThisMonth_Click(object sender, RoutedEventArgs e)
        {
            _selectedRangeDays = DateTime.Now.Day;
            RefreshReports();
        }

        private void ProjectFilterComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ProjectFilterComboBox.SelectedItem is ProjectFilterDisplayItem item)
            {
                _selectedFilterProjectId = item.Id;
                RefreshReports();
            }
        }

        private void BillableOnlyToggle_Click(object sender, RoutedEventArgs e)
        {
            _filterBillableOnly = BillableOnlyToggle.IsChecked == true;
            RefreshReports();
        }

        private void RefreshReports()
        {
            if (_repository == null) return;

            long endUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86400;
            long startUnix = endUnix - (_selectedRangeDays * 86400L);

            var allEntries = _repository.GetEntriesByRange(startUnix, endUnix);

            var filtered = allEntries.Where(entry =>
            {
                if (_filterBillableOnly && !entry.IsBillable) return false;
                if (_selectedFilterProjectId.HasValue && entry.ProjectId != _selectedFilterProjectId.Value) return false;
                return true;
            }).ToList();

            // 1. Overview Mode Data
            var breakdowns = WorkAnalyticsEngine.ComputeProjectBreakdown(filtered);
            _overviewProjectRows.Clear();

            long totalSec = filtered.Sum(e => (long)e.Duration.TotalSeconds);
            decimal totalEarned = filtered.Where(e => e.IsBillable).Sum(e => e.EarnedAmount);

            TimeSpan totalSpan = TimeSpan.FromSeconds(totalSec);
            OverviewGrandTotalText.Text = $"{(int)totalSpan.TotalHours:D1}:{totalSpan.Minutes:D2}:{totalSpan.Seconds:D2}";
            OverviewGrandCostText.Text = $"${totalEarned:N2}";

            foreach (var b in breakdowns)
            {
                var brush = new SolidColorBrush(ParseHexColor(b.ColorHex));
                string cost = b.TotalAmount > 0 ? $"${b.TotalAmount:N2}" : "--";
                _overviewProjectRows.Add(new OverviewProjectRowItem(b.ProjectName, cost, b.FormattedDuration, b.Percentage, $"{b.Percentage:F1}%", brush));
            }

            // 2. Overview Daily Bar Points
            var barPoints = new List<DailyBarChartPoint>();
            double maxHours = 1.0;
            DateTime today = DateTime.Now.Date;

            for (int i = _selectedRangeDays - 1; i >= 0; i--)
            {
                DateTime day = today.AddDays(-i);
                long daySec = filtered
                    .Where(e => DateTimeOffset.FromUnixTimeSeconds(e.StartTimestampUnix).ToLocalTime().Date == day)
                    .Sum(e => (long)e.Duration.TotalSeconds);

                TimeSpan daySpan = TimeSpan.FromSeconds(daySec);
                if (daySpan.TotalHours > maxHours) maxHours = daySpan.TotalHours;

                barPoints.Add(new DailyBarChartPoint(day, day.ToString("dd/MM"), Math.Round(daySpan.TotalHours, 2), $"{(int)daySpan.TotalHours:D1}:{daySpan.Minutes:D2}"));
            }

            OverviewBarChartControl.ItemsSource = barPoints.Select(p =>
            {
                double height = Math.Clamp((p.TotalHours / maxHours) * 125.0, 3.0, 125.0);
                string tooltip = $"{p.Date:dddd, MMM d}: {p.FormattedDuration} logged";
                return new { p.DateLabel, p.FormattedDuration, BarHeightPixels = height, Tooltip = tooltip };
            }).ToList();

            // 3. Detailed Audit Mode Data
            _detailedAuditRows.Clear();
            foreach (var e in filtered)
            {
                var brush = new SolidColorBrush(ParseHexColor(e.ProjectColorHex));
                string clientText = string.IsNullOrEmpty(e.ClientName) ? "" : $"• {e.ClientName}";

                _detailedAuditRows.Add(new DetailedAuditRowViewModel
                {
                    Id = e.Id,
                    TaskDescription = e.TaskDescription,
                    ProjectName = e.ProjectName,
                    ClientSubtitle = clientText,
                    ProjectColorBrush = brush,
                    BillableIconVisibility = e.IsBillable ? Visibility.Visible : Visibility.Collapsed,
                    FormattedTimeRange = e.FormattedTimeRange,
                    FormattedDate = e.FormattedDate,
                    FormattedDuration = e.FormattedDuration,
                    OriginalEntry = e
                });
            }
        }

        private void BulkDeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null) return;

            var selected = _detailedAuditRows.Where(r => r.IsSelected).ToList();
            foreach (var row in selected)
            {
                _repository.DeleteEntry(row.Id);
            }

            RefreshReports();
        }

        private void ContinueAuditEntry_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is long id)
            {
                var match = _detailedAuditRows.FirstOrDefault(r => r.Id == id);
                if (match != null && MainWindow.Current != null)
                {
                    MainWindow.Current.NavigateToTag("Tracker");
                }
            }
        }

        private async void ExportCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || MainWindow.Current == null) return;

            long endUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86400;
            long startUnix = endUnix - (_selectedRangeDays * 86400L);
            var entries = _repository.GetEntriesByRange(startUnix, endUnix);

            var savePicker = new FileSavePicker();
            IntPtr hwnd = WindowNative.GetWindowHandle(MainWindow.Current);
            InitializeWithWindow.Initialize(savePicker, hwnd);

            savePicker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            savePicker.FileTypeChoices.Add("CSV Spreadsheet", new List<string> { ".csv" });
            savePicker.SuggestedFileName = $"Tymra_Report_{DateTime.Now:yyyyMMdd}";

            var file = await savePicker.PickSaveFileAsync();
            if (file != null)
            {
                var coreEntries = entries.Select(e => new TimeEntry(e.Id, e.ProjectName, e.TaskDescription, e.StartTimestampUnix, e.EndTimestampUnix, (double)e.HourlyRate, e.IsBillable));
                CsvExporter.ExportToCsvFile(file.Path, coreEntries);
            }
        }

        private async void ConfirmExportInvoice_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || MainWindow.Current == null) return;

            // 1. Read Customizable Invoice Inputs
            string invoiceNumber = string.IsNullOrWhiteSpace(InvoiceNumberInput.Text) ? $"INV-{DateTime.Now:yyyyMMdd}-01" : InvoiceNumberInput.Text.Trim();
            string providerName = string.IsNullOrWhiteSpace(ProviderNameInput.Text) ? "Software Studio" : ProviderNameInput.Text.Trim();
            string providerAddress = string.IsNullOrWhiteSpace(ProviderAddressInput.Text) ? "Developer Lane" : ProviderAddressInput.Text.Trim();
            string clientName = string.IsNullOrWhiteSpace(ClientNameInput.Text) ? "Client Corporation" : ClientNameInput.Text.Trim();
            string clientAddress = string.IsNullOrWhiteSpace(ClientAddressInput.Text) ? "Corporate Office" : ClientAddressInput.Text.Trim();

            decimal.TryParse(InvoiceTaxRateInput.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal taxRate);

            var roundingRule = InvoiceRoundingComboBox.SelectedIndex switch
            {
                1 => RoundingRule.RoundUp,
                2 => RoundingRule.Nearest,
                _ => RoundingRule.Exact
            };

            // 2. Persist default business details if checked
            if (SaveProviderDefaultCheckBox.IsChecked == true)
            {
                var settings = MainWindow.Current.SettingsRepository;
                settings.SetSetting("Provider_BusinessName", providerName);
                settings.SetSetting("Provider_BusinessAddress", providerAddress);
            }

            // 3. Query filtered entries for invoice line items
            long endUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 86400;
            long startUnix = endUnix - (_selectedRangeDays * 86400L);
            var entries = _repository.GetEntriesByRange(startUnix, endUnix);

            var filtered = entries.Where(entry =>
            {
                if (_selectedFilterProjectId.HasValue && entry.ProjectId != _selectedFilterProjectId.Value) return false;
                return true;
            }).ToList();

            var coreEntries = filtered.Select(e => new TimeEntry(e.Id, e.ProjectName, e.TaskDescription, e.StartTimestampUnix, e.EndTimestampUnix, (double)e.HourlyRate, e.IsBillable)).ToList();

            var invoiceData = new InvoiceData(
                InvoiceNumber: invoiceNumber,
                ClientName: clientName,
                ClientAddress: clientAddress,
                ProviderName: providerName,
                ProviderAddress: providerAddress,
                InvoiceDate: DateTime.Now,
                DueDate: DateTime.Now.AddDays(14),
                LineItems: coreEntries,
                Rule: roundingRule,
                RoundingIntervalMinutes: 15,
                TaxRatePercent: taxRate
            );

            // 4. Save Dialog
            var savePicker = new FileSavePicker();
            IntPtr hwnd = WindowNative.GetWindowHandle(MainWindow.Current);
            InitializeWithWindow.Initialize(savePicker, hwnd);

            savePicker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            savePicker.FileTypeChoices.Add("HTML Invoice Document", new List<string> { ".html" });
            savePicker.SuggestedFileName = $"Invoice_{invoiceData.InvoiceNumber}.html";

            var file = await savePicker.PickSaveFileAsync();
            if (file != null)
            {
                InvoiceExporter.ExportHtmlInvoiceFile(file.Path, invoiceData);
                InvoiceSetupFlyout.Hide();
            }
        }

        private static Windows.UI.Color ParseHexColor(string hex)
        {
            hex = hex.Replace("#", "");
            byte a = 255;
            byte r = 0, g = 120, b = 212;

            if (hex.Length == 6)
            {
                r = Convert.ToByte(hex[..2], 16);
                g = Convert.ToByte(hex.Substring(2, 2), 16);
                b = Convert.ToByte(hex.Substring(4, 2), 16);
            }

            return Windows.UI.Color.FromArgb(a, r, g, b);
        }
    }
}