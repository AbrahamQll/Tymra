using System;
using System.Collections.Generic;
using System.Linq;

namespace Tymra.Core;

public record WorldCityItem(
    Guid Id,
    string CityName,
    string CountryName,
    string TimeZoneId,
    TimeSpan UtcOffset,
    string OffsetLabel
);

public record TimelineHourSlot(
    DateTime CityDateTime,
    string FormattedTime,
    bool IsDaylight
);

public record CityTimelineComparison(
    WorldCityItem City,
    IReadOnlyList<TimelineHourSlot> Hours
);

public class WorldClockEngine
{
    private class PinnedCity
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string CityName { get; set; }
        public string CountryName { get; set; }
        public string TimeZoneId { get; set; }

        public PinnedCity(string cityName, string countryName, string timeZoneId)
        {
            CityName = cityName;
            CountryName = countryName;
            TimeZoneId = timeZoneId;
        }
    }

    private readonly Dictionary<Guid, PinnedCity> _cities = new();
    private readonly object _lock = new();

    public Guid AddCity(string cityName, string countryName, string timeZoneId)
    {
        lock (_lock)
        {
            var city = new PinnedCity(cityName, countryName, timeZoneId);
            _cities[city.Id] = city;
            return city.Id;
        }
    }

    public void RemoveCity(Guid id)
    {
        lock (_lock)
        {
            _cities.Remove(id);
        }
    }

    public IReadOnlyList<WorldCityItem> GetPinnedCities(DateTime? referenceUtc = null)
    {
        lock (_lock)
        {
            DateTime utcNow = referenceUtc ?? DateTime.UtcNow;
            var list = new List<WorldCityItem>();

            foreach (var city in _cities.Values)
            {
                list.Add(ToItem(city, utcNow));
            }

            return list;
        }
    }

    public CityTimelineComparison? CalculateCityTimeline(Guid cityId, DateTime referenceUtc, int totalHours = 24)
    {
        lock (_lock)
        {
            if (!_cities.TryGetValue(cityId, out var city)) return null;

            var item = ToItem(city, referenceUtc);
            var slots = GenerateTimelineSlots(city.TimeZoneId, referenceUtc, totalHours);

            return new CityTimelineComparison(item, slots);
        }
    }

    public IReadOnlyList<CityTimelineComparison> CalculateAllTimelines(DateTime referenceUtc, int totalHours = 24)
    {
        lock (_lock)
        {
            var list = new List<CityTimelineComparison>();

            foreach (var city in _cities.Values)
            {
                var item = ToItem(city, referenceUtc);
                var slots = GenerateTimelineSlots(city.TimeZoneId, referenceUtc, totalHours);
                list.Add(new CityTimelineComparison(item, slots));
            }

            return list;
        }
    }

    public static string FormatOffsetLabel(TimeSpan offsetFromLocal)
    {
        if (offsetFromLocal == TimeSpan.Zero) return "Same time as local time";

        string direction = offsetFromLocal > TimeSpan.Zero ? "ahead" : "behind";
        TimeSpan abs = offsetFromLocal.Duration();

        if (abs.Minutes == 0)
        {
            return $"{abs.Hours} hour{(abs.Hours > 1 ? "s" : "")} {direction}";
        }

        return $"{abs.Hours} hour{(abs.Hours > 1 ? "s" : "")} {abs.Minutes} minute{(abs.Minutes > 1 ? "s" : "")} {direction}";
    }

    private static WorldCityItem ToItem(PinnedCity city, DateTime utcNow)
    {
        TimeZoneInfo tz = TimeZoneInfo.Utc;
        try
        {
            tz = TimeZoneInfo.FindSystemTimeZoneById(city.TimeZoneId);
        }
        catch
        {
            // Fallback for invalid ID
        }

        DateTime cityLocal = TimeZoneInfo.ConvertTimeFromUtc(utcNow, tz);
        DateTime systemLocal = utcNow.ToLocalTime();

        TimeSpan offsetFromLocal = cityLocal - systemLocal;
        TimeSpan utcOffset = tz.GetUtcOffset(utcNow);

        return new WorldCityItem(
            Id: city.Id,
            CityName: city.CityName,
            CountryName: city.CountryName,
            TimeZoneId: city.TimeZoneId,
            UtcOffset: utcOffset,
            OffsetLabel: FormatOffsetLabel(offsetFromLocal)
        );
    }

    private static List<TimelineHourSlot> GenerateTimelineSlots(string timeZoneId, DateTime startUtc, int totalHours)
    {
        TimeZoneInfo tz = TimeZoneInfo.Utc;
        try
        {
            tz = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch
        {
            // Fallback
        }

        var slots = new List<TimelineHourSlot>();
        for (int i = 0; i < totalHours; i++)
        {
            DateTime currentUtc = startUtc.AddHours(i);
            DateTime cityTime = TimeZoneInfo.ConvertTimeFromUtc(currentUtc, tz);

            bool isDaylight = cityTime.Hour >= 6 && cityTime.Hour < 18;
            string formatted = cityTime.ToString("h:mm tt");

            slots.Add(new TimelineHourSlot(cityTime, formatted, isDaylight));
        }

        return slots;
    }
}