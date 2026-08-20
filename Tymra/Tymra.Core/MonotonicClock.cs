using System.Diagnostics;

namespace Tymra.Core;

public static class MonotonicClock
{
    public static long GetTimestampTicks() => Stopwatch.GetTimestamp();

    public static long TicksToMicroseconds(long ticks)
    {
        return (long)((double)ticks * 1_000_000 / Stopwatch.Frequency);
    }

    public static double GetElapsedSeconds(long startTicks, long endTicks)
    {
        if (endTicks < startTicks) return 0.0;
        return (double)(endTicks - startTicks) / Stopwatch.Frequency;
    }

    public static long GetCurrentUnixTimeSeconds()
    {
        return System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}