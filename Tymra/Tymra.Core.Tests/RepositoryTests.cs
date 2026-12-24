using System;
using System.Linq;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class RepositoryTests
{
    [Fact]
    public void Repository_CreateStopAndQuery_ExecutesCorrectly()
    {
        using var db = TestDatabase.Create("repo");
        var repo = new TimeEntryRepository(db.DbPath);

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

    [Fact]
    public void Create_EnforcesSingleActiveEntry_AndStopTimerClampsEndTime()
    {
        using var db = TestDatabase.Create("repo_single_active");
        var repo = new TimeEntryRepository(db.DbPath);

        long baseUnix = 1_700_000_000;
        long firstId = repo.Create(new TimeEntry(0, "Proj", "Task 1", baseUnix, null, 100.0, true));
        long secondId = repo.Create(new TimeEntry(0, "Proj", "Task 2", baseUnix + 120, null, 100.0, true));

        // Stop second entry with timestamp earlier than start -> must clamp to StartTimestampUnix
        repo.StopTimer(secondId, baseUnix);

        var all = repo.GetEntriesByRange(baseUnix - 10, DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60);
        var first = all.Single(e => e.Id == firstId);
        var second = all.Single(e => e.Id == secondId);

        Assert.NotNull(first.EndTimestampUnix);
        Assert.True(first.EndTimestampUnix.Value >= first.StartTimestampUnix);
        Assert.Equal(second.StartTimestampUnix, second.EndTimestampUnix);
    }

    [Fact]
    public void GetEntriesByRange_IncludesMidnightCrossingOverlap()
    {
        using var db = TestDatabase.Create("repo_overlap");
        var repo = new TimeEntryRepository(db.DbPath);

        long rangeStart = 1_700_010_000;
        long rangeEnd = 1_700_020_000;

        repo.Create(new TimeEntry(0, "P", "Overnight", rangeStart - 3600, rangeStart + 3600, 50.0, true));
        repo.Create(new TimeEntry(0, "P", "Outside", rangeStart - 7200, rangeStart - 10, 50.0, true));

        var entries = repo.GetEntriesByRange(rangeStart, rangeEnd);
        Assert.Single(entries);
        Assert.Equal("Overnight", entries[0].TaskName);
    }
}