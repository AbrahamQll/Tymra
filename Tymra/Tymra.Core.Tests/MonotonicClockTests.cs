using System.Diagnostics;
using System.Threading;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class MonotonicClockTests
{
    [Fact]
    public void GetElapsedSeconds_SyntheticTickDeltas_ComputesExactValues()
    {
        long freq = Stopwatch.Frequency;

        Assert.Equal(1.0, MonotonicClock.GetElapsedSeconds(0, freq), precision: 9);
        Assert.Equal(2.5, MonotonicClock.GetElapsedSeconds(100, 100 + (long)(freq * 2.5)), precision: 6);
        Assert.Equal(0.0, MonotonicClock.GetElapsedSeconds(500, 500));
        Assert.Equal(0.0, MonotonicClock.GetElapsedSeconds(500, 100));

        // Large signed span that would overflow unchecked 64-bit subtraction
        double largeSpan = MonotonicClock.GetElapsedSeconds(long.MinValue, 1000);
        Assert.True(largeSpan > 0.0);
    }

    [Fact]
    public void MonotonicClock_MeasuresLiveElapsedDuration_WithoutTightUpperBoundFlakiness()
    {
        long start = MonotonicClock.GetTimestampTicks();
        Thread.Sleep(30);
        long end = MonotonicClock.GetTimestampTicks();

        double elapsedSeconds = MonotonicClock.GetElapsedSeconds(start, end);

        Assert.True(elapsedSeconds >= 0.015, $"Elapsed time was unexpectedly short: {elapsedSeconds}s");
        Assert.True(elapsedSeconds < 5.0, $"Elapsed time was unreasonably large: {elapsedSeconds}s");
    }

    [Fact]
    public void TicksToMicroseconds_ConvertsAccuratelyWithoutOverflow()
    {
        long freq = Stopwatch.Frequency;

        Assert.Equal(0, MonotonicClock.TicksToMicroseconds(0));
        Assert.Equal(1_000_000, MonotonicClock.TicksToMicroseconds(freq));
        Assert.Equal(500_000, MonotonicClock.TicksToMicroseconds(freq / 2));

        long liveTicks = MonotonicClock.GetTimestampTicks();
        Assert.True(MonotonicClock.TicksToMicroseconds(liveTicks) > 0);

        // Extreme ticks saturate cleanly instead of wrapping negative
        long maxConverted = MonotonicClock.TicksToMicroseconds(long.MaxValue);
        Assert.True(maxConverted > 0);
    }
}