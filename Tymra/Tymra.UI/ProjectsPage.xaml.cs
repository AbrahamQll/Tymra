using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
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

    public record ClientChoiceItem(
        Guid? Id,
        string Name,
        string CurrencySymbol,
        decimal DefaultHourlyRate
    );

    public record ColorChoiceItem(string Label, string Hex);

    public sealed partial class ProjectsPage : Page
    {
        private static readonly ColorChoiceItem[] ProjectColorPalette =
        {
            new("🔵 Electric Blue (#0078D4)", "#0078D4"),
            new("🟠 Solar Amber (#FFB900)", "#FFB900"),
            new("🟢 Emerald Green (#107C41)", "#107C41"),
            new("🟣 Royal Purple (#881798)", "#881798"),
            new("🔴 Hot Crimson (#D13438)", "#D13438"),
            new("🌊 Cyber Cyan (#00B4FF)", "#00B4FF")
        };

        private readonly ObservableCollection<ProjectDisplayViewModel> _projects = new();
        private readonly ObservableCollection<ClientDisplayViewModel> _clients = new();
        private readonly ObservableCollection<ClientItem> _availableClients = new();
        private readonly ObservableCollection<ClientChoiceItem> _projectClientChoices = new();
        private WorkTrackingRepository? _repository;
        private bool _isDialogOpen;

        public ProjectsPage()
        {
            this.InitializeComponent();

            ProjectsListView.ItemsSource = _projects;
            ClientsListView.ItemsSource = _clients;
            NewProjectClientComboBox.ItemsSource = _projectClientChoices;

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
            var clientCurrencies = clientsList.ToDictionary(c => c.Id, c => string.IsNullOrWhiteSpace(c.CurrencySymbol) ? "$" : c.CurrencySymbol);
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

            // 2. Clients Table & Project Client Choices
            _clients.Clear();
            _availableClients.Clear();
            _projectClientChoices.Clear();
            _projectClientChoices.Add(new ClientChoiceItem(null, "(No Client)", "$", 0m));

            foreach (var c in clientsList)
            {
                string sym = string.IsNullOrWhiteSpace(c.CurrencySymbol) ? "$" : c.CurrencySymbol;
                string rateText = c.DefaultHourlyRate > 0 ? $"{sym}{c.DefaultHourlyRate:N2}/hr" : "—";
                _clients.Add(new ClientDisplayViewModel(c.Id, c.Name, sym, rateText));
                _availableClients.Add(c);
                _projectClientChoices.Add(new ClientChoiceItem(c.Id, c.Name, sym, c.DefaultHourlyRate));
            }

            NewProjectClientComboBox.SelectedIndex = 0;

            EmptyProjectsText.Visibility = _projects.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyClientsText.Visibility = _clients.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        internal static bool TryParseNonNegativeDecimal(string? raw, out decimal value)
        {
            value = 0m;
            string trimmed = (raw ?? "").Trim();
            if (string.IsNullOrEmpty(trimmed)) return true;

            const NumberStyles SimpleDecimal = NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingWhite | NumberStyles.AllowTrailingWhite;

            // 1. Try CurrentCulture first WITHOUT AllowThousands so comma-decimal locales parse "12,50" as 12.50.
            if (decimal.TryParse(trimmed, SimpleDecimal, CultureInfo.CurrentCulture, out decimal parsed) && parsed >= 0m)
            {
                value = parsed;
                return true;
            }

            // 2. Only if input uses '.' and has NO ',', try InvariantCulture without AllowThousands.
            if (trimmed.Contains('.') && !trimmed.Contains(',') &&
                decimal.TryParse(trimmed, SimpleDecimal, CultureInfo.InvariantCulture, out parsed) && parsed >= 0m)
            {
                value = parsed;
                return true;
            }

            // 3. If input has both '.' and ',', parse with CurrentCulture NumberStyles.Number (thousands + decimal).
            if (trimmed.Contains('.') && trimmed.Contains(',') &&
                decimal.TryParse(trimmed, NumberStyles.Number, CultureInfo.CurrentCulture, out parsed) && parsed >= 0m)
            {
                value = parsed;
                return true;
            }

            return false;
        }

        private void NewClientCurrencyInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            if (NewClientRateInput == null) return;
            string sym = string.IsNullOrWhiteSpace(NewClientCurrencyInput.Text) ? "$" : NewClientCurrencyInput.Text.Trim();
            NewClientRateInput.Header = $"Default Rate ({sym}/hr)";
        }

        private void NewProjectClientComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (NewProjectRateInput == null) return;
            if (NewProjectClientComboBox.SelectedItem is ClientChoiceItem choice && choice.Id.HasValue)
            {
                string sym = string.IsNullOrWhiteSpace(choice.CurrencySymbol) ? "$" : choice.CurrencySymbol;
                NewProjectRateInput.Header = $"Hourly Rate ({sym}/hr)";
                if (choice.DefaultHourlyRate > 0m)
                {
                    NewProjectRateInput.Text = choice.DefaultHourlyRate.ToString("0.00", CultureInfo.CurrentCulture);
                }
            }
            else
            {
                NewProjectRateInput.Header = "Hourly Rate ($/hr)";
            }
        }

        private async void SaveNewProject_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_repository == null) return;

                NewProjectErrorText.Visibility = Visibility.Collapsed;

                string name = NewProjectNameInput.Text.Trim();
                if (string.IsNullOrEmpty(name))
                {
                    NewProjectErrorText.Text = "Please enter a project name.";
                    NewProjectErrorText.Visibility = Visibility.Visible;
                    return;
                }

                if (!TryParseNonNegativeDecimal(NewProjectRateInput.Text, out decimal rate))
                {
                    NewProjectErrorText.Text = $"'{NewProjectRateInput.Text}' is not a valid non-negative hourly rate.";
                    NewProjectErrorText.Visibility = Visibility.Visible;
                    return;
                }

                Guid? clientId = (NewProjectClientComboBox.SelectedItem as ClientChoiceItem)?.Id;

                int colorIdx = ColorPaletteComboBox.SelectedIndex;
                string colorHex = (colorIdx >= 0 && colorIdx < ProjectColorPalette.Length)
                    ? ProjectColorPalette[colorIdx].Hex
                    : ProjectColorPalette[0].Hex;

                bool isBillable = NewProjectBillableCheckBox.IsChecked == true;

                _repository.CreateProject(name, clientId, colorHex, rate, isBillable);

                // Reset Form & Close Flyout
                NewProjectNameInput.Text = "";
                NewProjectRateInput.Text = "120.00";
                NewProjectRateInput.Header = "Hourly Rate ($/hr)";
                NewProjectClientComboBox.SelectedIndex = 0;
                ColorPaletteComboBox.SelectedIndex = 0;
                NewProjectBillableCheckBox.IsChecked = true;
                NewProjectErrorText.Visibility = Visibility.Collapsed;
                NewProjectFlyout.Hide();

                RefreshData();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("ProjectsPage", $"SaveNewProject_Click failed: {ex}");
                await ShowErrorDialogSafeAsync("Unable to Save Project", ex.Message);
            }
        }

        private async void EditProject_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || _isDialogOpen || this.XamlRoot == null) return;
            if (sender is not Button btn || btn.Tag is not Guid id) return;

            var project = _repository.GetAllProjects().FirstOrDefault(p => p.Id == id);
            if (project == null) return;

            var clientChoices = new List<ClientChoiceItem> { new(null, "(No Client)", "$", 0m) };
            foreach (var c in _availableClients)
            {
                string sym = string.IsNullOrWhiteSpace(c.CurrencySymbol) ? "$" : c.CurrencySymbol;
                clientChoices.Add(new ClientChoiceItem(c.Id, c.Name, sym, c.DefaultHourlyRate));
            }
            var selectedClientChoice = clientChoices.FirstOrDefault(c => c.Id == project.ClientId) ?? clientChoices[0];

            var colorChoices = ProjectColorPalette.ToList();
            var selectedColorChoice = colorChoices.FirstOrDefault(c =>
                string.Equals(c.Hex, project.ColorHex, StringComparison.OrdinalIgnoreCase));
            if (selectedColorChoice == null)
            {
                string customHex = string.IsNullOrWhiteSpace(project.ColorHex) ? "#0078D4" : project.ColorHex.Trim();
                selectedColorChoice = new ColorChoiceItem($"🎨 Custom ({customHex})", customHex);
                colorChoices.Add(selectedColorChoice);
            }

            var nameBox = new TextBox { Header = "Project Name", Text = project.Name };
            var clientBox = new ComboBox
            {
                Header = "Client (Optional)",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                DisplayMemberPath = "Name",
                ItemsSource = clientChoices,
                SelectedItem = selectedClientChoice
            };
            var colorBox = new ComboBox
            {
                Header = "Color Dot",
                HorizontalAlignment = HorizontalAlignment.Stretch,
                DisplayMemberPath = "Label",
                ItemsSource = colorChoices,
                SelectedItem = selectedColorChoice
            };
            var rateBox = new TextBox
            {
                Header = $"Hourly Rate ({selectedClientChoice.CurrencySymbol}/hr)",
                Text = project.HourlyRate.ToString("0.00", CultureInfo.CurrentCulture)
            };
            var billableBox = new CheckBox { Content = "Billable by default", IsChecked = project.IsBillable };
            var errorText = new TextBlock
            {
                Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56)),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };

            clientBox.SelectionChanged += (_, _) =>
            {
                string sym = (clientBox.SelectedItem as ClientChoiceItem)?.CurrencySymbol ?? "$";
                rateBox.Header = $"Hourly Rate ({sym}/hr)";
            };

            string validatedName = project.Name;
            decimal validatedRate = project.HourlyRate;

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
                    Children = { nameBox, clientBox, colorBox, rateBox, billableBox, errorText }
                }
            };

            dialog.PrimaryButtonClick += (_, args) =>
            {
                string candidateName = nameBox.Text.Trim();
                if (string.IsNullOrEmpty(candidateName))
                {
                    errorText.Text = "Project name cannot be empty.";
                    errorText.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }

                if (!TryParseNonNegativeDecimal(rateBox.Text, out decimal candidateRate))
                {
                    errorText.Text = $"'{rateBox.Text}' is not a valid non-negative hourly rate.";
                    errorText.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }

                errorText.Visibility = Visibility.Collapsed;
                validatedName = candidateName;
                validatedRate = candidateRate;
            };

            _isDialogOpen = true;
            try
            {
                if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

                var chosenClient = clientBox.SelectedItem as ClientChoiceItem;
                var chosenColor = colorBox.SelectedItem as ColorChoiceItem ?? ProjectColorPalette[0];

                _repository.UpdateProject(project with
                {
                    Name = validatedName,
                    ClientId = chosenClient?.Id,
                    ClientName = chosenClient?.Id.HasValue == true ? chosenClient.Name : "",
                    ColorHex = chosenColor.Hex,
                    HourlyRate = validatedRate,
                    IsBillable = billableBox.IsChecked == true
                });

                RefreshData();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("ProjectsPage", $"EditProject_Click failed: {ex}");
            }
            finally
            {
                _isDialogOpen = false;
            }
        }

        private async void SaveNewClient_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (_repository == null) return;

                NewClientErrorText.Visibility = Visibility.Collapsed;

                string name = NewClientNameInput.Text.Trim();
                if (string.IsNullOrEmpty(name))
                {
                    NewClientErrorText.Text = "Please enter a client name.";
                    NewClientErrorText.Visibility = Visibility.Visible;
                    return;
                }

                if (!TryParseNonNegativeDecimal(NewClientRateInput.Text, out decimal rate))
                {
                    NewClientErrorText.Text = $"'{NewClientRateInput.Text}' is not a valid non-negative default rate.";
                    NewClientErrorText.Visibility = Visibility.Visible;
                    return;
                }

                string currency = string.IsNullOrWhiteSpace(NewClientCurrencyInput.Text) ? "$" : NewClientCurrencyInput.Text.Trim();

                _repository.CreateClient(name, currency, rate);

                // Reset Form & Close Flyout
                NewClientNameInput.Text = "";
                NewClientCurrencyInput.Text = "$";
                NewClientRateInput.Text = "100.00";
                NewClientRateInput.Header = "Default Rate ($/hr)";
                NewClientErrorText.Visibility = Visibility.Collapsed;
                NewClientFlyout.Hide();

                RefreshData();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("ProjectsPage", $"SaveNewClient_Click failed: {ex}");
                await ShowErrorDialogSafeAsync("Unable to Save Client", ex.Message);
            }
        }

        private async void EditClient_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || _isDialogOpen || this.XamlRoot == null) return;
            if (sender is not Button btn || btn.Tag is not Guid id) return;

            var client = _repository.GetAllClients().FirstOrDefault(c => c.Id == id);
            if (client == null) return;

            string initialSym = string.IsNullOrWhiteSpace(client.CurrencySymbol) ? "$" : client.CurrencySymbol;
            var nameBox = new TextBox { Header = "Client Name", Text = client.Name };
            var currencyBox = new TextBox { Header = "Currency Symbol", Text = initialSym };
            var rateBox = new TextBox
            {
                Header = $"Default Rate ({initialSym}/hr)",
                Text = client.DefaultHourlyRate.ToString("0.00", CultureInfo.CurrentCulture)
            };
            var errorText = new TextBlock
            {
                Foreground = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56)),
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed
            };

            currencyBox.TextChanged += (_, _) =>
            {
                string sym = string.IsNullOrWhiteSpace(currencyBox.Text) ? "$" : currencyBox.Text.Trim();
                rateBox.Header = $"Default Rate ({sym}/hr)";
            };

            string validatedName = client.Name;
            decimal validatedRate = client.DefaultHourlyRate;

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
                    Children = { nameBox, currencyBox, rateBox, errorText }
                }
            };

            dialog.PrimaryButtonClick += (_, args) =>
            {
                string candidateName = nameBox.Text.Trim();
                if (string.IsNullOrEmpty(candidateName))
                {
                    errorText.Text = "Client name cannot be empty.";
                    errorText.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }

                if (!TryParseNonNegativeDecimal(rateBox.Text, out decimal candidateRate))
                {
                    errorText.Text = $"'{rateBox.Text}' is not a valid non-negative default rate.";
                    errorText.Visibility = Visibility.Visible;
                    args.Cancel = true;
                    return;
                }

                errorText.Visibility = Visibility.Collapsed;
                validatedName = candidateName;
                validatedRate = candidateRate;
            };

            _isDialogOpen = true;
            try
            {
                if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;

                string currency = string.IsNullOrWhiteSpace(currencyBox.Text) ? "$" : currencyBox.Text.Trim();
                _repository.UpdateClient(client with
                {
                    Name = validatedName,
                    CurrencySymbol = currency,
                    DefaultHourlyRate = validatedRate
                });

                RefreshData();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("ProjectsPage", $"EditClient_Click failed: {ex}");
            }
            finally
            {
                _isDialogOpen = false;
            }
        }

        private async void DeleteProject_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || _isDialogOpen || this.XamlRoot == null) return;
            if (sender is not Button btn || btn.Tag is not Guid id) return;

            var project = _repository.GetAllProjects().FirstOrDefault(p => p.Id == id);
            string projectLabel = project != null ? $"'{project.Name}'" : "this project";

            _isDialogOpen = true;
            try
            {
                var confirm = new ContentDialog
                {
                    Title = "Delete Project?",
                    Content = $"Permanently delete {projectLabel}? Existing time entries will be kept as unlinked.",
                    PrimaryButtonText = "Delete",
                    CloseButtonText = "Cancel",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.XamlRoot
                };

                if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

                var active = _repository.GetActiveEntry();
                bool deletedActiveProject = active != null && active.ProjectId == id;

                _repository.DeleteProject(id);

                if (deletedActiveProject)
                {
                    MainWindow.Current?.NotifyActiveEntryChanged();
                }

                RefreshData();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("ProjectsPage", $"DeleteProject_Click failed: {ex}");
            }
            finally
            {
                _isDialogOpen = false;
            }
        }

        private async void DeleteClient_Click(object sender, RoutedEventArgs e)
        {
            if (_repository == null || _isDialogOpen || this.XamlRoot == null) return;
            if (sender is not Button btn || btn.Tag is not Guid id) return;

            var client = _repository.GetAllClients().FirstOrDefault(c => c.Id == id);
            string clientLabel = client != null ? $"'{client.Name}'" : "this client";

            _isDialogOpen = true;
            try
            {
                var confirm = new ContentDialog
                {
                    Title = "Delete Client?",
                    Content = $"Permanently delete {clientLabel}? Linked projects will be unassigned from this client.",
                    PrimaryButtonText = "Delete",
                    CloseButtonText = "Cancel",
                    DefaultButton = ContentDialogButton.Close,
                    XamlRoot = this.XamlRoot
                };

                if (await confirm.ShowAsync() != ContentDialogResult.Primary) return;

                _repository.DeleteClient(id);
                RefreshData();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("ProjectsPage", $"DeleteClient_Click failed: {ex}");
            }
            finally
            {
                _isDialogOpen = false;
            }
        }

        private async Task ShowErrorDialogSafeAsync(string title, string message)
        {
            if (_isDialogOpen || this.XamlRoot == null) return;
            _isDialogOpen = true;
            try
            {
                var dialog = new ContentDialog
                {
                    Title = title,
                    Content = message,
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("ProjectsPage", $"ShowErrorDialogSafeAsync failed: {ex}");
            }
            finally
            {
                _isDialogOpen = false;
            }
        }
    }
}