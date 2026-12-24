using System;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class SolarCalculatorTests
{
    [Fact]
    public void Calculate_EquatorAtEquinox_HasNear12HourDaylightAndHighNoonElevation()
    {
        // March 20, 2026 12:00 UTC at (0°N, 0°E): near solar noon on vernal equinox
        var info = SolarCalculator.Calculate(0.0, 0.0, new DateTime(2026, 3, 20, 12, 0, 0, DateTimeKind.Utc));

        Assert.Equal(SolarState.Daylight, info.State);
        Assert.True(info.IsSunAboveHorizon);
        Assert.InRange(info.SolarElevationDegrees, 85.0, 90.0);
        Assert.NotNull(info.SunriseUtc);
        Assert.NotNull(info.SunsetUtc);

        double daylightHours = (info.SunsetUtc.Value - info.SunriseUtc.Value).TotalHours;
        Assert.InRange(daylightHours, 11.8, 12.3);
    }

    [Fact]
    public void Calculate_MidLatitudeLondon_SummerHasHigherNoonAndLongerDayThanWinter()
    {
        var summer = SolarCalculator.Calculate(51.5074, -0.1278, new DateTime(2026, 6, 21, 12, 0, 0, DateTimeKind.Utc));
        var winter = SolarCalculator.Calculate(51.5074, -0.1278, new DateTime(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc));

        Assert.Equal(SolarState.Daylight, summer.State);
        Assert.Equal(SolarState.Daylight, winter.State);
        Assert.True(summer.SolarElevationDegrees > winter.SolarElevationDegrees + 40.0);

        Assert.NotNull(summer.SunriseUtc);
        Assert.NotNull(summer.SunsetUtc);
        Assert.NotNull(winter.SunriseUtc);
        Assert.NotNull(winter.SunsetUtc);

        double summerDayHours = (summer.SunsetUtc.Value - summer.SunriseUtc.Value).TotalHours;
        double winterDayHours = (winter.SunsetUtc.Value - winter.SunriseUtc.Value).TotalHours;
        Assert.InRange(summerDayHours, 16.0, 17.0);
        Assert.InRange(winterDayHours, 7.5, 8.5);
    }

    [Fact]
    public void Calculate_ArcticTromso_DetectsMidnightSunAndPolarNight()
    {
        // Tromsø, Norway (69.6492°N, 18.9553°E)
        var juneMidnight = SolarCalculator.Calculate(69.6492, 18.9553, new DateTime(2026, 6, 21, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(SolarState.MidnightSun, juneMidnight.State);
        Assert.True(juneMidnight.IsSunAboveHorizon);
        Assert.Null(juneMidnight.SunriseUtc);
        Assert.Null(juneMidnight.SunsetUtc);

        var decNoon = SolarCalculator.Calculate(69.6492, 18.9553, new DateTime(2026, 12, 21, 11, 0, 0, DateTimeKind.Utc));
        Assert.Equal(SolarState.PolarNight, decNoon.State);
        Assert.False(decNoon.IsSunAboveHorizon);
        Assert.Null(decNoon.SunriseUtc);
        Assert.Null(decNoon.SunsetUtc);
    }

    [Fact]
    public void Calculate_LocalDateTimeKind_NormalizedToUtcIdentically()
    {
        var utc = new DateTime(2026, 8, 17, 15, 30, 0, DateTimeKind.Utc);
        var local = utc.ToLocalTime();

        var fromUtc = SolarCalculator.Calculate(40.7128, -74.0060, utc);
        var fromLocal = SolarCalculator.Calculate(40.7128, -74.0060, local);

        Assert.Equal(fromUtc.SolarElevationDegrees, fromLocal.SolarElevationDegrees);
        Assert.Equal(fromUtc.SolarZenithDegrees, fromLocal.SolarZenithDegrees);
        Assert.Equal(fromUtc.State, fromLocal.State);
        Assert.Equal(fromUtc.SunriseUtc, fromLocal.SunriseUtc);
        Assert.Equal(fromUtc.SunsetUtc, fromLocal.SunsetUtc);
    }

    [Fact]
    public void Calculate_HighLatitudeIntraDaySunriseSunset_RemainsInvariantAcrossQueryHours()
    {
        // Reykjavik (64.1466°N, -21.9426°W) on March 15 (rapid declination change):
        // sunrise/sunset must NOT drift when queried at 01:00 vs 12:00 vs 23:00 UTC on the same day.
        var early = SolarCalculator.Calculate(64.1466, -21.9426, new DateTime(2026, 3, 15, 1, 0, 0, DateTimeKind.Utc));
        var noon = SolarCalculator.Calculate(64.1466, -21.9426, new DateTime(2026, 3, 15, 12, 0, 0, DateTimeKind.Utc));
        var late = SolarCalculator.Calculate(64.1466, -21.9426, new DateTime(2026, 3, 15, 23, 0, 0, DateTimeKind.Utc));

        Assert.NotNull(early.SunriseUtc);
        Assert.Equal(early.SunriseUtc, noon.SunriseUtc);
        Assert.Equal(noon.SunriseUtc, late.SunriseUtc);
        Assert.Equal(early.SunsetUtc, noon.SunsetUtc);
        Assert.Equal(noon.SunsetUtc, late.SunsetUtc);
        Assert.Equal(early.CivilDawnUtc, late.CivilDawnUtc);
        Assert.Equal(early.CivilDuskUtc, late.CivilDuskUtc);
    }

    [Theory]
    [InlineData(double.NaN, 0.0)]
    [InlineData(0.0, double.NaN)]
    [InlineData(double.PositiveInfinity, 10.0)]
    [InlineData(10.0, double.NegativeInfinity)]
    public void Calculate_NonFiniteCoordinates_ReturnsSafeInvalidFallbackWithoutThrowing(double lat, double lon)
    {
        var result = SolarCalculator.Calculate(lat, lon, new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc));

        Assert.Equal("Invalid Coordinates", result.StateDescription);
        Assert.Equal(SolarState.Night, result.State);
        Assert.Null(result.SunriseUtc);
        Assert.Null(result.SunsetUtc);
    }

    [Fact]
    public void Calculate_OutOfRangeFiniteCoordinates_ClampsAndWrapsSafely()
    {
        var result = SolarCalculator.Calculate(150.0, 540.0, new DateTime(2026, 6, 21, 12, 0, 0, DateTimeKind.Utc));
        Assert.True(double.IsFinite(result.SolarElevationDegrees));
        Assert.True(double.IsFinite(result.SolarZenithDegrees));
    }
}

