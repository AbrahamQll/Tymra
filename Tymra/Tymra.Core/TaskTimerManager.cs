using System;

namespace Tymra.Core;

public class TaskTimerManager
{
    private readonly TimeEntryRepository _repository;
    private readonly object _lock = new();

    private long? _activeEntryId;
    private long _startTicks;
    private long _startUnixSeconds;

    private bool _isRunning;
    private string? _currentProject;
    private string? _currentTask;
    private double _currentHourlyRate;
    private bool _currentIsBillable;

    public bool IsRunning
    {
        get { lock (_lock) return _isRunning; }
    }

    public string? CurrentProject
    {
        get { lock (_lock) return _currentProject; }
    }

    public string? CurrentTask
    {
        get { lock (_lock) return _currentTask; }
    }

    public double CurrentHourlyRate
    {
        get { lock (_lock) return _currentHourlyRate; }
    }

    public bool CurrentIsBillable
    {
        get { lock (_lock) return _currentIsBillable; }
    }

    public TaskTimerManager(TimeEntryRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
    }

    public void Start(string projectName, string taskName, double hourlyRate = 0.0, bool isBillable = false)
    {
        lock (_lock)
        {
            if (_isRunning)
            {
                Stop();
            }

            string safeProject = projectName ?? "";
            string safeTask = taskName ?? "";
            double safeRate = double.IsFinite(hourlyRate) ? hourlyRate : 0.0;

            long startUnix = MonotonicClock.GetCurrentUnixTimeSeconds();
            long startTicks = MonotonicClock.GetTimestampTicks();

            var entry = new TimeEntry(
                Id: 0,
                ProjectName: safeProject,
                TaskName: safeTask,
                StartTimestampUnix: startUnix,
                EndTimestampUnix: null,
                HourlyRate: safeRate,
                IsBillable: isBillable
            );

            // Persist first so a database failure never leaves partial in-memory state.
            long createdId = _repository.Create(entry);

            _activeEntryId = createdId;
            _startUnixSeconds = startUnix;
            _startTicks = startTicks;
            _currentProject = safeProject;
            _currentTask = safeTask;
            _currentHourlyRate = safeRate;
            _currentIsBillable = isBillable;
            _isRunning = true;
        }
    }

    public TimeSpan GetElapsedDuration()
    {
        lock (_lock)
        {
            if (!_isRunning) return TimeSpan.Zero;

            long currentTicks = MonotonicClock.GetTimestampTicks();
            double seconds = Math.Max(0.0, MonotonicClock.GetElapsedSeconds(_startTicks, currentTicks));
            return TimeSpan.FromSeconds(seconds);
        }
    }

    public long? Stop()
    {
        lock (_lock)
        {
            if (!_isRunning || _activeEntryId == null) return null;

            long currentTicks = MonotonicClock.GetTimestampTicks();
            double elapsedSec = Math.Max(0.0, MonotonicClock.GetElapsedSeconds(_startTicks, currentTicks));
            long stopUnixSeconds = Math.Max(_startUnixSeconds, _startUnixSeconds + (long)Math.Round(elapsedSec));

            _repository.StopTimer(_activeEntryId.Value, stopUnixSeconds);

            long stoppedId = _activeEntryId.Value;

            _isRunning = false;
            _activeEntryId = null;
            _currentProject = null;
            _currentTask = null;
            _currentHourlyRate = 0.0;
            _currentIsBillable = false;

            return stoppedId;
        }
    }
}
