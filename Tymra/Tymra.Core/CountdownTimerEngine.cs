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
        public Guid Id { get; } = Guid.NewGuid();
        public string Title { get; set; } = "Timer";
        public TimeSpan InitialDuration { get; set; }
        public TimeSpan RemainingAtStart { get; set; }
        public long StartTicks { get; set; }
        public bool IsRunning { get; set; }

        public Guid? NextTimerId { get; set; }
        public int EarlyAdjustmentSeconds { get; set; } = -30;
        public string SoundName { get; set; } = "Default Chime";
        public bool AutoStartNext { get; set; } = true;

        public string ExecutablePath { get; set; } = "";
        public string ExecutableArgs { get; set; } = "";

        public TimerState(string title, TimeSpan duration)
        {
            Title = string.IsNullOrWhiteSpace(title) ? "Timer" : title;
            InitialDuration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
            RemainingAtStart = InitialDuration;
        }
    }

    private readonly Dictionary<Guid, TimerState> _timers = new();
    private readonly object _lock = new();

    public Guid CreateTimer(string title, TimeSpan duration, string soundName = "Default Chime")
    {
        lock (_lock)
        {
            var state = new TimerState(title, duration) { SoundName = soundName };
            _timers[state.Id] = state;
            return state.Id;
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

    public void AdjustDuration(Guid id, TimeSpan offset)
    {
        lock (_lock)
        {
            if (!_timers.TryGetValue(id, out var state)) return;

            TimeSpan newRemaining = state.RemainingAtStart + offset;
            if (newRemaining < TimeSpan.Zero) newRemaining = TimeSpan.Zero;

            state.RemainingAtStart = newRemaining;
            state.InitialDuration += offset;
            if (state.InitialDuration < TimeSpan.FromSeconds(5)) state.InitialDuration = TimeSpan.FromSeconds(5);

            if (state.IsRunning)
            {
                state.StartTicks = MonotonicClock.GetTimestampTicks();
            }
        }
    }

    public void SetWorkflowChain(Guid timerId, Guid? nextTimerId, int earlyAdjustmentSec = -30, bool autoStartNext = true)
    {
        lock (_lock)
        {
            if (_timers.TryGetValue(timerId, out var state))
            {
                state.NextTimerId = nextTimerId;
                state.EarlyAdjustmentSeconds = earlyAdjustmentSec;
                state.AutoStartNext = autoStartNext;
            }
        }
    }

    public void SetTimerSound(Guid timerId, string soundName)
    {
        lock (_lock)
        {
            if (_timers.TryGetValue(timerId, out var state))
            {
                state.SoundName = string.IsNullOrWhiteSpace(soundName) ? "Default Chime" : soundName;
            }
        }
    }

    public void SetAutomationAction(Guid timerId, string path, string args)
    {
        lock (_lock)
        {
            if (_timers.TryGetValue(timerId, out var state))
            {
                state.ExecutablePath = path ?? "";
                state.ExecutableArgs = args ?? "";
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

            state.RemainingAtStart = state.RemainingAtStart > elapsed
                ? state.RemainingAtStart - elapsed
                : TimeSpan.Zero;

            state.IsRunning = false;
        }
    }

    public void ResetTimer(Guid id)
    {
        lock (_lock)
        {
            if (!_timers.TryGetValue(id, out var state)) return;

            state.IsRunning = false;
            state.RemainingAtStart = state.InitialDuration;
            state.StartTicks = 0;
        }
    }

    public CountdownTimerItem? CompleteEarly(Guid timerId)
    {
        lock (_lock)
        {
            if (!_timers.TryGetValue(timerId, out var state)) return null;

            state.IsRunning = false;
            state.RemainingAtStart = TimeSpan.Zero;

            if (state.NextTimerId.HasValue && _timers.TryGetValue(state.NextTimerId.Value, out var nextState))
            {
                TimeSpan adjusted = nextState.InitialDuration.Add(TimeSpan.FromSeconds(state.EarlyAdjustmentSeconds));
                if (adjusted < TimeSpan.FromSeconds(5)) adjusted = TimeSpan.FromSeconds(5);

                nextState.InitialDuration = adjusted;
                nextState.RemainingAtStart = adjusted;

                if (state.AutoStartNext)
                {
                    nextState.StartTicks = MonotonicClock.GetTimestampTicks();
                    nextState.IsRunning = true;
                }

                return ComputeItem(nextState);
            }

            return null;
        }
    }

    public void DeleteTimer(Guid id)
    {
        lock (_lock)
        {
            _timers.Remove(id);
            foreach (var state in _timers.Values)
            {
                if (state.NextTimerId == id) state.NextTimerId = null;
            }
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

            remaining = state.RemainingAtStart > elapsed
                ? state.RemainingAtStart - elapsed
                : TimeSpan.Zero;

            if (remaining == TimeSpan.Zero)
            {
                state.IsRunning = false;
                state.RemainingAtStart = TimeSpan.Zero;

                if (state.NextTimerId.HasValue && state.AutoStartNext && _timers.TryGetValue(state.NextTimerId.Value, out var nextState))
                {
                    if (!nextState.IsRunning && nextState.RemainingAtStart > TimeSpan.Zero)
                    {
                        nextState.StartTicks = MonotonicClock.GetTimestampTicks();
                        nextState.IsRunning = true;
                    }
                }
            }
        }

        bool isExpired = remaining == TimeSpan.Zero && state.InitialDuration > TimeSpan.Zero;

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
            IsExpired: isExpired,
            NextTimerId: state.NextTimerId,
            EarlyAdjustmentSeconds: state.EarlyAdjustmentSeconds,
            SoundName: state.SoundName,
            AutoStartNext: state.AutoStartNext,
            ExecutablePath: state.ExecutablePath,
            ExecutableArgs: state.ExecutableArgs
        );
    }
}