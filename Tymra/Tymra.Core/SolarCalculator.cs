using System;

namespace Tymra.Core;

public enum SolarState
{
    Daylight,
    GoldenHour,
    CivilTwilight,
    NauticalTwilight,
    AstronomicalTwilight,
    Night,
    MidnightSun,
    PolarNight
}

public record SolarPositionInfo(
    double SolarElevationDegrees,
    double SolarZenithDegrees,
    SolarState State,
    string StateDescription,
    string Symbol,
    bool IsSunAboveHorizon,
    TimeOnly? SunriseUtc,
    TimeOnly? SunsetUtc,
    TimeOnly? CivilDawnUtc,
    TimeOnly? CivilDuskUtc
);

public static class SolarCalculator
{
    private const double Rad2Deg = 180.0 / Math.PI;
    private const double Deg2Rad = Math.PI / 180.0;

    // Standard Solar Zenith Angles
    private const double ZenithSunriseSunset = 90.833; // -0.833° (Refraction + Solar Semi-diameter)
    private const double ZenithCivilTwilight = 96.0;   // -6°
    private const double ZenithNauticalTwilight = 102.0; // -12°
    private const double ZenithAstronomicalTwilight = 108.0; // -18°

    public static SolarPositionInfo Calculate(double latitude, double longitude, DateTime utcTime)
    {
        int dayOfYear = utcTime.DayOfYear;
        double hour = utcTime.Hour + (utcTime.Minute / 60.0) + (utcTime.Second / 3600.0) + (utcTime.Millisecond / 3600000.0);
        int daysInYear = DateTime.IsLeapYear(utcTime.Year) ? 366 : 365;

        // 1. Fractional Year (gamma in radians)
        double gamma = (2.0 * Math.PI / daysInYear) * (dayOfYear - 1 + ((hour - 12.0) / 24.0));

        // 2. Equation of Time (eqtime in minutes) and Solar Declination (delta in radians)
        double eqTime = 229.18 * (0.000075 +
                                 (0.001868 * Math.Cos(gamma)) -
                                 (0.032077 * Math.Sin(gamma)) -
                                 (0.014615 * Math.Cos(2.0 * gamma)) -
                                 (0.040849 * Math.Sin(2.0 * gamma)));

        double delta = 0.006918 -
                       (0.399912 * Math.Cos(gamma)) +
                       (0.070257 * Math.Sin(gamma)) -
                       (0.006758 * Math.Cos(2.0 * gamma)) +
                       (0.000907 * Math.Sin(2.0 * gamma)) -
                       (0.002697 * Math.Cos(3.0 * gamma)) +
                       (0.001480 * Math.Sin(3.0 * gamma));

        // 3. True Solar Time (tst in minutes) & Solar Hour Angle (ha in degrees)
        double timeOffset = eqTime + (4.0 * longitude);
        double tst = (hour * 60.0) + timeOffset;
        tst = (tst % 1440.0 + 1440.0) % 1440.0;

        double ha = (tst / 4.0) - 180.0;

        // 4. Solar Zenith Angle (phi) and Elevation Angle (alpha)
        double latRad = latitude * Deg2Rad;
        double haRad = ha * Deg2Rad;

        double cosZenith = (Math.Sin(latRad) * Math.Sin(delta)) +
                           (Math.Cos(latRad) * Math.Cos(delta) * Math.Cos(haRad));
        cosZenith = Math.Clamp(cosZenith, -1.0, 1.0);

        double zenithDeg = Math.Acos(cosZenith) * Rad2Deg;
        double elevationDeg = 90.0 - zenithDeg;

        // 5. Compute Transitions (Sunrise/Sunset, Twilight, and Polar Phenomena)
        var sunriseUtc = CalculateZenithTime(latitude, longitude, eqTime, delta, ZenithSunriseSunset, isSunrise: true);
        var sunsetUtc = CalculateZenithTime(latitude, longitude, eqTime, delta, ZenithSunriseSunset, isSunrise: false);
        var civilDawn = CalculateZenithTime(latitude, longitude, eqTime, delta, ZenithCivilTwilight, isSunrise: true);
        var civilDusk = CalculateZenithTime(latitude, longitude, eqTime, delta, ZenithCivilTwilight, isSunrise: false);

        bool isPolarDay = (sunriseUtc == null && sunsetUtc == null && elevationDeg > -0.833);
        bool isPolarNight = (sunriseUtc == null && sunsetUtc == null && elevationDeg <= -0.833);

        // 6. Classify Solar Lighting State and Symbol
        var (state, desc, symbol) = DetermineSolarState(elevationDeg, isPolarDay, isPolarNight);

        return new SolarPositionInfo(
            SolarElevationDegrees: Math.Round(elevationDeg, 2),
            SolarZenithDegrees: Math.Round(zenithDeg, 2),
            State: state,
            StateDescription: desc,
            Symbol: symbol,
            IsSunAboveHorizon: elevationDeg >= -0.833,
            SunriseUtc: sunriseUtc,
            SunsetUtc: sunsetUtc,
            CivilDawnUtc: civilDawn,
            CivilDuskUtc: civilDusk
        );
    }

