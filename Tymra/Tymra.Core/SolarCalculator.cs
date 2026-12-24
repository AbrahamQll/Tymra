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
        if (!double.IsFinite(latitude) || !double.IsFinite(longitude))
        {
            return new SolarPositionInfo(
                SolarElevationDegrees: 0.0,
                SolarZenithDegrees: 90.0,
                State: SolarState.Night,
                StateDescription: "Invalid Coordinates",
                Symbol: "🌙",
                IsSunAboveHorizon: false,
                SunriseUtc: null,
                SunsetUtc: null,
                CivilDawnUtc: null,
                CivilDuskUtc: null
            );
        }

        latitude = Math.Clamp(latitude, -90.0, 90.0);
        if (longitude < -180.0 || longitude > 180.0)
        {
            longitude = (((longitude + 180.0) % 360.0) + 360.0) % 360.0 - 180.0;
        }

        DateTime normalizedUtc = utcTime.Kind == DateTimeKind.Local
            ? utcTime.ToUniversalTime()
            : DateTime.SpecifyKind(utcTime, DateTimeKind.Utc);

        int dayOfYear = normalizedUtc.DayOfYear;
        double hour = normalizedUtc.Hour + (normalizedUtc.Minute / 60.0) + (normalizedUtc.Second / 3600.0) + (normalizedUtc.Millisecond / 3600000.0);
        int daysInYear = DateTime.IsLeapYear(normalizedUtc.Year) ? 366 : 365;

        // 1 & 2. Equation of Time and Solar Declination at query instant
        var (eqTime, delta) = ComputeEqTimeAndDeclination(dayOfYear, daysInYear, hour);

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

        // 5. Compute Transitions anchored at local solar noon with iterative refinement
        // so Sunrise/Sunset/Dawn/Dusk remain invariant across the day without high-latitude drift.
        var sunriseUtc = CalculateZenithTime(latitude, longitude, dayOfYear, daysInYear, ZenithSunriseSunset, isSunrise: true);
        var sunsetUtc = CalculateZenithTime(latitude, longitude, dayOfYear, daysInYear, ZenithSunriseSunset, isSunrise: false);
        var civilDawn = CalculateZenithTime(latitude, longitude, dayOfYear, daysInYear, ZenithCivilTwilight, isSunrise: true);
        var civilDusk = CalculateZenithTime(latitude, longitude, dayOfYear, daysInYear, ZenithCivilTwilight, isSunrise: false);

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

    private static (double EqTimeMinutes, double DeclinationRad) ComputeEqTimeAndDeclination(int dayOfYear, int daysInYear, double utcHour)
    {
        double gamma = (2.0 * Math.PI / daysInYear) * (dayOfYear - 1 + ((utcHour - 12.0) / 24.0));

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

        return (eqTime, delta);
    }

    private static TimeOnly? CalculateZenithTime(double latitude, double longitude, int dayOfYear, int daysInYear, double targetZenithDeg, bool isSunrise)
    {
        double latRad = latitude * Deg2Rad;
        double zenithRad = targetZenithDeg * Deg2Rad;

        // Start evaluation at approximate local solar noon UTC (independent of query hour)
        double estimateHour = ((12.0 - (longitude / 15.0)) % 24.0 + 24.0) % 24.0;
        double minutesUtc = 0.0;

        // 2-iteration refinement: first at solar noon, second at estimated event time
        for (int iter = 0; iter < 2; iter++)
        {
            var (eqTime, delta) = ComputeEqTimeAndDeclination(dayOfYear, daysInYear, estimateHour);

            double denom = Math.Cos(latRad) * Math.Cos(delta);
            if (Math.Abs(denom) < 1e-12)
            {
                return null;
            }

            double cosHa = (Math.Cos(zenithRad) - (Math.Sin(latRad) * Math.Sin(delta))) / denom;

            // Polar Day / Polar Night check: argument outside [-1, 1]
            if (!double.IsFinite(cosHa) || cosHa < -1.0 || cosHa > 1.0)
            {
                return null;
            }

            double haDeg = Math.Acos(cosHa) * Rad2Deg;
            double hourAngle = isSunrise ? haDeg : -haDeg;

            // UTC minutes from midnight: t = 720 - 4*(longitude + ha) - eqtime
            minutesUtc = 720.0 - (4.0 * (longitude + hourAngle)) - eqTime;
            if (!double.IsFinite(minutesUtc))
            {
                return null;
            }

            minutesUtc = ((minutesUtc % 1440.0) + 1440.0) % 1440.0;
            estimateHour = minutesUtc / 60.0;
        }

        int totalSeconds = (int)Math.Round(minutesUtc * 60.0);
        totalSeconds = ((totalSeconds % 86400) + 86400) % 86400;
        int hours = totalSeconds / 3600;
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