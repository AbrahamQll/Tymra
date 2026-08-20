using System;
using System.Threading;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class StopwatchEngineTests
{
    [Fact]
    public void StartAndGetElapsed_IncrementsCorrectly()
    {
        var engine = new StopwatchEngine();
        Assert.False(engine.IsRunning);

        engine.Start();
        Assert.True(engine.IsRunning);

        Thread.Sleep(50);
        TimeSpan elapsed = engine.GetElapsedTotal();

        Assert.True(elapsed.TotalMilliseconds >= 35);
    }

    [Fact]
    public void Pause_RetainsAccumulatedTicks()
    {
        var engine = new StopwatchEngine();
        engine.Start();
        Thread.Sleep(40);
        engine.Pause();

        Assert.False(engine.IsRunning);
        TimeSpan elapsedAfterPause = engine.GetElapsedTotal();

        Thread.Sleep(40);
        TimeSpan elapsedAfterIdle = engine.GetElapsedTotal();

        // Duration should not accumulate while paused
        Assert.Equal(elapsedAfterPause.TotalMilliseconds, elapsedAfterIdle.TotalMilliseconds, precision: 1);
    }

    [Fact]
    public void Reset_ClearsAllStateAndLaps()
    {
        var engine = new StopwatchEngine();
        engine.Start();
        Thread.Sleep(30);
        engine.RecordLap();
        engine.Reset();

        Assert.False(engine.IsRunning);
        Assert.Equal(TimeSpan.Zero, engine.GetElapsedTotal());
        Assert.Empty(engine.GetLaps());
    }

    [Fact]
    public void RecordLap_SingleLap_NotMarkedFastestOrSlowest()
    {
        var engine = new StopwatchEngine();
        engine.Start();
        Thread.Sleep(20);
        var lap = engine.RecordLap();

        Assert.NotNull(lap);
        Assert.Equal(1, lap.LapNumber);
        Assert.False(lap.IsFastest);
        Assert.False(lap.IsSlowest);
    }

    [Fact]
    public void RecordLap_MultipleLaps_CorrectlyIdentifiesFastestAndSlowest()
    {
        var engine = new StopwatchEngine();
        engine.Start();

        // Lap 1: 100ms
        Thread.Sleep(100);
        engine.RecordLap();

        // Lap 2: 20ms (Fastest)
        Thread.Sleep(20);
        engine.RecordLap();

        // Lap 3: 200ms (Slowest)
        Thread.Sleep(200);
        engine.RecordLap();

        var laps = engine.GetLaps();
        Assert.Equal(3, laps.Count);

        Assert.False(laps[0].IsFastest);
        Assert.False(laps[0].IsSlowest);

        Assert.True(laps[1].IsFastest, "Lap 2 should be fastest");
        Assert.False(laps[1].IsSlowest);

        Assert.False(laps[2].IsFastest);
        Assert.True(laps[2].IsSlowest, "Lap 3 should be slowest");
    }

    [Fact]
    public void RecordLap_RapidLaps_HandlesNearZeroIntervals()
    {
        var engine = new StopwatchEngine();
        engine.Start();

        for (int i = 0; i < 50; i++)
        {
            engine.RecordLap();
        }

        var laps = engine.GetLaps();
        Assert.Equal(50, laps.Count);
        Assert.Equal(50, laps[^1].LapNumber);
    }

    [Fact]
    public void RecordLap_UnstartedEngine_ReturnsNull()
    {
        var engine = new StopwatchEngine();
        var lap = engine.RecordLap();

        Assert.Null(lap);
    }
}