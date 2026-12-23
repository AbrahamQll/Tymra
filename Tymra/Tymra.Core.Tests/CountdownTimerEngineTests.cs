using System;
using System.Threading;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class CountdownTimerEngineTests
{
    [Fact]
    public void SetWorkflowChain_LinksTimersInCascade()
    {
        var engine = new CountdownTimerEngine();
        Guid t1 = engine.CreateTimer("Step 1: Prep", TimeSpan.FromMinutes(10));
        Guid t2 = engine.CreateTimer("Step 2: Cook", TimeSpan.FromMinutes(20));

        engine.SetWorkflowChain(t1, t2, earlyAdjustmentSec: -30);

        var item1 = engine.GetTimer(t1);
        Assert.NotNull(item1);
        Assert.Equal(t2, item1.NextTimerId);
        Assert.Equal(-30, item1.EarlyAdjustmentSeconds);
    }

    [Fact]
    public void CompleteEarly_AppliesAdjustmentAndTriggersNextTimer()
    {
        var engine = new CountdownTimerEngine();
        Guid t1 = engine.CreateTimer("Step 1", TimeSpan.FromMinutes(5));
        Guid t2 = engine.CreateTimer("Step 2: Rest", TimeSpan.FromSeconds(60));

        engine.SetWorkflowChain(t1, t2, earlyAdjustmentSec: -20, autoStartNext: true);
        engine.StartTimer(t1);

        // Complete Step 1 early
        var nextTimer = engine.CompleteEarly(t1);

        Assert.NotNull(nextTimer);
        Assert.Equal(t2, nextTimer.Id);
        Assert.Equal(TimeSpan.FromSeconds(40), nextTimer.InitialDuration); // 60s - 20s = 40s
        Assert.True(nextTimer.IsRunning);
    }

    [Fact]
    public void RestoreTimer_ClearedZeroDuration_DoesNotMarkExpired()
    {
        var engine = new CountdownTimerEngine();
        Guid id = Guid.NewGuid();

        engine.RestoreTimer(id, "Cleared", TimeSpan.Zero, TimeSpan.Zero, isRunning: false, "Alert_01");
        var item = engine.GetTimer(id);

        Assert.NotNull(item);
        Assert.False(item.IsExpired);
        Assert.False(item.IsRunning);
    }
}