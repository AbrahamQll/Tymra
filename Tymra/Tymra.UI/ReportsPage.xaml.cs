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
        private readonly ObservableCollection<OverviewProjectRowItem> _overviewProjectRows = new();
        private readonly ObservableCollection<DetailedAuditRowViewModel> _detailedAuditRows = new();

        private WorkTrackingRepository? _repository;
        private int _selectedRangeDays = 30;
        private bool _isThisMonthRange = false;
        private Guid? _selectedFilterProjectId = null;
        private bool _filterBillableOnly = false;

        public ReportsPage()
        {
            this.InitializeComponent();
            this.NavigationCacheMode = NavigationCacheMode.Required;

            ProjectFilterComboBox.ItemsSource = _filterProjects;
            InvoiceClientComboBox.ItemsSource = _availableClients;
            OverviewProjectListView.ItemsSource = _overviewProjectRows;
            DetailedAuditListView.ItemsSource = _detailedAuditRows;

            _repository = MainWindow.Current?.WorkRepository;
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

            if (string.IsNullOrWhiteSpace(InvoiceNumberInput.Text))
            {
                InvoiceNumberInput.Text = $"INV-{DateTime.Now:yyyyMMdd}-01";
            }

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
                if (string.IsNullOrWhiteSpace(ClientAddressInput.Text))
                {
                    ClientAddressInput.PlaceholderText = $"Enter address for {client.Name} ({client.CurrencySymbol})";
                }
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
            _isThisMonthRange = false;
            _selectedRangeDays = 7;
            UpdateRangeButtonStyles();
            RefreshReports();
        }

        private void Range30Days_Click(object sender, RoutedEventArgs e)
        {
            _isThisMonthRange = false;
            _selectedRangeDays = 30;
            UpdateRangeButtonStyles();
            RefreshReports();
        }

        private void RangeThisMonth_Click(object sender, RoutedEventArgs e)
        {
            _isThisMonthRange = true;
            _selectedRangeDays = DateTime.Now.Day;
            UpdateRangeButtonStyles();
            RefreshReports();
        }

        private void UpdateRangeButtonStyles()
        {
            var accent = (Style)Application.Current.Resources["AccentButtonStyle"];
            var normal = (Style)Application.Current.Resources["DefaultButtonStyle"];

            Range7DaysButton.Style = (!_isThisMonthRange && _selectedRangeDays == 7) ? accent : normal;
            Range30DaysButton.Style = (!_isThisMonthRange && _selectedRangeDays == 30) ? accent : normal;
            RangeThisMonthButton.Style = _isThisMonthRange ? accent : normal;
        }

        private Dictionary<Guid, string> GetProjectCurrencyMap()
        {
            if (_repository == null) return new Dictionary<Guid, string>();
            var clients = _repository.GetAllClients().ToDictionary(c => c.Id, c => string.IsNullOrWhiteSpace(c.CurrencySymbol) ? "$" : c.CurrencySymbol);
            var map = new Dictionary<Guid, string>();
            foreach (var p in _repository.GetAllProjects())
            {
                map[p.Id] = (p.ClientId.HasValue && clients.TryGetValue(p.ClientId.Value, out var sym)) ? sym : "$";
            }
            return map;
        }

        private string FormatMultiCurrencyTotals(IEnumerable<WorkTimeEntry> entries, Dictionary<Guid, string> projCurrencies)
        {
            var totals = new Dictionary<string, decimal>();
            foreach (var e in entries.Where(x => x.IsBillable))
            {
                string sym = (e.ProjectId.HasValue && projCurrencies.TryGetValue(e.ProjectId.Value, out var c)) ? c : "$";
                totals[sym] = totals.GetValueOrDefault(sym) + e.EarnedAmount;
            }
            if (totals.Count == 0) return "$0.00";
            return string.Join(" · ", totals.Select(kvp => $"{kvp.Key}{kvp.Value:N2}"));
        }

        private string GetOverviewCurrencySymbol(IEnumerable<WorkTimeEntry> entries, Dictionary<Guid, string> projCurrencies)
        {
            var symbols = entries
                .Select(e => (e.ProjectId.HasValue && projCurrencies.TryGetValue(e.ProjectId.Value, out var c)) ? c : "$")
                .Distinct()
                .ToList();
            return symbols.Count == 1 ? symbols[0] : "$";
        }

        private string GetInvoiceCurrencySymbol()
        {
            if (InvoiceClientComboBox.SelectedItem is ClientItem client && !string.IsNullOrWhiteSpace(client.CurrencySymbol))
            {
                return client.CurrencySymbol;
            }
            var currencies = _availableClients.Select(c => c.CurrencySymbol).Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToList();
            return currencies.Count == 1 ? currencies[0] : "$";
        }

        private (long StartUnix, long EndUnix) GetCurrentRangeUnix()
        {
            DateTime today = DateTime.Now.Date;
            DateTime startLocal = _isThisMonthRange
                ? new DateTime(today.Year, today.Month, 1)
                : today.AddDays(-(_selectedRangeDays - 1));
            DateTime endLocal = today.AddDays(1);
            return (new DateTimeOffset(startLocal).ToUnixTimeSeconds(), new DateTimeOffset(endLocal).ToUnixTimeSeconds() - 1);
        }

        private List<WorkTimeEntry> GetFilteredEntries()
        {
            if (_repository == null) return new List<WorkTimeEntry>();
            var (startUnix, endUnix) = GetCurrentRangeUnix();
            var allEntries = _repository.GetEntriesByRange(startUnix, endUnix);
            return allEntries.Where(entry =>
            {
                if (_filterBillableOnly && !entry.IsBillable) return false;
                if (_selectedFilterProjectId.HasValue && entry.ProjectId != _selectedFilterProjectId.Value) return false;
                return true;
            }).ToList();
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

            if (_isThisMonthRange)
            {
                _selectedRangeDays = DateTime.Now.Day;
            }

            var projCurrencies = GetProjectCurrencyMap();
            var filtered = GetFilteredEntries();

            // 1. Overview Mode Data
            var breakdowns = WorkAnalyticsEngine.ComputeProjectBreakdown(filtered);
            _overviewProjectRows.Clear();

            long totalSec = filtered.Sum(e => (long)e.Duration.TotalSeconds);

            TimeSpan totalSpan = TimeSpan.FromSeconds(totalSec);
            OverviewGrandTotalText.Text = $"{(int)totalSpan.TotalHours:D1}:{totalSpan.Minutes:D2}:{totalSpan.Seconds:D2}";
            OverviewGrandCostText.Text = FormatMultiCurrencyTotals(filtered, projCurrencies);

            foreach (var b in breakdowns)
            {
                var sample = filtered.FirstOrDefault(e => (string.IsNullOrWhiteSpace(e.ProjectName) ? "General" : e.ProjectName) == b.ProjectName);
                string sym = (sample?.ProjectId.HasValue == true && projCurrencies.TryGetValue(sample.ProjectId.Value, out var c)) ? c : "$";
                var brush = new SolidColorBrush(ColorHelper.ParseHexColor(b.ColorHex));
                string cost = b.TotalAmount > 0 ? $"{sym}{b.TotalAmount:N2}" : "--";
                _overviewProjectRows.Add(new OverviewProjectRowItem(b.ProjectName, cost, b.FormattedDuration, b.Percentage, $"{b.Percentage:F1}%", brush));
            }
            EmptyOverviewText.Visibility = _overviewProjectRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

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
                var brush = new SolidColorBrush(ColorHelper.ParseHexColor(e.ProjectColorHex));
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
            EmptyDetailedText.Visibility = _detailedAuditRows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (SelectAllAuditCheckBox != null) SelectAllAuditCheckBox.IsChecked = false;
        }

        private void SelectAllAuditCheckBox_Click(object sender, RoutedEventArgs e)
        {
            bool selectAll = SelectAllAuditCheckBox.IsChecked == true;
            foreach (var row in _detailedAuditRows)
            {
                row.IsSelected = selectAll;
            }
        }

        private async void BulkDeleteSelected_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null) return;

            var selected = _detailedAuditRows.Where(r => r.IsSelected).ToList();
            if (selected.Count == 0) return;

            var confirm = new ContentDialog
            {
                Title = "Delete Selected Entries?",
                Content = $"Permanently delete {selected.Count} time {(selected.Count == 1 ? "entry" : "entries")}?",
                PrimaryButtonText = "Delete",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = this.XamlRoot
            };
            if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

            var active = _repository.GetActiveEntry();
            bool deletedActive = false;
            foreach (var row in selected)
            {
                if (active != null && active.Id == row.Id) deletedActive = true;
                _repository.DeleteEntry(row.Id);
            }
            if (deletedActive) MainWindow.Current?.NotifyActiveEntryChanged();

            RefreshReports();
        }

        private void ContinueAuditEntry_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is long id)
            {
                var match = _detailedAuditRows.FirstOrDefault(r => r.Id == id);
                if (match != null && MainWindow.Current != null)
                {
                    MainWindow.Current.PendingResumeEntry = match.OriginalEntry;
                    MainWindow.Current.NavigateToTag("Tracker");
                }
            }
        }

        private async void ExportCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || MainWindow.Current == null) return;

            var entries = GetFilteredEntries();

            var savePicker = new FileSavePicker();
            IntPtr hwnd = WindowNative.GetWindowHandle(MainWindow.Current);
            InitializeWithWindow.Initialize(savePicker, hwnd);

            savePicker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            savePicker.FileTypeChoices.Add("CSV Spreadsheet", new List<string> { ".csv" });
            savePicker.SuggestedFileName = $"Tymra_Report_{DateTime.Now:yyyyMMdd}";

            var file = await savePicker.PickSaveFileAsync();
            if (file != null)
            {
                var projCurrencies = GetProjectCurrencyMap();
                var coreEntries = entries.Select(e => new TimeEntry(e.Id, e.ProjectName, e.TaskDescription, e.StartTimestampUnix, e.EndTimestampUnix, (double)e.HourlyRate, e.IsBillable));
                CsvExporter.ExportToCsvFile(file.Path, coreEntries, RoundingRule.Exact, 15, GetOverviewCurrencySymbol(entries, projCurrencies));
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

            string rawTax = (InvoiceTaxRateInput.Text ?? "").Trim().TrimEnd('%').Trim();
            decimal taxRate = 0.0m;
            if (!string.IsNullOrEmpty(rawTax))
            {
                if (!decimal.TryParse(rawTax, NumberStyles.Number, CultureInfo.InvariantCulture, out taxRate) &&
                    !decimal.TryParse(rawTax, NumberStyles.Number, CultureInfo.CurrentCulture, out taxRate) ||
                    taxRate < 0)
                {
                    var err = new ContentDialog
                    {
                        Title = "Invalid Tax Rate",
                        Content = $"'{InvoiceTaxRateInput.Text}' is not a valid non-negative tax percentage.",
                        CloseButtonText = "OK",
                        XamlRoot = this.XamlRoot
                    };
                    await err.ShowAsync();
                    return;
                }
            }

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
            var filtered = GetFilteredEntries();
            if (filtered.Any(x => !x.EndTimestampUnix.HasValue))
            {
                var warn = new ContentDialog
                {
                    Title = "Active Timer Running",
                    Content = "One or more included entries are still running and will be billed up to the current moment. Continue?",
                    PrimaryButtonText = "Continue",
                    CloseButtonText = "Cancel",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.XamlRoot
                };
                if (await warn.ShowAsync() != ContentDialogResult.Primary) return;
            }
            string currencySymbol = GetInvoiceCurrencySymbol();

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
                TaxRatePercent: taxRate,
                CurrencySymbol: currencySymbol
            );

            // 4. Save Dialog
            var savePicker = new FileSavePicker();
            IntPtr hwnd = WindowNative.GetWindowHandle(MainWindow.Current);
            InitializeWithWindow.Initialize(savePicker, hwnd);

            string safeInvoiceName = SanitizeFileName(invoiceData.InvoiceNumber, "Invoice");
            savePicker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
            savePicker.FileTypeChoices.Add("HTML Invoice Document", new List<string> { ".html" });
            savePicker.SuggestedFileName = $"Invoice_{safeInvoiceName}.html";

            var file = await savePicker.PickSaveFileAsync();
            if (file != null)
            {
                InvoiceExporter.ExportHtmlInvoiceFile(file.Path, invoiceData);
                InvoiceSetupFlyout.Hide();
            }
        }

        private static string SanitizeFileName(string name, string fallback)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var chars = new char[name.Length];
            for (int i = 0; i < name.Length; i++)
            {
                chars[i] = Array.IndexOf(invalid, name[i]) >= 0 ? '_' : name[i];
            }
            string cleaned = new string(chars).Trim().Trim('.');
            return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
        }

    }
}