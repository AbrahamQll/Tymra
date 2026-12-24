using System;

namespace Tymra.Core;

public enum WeekendPattern
{
    StandardSatSun,
    FridaySaturday,
    FridayOnly,
    IsraelSunThu
}

public enum WorkOverlapZone
{
    GreenCoreWork,
    YellowShoulder,
    RedDeepSleep,
    HolidayRestricted
}

public record WorkdayEvaluation(
    WorkOverlapZone Zone,
    string ZoneLabel,
    string ZoneColorHex,
    bool IsWorkday,
    bool IsWeekend,
    bool IsPublicHoliday,
    string? HolidayName
);

public static class WorkweekIntelligence
{
    public static WorkdayEvaluation Evaluate(DateTime localTime, string? countryCode)
    {
        string country = string.IsNullOrWhiteSpace(countryCode) ? "US" : countryCode.Trim().ToUpperInvariant();
        var pattern = GetWeekendPattern(country);

        bool isWeekend = IsWeekendDay(localTime.DayOfWeek, pattern);
        string? holidayName = GetPublicHoliday(localTime.Date, country);
        bool isHoliday = !string.IsNullOrEmpty(holidayName);

        bool isWorkday = !isWeekend && !isHoliday;
        int hour = localTime.Hour;

        // Zone Classification
        if (isHoliday)
        {
            if (hour >= 22 || hour < 7)
            {
                return new WorkdayEvaluation(WorkOverlapZone.RedDeepSleep, $"Sleep ({holidayName})", "#FF334B", false, isWeekend, true, holidayName);
            }
            return new WorkdayEvaluation(WorkOverlapZone.HolidayRestricted, $"Holiday: {holidayName}", "#FFB900", false, isWeekend, true, holidayName);
        }

        if (isWeekend)
        {
            if (hour >= 22 || hour < 7)
            {
                return new WorkdayEvaluation(WorkOverlapZone.RedDeepSleep, "Weekend Sleep", "#FF334B", false, true, false, null);
            }
            return new WorkdayEvaluation(WorkOverlapZone.YellowShoulder, "Weekend Leisure", "#FFB900", false, true, false, null);
        }

        // Active Working Day
        if (hour >= 9 && hour < 17)
        {
            return new WorkdayEvaluation(WorkOverlapZone.GreenCoreWork, "Core Business Hours", "#107C41", true, false, false, null);
        }

        if ((hour >= 7 && hour < 9) || (hour >= 17 && hour < 22))
        {
            return new WorkdayEvaluation(WorkOverlapZone.YellowShoulder, "Shoulder / Flexible Hours", "#FFB900", true, false, false, null);
        }

        return new WorkdayEvaluation(WorkOverlapZone.RedDeepSleep, "Deep Sleep Hours", "#FF334B", true, false, false, null);
    }

    public static WeekendPattern GetWeekendPattern(string? countryCode)
    {
        string normalized = string.IsNullOrWhiteSpace(countryCode) ? "US" : countryCode.Trim().ToUpperInvariant();

        return normalized switch
        {
            // Friday & Saturday Weekend (Note: UAE "AE" transitioned to Sat-Sun in Jan 2022)
            "SA" or "QA" or "KW" or "OM" or "BH" or "EG" or "JO" or "IQ" or "DZ" or "LY" or "SY" or "YE" or "BD"
                => WeekendPattern.FridaySaturday,

            // Friday-Only Weekend
            "IR" or "AF" or "DJ" or "SO"
                => WeekendPattern.FridayOnly,

            // Israel (Sunday-Thursday workweek)
            "IL"
                => WeekendPattern.IsraelSunThu,

            // Standard Saturday & Sunday Weekend (includes AE since Jan 2022)
            _ => WeekendPattern.StandardSatSun
        };
    }

    public static bool IsWeekendDay(DayOfWeek dayOfWeek, WeekendPattern pattern)
    {
        return pattern switch
        {
            WeekendPattern.FridaySaturday => dayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday,
            WeekendPattern.FridayOnly => dayOfWeek == DayOfWeek.Friday,
            WeekendPattern.IsraelSunThu => dayOfWeek is DayOfWeek.Friday or DayOfWeek.Saturday,
            _ => dayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday
        };
    }

