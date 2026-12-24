using System;
using System.Collections.Generic;
using System.Diagnostics;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class StopwatchPersistenceTests
{
    [Fact]
    public void SaveAndRestore_RunningStopwatch_RestoresExactDeltaTicksAndMetadata()
    {
        using var db = TestDatabase.Create("sw_persist");
        var repo = new StopwatchPersistenceRepository(db.DbPath);

        Guid sessionId = Guid.NewGuid();
        long shutdownStartUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60; // 60s elapsed offline

        var laps = new List<LapEntry>
        {
            new(1, (long)Math.Round(45.0 * Stopwatch.Frequency), (long)Math.Round(45.0 * Stopwatch.Frequency), TimeSpan.FromSeconds(45), TimeSpan.FromSeconds(45), true, false),
            new(2, (long)Math.Round(75.0 * Stopwatch.Frequency), (long)Math.Round(120.0 * Stopwatch.Frequency), TimeSpan.FromSeconds(75), TimeSpan.FromSeconds(120), false, true)
        };

        var metadata = new Dictionary<string, string>
        {
            ["Track"] = "Indoor 400m",
            ["Athlete"] = "Runner A"
        };

        var alertRules = new List<StopwatchAlertRule>
        {
            new(Guid.NewGuid(), "10m Mark", TimeSpan.FromMinutes(10), false, false, "Alert_01", true),
            new(Guid.NewGuid(), "+20m Repeat", TimeSpan.FromMinutes(20), true, true, "Alert_02", true)
        };

        var session = new StopwatchSessionItem(
            Id: sessionId,
            Name: "Restored Race",
            Metadata: metadata,
            TotalElapsed: TimeSpan.FromSeconds(120), // 120s accumulated before shutdown
            IsRunning: true,
            Laps: laps,
            AlertRules: alertRules
        );

        repo.SaveSession(session, shutdownStartUnix);

        var loaded = repo.LoadAllSessions();
        Assert.Single(loaded);

        var item = loaded[0];
        Assert.Equal("Restored Race", item.Name);
        Assert.True(item.IsRunning);
        Assert.Equal(sessionId, item.Id);
        Assert.Equal(120.0, item.AccumulatedSeconds, precision: 3);
        Assert.Equal(2, item.Laps.Count);
        Assert.NotNull(item.AlertRules);
        Assert.Equal(2, item.AlertRules.Count);
        Assert.Equal("10m Mark", item.AlertRules[0].Label);
        Assert.True(item.AlertRules[1].IsRelativeToLastAlert);
        Assert.True(item.AlertRules[1].IsRepeating);

        // Verify LapTicks & TotalTicks use Stopwatch.Frequency (not hardcoded 10 MHz TimeSpan.TicksPerSecond)
        Assert.Equal((long)Math.Round(45.0 * Stopwatch.Frequency), item.Laps[0].LapTicks);
        Assert.Equal((long)Math.Round(120.0 * Stopwatch.Frequency), item.Laps[1].TotalTicks);

        // Verify Metadata round-trip
        Assert.NotNull(item.Metadata);
        Assert.Equal("Indoor 400m", item.Metadata["Track"]);
        Assert.Equal("Runner A", item.Metadata["Athlete"]);

        // 120s accumulated + ~60s offline delta = ~180s exact range (not double-counted 360s)
        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        double totalRestoredSeconds = item.AccumulatedSeconds + (nowUnix - item.StartTimestampUnix);
        Assert.InRange(totalRestoredSeconds, 179.0, 185.0);
    }

    [Fact]
    public void DeleteSession_CascadesToStopwatchLaps()
    {
        using var db = TestDatabase.Create("sw_fk");
        var repo = new StopwatchPersistenceRepository(db.DbPath);

        Guid sessionId = Guid.NewGuid();
        var laps = new List<LapEntry>
        {
            new(1, 100, 100, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), false, false)
        };
        var session = new StopwatchSessionItem(sessionId, "Temp", new Dictionary<string, string>(), TimeSpan.FromSeconds(1), false, laps);
        repo.SaveSession(session, DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        repo.DeleteSession(sessionId);

        using var conn = DatabaseInitializer.OpenConnection(db.ConnectionString);
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM StopwatchLaps WHERE SessionId = @id;";
        cmd.Parameters.AddWithValue("@id", sessionId.ToString());
        long remaining = (long)cmd.ExecuteScalar()!;
        Assert.Equal(0, remaining);
    }
}
