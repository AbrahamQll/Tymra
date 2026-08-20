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
        Guid id = engine.AddCity("Tokyo", "Japan", "Tokyo Standard Time");

        var refUtc = new DateTime(2026, 8, 17, 12, 0, 0, DateTimeKind.Utc);
        var cities = engine.GetPinnedCities(refUtc);

        Assert.Single(cities);
        Assert.Equal("Tokyo", cities[0].CityName);
        Assert.False(string.IsNullOrWhiteSpace(cities[0].OffsetLabel));
    }

    [Fact]
    public void CalculateCityTimeline_GeneratesRequestedHourSlots()
    {
        var engine = new WorldClockEngine();
        Guid id = engine.AddCity("London", "UK", "GMT Standard Time");

        var refUtc = new DateTime(2026, 8, 17, 0, 0, 0, DateTimeKind.Utc);
        var comparison = engine.CalculateCityTimeline(id, refUtc, totalHours: 24);

        Assert.NotNull(comparison);
        Assert.Equal(24, comparison.Hours.Count);
        Assert.Equal("London", comparison.City.CityName);
    }

    [Fact]
    public void FormatOffsetLabel_FormatsPositiveAndNegativeOffsets()
    {
        string same = WorldClockEngine.FormatOffsetLabel(TimeSpan.Zero);
        Assert.Equal("Same time as local time", same);

        string ahead = WorldClockEngine.FormatOffsetLabel(TimeSpan.FromHours(5));
        Assert.Equal("5 hours ahead", ahead);

        string behind = WorldClockEngine.FormatOffsetLabel(TimeSpan.FromHours(-10.5));
        Assert.Equal("10 hours 30 minutes behind", behind);
    }

    [Fact]
    public void RemoveCity_RemovesFromPinnedList()
    {
        var engine = new WorldClockEngine();
        Guid id = engine.AddCity("Paris", "France", "W. Europe Standard Time");

        Assert.Single(engine.GetPinnedCities());
        engine.RemoveCity(id);
        Assert.Empty(engine.GetPinnedCities());
    }
}