using System;
using System.IO;

using Microsoft.Data.Sqlite;

using Tymra.Core;

using Xunit;

namespace Tymra.Core.Tests;

public class RepositoryTests
{
    [Fact]
    public void Repository_CreateStopAndQuery_ExecutesCorrectly()
    {
        string dbName = $"test_repo_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);
            var repo = new TimeEntryRepository(dbName);

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            var entry = new TimeEntry(
                Id: 0,
                ProjectName: "Tymra Core",
                TaskName: "SQLite DAL",
                StartTimestampUnix: now,
                EndTimestampUnix: null,
                HourlyRate: 125.0,
                IsBillable: true
            );

            long insertedId = repo.Create(entry);
            Assert.True(insertedId > 0);

            long stopTime = now + 1800; // 30 mins later
            repo.StopTimer(insertedId, stopTime);

            var entries = repo.GetEntriesByRange(now - 10, stopTime + 10);
            Assert.Single(entries);

            var fetched = entries[0];
            Assert.Equal(insertedId, fetched.Id);
            Assert.Equal("Tymra Core", fetched.ProjectName);
            Assert.Equal("SQLite DAL", fetched.TaskName);
            Assert.Equal(stopTime, fetched.EndTimestampUnix);
            Assert.Equal(125.0, fetched.HourlyRate);
            Assert.True(fetched.IsBillable);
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