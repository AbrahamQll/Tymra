using System;
using System.Collections.Generic;

namespace Tymra.Core;

public record CountdownTimerItem(
    Guid Id,
    string Title,
    TimeSpan InitialDuration,
    TimeSpan RemainingDuration,
    double ProgressPercentage,
    bool IsRunning,
    bool IsExpired,
    Guid? NextTimerId,
    int EarlyAdjustmentSeconds,
    string SoundName,
    bool AutoStartNext,
    string ExecutablePath,
    string ExecutableArgs
);

public class CountdownTimerEngine
{
    private class TimerState
    {
        public Guid Id { get; }
        public string Title { get; set; } = "Timer";
        public TimeSpan InitialDuration { get; set; }
        public TimeSpan RemainingAtStart { get; set; }
        public long StartTicks { get; set; }
        public bool IsRunning { get; set; }
        public bool HasExpired { get; set; }

        public Guid? NextTimerId { get; set; }
        public int EarlyAdjustmentSeconds { get; set; } = -30;
        public string SoundName { get; set; } = "Alert_01";
        public bool AutoStartNext { get; set; } = true;

        public string ExecutablePath { get; set; } = "";
        public string ExecutableArgs { get; set; } = "";

        public TimerState(Guid id, string title, TimeSpan duration)
        {
            Id = id;
            Title = string.IsNullOrWhiteSpace(title) ? "Timer" : title;
            InitialDuration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
            RemainingAtStart = InitialDuration;
            HasExpired = false;
        }
    }

    private readonly Dictionary<Guid, TimerState> _timers = new();
    private readonly object _lock = new();

    public Guid CreateTimer(string title, TimeSpan duration, string soundName = "Alert_01")
    {
        lock (_lock)
        {
            var state = new TimerState(Guid.NewGuid(), title, duration) { SoundName = soundName };
            _timers[state.Id] = state;
            return state.Id;
        }
    }

    public void RestoreTimer(Guid id, string title, TimeSpan initialDuration, TimeSpan remainingDuration, bool isRunning, string soundName, long backgroundDeltaSeconds = 0)
    {
        lock (_lock)
        {
            var state = new TimerState(id, title, initialDuration)
            {
                SoundName = string.IsNullOrWhiteSpace(soundName) ? "Alert_01" : soundName
            };

            if (isRunning)
            {
                TimeSpan adjustedRemaining = remainingDuration - TimeSpan.FromSeconds(backgroundDeltaSeconds);
                if (adjustedRemaining <= TimeSpan.Zero)
                {
                    state.RemainingAtStart = TimeSpan.Zero;
                    state.IsRunning = false;
                    state.HasExpired = true;
                }
                else
                {
                    state.RemainingAtStart = adjustedRemaining;
                    state.IsRunning = true;
                    state.StartTicks = MonotonicClock.GetTimestampTicks();
                }
            }
            else
            {
                state.RemainingAtStart = remainingDuration;
                state.IsRunning = false;
                // A cleared (00:00:00) timer has InitialDuration == 0 and must NOT restore as ringing.
                state.HasExpired = state.InitialDuration > TimeSpan.Zero && remainingDuration <= TimeSpan.Zero;
            }

            _timers[id] = state;
        }
    }

    public void SetTitle(Guid id, string title)
    {
        lock (_lock)
        {
            if (_timers.TryGetValue(id, out var state) && !string.IsNullOrWhiteSpace(title))
            {
                state.Title = title.Trim();
            }
        }
    }

    public void SetDuration(Guid id, TimeSpan newDuration)
    {
        lock (_lock)
        {
            if (!_timers.TryGetValue(id, out var state)) return;

            if (newDuration < TimeSpan.Zero) newDuration = TimeSpan.Zero;
            if (newDuration > TimeSpan.FromDays(999)) newDuration = TimeSpan.FromDays(999);

            state.InitialDuration = newDuration;
            state.RemainingAtStart = newDuration;
            state.IsRunning = false;
            state.HasExpired = false;
            state.StartTicks = 0;
        }
    }

    public void SetTimerSound(Guid timerId, string soundName)
    {
        lock (_lock)
        {
            if (_timers.TryGetValue(timerId, out var state))
            {
                state.SoundName = string.IsNullOrWhiteSpace(soundName) ? "Alert_01" : soundName;
            }
        }
    }

    public void StartTimer(Guid id)
    {
        lock (_lock)
        {
            if (!_timers.TryGetValue(id, out var state)) return;
            if (state.IsRunning || state.RemainingAtStart <= TimeSpan.Zero) return;

            state.StartTicks = MonotonicClock.GetTimestampTicks();
            state.IsRunning = true;
            state.HasExpired = false;
        }
    }

