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
    private static readonly TimeSpan MaxDuration = TimeSpan.FromDays(999);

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

        public TimerState(Guid id, string title, TimeSpan duration, string soundName = "Alert_01")
        {
            Id = id;
            Title = string.IsNullOrWhiteSpace(title) ? "Timer" : title.Trim();
            InitialDuration = ClampDuration(duration);
            RemainingAtStart = InitialDuration;
            SoundName = NormalizeSoundName(soundName);
            HasExpired = false;
        }
    }

    private readonly Dictionary<Guid, TimerState> _timers = new();
    private readonly object _lock = new();

    private static TimeSpan ClampDuration(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero) return TimeSpan.Zero;
        if (duration > MaxDuration) return MaxDuration;
        return duration;
    }

    private static string NormalizeSoundName(string? soundName)
    {
        return string.IsNullOrWhiteSpace(soundName) ? "Alert_01" : soundName.Trim();
    }

    public Guid CreateTimer(string title, TimeSpan duration, string soundName = "Alert_01")
    {
        lock (_lock)
        {
            var state = new TimerState(Guid.NewGuid(), title, duration, soundName);
            _timers[state.Id] = state;
            return state.Id;
        }
    }

    public void RestoreTimer(Guid id, string title, TimeSpan initialDuration, TimeSpan remainingDuration, bool isRunning, string soundName, long backgroundDeltaSeconds = 0)
    {
        lock (_lock)
        {
            var state = new TimerState(id, title, initialDuration, soundName);
            TimeSpan clampedRemaining = ClampDuration(remainingDuration);
            long safeDeltaSec = Math.Max(0L, backgroundDeltaSeconds);

            if (isRunning)
            {
                if (state.InitialDuration <= TimeSpan.Zero)
                {
                    state.RemainingAtStart = TimeSpan.Zero;
                    state.IsRunning = false;
                    state.HasExpired = false;
                    state.StartTicks = 0;
                }
                else
                {
                    TimeSpan adjustedRemaining;
                    if (safeDeltaSec >= (long)MaxDuration.TotalSeconds || safeDeltaSec >= clampedRemaining.TotalSeconds)
                    {
                        adjustedRemaining = TimeSpan.Zero;
                    }
                    else
                    {
                        TimeSpan delta = TimeSpan.FromSeconds(safeDeltaSec);
                        adjustedRemaining = clampedRemaining > delta ? clampedRemaining - delta : TimeSpan.Zero;
                    }

                    if (adjustedRemaining <= TimeSpan.Zero)
                    {
                        state.RemainingAtStart = TimeSpan.Zero;
                        state.IsRunning = false;
                        state.HasExpired = true;
                        state.StartTicks = 0;
                    }
                    else
                    {
                        state.RemainingAtStart = adjustedRemaining;
                        state.IsRunning = true;
                        state.HasExpired = false;
                        state.StartTicks = MonotonicClock.GetTimestampTicks();
                    }
                }
            }
            else
            {
                state.RemainingAtStart = clampedRemaining;
                state.IsRunning = false;
                state.StartTicks = 0;
                // A cleared (00:00:00) timer has InitialDuration == 0 and must NOT restore as ringing.
                state.HasExpired = state.InitialDuration > TimeSpan.Zero && clampedRemaining <= TimeSpan.Zero;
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

            newDuration = ClampDuration(newDuration);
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
                state.SoundName = NormalizeSoundName(soundName);
            }
        }
    }

    public void SetAutomation(Guid id, string executablePath, string executableArgs)
    {
        lock (_lock)
        {
            if (_timers.TryGetValue(id, out var state))
            {
                state.ExecutablePath = executablePath ?? "";
                state.ExecutableArgs = executableArgs ?? "";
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

            state.IsRunning = false;
            state.StartTicks = 0;

            if (state.RemainingAtStart > elapsed)
            {
                state.RemainingAtStart -= elapsed;
            }
            else
            {
                state.RemainingAtStart = TimeSpan.Zero;
                state.HasExpired = true;
                TriggerNextOnNaturalExpirationLocked(state, current);
            }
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
            foreach (var timer in _timers.Values)
            {
                if (timer.NextTimerId == id)
                {
                    timer.NextTimerId = null;
                }
            }
        }
    }

    public CountdownTimerItem? GetTimer(Guid id)
    {
        lock (_lock)
        {
            if (!_timers.TryGetValue(id, out var state)) return null;
            return ComputeItem(state, out _);
        }
    }

    public IReadOnlyList<CountdownTimerItem> GetAllTimers()
    {
        lock (_lock)
        {
            bool cascaded = false;
            var list = new List<CountdownTimerItem>(_timers.Count);
            foreach (var state in _timers.Values)
            {
                list.Add(ComputeItem(state, out bool didCascade));
                if (didCascade) cascaded = true;
            }

            if (cascaded)
            {
                list.Clear();
                foreach (var state in _timers.Values)
                {
                    list.Add(ComputeItem(state, out _));
                }
            }

            return list;
        }
    }

    private CountdownTimerItem ComputeItem(TimerState state, out bool triggeredCascade)
    {
        triggeredCascade = false;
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
                state.StartTicks = 0;
                state.HasExpired = true;

                triggeredCascade = TriggerNextOnNaturalExpirationLocked(state, current);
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

    private bool TriggerNextOnNaturalExpirationLocked(TimerState completedState, long nowTicks)
    {
        if (!completedState.NextTimerId.HasValue || completedState.NextTimerId.Value == completedState.Id)
        {
            return false;
        }

        if (!_timers.TryGetValue(completedState.NextTimerId.Value, out var nextState))
        {
            return false;
        }

        if (!completedState.AutoStartNext || nextState.IsRunning)
        {
            return false;
        }

        TimeSpan targetDuration = nextState.RemainingAtStart > TimeSpan.Zero && !nextState.HasExpired
            ? nextState.RemainingAtStart
            : nextState.InitialDuration;

        if (targetDuration <= TimeSpan.Zero)
        {
            return false;
        }

        nextState.RemainingAtStart = ClampDuration(targetDuration);
        nextState.StartTicks = nowTicks;
        nextState.IsRunning = true;
        nextState.HasExpired = false;
        return true;
    }

    public void SetWorkflowChain(Guid id, Guid nextTimerId, int earlyAdjustmentSec = 0, bool autoStartNext = false)
    {
        lock (_lock)
        {
            if (id == nextTimerId) return;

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
            state.StartTicks = 0;
            state.HasExpired = true;

            if (state.NextTimerId.HasValue &&
                state.NextTimerId.Value != state.Id &&
                _timers.TryGetValue(state.NextTimerId.Value, out var nextState))
            {
                TimeSpan adjusted = ClampDuration(nextState.InitialDuration + TimeSpan.FromSeconds(state.EarlyAdjustmentSeconds));
                nextState.RemainingAtStart = adjusted;
                nextState.HasExpired = false;

                if (state.AutoStartNext && adjusted > TimeSpan.Zero)
                {
                    nextState.StartTicks = MonotonicClock.GetTimestampTicks();
                    nextState.IsRunning = true;
                }
                else
                {
                    nextState.IsRunning = false;
                    nextState.StartTicks = 0;
                }

                return ComputeItem(nextState, out _);
            }

            return null;
        }
    }
}
