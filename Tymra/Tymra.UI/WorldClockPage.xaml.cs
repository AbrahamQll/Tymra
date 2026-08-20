using Microsoft.UI.Xaml.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Tymra.UI
{
    public record CityClockCard(
        string CityName,
        string FormattedTime,
        string OffsetLabel,
        string DayNightSymbol
    );

    public sealed partial class WorldClockPage : Page
    {
        private readonly ObservableCollection<CityClockCard> _cityCards = new();
        private readonly List<TimeZoneInfo> _allTimeZones;

        public WorldClockPage()
        {
            this.InitializeComponent();
            _allTimeZones = TimeZoneInfo.GetSystemTimeZones().ToList();
            CityCardsGridView.ItemsSource = _cityCards;

            AddInitialCity("London", "GMT Standard Time");
            AddInitialCity("New York", "Eastern Standard Time");
            AddInitialCity("Tokyo", "Tokyo Standard Time");
        }

        private void AddInitialCity(string name, string timeZoneId)
        {
            try
            {
                var tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
                AddCityCard(name, tz);
            }
            catch
            {
                // Fallback for non-matching platform IDs
            }
        }

        private void AddCityCard(string name, TimeZoneInfo tz)
        {
            DateTime utcNow = DateTime.UtcNow;
            DateTime cityTime = TimeZoneInfo.ConvertTimeFromUtc(utcNow, tz);
            TimeSpan offset = tz.GetUtcOffset(utcNow);

            string offsetStr = offset.Hours >= 0 ? $"+{offset.Hours}h" : $"{offset.Hours}h";
            string dayNight = (cityTime.Hour >= 6 && cityTime.Hour < 18) ? "☀️" : "🌙";

            _cityCards.Add(new CityClockCard(
                CityName: name,
                FormattedTime: cityTime.ToString("HH:mm:ss"),
                OffsetLabel: $"UTC {offsetStr} ({tz.DisplayName})",
                DayNightSymbol: dayNight
            ));
        }

        private void CitySearchBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                string query = sender.Text.ToLowerInvariant();
                var matches = _allTimeZones
                    .Where(tz => tz.DisplayName.ToLowerInvariant().Contains(query) || tz.Id.ToLowerInvariant().Contains(query))
                    .Select(tz => tz.DisplayName)
                    .Take(8)
                    .ToList();

                sender.ItemsSource = matches;
            }
        }

        private void CitySearchBox_SuggestionChosen(AutoSuggestBox sender, AutoSuggestBoxSuggestionChosenEventArgs args)
        {
            string chosenDisplayName = args.SelectedItem.ToString() ?? "";
            var tz = _allTimeZones.FirstOrDefault(t => t.DisplayName == chosenDisplayName);
            if (tz != null)
            {
                string cityName = chosenDisplayName.Split(')')[^1].Trim();
                AddCityCard(cityName, tz);
            }
        }
    }
}