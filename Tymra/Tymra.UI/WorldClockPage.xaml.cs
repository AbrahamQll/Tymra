using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Tymra.Core;

namespace Tymra.UI
{
    public record NtpPeerDisplayItem(
        string ServerName,
        string ResolvedIp,
        double OffsetMilliseconds,
        double RoundTripDelayMilliseconds,
        string PingText,
        string DriftText,
        string StatusText,
        Brush StatusBackgroundBrush
    );

    public class CityCardViewModel : INotifyPropertyChanged
    {
        private Guid _id;
        public Guid Id
        {
            get => _id;
            set { _id = value; OnPropertyChanged(nameof(Id)); }
        }

        private string _cityName = "";
        public string CityName
        {
            get => _cityName;
            set { _cityName = value; OnPropertyChanged(nameof(CityName)); }
        }

        private string _countryAndOffset = "";
        public string CountryAndOffset
        {
            get => _countryAndOffset;
            set { _countryAndOffset = value; OnPropertyChanged(nameof(CountryAndOffset)); }
        }

        private string _formattedLocalTime = "00:00:00";
        public string FormattedLocalTime
        {
            get => _formattedLocalTime;
            set { _formattedLocalTime = value; OnPropertyChanged(nameof(FormattedLocalTime)); }
        }

        private string _formattedLocalDate = "";
        public string FormattedLocalDate
        {
            get => _formattedLocalDate;
            set { _formattedLocalDate = value; OnPropertyChanged(nameof(FormattedLocalDate)); }
        }

        private string _dayDiffLabel = "Today";
        public string DayDiffLabel
        {
            get => _dayDiffLabel;
            set { _dayDiffLabel = value; OnPropertyChanged(nameof(DayDiffLabel)); }
        }

        private Brush _dayDiffBackground = new SolidColorBrush(Windows.UI.Color.FromArgb(30, 0, 180, 255));
        public Brush DayDiffBackground
        {
            get => _dayDiffBackground;
            set { _dayDiffBackground = value; OnPropertyChanged(nameof(DayDiffBackground)); }
        }

