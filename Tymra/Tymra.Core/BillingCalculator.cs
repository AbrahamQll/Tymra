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
        decimal hours = CalculateBillableHoursDecimal(startUnix, endUnix, rule, intervalMinutes);
        return Math.Round((double)hours, 4, MidpointRounding.AwayFromZero);
    }

    public static decimal CalculateBillableHoursDecimal(long startUnix, long endUnix, RoundingRule rule, int intervalMinutes = 15)
    {
        if (endUnix <= startUnix) return 0m;

        long durationSeconds = endUnix - startUnix;

        if (rule == RoundingRule.Exact || intervalMinutes <= 0)
        {
            return durationSeconds / 3600m;
        }

        decimal totalMinutes = durationSeconds / 60m;
        decimal interval = intervalMinutes;

        decimal roundedMinutes = rule switch
        {
            RoundingRule.RoundUp => Math.Ceiling(totalMinutes / interval) * interval,
            RoundingRule.Nearest => Math.Round(totalMinutes / interval, MidpointRounding.AwayFromZero) * interval,
            _ => totalMinutes
        };

        return roundedMinutes / 60m;
    }

    public static decimal CalculateExactAmount(long startUnix, long endUnix, decimal hourlyRate, RoundingRule rule = RoundingRule.Exact, int intervalMinutes = 15)
    {
        if (endUnix <= startUnix || hourlyRate <= 0m) return 0.00m;

        long durationSeconds = endUnix - startUnix;

        if (rule == RoundingRule.Exact || intervalMinutes <= 0)
        {
            decimal rawAmount;
            try
            {
                // Multiply before dividing so repeating fractions (e.g., 1/3h * $300 = $100.00) stay exact.
                rawAmount = (durationSeconds * hourlyRate) / 3600m;
            }
            catch (OverflowException)
            {
                rawAmount = (durationSeconds / 3600m) * hourlyRate;
            }

            return Math.Round(rawAmount, 2, MidpointRounding.AwayFromZero);
        }

        decimal totalMinutes = durationSeconds / 60m;
        decimal interval = intervalMinutes;

        decimal roundedMinutes = rule switch
        {
            RoundingRule.RoundUp => Math.Ceiling(totalMinutes / interval) * interval,
            RoundingRule.Nearest => Math.Round(totalMinutes / interval, MidpointRounding.AwayFromZero) * interval,
            _ => totalMinutes
        };

        decimal intervalAmount;
        try
        {
            intervalAmount = (roundedMinutes * hourlyRate) / 60m;
        }
        catch (OverflowException)
        {
            intervalAmount = (roundedMinutes / 60m) * hourlyRate;
        }

        return Math.Round(intervalAmount, 2, MidpointRounding.AwayFromZero);
    }

    public static decimal CalculateExactAmount(long startUnix, long endUnix, double hourlyRate, RoundingRule rule = RoundingRule.Exact, int intervalMinutes = 15)
    {
        if (!double.IsFinite(hourlyRate) || hourlyRate <= 0.0) return 0.00m;
        if (hourlyRate > (double)decimal.MaxValue) return 0.00m;

        try
        {
            return CalculateExactAmount(startUnix, endUnix, (decimal)hourlyRate, rule, intervalMinutes);
        }
        catch (OverflowException)
        {
            return 0.00m;
        }
    }

    public static decimal CalculateTotalAmount(decimal billableHours, decimal hourlyRate)
    {
        if (billableHours <= 0m || hourlyRate <= 0m) return 0.00m;

        try
        {
            return Math.Round(billableHours * hourlyRate, 2, MidpointRounding.AwayFromZero);
        }
        catch (OverflowException)
        {
            return 0.00m;
        }
    }

    public static decimal CalculateTotalAmount(double billableHours, double hourlyRate)
    {
        if (!double.IsFinite(billableHours) || !double.IsFinite(hourlyRate)) return 0.00m;
        if (billableHours <= 0.0 || hourlyRate <= 0.0) return 0.00m;

        double product = billableHours * hourlyRate;
        if (!double.IsFinite(product) || product > (double)decimal.MaxValue) return 0.00m;

        try
        {
            return Math.Round((decimal)billableHours * (decimal)hourlyRate, 2, MidpointRounding.AwayFromZero);
        }
        catch (OverflowException)
        {
            return 0.00m;
        }
    }
}
