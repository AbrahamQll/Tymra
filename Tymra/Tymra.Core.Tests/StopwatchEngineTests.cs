using System;
using System.Collections.Generic;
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

        Thread.Sleep(30);
        TimeSpan elapsed = engine.GetElapsedTotal();

        Assert.True(elapsed.TotalMilliseconds >= 15);
    }

    [Fact]
    public void Pause_RetainsExactAccumulatedTicks()
    {
        var engine = new StopwatchEngine();
        engine.Start();
        Thread.Sleep(25);
        engine.Pause();

        Assert.False(engine.IsRunning);
        TimeSpan elapsedAfterPause = engine.GetElapsedTotal();

        Thread.Sleep(30);
        TimeSpan elapsedAfterIdle = engine.GetElapsedTotal();

        // Paused stopwatch must remain identically frozen
        Assert.Equal(elapsedAfterPause, elapsedAfterIdle);
    }

    [Fact]
    public void Reset_ClearsAllStateAndLaps()
    {
        var engine = new StopwatchEngine();
        engine.Start();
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
        var lap = engine.RecordLap();

        Assert.NotNull(lap);
        Assert.Equal(1, lap.LapNumber);
        Assert.False(lap.IsFastest);
        Assert.False(lap.IsSlowest);
    }

    [Fact]
    public void RestoreState_MultipleLaps_DeterministicallyIdentifiesFastestAndSlowest()
    {
        var engine = new StopwatchEngine();
        var inputLaps = new List<LapEntry>
        {
            new(1, 0, 0, TimeSpan.FromSeconds(10.0), TimeSpan.FromSeconds(10.0), false, false),
            new(2, 0, 0, TimeSpan.FromSeconds(4.5), TimeSpan.FromSeconds(14.5), false, false),
            new(3, 0, 0, TimeSpan.FromSeconds(18.25), TimeSpan.FromSeconds(32.75), false, false)
        };

        engine.RestoreState(TimeSpan.FromSeconds(32.75), isRunning: false, inputLaps);

        var laps = engine.GetLaps();
        Assert.Equal(3, laps.Count);

        Assert.False(laps[0].IsFastest);
        Assert.False(laps[0].IsSlowest);

        Assert.True(laps[1].IsFastest);
        Assert.False(laps[1].IsSlowest);

        Assert.False(laps[2].IsFastest);
        Assert.True(laps[2].IsSlowest);

        Assert.Equal(32.75, engine.GetElapsedTotal().TotalSeconds, precision: 3);
    }

    [Fact]
    public void RestoreState_IdenticalLapDurations_MarksNeitherFastestNorSlowest()
    {
        var engine = new StopwatchEngine();
        var inputLaps = new List<LapEntry>
        {
            new(1, 0, 0, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5), false, false),
            new(2, 0, 0, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), false, false)
        };

        engine.RestoreState(TimeSpan.FromSeconds(10), isRunning: false, inputLaps);

        var laps = engine.GetLaps();
        Assert.Equal(2, laps.Count);
        Assert.All(laps, l =>
        {
            Assert.False(l.IsFastest);
            Assert.False(l.IsSlowest);
        });
    }

    [Fact]
    public void RestoreState_HandlesNullLapsAndNegativeValuesSafely()
    {
        var engine = new StopwatchEngine();
        engine.RestoreState(TimeSpan.FromSeconds(-10), isRunning: false, laps: null);
        Assert.Equal(TimeSpan.Zero, engine.GetElapsedTotal());
        Assert.Empty(engine.GetLaps());

        var negativeLaps = new List<LapEntry>
        {
            new(1, 0, 0, TimeSpan.FromSeconds(-5), TimeSpan.FromSeconds(-5), false, false),
            new(2, 0, 0, TimeSpan.FromSeconds(8), TimeSpan.FromSeconds(8), false, false)
        };

        // totalElapsed smaller than sum of laps must clamp up to sum of laps
        engine.RestoreState(TimeSpan.FromSeconds(2), isRunning: false, negativeLaps);
        Assert.Equal(8.0, engine.GetElapsedTotal().TotalSeconds, precision: 3);
        Assert.Equal(TimeSpan.Zero, engine.GetLaps()[0].LapDuration);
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
        Assert.Null(engine.RecordLap());
    }
}