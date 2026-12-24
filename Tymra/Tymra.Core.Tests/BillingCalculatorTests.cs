using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class BillingCalculatorTests
{
    [Theory]
    [InlineData(1080, RoundingRule.Exact, 15, 0.3)]        // 18 mins exact = 0.3 hrs
    [InlineData(1080, RoundingRule.RoundUp, 15, 0.5)]      // 18 mins rounded up to 30 mins = 0.5 hrs
    [InlineData(1080, RoundingRule.Nearest, 15, 0.25)]     // 18 mins rounded to nearest 15 mins (15m) = 0.25 hrs
    [InlineData(1380, RoundingRule.Nearest, 15, 0.5)]      // 23 mins rounded to nearest 15 mins (30m) = 0.5 hrs
    public void CalculateBillableHours_CalculatesCorrectIntervals(long durationSeconds, RoundingRule rule, int intervalMinutes, double expectedHours)
    {
        long start = 1700000000;
        long end = start + durationSeconds;

        double hours = BillingCalculator.CalculateBillableHours(start, end, rule, intervalMinutes);
        Assert.Equal(expectedHours, hours);
    }

    [Fact]
    public void CalculateExactAmount_RepeatingFractions_AvoidsPrematureRoundingPennyErrors()
    {
        long start = 1700000000;

        // 20 minutes (1/3 hour) @ $300/hr must be EXACTLY $100.00 (not $99.99 from 0.3333 * 300)
        Assert.Equal(100.00m, BillingCalculator.CalculateExactAmount(start, start + 1200, 300.00m, RoundingRule.Exact));
        Assert.Equal(100.00m, BillingCalculator.CalculateExactAmount(start, start + 1200, 300.00, RoundingRule.Exact));

        // 10 minutes (1/6 hour) @ $180/hr must be EXACTLY $30.00 (not $30.01 from 0.1667 * 180)
        Assert.Equal(30.00m, BillingCalculator.CalculateExactAmount(start, start + 600, 180.00m, RoundingRule.Exact));
        Assert.Equal(30.00m, BillingCalculator.CalculateExactAmount(start, start + 600, 180.00, RoundingRule.Exact));
    }

    [Fact]
    public void CalculateTotalAmount_UsesAwayFromZeroRounding()
    {
        Assert.Equal(180.00m, BillingCalculator.CalculateTotalAmount(1.5, 120.00));

        // Banker's rounding (ToEven) would turn 0.005 -> 0.00 and 0.025 -> 0.02; AwayFromZero rounds up
        Assert.Equal(0.01m, BillingCalculator.CalculateTotalAmount(0.005m, 1.00m));
        Assert.Equal(0.03m, BillingCalculator.CalculateTotalAmount(0.025m, 1.00m));
        Assert.Equal(0.03m, BillingCalculator.CalculateTotalAmount(0.025, 1.00));
    }

    [Fact]
    public void CalculateAmounts_NonFiniteNegativeAndReversedInputs_ReturnZeroWithoutThrowing()
    {
        long start = 1700000000;

        Assert.Equal(0.0, BillingCalculator.CalculateBillableHours(start, start - 60, RoundingRule.Exact));
        Assert.Equal(0m, BillingCalculator.CalculateBillableHoursDecimal(start, start, RoundingRule.RoundUp, 15));

        Assert.Equal(0.00m, BillingCalculator.CalculateTotalAmount(double.NaN, 100.0));
        Assert.Equal(0.00m, BillingCalculator.CalculateTotalAmount(1.0, double.PositiveInfinity));
        Assert.Equal(0.00m, BillingCalculator.CalculateTotalAmount(double.NegativeInfinity, 100.0));
        Assert.Equal(0.00m, BillingCalculator.CalculateTotalAmount(-2.0, 100.0));
        Assert.Equal(0.00m, BillingCalculator.CalculateTotalAmount(1e300, 1e10));
        Assert.Equal(0.00m, BillingCalculator.CalculateTotalAmount(decimal.MaxValue, 10m));

        Assert.Equal(0.00m, BillingCalculator.CalculateExactAmount(start, start + 3600, double.NaN));
        Assert.Equal(0.00m, BillingCalculator.CalculateExactAmount(start, start + 3600, double.PositiveInfinity));
        Assert.Equal(0.00m, BillingCalculator.CalculateExactAmount(start, start + 3600, -50m));
    }
}
