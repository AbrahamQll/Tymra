using System;
using System.Threading;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class TaskTimerManagerTests
{
    [Fact]
    public void TaskTimerManager_StartElapsedAndStop_PersistsToDatabase()
    {
        using var db = TestDatabase.Create("task_timer");
        var repo = new TimeEntryRepository(db.DbPath);
        var timerManager = new TaskTimerManager(repo);

        Assert.False(timerManager.IsRunning);
        Assert.Equal(TimeSpan.Zero, timerManager.GetElapsedDuration());

        timerManager.Start("Tymra Project", "Building Timer Core", 150.0, true);
        Assert.True(timerManager.IsRunning);
        Assert.Equal("Tymra Project", timerManager.CurrentProject);
        Assert.Equal("Building Timer Core", timerManager.CurrentTask);
        Assert.Equal(150.0, timerManager.CurrentHourlyRate);
        Assert.True(timerManager.CurrentIsBillable);

        Thread.Sleep(30);
        TimeSpan elapsed = timerManager.GetElapsedDuration();
        Assert.True(elapsed.TotalMilliseconds >= 15);

        long? stoppedId = timerManager.Stop();
        Assert.NotNull(stoppedId);
        Assert.False(timerManager.IsRunning);
        Assert.Null(timerManager.CurrentProject);
        Assert.Null(timerManager.Stop()); // Stopping while stopped is a no-op

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var entries = repo.GetEntriesByRange(now - 100, now + 100);

        Assert.Single(entries);
        Assert.Equal("Tymra Project", entries[0].ProjectName);
        Assert.NotNull(entries[0].EndTimestampUnix);
        Assert.True(entries[0].EndTimestampUnix.GetValueOrDefault() >= entries[0].StartTimestampUnix);
    }

    [Fact]
    public void TaskTimerManager_StartingWhileRunning_StopsPreviousAndPersistsBoth()
    {
        using var db = TestDatabase.Create("task_timer_switch");
        var repo = new TimeEntryRepository(db.DbPath);
        var timerManager = new TaskTimerManager(repo);

        timerManager.Start("Proj A", "Task 1", 100.0, true);
        timerManager.Start("Proj B", "Task 2", 120.0, false);
        timerManager.Stop();

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var entries = repo.GetEntriesByRange(now - 100, now + 100);
        Assert.Equal(2, entries.Count);
        Assert.All(entries, e => Assert.NotNull(e.EndTimestampUnix));
    }
}
