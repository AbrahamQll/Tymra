using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;

namespace Tymra.Core;

public record WorldCityItem(
    Guid Id,
    string CityName,
    string CountryName,
    string CountryCode,
    string TimeZoneId,
    double Latitude,
    double Longitude,
    TimeSpan UtcOffset,
    string OffsetLabel,
    DateTime CurrentLocalTime,
    int DayDifference,
    SolarPositionInfo SolarInfo,
    WorkdayEvaluation WorkdayInfo,
    string? UpcomingDstAlert
);

public enum MatrixOverlapStatus
{
    GoldenOverlap,
    ShoulderAllowed,
    SleepConflict,
    HolidayRestricted
}

public record OverlapHourSlot(
    DateTime SlotUtc,
    string FormattedUtcTime,
    MatrixOverlapStatus Status,
    string StatusDescription,
    string StatusColorHex,
    IReadOnlyList<(Guid CityId, string CityName, DateTime CityTime, WorkOverlapZone Zone, string ZoneColorHex)> CitySnapshots
);

public record CircadianShiftInfo(
    string HomeCityName,
    string TargetCityName,
    double TimeDifferenceHours,
    int EstimatedAdaptationDays,
    string Direction,
    string MelatoninOnsetLocal,
    string PeakCognitiveAlertnessLocal,
    string AdaptationAdvice
);

public class WorldClockEngine
{
    private class PinnedCity
    {
        public Guid Id { get; }
        public string CityName { get; set; }
        public string CountryName { get; set; }
        public string CountryCode { get; set; }
        public string TimeZoneId { get; set; }
        public double Latitude { get; set; }
        public double Longitude { get; set; }

        public PinnedCity(Guid id, string cityName, string countryName, string countryCode, string timeZoneId, double latitude, double longitude)
        {
            Id = id;
            CityName = cityName ?? "";
            CountryName = countryName ?? "";
            CountryCode = countryCode ?? "";
            TimeZoneId = timeZoneId ?? "UTC";
            Latitude = latitude;
            Longitude = longitude;
        }
    }

    private readonly Dictionary<Guid, PinnedCity> _cities = new();
    private readonly object _lock = new();

