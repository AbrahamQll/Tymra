using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class StopwatchPersistenceTests
{
    [Fact]
    public void SaveAndRestore_RunningStopwatch_RestoresExactDelta()
    {
        string dbName = $"test_sw_persist_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);
            var repo = new StopwatchPersistenceRepository(dbName);

            Guid sessionId = Guid.NewGuid();
            long shutdownStartUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 180; // Started 3 mins (180s) ago

            var laps = new List<LapEntry>
            {
                new LapEntry(1, 600000000, 600000000, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), false, false)
            };

            var session = new StopwatchSessionItem(
                Id: sessionId,
                Name: "Restored Race",
                Metadata: new Dictionary<string, string>(),
                TotalElapsed: TimeSpan.FromMinutes(3),
                IsRunning: true,
                Laps: laps
            );

            repo.SaveSession(session, shutdownStartUnix);

            var loaded = repo.LoadAllSessions();
            Assert.Single(loaded);

            var item = loaded[0];
            Assert.Equal("Restored Race", item.Name);
            Assert.True(item.IsRunning);
            Assert.Equal(sessionId, item.Id);
            Assert.Single(item.Laps);

            // Calculate exact time delta elapsed while application was shut down
            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            double totalRestoredSeconds = item.AccumulatedSeconds + (nowUnix - item.StartTimestampUnix);

            Assert.True(totalRestoredSeconds >= 180.0);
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

    [Fact]
    public void DeleteSession_CascadesToStopwatchLaps()
    {
        string dbName = $"test_sw_fk_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);
            var repo = new StopwatchPersistenceRepository(dbName);

            Guid sessionId = Guid.NewGuid();
            var laps = new List<LapEntry>
            {
                new LapEntry(1, 100, 100, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), false, false)
            };
            var session = new StopwatchSessionItem(sessionId, "Temp", new Dictionary<string, string>(), TimeSpan.FromSeconds(1), false, laps);
            repo.SaveSession(session, DateTimeOffset.UtcNow.ToUnixTimeSeconds());

            repo.DeleteSession(sessionId);

            using var conn = DatabaseInitializer.OpenConnection($"Data Source={dbName}");
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT COUNT(*) FROM StopwatchLaps WHERE SessionId = @id;";
            cmd.Parameters.AddWithValue("@id", sessionId.ToString());
            long remaining = (long)cmd.ExecuteScalar()!;
            Assert.Equal(0, remaining);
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