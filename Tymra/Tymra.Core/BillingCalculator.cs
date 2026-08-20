using System;

namespace Tymra.Core;

public enum RoundingRule
{
    Exact,
    RoundUp,
    Nearest
}

public static class BillingCalculator
{
    public static double CalculateBillableHours(long startUnix, long endUnix, RoundingRule rule, int intervalMinutes = 15)
    {
        if (endUnix <= startUnix) return 0.0;

        double totalMinutes = (endUnix - startUnix) / 60.0;

        if (rule == RoundingRule.Exact || intervalMinutes <= 0)
        {
            return Math.Round(totalMinutes / 60.0, 4);
        }

        double interval = intervalMinutes;

        double roundedMinutes = rule switch
        {
            RoundingRule.RoundUp => Math.Ceiling(totalMinutes / interval) * interval,
            RoundingRule.Nearest => Math.Round(totalMinutes / interval, MidpointRounding.AwayFromZero) * interval,
            _ => totalMinutes
        };

        return Math.Round(roundedMinutes / 60.0, 4);
    }

    public static decimal CalculateTotalAmount(double billableHours, double hourlyRate)
    {
        if (billableHours <= 0 || hourlyRate <= 0) return 0.00m;
        return Math.Round((decimal)billableHours * (decimal)hourlyRate, 2);
    }
}