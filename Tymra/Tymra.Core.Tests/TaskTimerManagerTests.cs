using System;
using System.IO;
using System.Threading;
using Microsoft.Data.Sqlite;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class TaskTimerManagerTests
{
    [Fact]
    public void TaskTimerManager_StartElapsedAndStop_PersistsToDatabase()
    {
        string dbName = $"test_timer_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);
            var repo = new TimeEntryRepository(dbName);
            var timerManager = new TaskTimerManager(repo);

            Assert.False(timerManager.IsRunning);

            timerManager.Start("Tymra Project", "Building Timer Core", 150.0, true);
            Assert.True(timerManager.IsRunning);

            Thread.Sleep(50);
            TimeSpan elapsed = timerManager.GetElapsedDuration();
            Assert.True(elapsed.TotalMilliseconds >= 40);

            long? stoppedId = timerManager.Stop();
            Assert.NotNull(stoppedId);
            Assert.False(timerManager.IsRunning);

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            var entries = repo.GetEntriesByRange(now - 100, now + 100);

            Assert.Single(entries);
            Assert.Equal("Tymra Project", entries[0].ProjectName);
            Assert.NotNull(entries[0].EndTimestampUnix);
        }
        finally
        {
            if (File.Exists(dbName))
            {
                SqliteConnection.ClearAllPools();
                File.Delete(dbName);
            }
        }
    }
}