using System;
using System.Linq;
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

        engine.SetWorkflowChain(t1, t2, earlyAdjustmentSec: -30, autoStartNext: true);

        var item1 = engine.GetTimer(t1);
        Assert.NotNull(item1);
        Assert.Equal(t2, item1.NextTimerId);
        Assert.Equal(-30, item1.EarlyAdjustmentSeconds);
        Assert.True(item1.AutoStartNext);
    }

    [Fact]
    public void SetWorkflowChain_RejectsSelfChain()
    {
        var engine = new CountdownTimerEngine();
        Guid t1 = engine.CreateTimer("Self", TimeSpan.FromMinutes(5));

        engine.SetWorkflowChain(t1, t1, earlyAdjustmentSec: -10, autoStartNext: true);

        var item = engine.GetTimer(t1);
        Assert.NotNull(item);
        Assert.Null(item.NextTimerId);
    }

    [Fact]
    public void CompleteEarly_AppliesAdjustmentWithoutMutatingInitialDurationAndTriggersNextTimer()
    {
        var engine = new CountdownTimerEngine();
        Guid t1 = engine.CreateTimer("Step 1", TimeSpan.FromMinutes(5));
        Guid t2 = engine.CreateTimer("Step 2: Rest", TimeSpan.FromSeconds(60));

        engine.SetWorkflowChain(t1, t2, earlyAdjustmentSec: -20, autoStartNext: true);
        engine.StartTimer(t1);

        var nextTimer = engine.CompleteEarly(t1);

        Assert.NotNull(nextTimer);
        Assert.Equal(t2, nextTimer.Id);
        Assert.Equal(TimeSpan.FromSeconds(60), nextTimer.InitialDuration);
        Assert.True(nextTimer.RemainingDuration <= TimeSpan.FromSeconds(40));
        Assert.True(nextTimer.RemainingDuration > TimeSpan.FromSeconds(38));
        Assert.True(nextTimer.IsRunning);
        Assert.False(nextTimer.IsExpired);

        var firstTimer = engine.GetTimer(t1)!;
        Assert.False(firstTimer.IsRunning);
        Assert.True(firstTimer.IsExpired);
        Assert.Equal(TimeSpan.Zero, firstTimer.RemainingDuration);
    }

    [Fact]
    public void CompleteEarly_WhenAutoStartNextFalse_ResetsNextStateWithoutStarting()
    {
        var engine = new CountdownTimerEngine();
        Guid t1 = engine.CreateTimer("Step 1", TimeSpan.FromMinutes(5));
        Guid t2 = engine.CreateTimer("Step 2", TimeSpan.FromSeconds(60));

        // Put t2 in running state first to ensure stale IsRunning is cleared when AutoStartNext == false
        engine.StartTimer(t2);
        engine.SetWorkflowChain(t1, t2, earlyAdjustmentSec: -15, autoStartNext: false);
        engine.StartTimer(t1);

        var nextTimer = engine.CompleteEarly(t1);

        Assert.NotNull(nextTimer);
        Assert.Equal(TimeSpan.FromSeconds(60), nextTimer.InitialDuration);
        Assert.Equal(TimeSpan.FromSeconds(45), nextTimer.RemainingDuration);
        Assert.False(nextTimer.IsRunning);
        Assert.False(nextTimer.IsExpired);
    }

    [Fact]
    public void CompleteEarly_WhenAdjustmentReachesZero_DoesNotAutoStartNext()
    {
        var engine = new CountdownTimerEngine();
        Guid t1 = engine.CreateTimer("Step 1", TimeSpan.FromMinutes(5));
        Guid t2 = engine.CreateTimer("Step 2", TimeSpan.FromSeconds(30));

        engine.SetWorkflowChain(t1, t2, earlyAdjustmentSec: -60, autoStartNext: true);
        engine.StartTimer(t1);

        var nextTimer = engine.CompleteEarly(t1);

        Assert.NotNull(nextTimer);
        Assert.Equal(TimeSpan.FromSeconds(30), nextTimer.InitialDuration);
        Assert.Equal(TimeSpan.Zero, nextTimer.RemainingDuration);
        Assert.False(nextTimer.IsRunning);
        Assert.False(nextTimer.IsExpired);
    }

    [Fact]
    public void NaturalExpiration_TriggersChainedNextTimerWhenAutoStartEnabled()
    {
        var engine = new CountdownTimerEngine();
        Guid t1 = engine.CreateTimer("Quick Step", TimeSpan.FromMilliseconds(35));
        Guid t2 = engine.CreateTimer("Follow-Up", TimeSpan.FromMinutes(2));

        engine.SetWorkflowChain(t1, t2, earlyAdjustmentSec: 0, autoStartNext: true);
        engine.StartTimer(t1);

        Thread.Sleep(70);

        var all = engine.GetAllTimers();
        var item1 = all.Single(x => x.Id == t1);
        var item2 = all.Single(x => x.Id == t2);

        Assert.True(item1.IsExpired);
        Assert.False(item1.IsRunning);
        Assert.True(item2.IsRunning);
        Assert.False(item2.IsExpired);
    }

    [Fact]
    public void RestoreTimer_ClearedZeroDuration_DoesNotMarkExpired()
    {
        var engine = new CountdownTimerEngine();
        Guid idPaused = Guid.NewGuid();
        Guid idRunning = Guid.NewGuid();

        engine.RestoreTimer(idPaused, "Cleared Paused", TimeSpan.Zero, TimeSpan.Zero, isRunning: false, "Alert_01");
        engine.RestoreTimer(idRunning, "Cleared Running", TimeSpan.Zero, TimeSpan.Zero, isRunning: true, "Alert_01", backgroundDeltaSeconds: 5);

        var paused = engine.GetTimer(idPaused)!;
        var running = engine.GetTimer(idRunning)!;

        Assert.False(paused.IsExpired);
        Assert.False(paused.IsRunning);
        Assert.False(running.IsExpired);
        Assert.False(running.IsRunning);
    }

    [Fact]
    public void RestoreTimer_NegativeAndOverflowBackgroundDelta_HandledSafely()
    {
        var engine = new CountdownTimerEngine();
        Guid negDeltaId = Guid.NewGuid();
        Guid overflowId = Guid.NewGuid();
        Guid negRemId = Guid.NewGuid();

        engine.RestoreTimer(negDeltaId, "NegDelta", TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(45), isRunning: true, "Alert_01", backgroundDeltaSeconds: -500);
        engine.RestoreTimer(overflowId, "Overflow", TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(45), isRunning: true, "Alert_01", backgroundDeltaSeconds: long.MaxValue);
        engine.RestoreTimer(negRemId, "NegRem", TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(-20), isRunning: false, "   ");

        var negDelta = engine.GetTimer(negDeltaId)!;
        Assert.True(negDelta.IsRunning);
        Assert.True(negDelta.RemainingDuration <= TimeSpan.FromSeconds(45));
        Assert.True(negDelta.RemainingDuration <= negDelta.InitialDuration);

        var overflow = engine.GetTimer(overflowId)!;
        Assert.False(overflow.IsRunning);
        Assert.True(overflow.IsExpired);
        Assert.Equal(TimeSpan.Zero, overflow.RemainingDuration);

        var negRem = engine.GetTimer(negRemId)!;
        Assert.Equal(TimeSpan.Zero, negRem.RemainingDuration);
        Assert.True(negRem.IsExpired);
        Assert.Equal("Alert_01", negRem.SoundName);
    }

    [Fact]
    public void PauseResetDeleteAndMutators_MaintainConsistentState()
    {
        var engine = new CountdownTimerEngine();
        Guid t1 = engine.CreateTimer("  Focus  ", TimeSpan.FromSeconds(60), "  ");
        Guid t2 = engine.CreateTimer("Break", TimeSpan.FromDays(2000)); // Clamped to 999d

        Assert.Equal("Focus", engine.GetTimer(t1)!.Title);
        Assert.Equal("Alert_01", engine.GetTimer(t1)!.SoundName);
        Assert.Equal(TimeSpan.FromDays(999), engine.GetTimer(t2)!.InitialDuration);

        engine.SetWorkflowChain(t1, t2, earlyAdjustmentSec: 0, autoStartNext: true);
        engine.StartTimer(t1);
        Thread.Sleep(25);
        engine.PauseTimer(t1);

        var paused = engine.GetTimer(t1)!;
        Assert.False(paused.IsRunning);
        Assert.True(paused.RemainingDuration < TimeSpan.FromSeconds(60));
        Assert.True(paused.RemainingDuration > TimeSpan.FromSeconds(50));

        engine.ResetTimer(t1);
        var reset = engine.GetTimer(t1)!;
        Assert.Equal(TimeSpan.FromSeconds(60), reset.RemainingDuration);
        Assert.False(reset.IsExpired);

        engine.SetAutomation(t1, "script.ps1", "-arg 1");
        Assert.Equal("script.ps1", engine.GetTimer(t1)!.ExecutablePath);
        Assert.Equal("-arg 1", engine.GetTimer(t1)!.ExecutableArgs);

        // Deleting t2 clears t1's NextTimerId reference
        engine.DeleteTimer(t2);
        Assert.Null(engine.GetTimer(t2));
        Assert.Null(engine.GetTimer(t1)!.NextTimerId);
    }
}