    public Guid AddCity(string cityName, string countryName, string countryCode, string timeZoneId, double latitude, double longitude, Guid? customId = null)
    {
        lock (_lock)
        {
            var id = customId ?? Guid.NewGuid();
            var city = new PinnedCity(id, cityName, countryName, countryCode, timeZoneId, latitude, longitude);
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

    public void ClearAllCities()
    {
        lock (_lock)
        {
            _cities.Clear();
        }
    }

    public IReadOnlyList<WorldCityItem> GetScrubbedCities(DateTime referenceUtc)
    {
        DateTime utcRef = NormalizeToUtc(referenceUtc);
        lock (_lock)
        {
            var list = new List<WorldCityItem>(_cities.Count);
            foreach (var city in _cities.Values)
            {
                list.Add(EvaluateCity(city, utcRef));
            }
            return list;
        }
    }

    public IReadOnlyList<OverlapHourSlot> CalculateGlobalOverlapMatrix(DateTime startUtc, int totalHours = 24)
    {
        DateTime utcStart = NormalizeToUtc(startUtc);
        int clampedHours = Math.Max(0, totalHours);

        lock (_lock)
        {
            var slots = new List<OverlapHourSlot>(clampedHours);
            var cities = _cities.Values.ToList();

            for (int h = 0; h < clampedHours; h++)
            {
                DateTime currentUtc = utcStart.AddHours(h);
                var citySnapshots = new List<(Guid CityId, string CityName, DateTime CityTime, WorkOverlapZone Zone, string ZoneColorHex)>(cities.Count);

                bool hasSleepConflict = false;
                bool hasHolidayConflict = false;
                int greenCount = 0;

                foreach (var city in cities)
                {
                    var tz = ResolveTimeZone(city.TimeZoneId);
                    DateTime cityTime = TimeZoneInfo.ConvertTimeFromUtc(currentUtc, tz);
                    var workInfo = WorkweekIntelligence.Evaluate(cityTime, city.CountryCode);

                    citySnapshots.Add((city.Id, city.CityName, cityTime, workInfo.Zone, workInfo.ZoneColorHex));

                    if (workInfo.Zone == WorkOverlapZone.RedDeepSleep) hasSleepConflict = true;
                    if (workInfo.Zone == WorkOverlapZone.HolidayRestricted) hasHolidayConflict = true;
                    if (workInfo.Zone == WorkOverlapZone.GreenCoreWork) greenCount++;
                }

                MatrixOverlapStatus status;
                string desc;
                string color;

                if (cities.Count == 0)
                {
                    status = MatrixOverlapStatus.ShoulderAllowed;
                    desc = "No pinned cities selected.";
                    color = "#FFB900";
                }
                else if (hasSleepConflict)
                {
                    status = MatrixOverlapStatus.SleepConflict;
                    desc = "Sleep Conflict (One or more participants are sleeping)";
                    color = "#FF334B";
                }
                else if (hasHolidayConflict)
                {
                    status = MatrixOverlapStatus.HolidayRestricted;
                    desc = "Holiday Conflict";
                    color = "#FFB900";
                }
                else if (greenCount == cities.Count)
                {
                    status = MatrixOverlapStatus.GoldenOverlap;
                    desc = "Golden Window (Mutual Core Business Hours)";
                    color = "#107C41";
                }
                else
                {
                    status = MatrixOverlapStatus.ShoulderAllowed;
                    desc = "Flexible Hours (Early morning / Evening)";
                    color = "#FFB900";
                }

                slots.Add(new OverlapHourSlot(
                    SlotUtc: currentUtc,
                    FormattedUtcTime: currentUtc.ToString("HH:mm 'UTC'", CultureInfo.InvariantCulture),
                    Status: status,
                    StatusDescription: desc,
                    StatusColorHex: color,
                    CitySnapshots: citySnapshots
                ));
            }

            return slots;
        }
    }

    public static double WrapCircadianOffsetHours(double rawDiffHours)
    {
        if (!double.IsFinite(rawDiffHours)) return 0.0;

        double wrapped = (((rawDiffHours + 12.0) % 24.0) + 24.0) % 24.0 - 12.0;
        // Map -12.0 to +12.0 so canonical range is (-12h, +12h]
        if (Math.Abs(wrapped + 12.0) < 1e-9)
        {
            wrapped = 12.0;
        }

        return Math.Round(wrapped, 2);
    }

    public CircadianShiftInfo? CalculateCircadianPhaseShift(Guid homeCityId, Guid targetCityId, DateTime referenceUtc)
    {
        DateTime utcRef = NormalizeToUtc(referenceUtc);

        lock (_lock)
        {
            if (!_cities.TryGetValue(homeCityId, out var home) || !_cities.TryGetValue(targetCityId, out var target))
            {
                return null;
            }

            var homeTz = ResolveTimeZone(home.TimeZoneId);
            var targetTz = ResolveTimeZone(target.TimeZoneId);

            DateTime homeTime = TimeZoneInfo.ConvertTimeFromUtc(utcRef, homeTz);
            TimeSpan rawOffsetDiff = targetTz.GetUtcOffset(utcRef) - homeTz.GetUtcOffset(utcRef);

            double wrappedHours = WrapCircadianOffsetHours(rawOffsetDiff.TotalHours);
            double diffHours = Math.Round(wrappedHours, 1);

            string direction;
            double absHours = Math.Abs(diffHours);
            int adaptationDays;
            string advice;

            if (absHours < 0.01)
            {
                direction = "Same Timezone";
                adaptationDays = 0;
                advice = "No circadian phase shift required — both cities share the same UTC offset.";
            }
            else if (diffHours > 0)
            {
                direction = "Eastward";
                adaptationDays = Math.Max(1, (int)Math.Ceiling(absHours * 1.0));
                advice = "Eastward travel phase advance: Seek bright morning light at destination and avoid evening light.";
            }
            else
            {
                direction = "Westward";
                adaptationDays = Math.Max(1, (int)Math.Ceiling(absHours / 1.5));
                advice = "Westward travel phase delay: Seek late afternoon light at destination to push body clock back.";
            }

            DateTime homeMelatoninTime = homeTime.Date.AddHours(21);
            DateTime targetMelatoninTime = homeMelatoninTime.Add(rawOffsetDiff);

            DateTime homePeakAlertness = homeTime.Date.AddHours(10);
            DateTime targetPeakAlertness = homePeakAlertness.Add(rawOffsetDiff);

            return new CircadianShiftInfo(
                HomeCityName: home.CityName,
                TargetCityName: target.CityName,
                TimeDifferenceHours: diffHours,
                EstimatedAdaptationDays: adaptationDays,
                Direction: direction,
                MelatoninOnsetLocal: targetMelatoninTime.ToString("h:mm tt", CultureInfo.InvariantCulture),
                PeakCognitiveAlertnessLocal: targetPeakAlertness.ToString("h:mm tt", CultureInfo.InvariantCulture),
                AdaptationAdvice: advice
            );
        }
    }

    public static string? GetUpcomingDstTransition(TimeZoneInfo tz, DateTime referenceUtc)
    {
        if (tz == null) return null;

        try
        {
            DateTime utcRef = NormalizeToUtc(referenceUtc);
            TimeSpan currentOffset = tz.GetUtcOffset(utcRef);

            const int maxHours = 30 * 24;
            for (int h = 1; h <= maxHours; h++)
            {
                DateTime checkUtc = utcRef.AddHours(h);
                TimeSpan futureOffset = tz.GetUtcOffset(checkUtc);

                if (futureOffset != currentOffset)
                {
                    TimeSpan delta = futureOffset - currentOffset;
                    string sign = delta > TimeSpan.Zero ? "+" : "-";
                    TimeSpan absDelta = delta.Duration();

                    string deltaLabel = absDelta.Minutes == 0
                        ? $"{sign}{(int)absDelta.TotalHours}h"
                        : (int)absDelta.TotalHours == 0
                            ? $"{sign}{absDelta.Minutes}m"
                            : $"{sign}{(int)absDelta.TotalHours}h {absDelta.Minutes}m";

                    string transitionType = delta > TimeSpan.Zero
                        ? $"DST Starts ({deltaLabel})"
                        : $"DST Ends ({deltaLabel})";

                    if (h <= 24)
                    {
                        return $"⚠️ Changes clock within 24h ({transitionType})";
                    }

                    int days = h / 24;
                    return $"⚠️ Changes clock in {days} day{(days > 1 ? "s" : "")} ({transitionType})";
                }
            }
        }
        catch { }

        return null;
    }

    private static WorldCityItem EvaluateCity(PinnedCity city, DateTime utcRef)
    {
        var tz = ResolveTimeZone(city.TimeZoneId);

        DateTime cityLocal = TimeZoneInfo.ConvertTimeFromUtc(utcRef, tz);
        DateTime systemLocal = utcRef.ToLocalTime();

        TimeSpan offsetFromLocal = cityLocal - systemLocal;
        TimeSpan utcOffset = tz.GetUtcOffset(utcRef);

        int dayDiff = (cityLocal.Date - systemLocal.Date).Days;

        var solar = SolarCalculator.Calculate(city.Latitude, city.Longitude, utcRef);
        var workday = WorkweekIntelligence.Evaluate(cityLocal, city.CountryCode);
        string? dstAlert = GetUpcomingDstTransition(tz, utcRef);

        return new WorldCityItem(
            Id: city.Id,
            CityName: city.CityName,
            CountryName: city.CountryName,
            CountryCode: city.CountryCode,
            TimeZoneId: city.TimeZoneId,
            Latitude: city.Latitude,
            Longitude: city.Longitude,
            UtcOffset: utcOffset,
            OffsetLabel: FormatOffsetLabel(offsetFromLocal, utcOffset),
            CurrentLocalTime: cityLocal,
            DayDifference: dayDiff,
            SolarInfo: solar,
            WorkdayInfo: workday,
            UpcomingDstAlert: dstAlert
        );
    }

    private static DateTime NormalizeToUtc(DateTime dateTime)
    {
        return dateTime.Kind switch
        {
            DateTimeKind.Utc => dateTime,
            DateTimeKind.Local => dateTime.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)
        };
    }

    public static string FormatOffsetLabel(TimeSpan offsetFromLocal, TimeSpan utcOffset)
    {
        string sign = utcOffset < TimeSpan.Zero ? "-" : "+";
        TimeSpan absUtc = utcOffset.Duration();
        string utcPart = absUtc.Minutes != 0
            ? $"UTC{sign}{(int)absUtc.TotalHours}:{absUtc.Minutes:D2}"
            : $"UTC{sign}{(int)absUtc.TotalHours}";

        if (offsetFromLocal == TimeSpan.Zero)
        {
            return $"{utcPart} · Same as local";
        }

        string direction = offsetFromLocal > TimeSpan.Zero ? "ahead" : "behind";
        TimeSpan abs = offsetFromLocal.Duration();

        int totalDiffHours = (int)abs.TotalHours;
        string diffText = abs.Minutes == 0
            ? $"{totalDiffHours}h {direction}"
            : $"{totalDiffHours}h {abs.Minutes}m {direction}";

        return $"{utcPart} · {diffText}";
    }

    public static bool TryResolveTimeZone(string? timeZoneId, out TimeZoneInfo timeZone)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            try
            {
                timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId.Trim());
                return true;
            }
            catch
            {
                // Fall through to UTC fallback
            }
        }

        timeZone = TimeZoneInfo.Utc;
        return false;
    }

    public static TimeZoneInfo ResolveTimeZone(string? timeZoneId)
    {
        if (TryResolveTimeZone(timeZoneId, out var tz))
        {
            return tz;
        }

        Debug.WriteLine($"[WorldClockEngine] Unrecognized TimeZoneId '{timeZoneId}', falling back to UTC.");
        return TimeZoneInfo.Utc;
    }
}
