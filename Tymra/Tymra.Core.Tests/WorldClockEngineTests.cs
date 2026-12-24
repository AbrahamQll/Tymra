using System;
using System.Globalization;
using System.Linq;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class WorldClockEngineTests
{
    [Fact]
    public void AddCity_CalculatesCorrectOffsetLabelAndHandlesLocalOrUnspecifiedReference()
    {
        var engine = new WorldClockEngine();
        engine.AddCity("Tokyo", "Japan", "JP", "Tokyo Standard Time", 35.6895, 139.6917);

        var refUtc = new DateTime(2026, 8, 17, 12, 0, 0, DateTimeKind.Utc);
        var citiesUtc = engine.GetScrubbedCities(refUtc);
        var citiesLocal = engine.GetScrubbedCities(refUtc.ToLocalTime());
        var citiesUnspecified = engine.GetScrubbedCities(DateTime.SpecifyKind(refUtc, DateTimeKind.Unspecified));

        Assert.Single(citiesUtc);
        Assert.Equal("Tokyo", citiesUtc[0].CityName);
        Assert.Equal(TimeSpan.FromHours(9), citiesUtc[0].UtcOffset);
        Assert.False(string.IsNullOrWhiteSpace(citiesUtc[0].OffsetLabel));

        Assert.Equal(citiesUtc[0].CurrentLocalTime, citiesLocal[0].CurrentLocalTime);
        Assert.Equal(citiesUtc[0].CurrentLocalTime, citiesUnspecified[0].CurrentLocalTime);
    }

    [Fact]
    public void CalculateGlobalOverlapMatrix_GoldenOverlapRequiresAllCitiesInCoreWorkHours()
    {
        var engine = new WorldClockEngine();
        // Monday Jan 19, 2026 10:00 UTC:
        // London (UTC+0) = 10:00 (GreenCoreWork)
        // Tokyo (UTC+9) = 19:00 (YellowShoulder, NOT GreenCoreWork)
        engine.AddCity("London", "UK", "GB", "GMT Standard Time", 51.5074, -0.1278);
        engine.AddCity("Tokyo", "Japan", "JP", "Tokyo Standard Time", 35.6895, 139.6917);

        var refUtc = new DateTime(2026, 1, 19, 10, 0, 0, DateTimeKind.Utc);
        var slots = engine.CalculateGlobalOverlapMatrix(refUtc, totalHours: 1);

        Assert.Single(slots);
        Assert.Equal(MatrixOverlapStatus.ShoulderAllowed, slots[0].Status);

        // Two cities BOTH in core work hours at 10:00 UTC -> London (10:00) & Berlin (11:00) = GoldenOverlap
        var euEngine = new WorldClockEngine();
        euEngine.AddCity("London", "UK", "GB", "GMT Standard Time", 51.5074, -0.1278);
        euEngine.AddCity("Berlin", "Germany", "DE", "W. Europe Standard Time", 52.52, 13.405);

        var euSlots = euEngine.CalculateGlobalOverlapMatrix(refUtc, totalHours: 1);
        Assert.Equal(MatrixOverlapStatus.GoldenOverlap, euSlots[0].Status);
    }

    [Fact]
    public void CalculateCircadianPhaseShift_WrapsAcrossInternationalDateLine()
    {
        var engine = new WorldClockEngine();
        // Winter (Jan 15, 2026): San Francisco = UTC-8, Tokyo = UTC+9 (raw diff = +17h -> wrapped = -7h Westward)
        Guid sf = engine.AddCity("San Francisco", "US", "US", "Pacific Standard Time", 37.7749, -122.4194);
        Guid tokyo = engine.AddCity("Tokyo", "Japan", "JP", "Tokyo Standard Time", 35.6895, 139.6917);

        var winterUtc = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
        var shift = engine.CalculateCircadianPhaseShift(sf, tokyo, winterUtc);

        Assert.NotNull(shift);
        Assert.Equal(-7.0, shift.TimeDifferenceHours);
        Assert.Equal("Westward", shift.Direction);
        Assert.Equal(5, shift.EstimatedAdaptationDays); // ceil(7 / 1.5) = 5

        // Verify WrapCircadianOffsetHours canonical range (-12h, +12h]
        Assert.Equal(-7.0, WorldClockEngine.WrapCircadianOffsetHours(17.0));
        Assert.Equal(7.0, WorldClockEngine.WrapCircadianOffsetHours(-17.0));
        Assert.Equal(12.0, WorldClockEngine.WrapCircadianOffsetHours(-12.0));
        Assert.Equal(12.0, WorldClockEngine.WrapCircadianOffsetHours(12.0));
        Assert.Equal(0.0, WorldClockEngine.WrapCircadianOffsetHours(double.NaN));
    }

    [Fact]
    public void Formatting_UsesInvariantCultureUnder24HourLocales()
    {
        var engine = new WorldClockEngine();
        Guid london = engine.AddCity("London", "UK", "GB", "GMT Standard Time", 51.5074, -0.1278);
        Guid ny = engine.AddCity("New York", "US", "US", "Eastern Standard Time", 40.7128, -74.0060);

        var prevCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");

            var refUtc = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
            var shift = engine.CalculateCircadianPhaseShift(london, ny, refUtc)!;
            var slots = engine.CalculateGlobalOverlapMatrix(refUtc, totalHours: 1);

            // Must preserve AM/PM designators even under de-DE (24h locale where tt is empty)
            Assert.Matches(@"^\d{1,2}:\d{2} (AM|PM)$", shift.MelatoninOnsetLocal);
            Assert.Matches(@"^\d{1,2}:\d{2} (AM|PM)$", shift.PeakCognitiveAlertnessLocal);
            Assert.Equal("12:00 UTC", slots[0].FormattedUtcTime);
        }
        finally
        {
            CultureInfo.CurrentCulture = prevCulture;
        }
    }

    [Fact]
    public void GetUpcomingDstTransition_DetectsUpcomingShiftAccurately()
    {
        var nyTz = WorldClockEngine.ResolveTimeZone("Eastern Standard Time");
        // US DST 2026 starts Sunday March 8 at 07:00 UTC (2:00 AM EST -> 3:00 AM EDT)
        var twoDaysBefore = new DateTime(2026, 3, 6, 7, 0, 0, DateTimeKind.Utc);
        string? alert2d = WorldClockEngine.GetUpcomingDstTransition(nyTz, twoDaysBefore);
        Assert.NotNull(alert2d);
        Assert.Contains("in 2 days", alert2d);
        Assert.Contains("DST Starts (+1h)", alert2d);

        var within24h = new DateTime(2026, 3, 7, 12, 0, 0, DateTimeKind.Utc);
        string? alert24h = WorldClockEngine.GetUpcomingDstTransition(nyTz, within24h);
        Assert.NotNull(alert24h);
        Assert.Contains("within 24h", alert24h);
    }

    [Fact]
    public void FormatOffsetLabel_FormatsPositiveNegativeSubHourAndOver24Hours()
    {
        Assert.Equal("UTC+0 · Same as local", WorldClockEngine.FormatOffsetLabel(TimeSpan.Zero, TimeSpan.Zero));
        Assert.Equal("UTC+5 · 5h ahead", WorldClockEngine.FormatOffsetLabel(TimeSpan.FromHours(5), TimeSpan.FromHours(5)));
        Assert.Equal("UTC-10:30 · 10h 30m behind", WorldClockEngine.FormatOffsetLabel(TimeSpan.FromHours(-10.5), TimeSpan.FromHours(-10.5)));
        Assert.Equal("UTC-0:30 · 0h 30m behind", WorldClockEngine.FormatOffsetLabel(TimeSpan.FromMinutes(-30), TimeSpan.FromMinutes(-30)));
        Assert.Equal("UTC+14 · 26h ahead", WorldClockEngine.FormatOffsetLabel(TimeSpan.FromHours(26), TimeSpan.FromHours(14)));
    }

    [Fact]
    public void RemoveCity_AndClearAllCities_ModifyPinnedList()
    {
        var engine = new WorldClockEngine();
        Guid id = engine.AddCity("Paris", "France", "FR", "W. Europe Standard Time", 48.8566, 2.3522);

        var refUtc = new DateTime(2026, 8, 17, 12, 0, 0, DateTimeKind.Utc);
        Assert.Single(engine.GetScrubbedCities(refUtc));
        engine.RemoveCity(id);
        Assert.Empty(engine.GetScrubbedCities(refUtc));

        engine.AddCity("Tokyo", "Japan", "JP", "Tokyo Standard Time", 35.6895, 139.6917);
        engine.ClearAllCities();
        Assert.Empty(engine.GetScrubbedCities(refUtc));
    }

    [Fact]
    public void CalculateCircadianPhaseShift_SameTimezone_ReportsZeroAdaptationDays()
    {
        var engine = new WorldClockEngine();
        Guid id1 = engine.AddCity("London A", "UK", "GB", "GMT Standard Time", 51.5, -0.1);
        Guid id2 = engine.AddCity("London B", "UK", "GB", "GMT Standard Time", 51.5, -0.1);

        var shift = engine.CalculateCircadianPhaseShift(id1, id2, new DateTime(2026, 8, 17, 12, 0, 0, DateTimeKind.Utc));
        Assert.NotNull(shift);
        Assert.Equal(0, shift.EstimatedAdaptationDays);
        Assert.Equal("Same Timezone", shift.Direction);
    }

    [Fact]
    public void WorkweekIntelligence_RegionalWeekendsAndHolidays_MatchUpdatedRules()
    {
        // Normalization of lowercase & whitespace country codes
        Assert.Equal(WeekendPattern.FridaySaturday, WorkweekIntelligence.GetWeekendPattern("sa"));
        Assert.Equal(WeekendPattern.IsraelSunThu, WorkweekIntelligence.GetWeekendPattern(" IL "));
        Assert.Equal(WeekendPattern.FridayOnly, WorkweekIntelligence.GetWeekendPattern(" ir "));
        // UAE transitioned to Sat-Sun in Jan 2022
        Assert.Equal(WeekendPattern.StandardSatSun, WorkweekIntelligence.GetWeekendPattern("AE"));

        // Jan 1 excluded for SA, IL, IR, AF; included for US/GB
        var jan1 = new DateTime(2026, 1, 1);
        Assert.Null(WorkweekIntelligence.GetPublicHoliday(jan1, "SA"));
        Assert.Null(WorkweekIntelligence.GetPublicHoliday(jan1, "IL"));
        Assert.Null(WorkweekIntelligence.GetPublicHoliday(jan1, "IR"));
        Assert.Equal("New Year's Day", WorkweekIntelligence.GetPublicHoliday(jan1, "US"));

        // Spain Dec 26 is NOT a national holiday; Germany/Italy Dec 26 IS
        var dec26 = new DateTime(2026, 12, 26);
        Assert.Null(WorkweekIntelligence.GetPublicHoliday(dec26, "ES"));
        Assert.Null(WorkweekIntelligence.GetPublicHoliday(dec26, "FR"));
        Assert.Equal("Saint Stephen's Day", WorkweekIntelligence.GetPublicHoliday(dec26, "de"));

        // SA vs AE national days
        Assert.Equal("Saudi National Day", WorkweekIntelligence.GetPublicHoliday(new DateTime(2026, 9, 23), "SA"));
        Assert.Null(WorkweekIntelligence.GetPublicHoliday(new DateTime(2026, 9, 23), "AE"));
        Assert.Equal("UAE National Day", WorkweekIntelligence.GetPublicHoliday(new DateTime(2026, 12, 2), "AE"));
        Assert.Null(WorkweekIntelligence.GetPublicHoliday(new DateTime(2026, 12, 2), "SA"));

        // Workday at 21:00 is YellowShoulder
        var eval = WorkweekIntelligence.Evaluate(new DateTime(2026, 8, 17, 21, 0, 0), "US");
        Assert.Equal(WorkOverlapZone.YellowShoulder, eval.Zone);
    }

    [Fact]
    public void TryResolveTimeZone_DistinguishesValidAndInvalidIds()
    {
        Assert.True(WorldClockEngine.TryResolveTimeZone("UTC", out var utcTz));
        Assert.Equal(TimeZoneInfo.Utc.Id, utcTz.Id);

        Assert.False(WorldClockEngine.TryResolveTimeZone("Not/A_Real_Zone", out var fallback));
        Assert.Equal(TimeZoneInfo.Utc.Id, fallback.Id);
    }
}