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
}