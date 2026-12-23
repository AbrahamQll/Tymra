using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using Tymra.Core;

namespace Tymra.UI
{
    public record ProjectDisplayViewModel(
        Guid Id,
        string Name,
        string ClientNameDisplay,
        string ColorHex,
        Brush ColorBrush,
        string FormattedRate,
        string BillableBadgeText,
        Brush BillableBadgeBackground,
        Brush BillableBadgeForeground
    );

    public record ClientDisplayViewModel(
        Guid Id,
        string Name,
        string CurrencySymbol,
        string FormattedRate
    );

    public sealed partial class ProjectsPage : Page
    {
        private readonly ObservableCollection<ProjectDisplayViewModel> _projects = new();
        private readonly ObservableCollection<ClientDisplayViewModel> _clients = new();
        private readonly ObservableCollection<ClientItem> _availableClients = new();
        private WorkTrackingRepository? _repository;

        public ProjectsPage()
        {
            this.InitializeComponent();

            ProjectsListView.ItemsSource = _projects;
            ClientsListView.ItemsSource = _clients;
            NewProjectClientComboBox.ItemsSource = _availableClients;

            _repository = MainWindow.Current?.WorkRepository;
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            RefreshData();
        }

        private void RefreshData()
        {
            if (_repository == null) return;

            var projectsList = _repository.GetAllProjects();
            var clientsList = _repository.GetAllClients();

            // 1. Projects Table
            var clientCurrencies = clientsList.ToDictionary(c => c.Id, c => c.CurrencySymbol);
            _projects.Clear();
            foreach (var p in projectsList)
            {
                var colorBrush = new SolidColorBrush(ColorHelper.ParseHexColor(p.ColorHex));
                string clientText = string.IsNullOrEmpty(p.ClientName) ? "—" : p.ClientName;
                string currency = (p.ClientId.HasValue && clientCurrencies.TryGetValue(p.ClientId.Value, out var sym)) ? sym : "$";
                string rateText = p.HourlyRate > 0 ? $"{currency}{p.HourlyRate:N2}/hr" : "—";
                string billableText = p.IsBillable ? "Billable" : "Non-billable";

                Brush badgeBg = p.IsBillable
                    ? new SolidColorBrush(Windows.UI.Color.FromArgb(30, 16, 124, 65))
                    : new SolidColorBrush(Windows.UI.Color.FromArgb(28, 128, 128, 128));

                Brush badgeFg = p.IsBillable
                    ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 140, 72))
                    : new SolidColorBrush(Windows.UI.Color.FromArgb(255, 110, 120, 135));

                _projects.Add(new ProjectDisplayViewModel(
                    Id: p.Id,
                    Name: p.Name,
                    ClientNameDisplay: clientText,
                    ColorHex: p.ColorHex,
                    ColorBrush: colorBrush,
                    FormattedRate: rateText,
                    BillableBadgeText: billableText,
                    BillableBadgeBackground: badgeBg,
                    BillableBadgeForeground: badgeFg
                ));
            }

            // 2. Clients Table
            _clients.Clear();
            _availableClients.Clear();
            foreach (var c in clientsList)
            {
                string rateText = c.DefaultHourlyRate > 0 ? $"{c.CurrencySymbol}{c.DefaultHourlyRate:N2}/hr" : "—";
                _clients.Add(new ClientDisplayViewModel(c.Id, c.Name, c.CurrencySymbol, rateText));
                _availableClients.Add(c);
            }

