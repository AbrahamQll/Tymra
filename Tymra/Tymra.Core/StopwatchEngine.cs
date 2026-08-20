using System;
using System.Collections.Generic;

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

    public bool IsRunning { get; private set; }

    public void Start()
    {
        lock (_lock)
        {
            if (IsRunning) return;

            _startTicks = MonotonicClock.GetTimestampTicks();
            IsRunning = true;
        }
    }

    public void Pause()
    {
        lock (_lock)
        {
            if (!IsRunning) return;

            long current = MonotonicClock.GetTimestampTicks();
            _accumulatedTicks += (current - _startTicks);
            IsRunning = false;
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            IsRunning = false;
            _accumulatedTicks = 0;
            _startTicks = 0;
            _lastLapTicks = 0;
            _lapDurationTicks.Clear();
        }
    }

    public void RestoreState(TimeSpan totalElapsed, bool isRunning, List<LapEntry> laps)
    {
        lock (_lock)
        {
            double totalSec = totalElapsed.TotalSeconds;
            _accumulatedTicks = (long)(totalSec * System.Diagnostics.Stopwatch.Frequency);
            _lastLapTicks = _accumulatedTicks;
            _lapDurationTicks.Clear();

            foreach (var lap in laps)
            {
                _lapDurationTicks.Add((long)(lap.LapDuration.TotalSeconds * System.Diagnostics.Stopwatch.Frequency));
            }

            if (isRunning)
            {
                _startTicks = MonotonicClock.GetTimestampTicks();
                IsRunning = true;
            }
            else
            {
                IsRunning = false;
            }
        }
    }

    public TimeSpan GetElapsedTotal()
    {
        lock (_lock)
        {
            long totalTicks = _accumulatedTicks;
            if (IsRunning)
            {
                long current = MonotonicClock.GetTimestampTicks();
                totalTicks += (current - _startTicks);
            }
            double seconds = MonotonicClock.GetElapsedSeconds(0, totalTicks);
            return TimeSpan.FromSeconds(seconds);
        }
    }

    public LapEntry? RecordLap()
    {
        lock (_lock)
        {
            if (!IsRunning && _accumulatedTicks == 0)
            {
                return null;
            }

            long totalTicks = _accumulatedTicks;
            if (IsRunning)
            {
                long current = MonotonicClock.GetTimestampTicks();
                totalTicks += (current - _startTicks);
            }

            long currentLapTicks = totalTicks - _lastLapTicks;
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
            var result = new List<LapEntry>();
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

            long accumulated = 0;
            for (int i = 0; i < _lapDurationTicks.Count; i++)
            {
                long lapTicks = _lapDurationTicks[i];
                accumulated += lapTicks;

                bool isFastest = (_lapDurationTicks.Count >= 2) && (lapTicks == minTicks);
                bool isSlowest = (_lapDurationTicks.Count >= 2) && (lapTicks == maxTicks && minTicks != maxTicks);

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