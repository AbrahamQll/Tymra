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
    public void CalculateTotalAmount_ComputesCorrectCurrency()
    {
        double hours = 1.5;
        double rate = 120.00;

        decimal total = BillingCalculator.CalculateTotalAmount(hours, rate);
        Assert.Equal(180.00m, total);
    }
}