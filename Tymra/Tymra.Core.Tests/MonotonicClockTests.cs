using System.Threading;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class MonotonicClockTests
{
    [Fact]
    public void MonotonicClock_MeasuresElapsedDurationAccurately()
    {
        long start = MonotonicClock.GetTimestampTicks();
        Thread.Sleep(50); // Sleep for 50ms
        long end = MonotonicClock.GetTimestampTicks();

        double elapsedSeconds = MonotonicClock.GetElapsedSeconds(start, end);

        // Sleep precision varies by OS, but should be strictly between 40ms and 100ms
        Assert.True(elapsedSeconds >= 0.04, $"Elapsed time was too short: {elapsedSeconds}s");
        Assert.True(elapsedSeconds <= 0.15, $"Elapsed time was too long: {elapsedSeconds}s");
    }

    [Fact]
    public void TicksToMicroseconds_ConvertsNonZeroValue()
    {
        long ticks = MonotonicClock.GetTimestampTicks();
        long micros = MonotonicClock.TicksToMicroseconds(ticks);

        Assert.True(micros > 0);
    }
}