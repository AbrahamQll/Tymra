using System.Diagnostics;

namespace Tymra.Core;

public static class MonotonicClock
{
    public static long GetTimestampTicks() => Stopwatch.GetTimestamp();

    public static long TicksToMicroseconds(long ticks)
    {
        long freq = Stopwatch.Frequency;
        if (freq <= 0) return 0;

        Int128 scaled = ((Int128)ticks * 1_000_000) / freq;
        if (scaled >= long.MaxValue) return long.MaxValue;
        if (scaled <= long.MinValue) return long.MinValue;
        return (long)scaled;
    }

    public static double GetElapsedSeconds(long startTicks, long endTicks)
    {
        if (endTicks <= startTicks) return 0.0;

        Int128 delta = (Int128)endTicks - (Int128)startTicks;
        return (double)delta / Stopwatch.Frequency;
    }

    public static long GetCurrentUnixTimeSeconds()
    {
        return System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }
}