using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Tymra.Core;

public record LapEntry(
    int LapNumber,
    long LapTicks,
    long TotalTicks,
    TimeSpan LapDuration,
    TimeSpan TotalDuration,
    bool IsFastest,
    bool IsSlowest
);

public class StopwatchEngine
{
    private readonly List<long> _lapDurationTicks = new();
    private readonly object _lock = new();

    private long _accumulatedTicks;
    private long _startTicks;
    private long _lastLapTicks;
    private bool _isRunning;

    public bool IsRunning
    {
        get
        {
            lock (_lock)
            {
                return _isRunning;
            }
        }
    }

    private static long SafeElapsedTicks(long startTicks, long endTicks)
    {
        if (endTicks <= startTicks) return 0;
        Int128 delta = (Int128)endTicks - (Int128)startTicks;
        return delta >= long.MaxValue ? long.MaxValue : (long)delta;
    }

    public void Start()
    {
        lock (_lock)
        {
            if (_isRunning) return;

            _startTicks = MonotonicClock.GetTimestampTicks();
            _isRunning = true;
        }
    }

    public void Pause()
    {
        lock (_lock)
        {
            if (!_isRunning) return;

            long current = MonotonicClock.GetTimestampTicks();
            _accumulatedTicks += SafeElapsedTicks(_startTicks, current);
            _isRunning = false;
            _startTicks = 0;
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            _isRunning = false;
            _accumulatedTicks = 0;
            _startTicks = 0;
            _lastLapTicks = 0;
            _lapDurationTicks.Clear();
        }
    }

    public void RestoreState(TimeSpan totalElapsed, bool isRunning, List<LapEntry>? laps)
    {
        lock (_lock)
        {
            double totalSec = Math.Max(0.0, totalElapsed.TotalSeconds);
            _accumulatedTicks = (long)Math.Round(totalSec * Stopwatch.Frequency);
            _lapDurationTicks.Clear();

            // Correctly set split anchor to the sum of past laps
            _lastLapTicks = 0;
            if (laps != null)
            {
                foreach (var lap in laps)
                {
                    if (lap == null) continue;
                    double lapSec = Math.Max(0.0, lap.LapDuration.TotalSeconds);
                    long ticks = (long)Math.Round(lapSec * Stopwatch.Frequency);
                    _lapDurationTicks.Add(ticks);
                    _lastLapTicks += ticks;
                }
            }

            if (_accumulatedTicks < _lastLapTicks)
            {
                _accumulatedTicks = _lastLapTicks;
            }

            if (isRunning)
            {
                _startTicks = MonotonicClock.GetTimestampTicks();
                _isRunning = true;
            }
            else
            {
                _startTicks = 0;
                _isRunning = false;
            }
        }
    }

    public TimeSpan GetElapsedTotal()
    {
        lock (_lock)
        {
            long totalTicks = _accumulatedTicks;
            if (_isRunning)
            {
                long current = MonotonicClock.GetTimestampTicks();
                totalTicks += SafeElapsedTicks(_startTicks, current);
            }
            double seconds = MonotonicClock.GetElapsedSeconds(0, totalTicks);
            return TimeSpan.FromSeconds(seconds);
        }
    }

    public LapEntry? RecordLap()
    {
        lock (_lock)
        {
            // Only allow lap recording when the stopwatch is actively running
            if (!_isRunning)
            {
                return null;
            }

            long totalTicks = _accumulatedTicks;
            long current = MonotonicClock.GetTimestampTicks();
            totalTicks += SafeElapsedTicks(_startTicks, current);

            long currentLapTicks = Math.Max(0, totalTicks - _lastLapTicks);
            _lastLapTicks = totalTicks;

            _lapDurationTicks.Add(currentLapTicks);

            var laps = GetLaps();
            return laps[^1];
        }
    }

    public IReadOnlyList<LapEntry> GetLaps()
    {
        lock (_lock)
        {
            var result = new List<LapEntry>(_lapDurationTicks.Count);
            if (_lapDurationTicks.Count == 0) return result;

            long minTicks = long.MaxValue;
            long maxTicks = long.MinValue;

            if (_lapDurationTicks.Count >= 2)
            {
                foreach (var ticks in _lapDurationTicks)
                {
                    if (ticks < minTicks) minTicks = ticks;
                    if (ticks > maxTicks) maxTicks = ticks;
                }
            }

            // Only mark fastest/slowest when there is actual variation across laps
            bool hasVariation = (_lapDurationTicks.Count >= 2) && (minTicks != maxTicks);

            long accumulated = 0;
            for (int i = 0; i < _lapDurationTicks.Count; i++)
            {
                long lapTicks = _lapDurationTicks[i];
                accumulated += lapTicks;

                bool isFastest = hasVariation && (lapTicks == minTicks);
                bool isSlowest = hasVariation && (lapTicks == maxTicks);

                double lapSec = MonotonicClock.GetElapsedSeconds(0, lapTicks);
                double totalSec = MonotonicClock.GetElapsedSeconds(0, accumulated);

                result.Add(new LapEntry(
                    LapNumber: i + 1,
                    LapTicks: lapTicks,
                    TotalTicks: accumulated,
                    LapDuration: TimeSpan.FromSeconds(lapSec),
                    TotalDuration: TimeSpan.FromSeconds(totalSec),
                    IsFastest: isFastest,
                    IsSlowest: isSlowest
                ));
            }

            return result;
        }
    }
}