using System;

namespace Tymra.Core;

public class TaskTimerManager
{
    private readonly TimeEntryRepository _repository;
    private readonly object _lock = new();

    private long? _activeEntryId;
    private long _startTicks;
    private long _startUnixSeconds;

    public bool IsRunning { get; private set; }
    public string? CurrentProject { get; private set; }
    public string? CurrentTask { get; private set; }
    public double CurrentHourlyRate { get; private set; }
    public bool CurrentIsBillable { get; private set; }

    public TaskTimerManager(TimeEntryRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    public void Start(string projectName, string taskName, double hourlyRate = 0.0, bool isBillable = false)
    {
        lock (_lock)
        {
            if (IsRunning)
            {
                Stop();
            }

            CurrentProject = projectName;
            CurrentTask = taskName;
            CurrentHourlyRate = hourlyRate;
            CurrentIsBillable = isBillable;

            _startUnixSeconds = MonotonicClock.GetCurrentUnixTimeSeconds();
            _startTicks = MonotonicClock.GetTimestampTicks();

            var entry = new TimeEntry(
                Id: 0,
                ProjectName: projectName,
                TaskName: taskName,
                StartTimestampUnix: _startUnixSeconds,
                EndTimestampUnix: null,
                HourlyRate: hourlyRate,
                IsBillable: isBillable
            );

            _activeEntryId = _repository.Create(entry);
            IsRunning = true;
        }
    }

    public TimeSpan GetElapsedDuration()
    {
        lock (_lock)
        {
            if (!IsRunning) return TimeSpan.Zero;

            long currentTicks = MonotonicClock.GetTimestampTicks();
            double seconds = MonotonicClock.GetElapsedSeconds(_startTicks, currentTicks);
            return TimeSpan.FromSeconds(seconds);
        }
    }

    public long? Stop()
    {
        lock (_lock)
        {
            if (!IsRunning || _activeEntryId == null) return null;

            long stopUnixSeconds = MonotonicClock.GetCurrentUnixTimeSeconds();
            _repository.StopTimer(_activeEntryId.Value, stopUnixSeconds);

            long stoppedId = _activeEntryId.Value;

            IsRunning = false;
            _activeEntryId = null;
            CurrentProject = null;
            CurrentTask = null;
            CurrentHourlyRate = 0.0;
            CurrentIsBillable = false;

            return stoppedId;
        }
    }
}