    private static TimeOnly? CalculateZenithTime(double latitude, double longitude, double eqTime, double delta, double targetZenithDeg, bool isSunrise)
    {
        double latRad = latitude * Deg2Rad;
        double zenithRad = targetZenithDeg * Deg2Rad;

        double cosHa = (Math.Cos(zenithRad) - (Math.Sin(latRad) * Math.Sin(delta))) /
                       (Math.Cos(latRad) * Math.Cos(delta));

        // Polar Day / Polar Night check: argument outside [-1, 1]
        if (double.IsNaN(cosHa) || cosHa < -1.0 || cosHa > 1.0)
        {
            return null;
        }

        double haDeg = Math.Acos(cosHa) * Rad2Deg;
        double hourAngle = isSunrise ? haDeg : -haDeg;

        // UTC minutes from midnight: t = 720 - 4*(longitude + ha) - eqtime
        double minutesUtc = 720.0 - (4.0 * (longitude + hourAngle)) - eqTime;
        minutesUtc = (minutesUtc % 1440.0 + 1440.0) % 1440.0;

        int totalSeconds = (int)Math.Round(minutesUtc * 60.0);
        int hours = (totalSeconds / 3600) % 24;
        int mins = (totalSeconds % 3600) / 60;
        int secs = totalSeconds % 60;

        return new TimeOnly(hours, mins, secs);
    }

    private static (SolarState State, string Desc, string Symbol) DetermineSolarState(double elevationDeg, bool isPolarDay, bool isPolarNight)
    {
        if (isPolarDay)
        {
            return (SolarState.MidnightSun, "Midnight Sun (24h Day)", "🌞");
        }

        if (isPolarNight)
        {
            return (SolarState.PolarNight, "Polar Night (24h Dark)", "🌌");
        }

        if (elevationDeg >= 6.0)
        {
            return (SolarState.Daylight, "Broad Daylight", "☀️");
        }

        if (elevationDeg >= -0.833 && elevationDeg < 6.0)
        {
            return (SolarState.GoldenHour, "Golden Hour", "🌅");
        }

        if (elevationDeg >= -6.0 && elevationDeg < -0.833)
        {
            return (SolarState.CivilTwilight, "Civil Twilight (Dawn/Dusk)", "🌆");
        }

        if (elevationDeg >= -12.0 && elevationDeg < -6.0)
        {
            return (SolarState.NauticalTwilight, "Nautical Twilight", "🌙");
        }

        if (elevationDeg >= -18.0 && elevationDeg < -12.0)
        {
            return (SolarState.AstronomicalTwilight, "Astronomical Twilight", "✨");
        }

        return (SolarState.Night, "Night Time", "🌙");
    }
}