        private Brush _dayDiffTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 200, 255));
        public Brush DayDiffTextBrush
        {
            get => _dayDiffTextBrush;
            set { _dayDiffTextBrush = value; OnPropertyChanged(nameof(DayDiffTextBrush)); }
        }

        private string _solarSymbol = "☀️";
        public string SolarSymbol
        {
            get => _solarSymbol;
            set { _solarSymbol = value; OnPropertyChanged(nameof(SolarSymbol)); }
        }

        private string _solarStateDescription = "Daylight";
        public string SolarStateDescription
        {
            get => _solarStateDescription;
            set { _solarStateDescription = value; OnPropertyChanged(nameof(SolarStateDescription)); }
        }

        private string _solarTimesText = "";
        public string SolarTimesText
        {
            get => _solarTimesText;
            set { _solarTimesText = value; OnPropertyChanged(nameof(SolarTimesText)); }
        }

        private string _solarElevationText = "+0.0°";
        public string SolarElevationText
        {
            get => _solarElevationText;
            set { _solarElevationText = value; OnPropertyChanged(nameof(SolarElevationText)); }
        }

        private string _workdayStatusLabel = "Core Work";
        public string WorkdayStatusLabel
        {
            get => _workdayStatusLabel;
            set { _workdayStatusLabel = value; OnPropertyChanged(nameof(WorkdayStatusLabel)); }
        }

        private Brush _zoneBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 124, 65));
        public Brush ZoneBackgroundBrush
        {
            get => _zoneBackgroundBrush;
            set { _zoneBackgroundBrush = value; OnPropertyChanged(nameof(ZoneBackgroundBrush)); }
        }

        private string _dstWarningText = "";
        public string DstWarningText
        {
            get => _dstWarningText;
            set { _dstWarningText = value; OnPropertyChanged(nameof(DstWarningText)); }
        }

        private string _circadianSummaryText = "";
        public string CircadianSummaryText
        {
            get => _circadianSummaryText;
            set { _circadianSummaryText = value; OnPropertyChanged(nameof(CircadianSummaryText)); }
        }

        private double _circadianAlertnessPercent = 80;
        public double CircadianAlertnessPercent
        {
            get => _circadianAlertnessPercent;
            set { _circadianAlertnessPercent = value; OnPropertyChanged(nameof(CircadianAlertnessPercent)); }
        }

        // Multi-Layer LED Underglow
        private Brush _cardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 180, 255));
        public Brush CardBorderBrush
        {
            get => _cardBorderBrush;
            set { _cardBorderBrush = value; OnPropertyChanged(nameof(CardBorderBrush)); }
        }

        private Brush _neonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(20, 0, 180, 255));
        public Brush NeonGlowBackgroundBrush
        {
            get => _neonGlowBackgroundBrush;
            set { _neonGlowBackgroundBrush = value; OnPropertyChanged(nameof(NeonGlowBackgroundBrush)); }
        }

        private Brush _accentTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 180, 255));
        public Brush AccentTextBrush
        {
            get => _accentTextBrush;
            set { _accentTextBrush = value; OnPropertyChanged(nameof(AccentTextBrush)); }
        }

        private Brush _statusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 180, 255));
        public Brush StatusBrush
        {
            get => _statusBrush;
            set { _statusBrush = value; OnPropertyChanged(nameof(StatusBrush)); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed partial class WorldClockPage : Page
    {
        private readonly DispatcherTimer _renderTimer;
        private readonly ObservableCollection<CityCardViewModel> _cityViewModels = new();
        private readonly ObservableCollection<NtpPeerDisplayItem> _ntpPeers = new();
        private readonly CityDatabaseService _cityDatabase = new();
        private readonly MultiPeerNtpEngine _ntpEngine = new();
        private WorldCityPersistenceRepository? _repository;

        public WorldClockPage()
        {
            this.InitializeComponent();

            CityCardsGridView.ItemsSource = _cityViewModels;
            NtpPeersListView.ItemsSource = _ntpPeers;

            string dbPath = Path.Combine(AppContext.BaseDirectory, "tymra.db");
            _repository = new WorldCityPersistenceRepository(dbPath);

            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            _renderTimer.Tick += RenderTimer_Tick;

            ChronosControl.OnScrubbedUtcChanged += (scrubbedUtc) =>
            {
                RefreshCityCards(scrubbedUtc);
            };

            _ = _cityDatabase.InitializeAsync();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            RestoreAndSyncCitiesFromDb();
            RefreshCityCards(ChronosControl.CurrentScrubbedUtc);
            _renderTimer.Start();

            _ = RunNtpDiagnosticsAsync();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            _renderTimer.Stop();
        }

        private void RestoreAndSyncCitiesFromDb()
        {
            var engine = MainWindow.Current?.WorldClockEngine;
            var settings = MainWindow.Current?.SettingsRepository;
            if (engine == null || _repository == null) return;

            var persisted = _repository.LoadAllCities();
            string isInitializedFlag = settings?.GetSetting("WorldClock_Initialized", "false") ?? "false";

            // Clear in-memory state before loading to prevent duplicate/resurrected cities
            engine.ClearAllCities();

            if (persisted.Count > 0)
            {
                foreach (var p in persisted)
                {
                    engine.AddCity(p.CityName, p.CountryName, p.CountryCode, p.TimeZoneId, p.Latitude, p.Longitude, p.Id);
                }
            }
            else if (isInitializedFlag == "false")
            {
                // First-time install default seed
                var defaultCities = new[]
                {
                    ("Tokyo", "Japan", "JP", "Asia/Tokyo", 35.6895, 139.6917),
                    ("London", "United Kingdom", "GB", "Europe/London", 51.5074, -0.1278),
                    ("New York", "United States", "US", "America/New_York", 40.7128, -74.0060),
                    ("Dubai", "United Arab Emirates", "AE", "Asia/Dubai", 25.2048, 55.2708),
                    ("Reykjavik", "Iceland", "IS", "Atlantic/Reykjavik", 64.1466, -21.9426)
                };

                int sortOrder = 0;
                foreach (var (city, country, code, tz, lat, lon) in defaultCities)
                {
                    Guid id = engine.AddCity(city, country, code, tz, lat, lon);
                    _repository.SaveCity(id, city, country, code, tz, lat, lon, sortOrder++);
                }

                settings?.SetSetting("WorldClock_Initialized", "true");
            }
        }

        private void RenderTimer_Tick(object? sender, object e)
        {
            if (ChronosControl != null)
            {
                RefreshCityCards(ChronosControl.CurrentScrubbedUtc);
            }
        }

        private void RefreshCityCards(DateTime referenceUtc)
        {
            var engine = MainWindow.Current?.WorldClockEngine;
            if (engine == null) return;

            var cities = engine.GetScrubbedCities(referenceUtc);

            while (_cityViewModels.Count < cities.Count) _cityViewModels.Add(new CityCardViewModel());
            while (_cityViewModels.Count > cities.Count) _cityViewModels.RemoveAt(_cityViewModels.Count - 1);

            for (int i = 0; i < cities.Count; i++)
            {
                var city = cities[i];
                var vm = _cityViewModels[i];

                vm.Id = city.Id;
                vm.CityName = city.CityName;
                vm.CountryAndOffset = $"{city.CountryName} · {city.OffsetLabel}";
                vm.FormattedLocalTime = city.CurrentLocalTime.ToString("h:mm:ss tt");
                vm.FormattedLocalDate = city.CurrentLocalTime.ToString("dddd, MMM d, yyyy");

                // Day Difference Pill
                if (city.DayDifference == 0)
                {
                    vm.DayDiffLabel = "Today";
                    vm.DayDiffBackground = new SolidColorBrush(Windows.UI.Color.FromArgb(30, 0, 180, 255));
                    vm.DayDiffTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 200, 255));
                }
                else if (city.DayDifference > 0)
                {
                    vm.DayDiffLabel = $"+{city.DayDifference}d (Tomorrow)";
                    vm.DayDiffBackground = new SolidColorBrush(Windows.UI.Color.FromArgb(35, 16, 124, 65));
                    vm.DayDiffTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 50, 200, 100));
                }
                else
                {
                    vm.DayDiffLabel = $"{city.DayDifference}d (Yesterday)";
                    vm.DayDiffBackground = new SolidColorBrush(Windows.UI.Color.FromArgb(35, 209, 52, 56));
                    vm.DayDiffTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 100, 100));
                }

                // NOAA Solar Altitude & State
                vm.SolarSymbol = city.SolarInfo.Symbol;
                vm.SolarStateDescription = city.SolarInfo.StateDescription;
                vm.SolarElevationText = $"Alt: {city.SolarInfo.SolarElevationDegrees:+0.0;-0.0;0.0}°";

                if (city.SolarInfo.SunriseUtc.HasValue && city.SolarInfo.SunsetUtc.HasValue)
                {
                    var tz = WorldClockEngine.ResolveTimeZone(city.TimeZoneId);
                    DateTime riseUtc = DateTime.SpecifyKind(referenceUtc.Date.Add(city.SolarInfo.SunriseUtc.Value.ToTimeSpan()), DateTimeKind.Utc);
                    DateTime setUtc = DateTime.SpecifyKind(referenceUtc.Date.Add(city.SolarInfo.SunsetUtc.Value.ToTimeSpan()), DateTimeKind.Utc);

                    DateTime riseLocal = TimeZoneInfo.ConvertTimeFromUtc(riseUtc, tz);
                    DateTime setLocal = TimeZoneInfo.ConvertTimeFromUtc(setUtc, tz);

                    vm.SolarTimesText = $"Rise {riseLocal:h:mm tt} · Set {setLocal:h:mm tt}";
                }
                else
                {
                    vm.SolarTimesText = city.SolarInfo.State == SolarState.MidnightSun ? "24h Continuous Sunlight" : "24h Continuous Night";
                }

                // Workweek & Overlap Zone
                vm.WorkdayStatusLabel = city.WorkdayInfo.ZoneLabel;
                vm.ZoneBackgroundBrush = new SolidColorBrush(ParseHexColor(city.WorkdayInfo.ZoneColorHex));
                vm.DstWarningText = city.UpcomingDstAlert ?? "";

                // Circadian Phase Shift Calculation
                var homeCity = cities[0];
                var circadian = engine.CalculateCircadianPhaseShift(homeCity.Id, city.Id, referenceUtc);
                if (circadian != null && city.Id != homeCity.Id)
                {
                    vm.CircadianSummaryText = $"Body Lag: {circadian.TimeDifferenceHours:+0.0;-0.0;0.0}h ({circadian.Direction}) · ~{circadian.EstimatedAdaptationDays}d adapt";
                    int hour = city.CurrentLocalTime.Hour;
                    vm.CircadianAlertnessPercent = (hour >= 9 && hour <= 18) ? 90.0 : (hour >= 6 && hour < 22 ? 50.0 : 15.0);
                }
                else
                {
                    vm.CircadianSummaryText = "Reference Baseline (Home Rhythm)";
                    vm.CircadianAlertnessPercent = 100.0;
                }

                UpdateVmUnderglow(vm, city);
            }
        }

        private static void UpdateVmUnderglow(CityCardViewModel vm, WorldCityItem city)
        {
            if (city.WorkdayInfo.Zone == WorkOverlapZone.GreenCoreWork)
            {
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 180, 80));
                vm.NeonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(25, 16, 180, 80));
                vm.AccentTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 50, 220, 120));
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 180, 80));
            }
            else if (city.SolarInfo.State == SolarState.Daylight || city.SolarInfo.State == SolarState.MidnightSun)
            {
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 185, 0));
                vm.NeonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(25, 255, 185, 0));
                vm.AccentTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 200, 50));
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 185, 0));
            }
            else if (city.SolarInfo.State is SolarState.GoldenHour or SolarState.CivilTwilight)
            {
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 140, 0));
                vm.NeonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(25, 255, 140, 0));
                vm.AccentTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 160, 50));
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 140, 0));
            }
            else
            {
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 150, 255));
                vm.NeonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(20, 0, 150, 255));
                vm.AccentTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 180, 255));
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 150, 255));
            }
        }

        private static Windows.UI.Color ParseHexColor(string hex)
        {
            hex = hex.Replace("#", "");
            byte a = 255;
            byte r = 0, g = 0, b = 0;

            if (hex.Length == 6)
            {
                r = Convert.ToByte(hex[..2], 16);
                g = Convert.ToByte(hex.Substring(2, 2), 16);
                b = Convert.ToByte(hex.Substring(4, 2), 16);
            }

            return Windows.UI.Color.FromArgb(a, r, g, b);
        }

        private void CitySearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                string query = sender.Text.Trim();
                if (query.Length >= 2)
                {
                    var results = _cityDatabase.SearchCities(query, 10);
                    sender.ItemsSource = results;
                }
                else
                {
                    sender.ItemsSource = null;
                }
            }
        }

        private void CitySearchBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
            if (args.SelectedItem is CityRecord city)
            {
                var engine = MainWindow.Current?.WorldClockEngine;
                if (engine != null)
                {
                    int sortOrder = _cityViewModels.Count;
                    Guid id = engine.AddCity(city.CityName, city.CountryName, city.CountryCode, city.TimeZoneId, city.Latitude, city.Longitude);
                    _repository?.SaveCity(id, city.CityName, city.CountryName, city.CountryCode, city.TimeZoneId, city.Latitude, city.Longitude, sortOrder);

                    sender.Text = "";
                    RefreshCityCards(ChronosControl.CurrentScrubbedUtc);
                    ChronosControl.RefreshMatrix();
                }
            }
        }

        private void DeleteCity_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.WorldClockEngine;
                engine?.RemoveCity(id);
                _repository?.DeleteCity(id);

                var vmToRemove = _cityViewModels.FirstOrDefault(v => v.Id == id);
                if (vmToRemove != null)
                {
                    _cityViewModels.Remove(vmToRemove);
                }

                RefreshCityCards(ChronosControl.CurrentScrubbedUtc);
                ChronosControl.RefreshMatrix();
            }
        }

        private async void CheckNtpButton_Click(object sender, RoutedEventArgs e)
        {
            await RunNtpDiagnosticsAsync();
        }

        private async Task RunNtpDiagnosticsAsync()
        {
            NtpProgressRing.Visibility = Visibility.Visible;
            NtpProgressRing.IsActive = true;
            NtpRefreshIcon.Visibility = Visibility.Collapsed;
            CheckNtpButton.IsEnabled = false;

            try
            {
                var result = await _ntpEngine.MeasureConsensusAsync(timeoutMs: 2500);

                NtpStatusText.Text = result.IsSynchronized ? "Atomic Consensus Synchronized" : "Drift Verification Failed";
                NtpStatusPill.Background = result.IsSynchronized
                    ? new SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 124, 65))
                    : new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));

                NtpAccuracyRatingText.Text = result.AccuracyRating;
                NtpDescriptionText.Text = result.AccuracyDescription;

                _ntpPeers.Clear();
                foreach (var peer in result.PeerResults)
                {
                    Brush statusBrush = peer.Status switch
                    {
                        NtpPeerStatus.Online => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 124, 65)),
                        NtpPeerStatus.Timeout => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56)),
                        _ => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 128, 128, 128))
                    };

                    _ntpPeers.Add(new NtpPeerDisplayItem(
                        ServerName: peer.ServerName,
                        ResolvedIp: peer.ResolvedIp,
                        OffsetMilliseconds: peer.OffsetMilliseconds,
                        RoundTripDelayMilliseconds: peer.RoundTripDelayMilliseconds,
                        PingText: $"Ping: {peer.RoundTripDelayMilliseconds:F1}ms",
                        DriftText: $"Drift: {peer.OffsetMilliseconds:+0.0;-0.0;0.0}ms",
                        StatusText: peer.Status == NtpPeerStatus.Online ? "ONLINE" : peer.Status.ToString().ToUpperInvariant(),
                        StatusBackgroundBrush: statusBrush
                    ));
                }
            }
            finally
            {
                NtpProgressRing.IsActive = false;
                NtpProgressRing.Visibility = Visibility.Collapsed;
                NtpRefreshIcon.Visibility = Visibility.Visible;
                CheckNtpButton.IsEnabled = true;
            }
        }
    }
}