using System;
using System.Collections.Generic;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class MultiStopwatchEngineTests
{
    [Fact]
    public void RestoreStopwatchSession_RestoresElapsedDurationLapsAndMetadata()
    {
        var manager = new MultiStopwatchEngine();
        Guid id = Guid.NewGuid();

        var laps = new List<LapEntry>
        {
            new(1, 600000000, 600000000, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), false, false)
        };
        var metadata = new Dictionary<string, string>
        {
            ["  Venue  "] = "Track A",
            ["Surface"] = "Synthetic"
        };

        manager.RestoreStopwatchSession(id, "  Restored Runner  ", TimeSpan.FromMinutes(5), isRunning: true, laps, metadata);

        var sw = manager.GetStopwatch(id);
        Assert.NotNull(sw);
        Assert.Equal("Restored Runner", sw.Name);
        Assert.True(sw.IsRunning);
        Assert.True(sw.TotalElapsed.TotalMinutes >= 5.0);
        Assert.Single(sw.Laps);
        Assert.Equal("Track A", sw.Metadata["Venue"]);
        Assert.Equal("Synthetic", sw.Metadata["Surface"]);
    }

    [Fact]
    public void CreateSetNameSetMetadataAndLifecycle_WorkDeterministically()
    {
        var manager = new MultiStopwatchEngine();
        Guid id1 = manager.CreateStopwatch("  Sprint A  ");
        Guid id2 = manager.CreateStopwatch("   ");

        Assert.Equal("Sprint A", manager.GetStopwatch(id1)!.Name);
        Assert.Equal("Stopwatch", manager.GetStopwatch(id2)!.Name);

        manager.SetName(id1, "  Finals  ");
        manager.SetMetadata(id1, " Lane ", "4");
        manager.Start(id1);
        var lap = manager.RecordLap(id1);
        Assert.NotNull(lap);

        manager.Pause(id1);
        var item = manager.GetStopwatch(id1)!;
        Assert.Equal("Finals", item.Name);
        Assert.Equal("4", item.Metadata["Lane"]);
        Assert.False(item.IsRunning);
        Assert.Single(item.Laps);

        manager.Reset(id1);
        Assert.Empty(manager.GetStopwatch(id1)!.Laps);

        manager.RemoveStopwatch(id2);
        Assert.Single(manager.GetAllStopwatches());
        Assert.Null(manager.GetStopwatch(id2));
    }

    [Fact]
    public void StopwatchAlerts_FixedMilestonesAndRelativeRepeatingFromLastAlert_FireInExactSequence()
    {
        var manager = new MultiStopwatchEngine();
        Guid id = manager.CreateStopwatch("Event Timer");

        // Fixed milestones at 10m and 18m + repeating reminder 20m after the last time reminded
        manager.AddAlertRule(id, new StopwatchAlertRule(Guid.NewGuid(), "10m Check", TimeSpan.FromMinutes(10), IsRelativeToLastAlert: false, IsRepeating: false, SoundName: "Alert_01"));
        manager.AddAlertRule(id, new StopwatchAlertRule(Guid.NewGuid(), "18m Check", TimeSpan.FromMinutes(18), IsRelativeToLastAlert: false, IsRepeating: false, SoundName: "Alert_02"));
        manager.AddAlertRule(id, new StopwatchAlertRule(Guid.NewGuid(), "Every 20m After Last", TimeSpan.FromMinutes(20), IsRelativeToLastAlert: true, IsRepeating: true, SoundName: "Alert_03"));

        // At 9:59 -> nothing yet
        Assert.Empty(manager.CheckAlertsAtElapsed(id, TimeSpan.FromMinutes(9.9)));

        // At 10:00 -> fires 10m Check; relative rule shifts from 20m -> 30m
        var at10 = manager.CheckAlertsAtElapsed(id, TimeSpan.FromMinutes(10));
        Assert.Single(at10);
        Assert.Equal("10m Check", at10[0].Label);
        Assert.Equal(TimeSpan.FromMinutes(18), manager.GetNextAlert(id).NextElapsed);

        // At 18:00 -> fires 18m Check; relative rule shifts from 30m -> 38m!
        var at18 = manager.CheckAlertsAtElapsed(id, TimeSpan.FromMinutes(18));
        Assert.Single(at18);
        Assert.Equal("18m Check", at18[0].Label);
        Assert.Equal(TimeSpan.FromMinutes(38), manager.GetNextAlert(id).NextElapsed);

        // At 30:00 -> must NOT fire (shifted to 38m)
        Assert.Empty(manager.CheckAlertsAtElapsed(id, TimeSpan.FromMinutes(30)));

        // At 38:00 -> fires relative rule; next shifts to 58m
        var at38 = manager.CheckAlertsAtElapsed(id, TimeSpan.FromMinutes(38));
        Assert.Single(at38);
        Assert.Equal("Every 20m After Last", at38[0].Label);
        Assert.Equal(TimeSpan.FromMinutes(58), manager.GetNextAlert(id).NextElapsed);

        // At 58:00 -> fires again
        var at58 = manager.CheckAlertsAtElapsed(id, TimeSpan.FromMinutes(58));
        Assert.Single(at58);
        Assert.Equal(TimeSpan.FromMinutes(58), at58[0].TriggerElapsed);

        // Reset -> schedules restart cleanly from 10m
        manager.Reset(id);
        Assert.Equal(TimeSpan.FromMinutes(10), manager.GetNextAlert(id).NextElapsed);
    }
}