    public static string? GetPublicHoliday(DateTime date, string? countryCode)
    {
        string country = string.IsNullOrWhiteSpace(countryCode) ? "US" : countryCode.Trim().ToUpperInvariant();
        int month = date.Month;
        int day = date.Day;

        // Gregorian New Year's Day (excluded for countries where Jan 1 is not a public holiday)
        if (month == 1 && day == 1 && country is not ("SA" or "IL" or "IR" or "AF"))
        {
            return "New Year's Day";
        }

        switch (country)
        {
            case "US":
                if (month == 7 && day == 4) return "Independence Day";
                if (month == 11 && day == 11) return "Veterans Day";
                if (month == 12 && day == 25) return "Christmas Day";
                if (month == 6 && day == 19) return "Juneteenth";
                // MLK: 3rd Monday of Jan
                if (month == 1 && date.DayOfWeek == DayOfWeek.Monday && day >= 15 && day <= 21) return "Martin Luther King Jr. Day";
                // Presidents Day: 3rd Monday of Feb
                if (month == 2 && date.DayOfWeek == DayOfWeek.Monday && day >= 15 && day <= 21) return "Presidents' Day";
                // Memorial Day: Last Monday of May
                if (month == 5 && date.DayOfWeek == DayOfWeek.Monday && day >= 25) return "Memorial Day";
                // Labor Day: 1st Monday of Sep
                if (month == 9 && date.DayOfWeek == DayOfWeek.Monday && day <= 7) return "Labor Day";
                // Thanksgiving: 4th Thursday of Nov
                if (month == 11 && date.DayOfWeek == DayOfWeek.Thursday && day >= 22 && day <= 28) return "Thanksgiving Day";
                break;

            case "GB":
                if (month == 12 && day == 25) return "Christmas Day";
                if (month == 12 && day == 26) return "Boxing Day";
                if (month == 5 && date.DayOfWeek == DayOfWeek.Monday && day <= 7) return "Early May Bank Holiday";
                if (month == 5 && date.DayOfWeek == DayOfWeek.Monday && day >= 25) return "Spring Bank Holiday";
                if (month == 8 && date.DayOfWeek == DayOfWeek.Monday && day >= 25) return "Summer Bank Holiday";
                break;

            case "JP":
                if (month == 2 && day == 11) return "National Foundation Day";
                if (month == 2 && day == 23) return "Emperor's Birthday";
                if (month == 4 && day == 29) return "Shōwa Day (Golden Week)";
                if (month == 5 && day == 3) return "Constitution Memorial Day";
                if (month == 5 && day == 4) return "Greenery Day";
                if (month == 5 && day == 5) return "Children's Day";
                if (month == 8 && day == 11) return "Mountain Day";
                if (month == 11 && day == 3) return "Culture Day";
                if (month == 11 && day == 23) return "Labor Thanksgiving Day";
                break;

            case "CN":
                if (month == 10 && day >= 1 && day <= 7) return "National Day Golden Week";
                if (month == 5 && day >= 1 && day <= 3) return "Labor Day Holiday";
                break;

            case "SA":
                if (month == 9 && day == 23) return "Saudi National Day";
                break;

            case "AE":
                if (month == 12 && day == 2) return "UAE National Day";
                if (month == 11 && day == 30) return "Commemoration Day";
                break;

            case "FR":
                if (month == 5 && day == 1) return "International Labor Day";
                if (month == 7 && day == 14) return "Bastille Day";
                if (month == 12 && day == 25) return "Christmas Day";
                break;

            case "ES":
                if (month == 5 && day == 1) return "International Labor Day";
                if (month == 10 && day == 12) return "National Day of Spain";
                if (month == 12 && day == 25) return "Christmas Day";
                break;

            case "DE" or "IT":
                if (month == 5 && day == 1) return "International Labor Day";
                if (month == 12 && day == 25) return "Christmas Day";
                if (month == 12 && day == 26) return "Saint Stephen's Day";
                break;
        }

        return null;
    }
}
