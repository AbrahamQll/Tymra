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

            string dbPath = Path.Combine(AppContext.BaseDirectory, "tymra.db");
            _repository = new WorkTrackingRepository(dbPath);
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
            _projects.Clear();
            foreach (var p in projectsList)
            {
                var colorBrush = new SolidColorBrush(ParseHexColor(p.ColorHex));
                string clientText = string.IsNullOrEmpty(p.ClientName) ? "—" : p.ClientName;
                string rateText = p.HourlyRate > 0 ? $"${p.HourlyRate:N2}/hr" : "—";
                string billableText = p.IsBillable ? "Billable" : "Non-billable";

                Brush badgeBg = p.IsBillable
                    ? new SolidColorBrush(Windows.UI.Color.FromArgb(30, 16, 124, 65))
                    : new SolidColorBrush(Windows.UI.Color.FromArgb(20, 255, 255, 255));

                Brush badgeFg = p.IsBillable
                    ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 50, 200, 100))
                    : new SolidColorBrush(Windows.UI.Color.FromArgb(255, 140, 150, 165));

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
        }

        private void SaveNewProject_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null) return;

            string name = NewProjectNameInput.Text.Trim();
            if (string.IsNullOrEmpty(name)) return;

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

            decimal.TryParse(NewProjectRateInput.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal rate);
            bool isBillable = NewProjectBillableCheckBox.IsChecked == true;

            _repository.CreateProject(name, clientId, colorHex, rate, isBillable);

            // Reset Form & Close Flyout
            NewProjectNameInput.Text = "";
            NewProjectRateInput.Text = "120.00";
            NewProjectClientComboBox.SelectedIndex = -1;
            NewProjectFlyout.Hide();

            RefreshData();
        }

        private void SaveNewClient_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null) return;

            string name = NewClientNameInput.Text.Trim();
            if (string.IsNullOrEmpty(name)) return;

            string currency = string.IsNullOrWhiteSpace(NewClientCurrencyInput.Text) ? "$" : NewClientCurrencyInput.Text.Trim();
            decimal.TryParse(NewClientRateInput.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal rate);

            _repository.CreateClient(name, currency, rate);

            // Reset Form & Close Flyout
            NewClientNameInput.Text = "";
            NewClientCurrencyInput.Text = "$";
            NewClientRateInput.Text = "100.00";
            NewClientFlyout.Hide();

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