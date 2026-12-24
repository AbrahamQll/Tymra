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
        private readonly CityDatabaseService _cityDatabase;
        private readonly MultiPeerNtpEngine _ntpEngine;
        private WorldCityPersistenceRepository? _repository;
        private System.Threading.CancellationTokenSource? _ntpCts;
        private bool _isDialogOpen;
        private readonly Dictionary<string, SolidColorBrush> _zoneBrushCache = new(StringComparer.OrdinalIgnoreCase);

        private static readonly SolidColorBrush TodayBgBrush = new(Windows.UI.Color.FromArgb(30, 0, 180, 255));
        private static readonly SolidColorBrush TodayTextBrush = new(Windows.UI.Color.FromArgb(255, 0, 200, 255));
        private static readonly SolidColorBrush TomorrowBgBrush = new(Windows.UI.Color.FromArgb(35, 16, 124, 65));
        private static readonly SolidColorBrush TomorrowTextBrush = new(Windows.UI.Color.FromArgb(255, 50, 200, 100));
        private static readonly SolidColorBrush YesterdayBgBrush = new(Windows.UI.Color.FromArgb(35, 209, 52, 56));
        private static readonly SolidColorBrush YesterdayTextBrush = new(Windows.UI.Color.FromArgb(255, 255, 100, 100));

        private static readonly SolidColorBrush GreenBorderBrush = new(Windows.UI.Color.FromArgb(255, 16, 180, 80));
        private static readonly SolidColorBrush GreenGlowBrush = new(Windows.UI.Color.FromArgb(25, 16, 180, 80));
        private static readonly SolidColorBrush GreenAccentBrush = new(Windows.UI.Color.FromArgb(255, 50, 220, 120));

        private static readonly SolidColorBrush DayBorderBrush = new(Windows.UI.Color.FromArgb(255, 255, 185, 0));
        private static readonly SolidColorBrush DayGlowBrush = new(Windows.UI.Color.FromArgb(25, 255, 185, 0));
        private static readonly SolidColorBrush DayAccentBrush = new(Windows.UI.Color.FromArgb(255, 255, 200, 50));

        private static readonly SolidColorBrush DuskBorderBrush = new(Windows.UI.Color.FromArgb(255, 255, 140, 0));
        private static readonly SolidColorBrush DuskGlowBrush = new(Windows.UI.Color.FromArgb(25, 255, 140, 0));
        private static readonly SolidColorBrush DuskAccentBrush = new(Windows.UI.Color.FromArgb(255, 255, 160, 50));

        private static readonly SolidColorBrush NightBorderBrush = new(Windows.UI.Color.FromArgb(255, 0, 150, 255));
        private static readonly SolidColorBrush NightGlowBrush = new(Windows.UI.Color.FromArgb(20, 0, 150, 255));
        private static readonly SolidColorBrush NightAccentBrush = new(Windows.UI.Color.FromArgb(255, 0, 180, 255));

        private static readonly SolidColorBrush NtpOnlineBrush = new(Windows.UI.Color.FromArgb(255, 16, 124, 65));
        private static readonly SolidColorBrush NtpTimeoutBrush = new(Windows.UI.Color.FromArgb(255, 209, 52, 56));
        private static readonly SolidColorBrush NtpOtherBrush = new(Windows.UI.Color.FromArgb(255, 128, 128, 128));

        public WorldClockPage()
        {
            this.InitializeComponent();
            this.NavigationCacheMode = NavigationCacheMode.Required;

            CityCardsGridView.ItemsSource = _cityViewModels;
            NtpPeersListView.ItemsSource = _ntpPeers;

            _repository = MainWindow.Current?.WorldCityRepository;
            _cityDatabase = MainWindow.Current?.CityDatabase ?? new CityDatabaseService();
            _ntpEngine = MainWindow.Current?.NtpEngine ?? new MultiPeerNtpEngine();

            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _renderTimer.Tick += RenderTimer_Tick;

            ChronosControl.OnScrubbedUtcChanged += (scrubbedUtc) =>
            {
                RefreshCityCards(scrubbedUtc);
            };

            _ = InitializeCityDatabaseAsync();
        }

        private async Task InitializeCityDatabaseAsync()
        {
            if (!_cityDatabase.IsLoaded)
            {
                CitySearchBox.PlaceholderText = "Loading global city database...";
            }
            await _cityDatabase.InitializeAsync();
            if (!string.IsNullOrWhiteSpace(_cityDatabase.LastLoadError))
            {
                AppLogger.LogError("WORLDCLOCK_DB", _cityDatabase.LastLoadError);
            }
            DispatcherQueue.TryEnqueue(() =>
            {
                CitySearchBox.PlaceholderText = $"Search {_cityDatabase.LoadedCount:N0} global cities by name or country...";
            });
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            RestoreAndSyncCitiesFromDb();
            RefreshCityCards(ChronosControl.CurrentScrubbedUtc);
            ChronosControl.RefreshMatrix();
            _renderTimer.Start();

            DateTime lastCheck = MainWindow.Current?.LastNtpCheckUtc ?? DateTime.MinValue;
            if ((DateTime.UtcNow - lastCheck).TotalMinutes >= 5)
            {
                _ = RunNtpDiagnosticsAsync();
            }
            else if (MainWindow.Current?.LastNtpResult is NtpConsensusResult cached && _ntpPeers.Count == 0)
            {
                ApplyNtpResultToUi(cached);
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            _renderTimer.Stop();
            _ntpCts?.Cancel();
            SoundManager.StopSound();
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
                if (isInitializedFlag == "false")
                {
                    settings?.SetSetting("WorldClock_Initialized", "true");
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
                ChronosControl.TickLive();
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

            if (EmptyCitiesText != null)
            {
                EmptyCitiesText.Visibility = cities.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            TimeSpan localUtcOffset = TimeZoneInfo.Local.GetUtcOffset(referenceUtc);

            for (int i = 0; i < cities.Count; i++)
            {
                var city = cities[i];
                var vm = _cityViewModels[i];

                string countryAndOffset = $"{city.CountryName} · {city.OffsetLabel}";
                string formattedTime = city.CurrentLocalTime.ToString("h:mm:ss tt", CultureInfo.InvariantCulture);
                string formattedDate = city.CurrentLocalTime.ToString("dddd, MMM d, yyyy", CultureInfo.InvariantCulture);

                if (vm.Id != city.Id) vm.Id = city.Id;
                if (vm.CityName != city.CityName) vm.CityName = city.CityName;
                if (vm.CountryAndOffset != countryAndOffset) vm.CountryAndOffset = countryAndOffset;
                if (vm.FormattedLocalTime != formattedTime) vm.FormattedLocalTime = formattedTime;
                if (vm.FormattedLocalDate != formattedDate) vm.FormattedLocalDate = formattedDate;

                // Day Difference Pill
                string dayLabel;
                Brush dayBg, dayFg;
                if (city.DayDifference == 0)
                {
                    dayLabel = "Today";
                    dayBg = TodayBgBrush;
                    dayFg = TodayTextBrush;
                }
                else if (city.DayDifference > 0)
                {
                    dayLabel = city.DayDifference == 1 ? "+1d (Tomorrow)" : $"+{city.DayDifference}d";
                    dayBg = TomorrowBgBrush;
                    dayFg = TomorrowTextBrush;
                }
                else
                {
                    dayLabel = city.DayDifference == -1 ? "-1d (Yesterday)" : $"{city.DayDifference}d";
                    dayBg = YesterdayBgBrush;
                    dayFg = YesterdayTextBrush;
                }
                if (vm.DayDiffLabel != dayLabel) vm.DayDiffLabel = dayLabel;
                if (!ReferenceEquals(vm.DayDiffBackground, dayBg)) vm.DayDiffBackground = dayBg;
                if (!ReferenceEquals(vm.DayDiffTextBrush, dayFg)) vm.DayDiffTextBrush = dayFg;

                // NOAA Solar Altitude & State
                string elevationText = $"Alt: {city.SolarInfo.SolarElevationDegrees:+0.0;-0.0;0.0}°";
                if (vm.SolarSymbol != city.SolarInfo.Symbol) vm.SolarSymbol = city.SolarInfo.Symbol;
                if (vm.SolarStateDescription != city.SolarInfo.StateDescription) vm.SolarStateDescription = city.SolarInfo.StateDescription;
                if (vm.SolarElevationText != elevationText) vm.SolarElevationText = elevationText;

                string solarTimes;
                if (city.SolarInfo.SunriseUtc.HasValue && city.SolarInfo.SunsetUtc.HasValue)
                {
                    var tz = WorldClockEngine.ResolveTimeZone(city.TimeZoneId);
                    DateTime riseUtc = DateTime.SpecifyKind(referenceUtc.Date.Add(city.SolarInfo.SunriseUtc.Value.ToTimeSpan()), DateTimeKind.Utc);
                    DateTime setUtc = DateTime.SpecifyKind(referenceUtc.Date.Add(city.SolarInfo.SunsetUtc.Value.ToTimeSpan()), DateTimeKind.Utc);

                    DateTime riseLocal = TimeZoneInfo.ConvertTimeFromUtc(riseUtc, tz);
                    DateTime setLocal = TimeZoneInfo.ConvertTimeFromUtc(setUtc, tz);

                    solarTimes = string.Create(CultureInfo.InvariantCulture, $"Rise {riseLocal:h:mm tt} · Set {setLocal:h:mm tt}");
                }
                else
                {
                    solarTimes = city.SolarInfo.State == SolarState.MidnightSun ? "24h Continuous Sunlight" : "24h Continuous Night";
                }
                if (vm.SolarTimesText != solarTimes) vm.SolarTimesText = solarTimes;

                // Workweek & Overlap Zone
                var zoneBrush = GetCachedZoneBrush(city.WorkdayInfo.ZoneColorHex);
                string dstText = city.UpcomingDstAlert ?? "";
                if (vm.WorkdayStatusLabel != city.WorkdayInfo.ZoneLabel) vm.WorkdayStatusLabel = city.WorkdayInfo.ZoneLabel;
                if (!ReferenceEquals(vm.ZoneBackgroundBrush, zoneBrush)) vm.ZoneBackgroundBrush = zoneBrush;
                if (vm.DstWarningText != dstText) vm.DstWarningText = dstText;

                // Circadian Phase Shift Calculation relative to the user's local system timezone (wrapped across IDL)
                double diffHours = Math.Round(WorldClockEngine.WrapCircadianOffsetHours((city.UtcOffset - localUtcOffset).TotalHours), 1);
                string circadianSummary;
                double alertness;
                if (Math.Abs(diffHours) < 0.01)
                {
                    circadianSummary = "Matches Local System Timezone (0h lag)";
                    alertness = 100.0;
                }
                else
                {
                    string direction = diffHours > 0 ? "Eastward" : "Westward";
                    int adaptDays = diffHours > 0
                        ? Math.Max(1, (int)Math.Ceiling(Math.Abs(diffHours)))
                        : Math.Max(1, (int)Math.Ceiling(Math.Abs(diffHours) / 1.5));
                    circadianSummary = $"Body Lag: {diffHours:+0.0;-0.0;0.0}h ({direction}) · ~{adaptDays}d adapt";
                    int hour = city.CurrentLocalTime.Hour;
                    alertness = (hour >= 9 && hour <= 18) ? 90.0 : (hour >= 6 && hour < 22 ? 50.0 : 15.0);
                }
                if (vm.CircadianSummaryText != circadianSummary) vm.CircadianSummaryText = circadianSummary;
                if (Math.Abs(vm.CircadianAlertnessPercent - alertness) > 0.01) vm.CircadianAlertnessPercent = alertness;

                UpdateVmUnderglow(vm, city);
            }
        }

        private SolidColorBrush GetCachedZoneBrush(string hex)
        {
            if (!_zoneBrushCache.TryGetValue(hex, out var brush))
            {
                brush = new SolidColorBrush(ColorHelper.ParseHexColor(hex, 0, 0, 0));
                _zoneBrushCache[hex] = brush;
            }
            return brush;
        }

        private static void UpdateVmUnderglow(CityCardViewModel vm, WorldCityItem city)
        {
            if (city.WorkdayInfo.Zone == WorkOverlapZone.GreenCoreWork)
            {
                vm.CardBorderBrush = GreenBorderBrush;
                vm.NeonGlowBackgroundBrush = GreenGlowBrush;
                vm.AccentTextBrush = GreenAccentBrush;
                vm.StatusBrush = GreenBorderBrush;
            }
            else if (city.SolarInfo.State == SolarState.Daylight || city.SolarInfo.State == SolarState.MidnightSun)
            {
                vm.CardBorderBrush = DayBorderBrush;
                vm.NeonGlowBackgroundBrush = DayGlowBrush;
                vm.AccentTextBrush = DayAccentBrush;
                vm.StatusBrush = DayBorderBrush;
            }
            else if (city.SolarInfo.State is SolarState.GoldenHour or SolarState.CivilTwilight)
            {
                vm.CardBorderBrush = DuskBorderBrush;
                vm.NeonGlowBackgroundBrush = DuskGlowBrush;
                vm.AccentTextBrush = DuskAccentBrush;
                vm.StatusBrush = DuskBorderBrush;
            }
            else
            {
                vm.CardBorderBrush = NightBorderBrush;
                vm.NeonGlowBackgroundBrush = NightGlowBrush;
                vm.AccentTextBrush = NightAccentBrush;
                vm.StatusBrush = NightBorderBrush;
            }
        }

        private void CitySearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                if (!_cityDatabase.IsLoaded)
                {
                    sender.ItemsSource = null;
                    return;
                }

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

        private void CitySearchBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
        {
            CityRecord? city = args.ChosenSuggestion as CityRecord;
            if (city == null && !string.IsNullOrWhiteSpace(args.QueryText))
            {
                if (!_cityDatabase.IsLoaded) return;
                city = _cityDatabase.SearchCities(args.QueryText, 1).FirstOrDefault();
            }

            if (city != null)
            {
                var engine = MainWindow.Current?.WorldClockEngine;
                if (engine != null)
                {
                    var existingCities = engine.GetScrubbedCities(ChronosControl.CurrentScrubbedUtc);
                    bool alreadyPinned = existingCities.Any(c =>
                        string.Equals(c.CityName, city.CityName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(c.CountryCode, city.CountryCode, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(c.TimeZoneId, city.TimeZoneId, StringComparison.OrdinalIgnoreCase));

                    if (alreadyPinned)
                    {
                        sender.Text = "";
                        sender.ItemsSource = null;
                        return;
                    }

                    var persisted = _repository?.LoadAllCities();
                    int sortOrder = (persisted != null && persisted.Count > 0)
                        ? persisted.Max(c => c.SortOrder) + 1
                        : 0;

                    Guid id = engine.AddCity(city.CityName, city.CountryName, city.CountryCode, city.TimeZoneId, city.Latitude, city.Longitude);
                    _repository?.SaveCity(id, city.CityName, city.CountryName, city.CountryCode, city.TimeZoneId, city.Latitude, city.Longitude, sortOrder);

                    sender.Text = "";
                    sender.ItemsSource = null;
                    RefreshCityCards(ChronosControl.CurrentScrubbedUtc);
                    ChronosControl.RefreshMatrix();
                }
            }
        }

        private async void CreateCityAlarm_Click(object sender, RoutedEventArgs e)
        {
            if (_isDialogOpen || this.XamlRoot == null) return;
            if (sender is not Button btn || btn.Tag is not Guid cityId) return;

            _isDialogOpen = true;
            try
            {
                var worldEngine = MainWindow.Current?.WorldClockEngine;
                var alarmEngine = MainWindow.Current?.AlarmEngine;
                var alarmRepo = MainWindow.Current?.AlarmRepository;
                if (worldEngine == null || alarmEngine == null || alarmRepo == null) return;

                var city = worldEngine.GetScrubbedCities(DateTime.UtcNow).FirstOrDefault(c => c.Id == cityId);
                if (city == null) return;

                var sounds = SoundManager.GetAvailableSounds();
                string defaultSound = sounds.FirstOrDefault(s => !s.StartsWith("None", StringComparison.OrdinalIgnoreCase)) ?? "Alert_01";

                var titleBox = new TextBox
                {
                    Header = "Alarm Label",
                    Text = $"{city.CityName} Alarm"
                };
                var timePicker = new TimePicker
                {
                    Header = $"Time in {city.CityName} ({city.OffsetLabel})",
                    Time = new TimeSpan(9, 0, 0),
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                var repeatBox = new ComboBox
                {
                    Header = "Repeat",
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Items =
                    {
                        new ComboBoxItem { Content = "Once" },
                        new ComboBoxItem { Content = "Everyday" },
                        new ComboBoxItem { Content = "Weekdays (Mon-Fri)" },
                        new ComboBoxItem { Content = "Weekends (Sat-Sun)" }
                    }
                };
                repeatBox.SelectedIndex = 0;

                var soundPicker = new SoundPickerControl
                {
                    AvailableSounds = sounds,
                    SelectedSound = defaultSound,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                var soundSection = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = "Alert Tone", FontSize = 12 },
                        soundPicker
                    }
                };

                var panel = new StackPanel
                {
                    Spacing = 10,
                    Width = 320,
                    Children = { titleBox, timePicker, repeatBox, soundSection }
                };

                var dialog = new ContentDialog
                {
                    Title = $"Set Alarm for {city.CityName}",
                    Content = panel,
                    PrimaryButtonText = "Create Alarm",
                    CloseButtonText = "Cancel",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = this.XamlRoot
                };

                var result = await dialog.ShowAsync();
                SoundManager.StopSound();

                if (result == ContentDialogResult.Primary)
                {
                    var selectedTime = new TimeOnly(timePicker.Time.Hours, timePicker.Time.Minutes, 0);
                    AlarmDays days = repeatBox.SelectedIndex switch
                    {
                        1 => AlarmDays.Everyday,
                        2 => AlarmDays.Weekdays,
                        3 => AlarmDays.Weekends,
                        _ => AlarmDays.None
                    };
                    string chosenSound = string.IsNullOrWhiteSpace(soundPicker.SelectedSound) ? defaultSound : soundPicker.SelectedSound;
                    string label = string.IsNullOrWhiteSpace(titleBox.Text) ? $"{city.CityName} Alarm" : titleBox.Text.Trim();
                    string tzLabel = $"{city.CityName}, {city.CountryName}";

                    Guid alarmId = alarmEngine.CreateAlarm(
                        label,
                        selectedTime,
                        days,
                        chosenSound,
                        10,
                        DateTime.Now,
                        timeZoneId: city.TimeZoneId,
                        timeZoneLabel: tzLabel);

                    var created = alarmEngine.GetAlarm(alarmId);
                    if (created != null)
                    {
                        alarmRepo.SaveAlarm(created);
                        string countdown = AlarmEngine.FormatTimeUntil(created.NextOccurrence, DateTime.Now);
                        NotificationService.SendTimerToast(
                            $"{city.CityName} Alarm Created",
                            $"'{created.Title}' set for {selectedTime.ToString("h:mm tt", CultureInfo.InvariantCulture)} ({city.CityName}) — {countdown}.");
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("WORLDCLOCK_ALARM", $"CreateCityAlarm_Click failed: {ex.Message}");
            }
            finally
            {
                _isDialogOpen = false;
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

        private int _ntpRequestVersion;

        private async Task RunNtpDiagnosticsAsync()
        {
            int version = ++_ntpRequestVersion;

            _ntpCts?.Cancel();
            _ntpCts?.Dispose();
            _ntpCts = new System.Threading.CancellationTokenSource();
            var ct = _ntpCts.Token;

            NtpProgressRing.Visibility = Visibility.Visible;
            NtpProgressRing.IsActive = true;
            NtpRefreshIcon.Visibility = Visibility.Collapsed;
            CheckNtpButton.IsEnabled = false;

            try
            {
                var result = await _ntpEngine.MeasureConsensusAsync(timeoutMs: 2500, cancellationToken: ct);
                if (ct.IsCancellationRequested || version != _ntpRequestVersion) return;

                if (MainWindow.Current != null)
                {
                    MainWindow.Current.LastNtpCheckUtc = DateTime.UtcNow;
                    MainWindow.Current.LastNtpResult = result;
                }

                ApplyNtpResultToUi(result);
            }
            catch (OperationCanceledException)
            {
                // Navigation or a newer request cancelled the in-flight NTP check
            }
            catch (ObjectDisposedException)
            {
                // CTS disposed during shutdown
            }
            catch (Exception ex)
            {
                AppLogger.LogError("WORLDCLOCK_NTP", $"NTP consensus check failed: {ex.Message}");
            }
            finally
            {
                if (version == _ntpRequestVersion)
                {
                    NtpProgressRing.IsActive = false;
                    NtpProgressRing.Visibility = Visibility.Collapsed;
                    NtpRefreshIcon.Visibility = Visibility.Visible;
                    CheckNtpButton.IsEnabled = true;
                }
            }
        }

        private void ApplyNtpResultToUi(NtpConsensusResult result)
        {
            NtpStatusText.Text = result.IsSynchronized ? "Atomic Consensus Synchronized" : "Drift Verification Failed";
            NtpStatusPill.Background = result.IsSynchronized ? NtpOnlineBrush : NtpTimeoutBrush;

            NtpAccuracyRatingText.Text = result.AccuracyRating;
            NtpDescriptionText.Text = result.AccuracyDescription;

            _ntpPeers.Clear();
            foreach (var peer in result.PeerResults)
            {
                Brush statusBrush = peer.Status switch
                {
                    NtpPeerStatus.Online => NtpOnlineBrush,
                    NtpPeerStatus.Timeout => NtpTimeoutBrush,
                    _ => NtpOtherBrush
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
    }
}