    public void PauseTimer(Guid id)
    {
        lock (_lock)
        {
            if (!_timers.TryGetValue(id, out var state)) return;
            if (!state.IsRunning) return;

            long current = MonotonicClock.GetTimestampTicks();
            double elapsedSec = MonotonicClock.GetElapsedSeconds(state.StartTicks, current);
            TimeSpan elapsed = TimeSpan.FromSeconds(elapsedSec);

            if (state.RemainingAtStart > elapsed)
            {
                state.RemainingAtStart -= elapsed;
            }
            else
            {
                state.RemainingAtStart = TimeSpan.Zero;
                state.HasExpired = true;
            }

            state.IsRunning = false;
        }
    }

    public void ResetTimer(Guid id)
    {
        lock (_lock)
        {
            if (!_timers.TryGetValue(id, out var state)) return;

            state.IsRunning = false;
            state.HasExpired = false;
            state.RemainingAtStart = state.InitialDuration;
            state.StartTicks = 0;
        }
    }

    public void DismissExpired(Guid id)
    {
        ResetTimer(id);
    }

    public void DeleteTimer(Guid id)
    {
        lock (_lock)
        {
            _timers.Remove(id);
        }
    }

    public CountdownTimerItem? GetTimer(Guid id)
    {
        lock (_lock)
        {
            if (!_timers.TryGetValue(id, out var state)) return null;
            return ComputeItem(state);
        }
    }

    public IReadOnlyList<CountdownTimerItem> GetAllTimers()
    {
        lock (_lock)
        {
            var list = new List<CountdownTimerItem>();
            foreach (var state in _timers.Values)
            {
                list.Add(ComputeItem(state));
            }
            return list;
        }
    }

    private CountdownTimerItem ComputeItem(TimerState state)
    {
        TimeSpan remaining = state.RemainingAtStart;

        if (state.IsRunning)
        {
            long current = MonotonicClock.GetTimestampTicks();
            double elapsedSec = MonotonicClock.GetElapsedSeconds(state.StartTicks, current);
            TimeSpan elapsed = TimeSpan.FromSeconds(elapsedSec);

            if (state.RemainingAtStart > elapsed)
            {
                remaining = state.RemainingAtStart - elapsed;
            }
            else
            {
                remaining = TimeSpan.Zero;
                state.IsRunning = false;
                state.RemainingAtStart = TimeSpan.Zero;
                state.HasExpired = true;
            }
        }

        double progress = 0.0;
        if (state.InitialDuration.TotalMilliseconds > 0)
        {
            double elapsedMs = state.InitialDuration.TotalMilliseconds - remaining.TotalMilliseconds;
            progress = Math.Clamp((elapsedMs / state.InitialDuration.TotalMilliseconds) * 100.0, 0.0, 100.0);
        }

        return new CountdownTimerItem(
            Id: state.Id,
            Title: state.Title,
            InitialDuration: state.InitialDuration,
            RemainingDuration: remaining,
            ProgressPercentage: progress,
            IsRunning: state.IsRunning,
            IsExpired: state.HasExpired,
            NextTimerId: state.NextTimerId,
            EarlyAdjustmentSeconds: state.EarlyAdjustmentSeconds,
            SoundName: state.SoundName,
            AutoStartNext: state.AutoStartNext,
            ExecutablePath: state.ExecutablePath,
            ExecutableArgs: state.ExecutableArgs
        );
    }
    public void SetWorkflowChain(Guid id, Guid nextTimerId, int earlyAdjustmentSec = 0, bool autoStartNext = false)
    {
        lock (_lock)
        {
            if (_timers.TryGetValue(id, out var state))
            {
                state.NextTimerId = nextTimerId;
                state.EarlyAdjustmentSeconds = earlyAdjustmentSec;
                state.AutoStartNext = autoStartNext;
            }
        }
    }

    public CountdownTimerItem? CompleteEarly(Guid id)
    {
        lock (_lock)
        {
            if (!_timers.TryGetValue(id, out var state)) return null;

            state.IsRunning = false;
            state.RemainingAtStart = TimeSpan.Zero;
            state.HasExpired = true;

            if (state.NextTimerId.HasValue && _timers.TryGetValue(state.NextTimerId.Value, out var nextState))
            {
                TimeSpan adjusted = nextState.InitialDuration + TimeSpan.FromSeconds(state.EarlyAdjustmentSeconds);
                nextState.InitialDuration = adjusted < TimeSpan.Zero ? TimeSpan.Zero : adjusted;
                nextState.RemainingAtStart = nextState.InitialDuration;

                if (state.AutoStartNext)
                {
                    nextState.StartTicks = MonotonicClock.GetTimestampTicks();
                    nextState.IsRunning = true;
                    nextState.HasExpired = false;
                }

                return ComputeItem(nextState);
            }

            return null;
        }
    }
}