            EmptyProjectsText.Visibility = _projects.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyClientsText.Visibility = _clients.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private async Task<decimal?> ParseRateOrAlertAsync(string raw, string fieldName)
        {
            string trimmed = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed)) return 0.0m;

            if ((decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal rate) ||
                 decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.CurrentCulture, out rate)) &&
                rate >= 0)
            {
                return rate;
            }

            var dialog = new ContentDialog
            {
                Title = $"Invalid {fieldName}",
                Content = $"'{raw}' is not a valid non-negative hourly rate.",
                CloseButtonText = "OK",
                XamlRoot = this.XamlRoot
            };
            await dialog.ShowAsync();
            return null;
        }

        private async void SaveNewProject_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null) return;

            string name = NewProjectNameInput.Text.Trim();
            if (string.IsNullOrEmpty(name)) return;

            var rate = await ParseRateOrAlertAsync(NewProjectRateInput.Text, "Hourly Rate");
            if (!rate.HasValue) return;

            Guid? clientId = (NewProjectClientComboBox.SelectedItem as ClientItem)?.Id;

            string colorHex = ColorPaletteComboBox.SelectedIndex switch
            {
                1 => "#FFB900", // Solar Amber
                2 => "#107C41", // Emerald Green
                3 => "#881798", // Royal Purple
                4 => "#D13438", // Hot Crimson
                5 => "#00B4FF", // Cyber Cyan
                _ => "#0078D4"  // Electric Blue
            };

            bool isBillable = NewProjectBillableCheckBox.IsChecked == true;

            _repository.CreateProject(name, clientId, colorHex, rate.Value, isBillable);

            // Reset Form & Close Flyout
            NewProjectNameInput.Text = "";
            NewProjectRateInput.Text = "120.00";
            NewProjectClientComboBox.SelectedIndex = -1;
            NewProjectFlyout.Hide();

            RefreshData();
        }

        private async void EditProject_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || sender is not Button btn || btn.Tag is not Guid id) return;

            var project = _repository.GetAllProjects().FirstOrDefault(p => p.Id == id);
            if (project == null) return;

            var nameBox = new TextBox { Header = "Project Name", Text = project.Name };
            var rateBox = new TextBox { Header = "Hourly Rate", Text = project.HourlyRate.ToString("0.00", CultureInfo.InvariantCulture) };
            var billableBox = new CheckBox { Content = "Billable by default", IsChecked = project.IsBillable };
            var clientBox = new ComboBox
            {
                Header = "Client (Optional)",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                DisplayMemberPath = "Name",
                ItemsSource = _availableClients.ToList(),
                SelectedItem = _availableClients.FirstOrDefault(c => c.Id == project.ClientId)
            };

            var dialog = new ContentDialog
            {
                Title = "Edit Project",
                PrimaryButtonText = "Save",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.XamlRoot,
                Content = new StackPanel
                {
                    Spacing = 10,
                    Width = 300,
                    Children = { nameBox, clientBox, rateBox, billableBox }
                }
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

            string updatedName = nameBox.Text.Trim();
            if (string.IsNullOrEmpty(updatedName)) return;

            var updatedRate = await ParseRateOrAlertAsync(rateBox.Text, "Hourly Rate");
            if (!updatedRate.HasValue) return;

            var selectedClient = clientBox.SelectedItem as ClientItem;
            _repository.UpdateProject(project with
            {
                Name = updatedName,
                ClientId = selectedClient?.Id,
                ClientName = selectedClient?.Name ?? "",
                HourlyRate = updatedRate.Value,
                IsBillable = billableBox.IsChecked == true
            });

            RefreshData();
        }

        private async void SaveNewClient_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null) return;

            string name = NewClientNameInput.Text.Trim();
            if (string.IsNullOrEmpty(name)) return;

            var rate = await ParseRateOrAlertAsync(NewClientRateInput.Text, "Default Rate");
            if (!rate.HasValue) return;

            string currency = string.IsNullOrWhiteSpace(NewClientCurrencyInput.Text) ? "$" : NewClientCurrencyInput.Text.Trim();

            _repository.CreateClient(name, currency, rate.Value);

            // Reset Form & Close Flyout
            NewClientNameInput.Text = "";
            NewClientCurrencyInput.Text = "$";
            NewClientRateInput.Text = "100.00";
            NewClientFlyout.Hide();

            RefreshData();
        }

        private async void EditClient_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || sender is not Button btn || btn.Tag is not Guid id) return;

            var client = _repository.GetAllClients().FirstOrDefault(c => c.Id == id);
            if (client == null) return;

            var nameBox = new TextBox { Header = "Client Name", Text = client.Name };
            var currencyBox = new TextBox { Header = "Currency Symbol", Text = client.CurrencySymbol };
            var rateBox = new TextBox { Header = "Default Rate", Text = client.DefaultHourlyRate.ToString("0.00", CultureInfo.InvariantCulture) };

            var dialog = new ContentDialog
            {
                Title = "Edit Client",
                PrimaryButtonText = "Save",
                CloseButtonText = "Cancel",
                DefaultButton = ContentDialogButton.Primary,
                XamlRoot = this.XamlRoot,
                Content = new StackPanel
                {
                    Spacing = 10,
                    Width = 280,
                    Children = { nameBox, currencyBox, rateBox }
                }
            };

            if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

            string updatedName = nameBox.Text.Trim();
            if (string.IsNullOrEmpty(updatedName)) return;

            var updatedRate = await ParseRateOrAlertAsync(rateBox.Text, "Default Rate");
            if (!updatedRate.HasValue) return;

            string currency = string.IsNullOrWhiteSpace(currencyBox.Text) ? "$" : currencyBox.Text.Trim();
            _repository.UpdateClient(client with
            {
                Name = updatedName,
                CurrencySymbol = currency,
                DefaultHourlyRate = updatedRate.Value
            });

            RefreshData();
        }

        private void DeleteProject_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                _repository?.DeleteProject(id);
                RefreshData();
            }
        }

        private void DeleteClient_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                _repository?.DeleteClient(id);
                RefreshData();
            }
        }

    }
}