using System;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class WorldClockEngineTests
{
    [Fact]
    public void AddCity_CalculatesCorrectOffsetLabel()
    {
        var engine = new WorldClockEngine();
        Guid id = engine.AddCity("Tokyo", "Japan", "JP", "Tokyo Standard Time", 35.6895, 139.6917);

        var refUtc = new DateTime(2026, 8, 17, 12, 0, 0, DateTimeKind.Utc);
        var cities = engine.GetScrubbedCities(refUtc);

        Assert.Single(cities);
        Assert.Equal("Tokyo", cities[0].CityName);
        Assert.False(string.IsNullOrWhiteSpace(cities[0].OffsetLabel));
    }

    [Fact]
    public void CalculateGlobalOverlapMatrix_GeneratesRequestedHourSlots()
    {
        var engine = new WorldClockEngine();
        Guid id = engine.AddCity("London", "United Kingdom", "GB", "GMT Standard Time", 51.5074, -0.1278);

        var refUtc = new DateTime(2026, 8, 17, 0, 0, 0, DateTimeKind.Utc);
        var slots = engine.CalculateGlobalOverlapMatrix(refUtc, totalHours: 24);

        Assert.NotNull(slots);
        Assert.Equal(24, slots.Count);
        Assert.Equal("London", slots[0].CitySnapshots[0].CityName);
    }

    [Fact]
    public void FormatOffsetLabel_FormatsPositiveAndNegativeOffsets()
    {
        string same = WorldClockEngine.FormatOffsetLabel(TimeSpan.Zero, TimeSpan.Zero);
        Assert.Equal("UTC+0 · Same as local", same);

        string ahead = WorldClockEngine.FormatOffsetLabel(TimeSpan.FromHours(5), TimeSpan.FromHours(5));
        Assert.Equal("UTC+5 · 5h ahead", ahead);

        string behind = WorldClockEngine.FormatOffsetLabel(TimeSpan.FromHours(-10.5), TimeSpan.FromHours(-10.5));
        Assert.Equal("UTC-10:30 · 10h 30m behind", behind);
    }

    [Fact]
    public void RemoveCity_RemovesFromPinnedList()
    {
        var engine = new WorldClockEngine();
        Guid id = engine.AddCity("Paris", "France", "FR", "W. Europe Standard Time", 48.8566, 2.3522);

        var refUtc = DateTime.UtcNow;
        Assert.Single(engine.GetScrubbedCities(refUtc));
        engine.RemoveCity(id);
        Assert.Empty(engine.GetScrubbedCities(refUtc));
    }

    [Fact]
    public void FormatOffsetLabel_NegativeSubHourOffset_PreservesMinusSign()
    {
        string label = WorldClockEngine.FormatOffsetLabel(TimeSpan.FromMinutes(-30), TimeSpan.FromMinutes(-30));
        Assert.Equal("UTC-0:30 · 0h 30m behind", label);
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
    public void WorkweekIntelligence_SeparatesAeAndSaHolidays()
    {
        var saudiDay = new DateTime(2026, 9, 23);
        var uaeDay = new DateTime(2026, 12, 2);

        Assert.Equal("Saudi National Day", WorkweekIntelligence.GetPublicHoliday(saudiDay, "SA"));
        Assert.Null(WorkweekIntelligence.GetPublicHoliday(saudiDay, "AE"));

        Assert.Equal("UAE National Day", WorkweekIntelligence.GetPublicHoliday(uaeDay, "AE"));
        Assert.Null(WorkweekIntelligence.GetPublicHoliday(uaeDay, "SA"));
    }

    [Fact]
    public void WorkweekIntelligence_WorkdayAt21Hours_IsShoulderNotSleep()
    {
        // Monday 21:00
        var eval = WorkweekIntelligence.Evaluate(new DateTime(2026, 8, 17, 21, 0, 0), "US");
        Assert.Equal(WorkOverlapZone.YellowShoulder, eval.Zone);
    }

    [Fact]
    public void FormatOffsetLabel_Over24Hours_DoesNotWrap()
    {
        string label = WorldClockEngine.FormatOffsetLabel(TimeSpan.FromHours(26), TimeSpan.FromHours(14));
        Assert.Equal("UTC+14 · 26h ahead", label);
    }

    [Fact]
    public void WorkweekIntelligence_LowercaseCountryAndFranceDec26()
    {
        Assert.Equal("Bastille Day", WorkweekIntelligence.GetPublicHoliday(new DateTime(2026, 7, 14), "fr"));
        Assert.Null(WorkweekIntelligence.GetPublicHoliday(new DateTime(2026, 12, 26), "FR"));
        Assert.Equal("Saint Stephen's Day", WorkweekIntelligence.GetPublicHoliday(new DateTime(2026, 12, 26), "de"));
    }
}