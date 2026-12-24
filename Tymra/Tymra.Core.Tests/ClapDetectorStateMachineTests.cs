using System;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class ClapDetectorStateMachineTests
{
    private static readonly DateTime BaseTime = new(2026, 8, 17, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ProcessLevel_LowAmbientNoise_RemainsIdle()
    {
        var detector = new ClapDetectorStateMachine();

        for (int i = 0; i < 10; i++)
        {
            detector.ProcessLevel(0.002f, 0.30, BaseTime.AddMilliseconds(i * 10));
        }

        Assert.Equal(ClapState.Idle, detector.CurrentState);
    }

    [Fact]
    public void ProcessLevel_GradualDecayClapSequence_FiresOnClapDetected()
    {
        var detector = new ClapDetectorStateMachine();

        bool fired = false;
        detector.OnClapDetected += () => fired = true;

        // Baseline quiet
        detector.ProcessLevel(0.001f, 0.30, BaseTime);

        // 1. Idle -> Attack (Sharp spike to 0.80)
        detector.ProcessLevel(0.80f, 0.30, BaseTime.AddMilliseconds(10));
        Assert.Equal(ClapState.Attack, detector.CurrentState);

        // 2. Attack -> Decay (0.50 is < 0.80 * 0.8 = 0.64, but >= 0.80 * 0.30 = 0.24)
        detector.ProcessLevel(0.50f, 0.30, BaseTime.AddMilliseconds(20));
        Assert.Equal(ClapState.Decay, detector.CurrentState);

        // 3. Decay -> Settle (0.15 is < 0.80 * 0.30 = 0.24)
        detector.ProcessLevel(0.15f, 0.30, BaseTime.AddMilliseconds(30));
        Assert.Equal(ClapState.Settle, detector.CurrentState);

        // 4. Settle Window Passed (> 150ms) -> Clap Confirmed!
        detector.ProcessLevel(0.001f, 0.30, BaseTime.AddMilliseconds(200));

        Assert.True(fired);
        Assert.Equal(ClapState.Idle, detector.CurrentState);
    }

    [Fact]
    public void ProcessLevel_FastDecayFallthrough_AttackDirectlyToSettle_FiresOnClapDetected()
    {
        var detector = new ClapDetectorStateMachine();

        bool fired = false;
        detector.OnClapDetected += () => fired = true;

        detector.ProcessLevel(0.001f, 0.30, BaseTime);

        // Idle -> Attack
        detector.ProcessLevel(0.80f, 0.30, BaseTime.AddMilliseconds(10));
        Assert.Equal(ClapState.Attack, detector.CurrentState);

        // Single-frame fast decay: 0.15 < 0.80 * 0.30 (0.24) jumps straight to Settle
        detector.ProcessLevel(0.15f, 0.30, BaseTime.AddMilliseconds(20));
        Assert.Equal(ClapState.Settle, detector.CurrentState);

        // Settle completes
        detector.ProcessLevel(0.001f, 0.30, BaseTime.AddMilliseconds(180));
        Assert.True(fired);
        Assert.Equal(ClapState.Idle, detector.CurrentState);
    }

    [Fact]
    public void ProcessLevel_SustainedSpeech_FailsSettleCheck()
    {
        var detector = new ClapDetectorStateMachine();

        bool fired = false;
        detector.OnClapDetected += () => fired = true;

        detector.ProcessLevel(0.80f, 0.30, BaseTime);
        detector.ProcessLevel(0.50f, 0.30, BaseTime.AddMilliseconds(20)); // Decay
        detector.ProcessLevel(0.05f, 0.30, BaseTime.AddMilliseconds(30)); // Settle
        Assert.Equal(ClapState.Settle, detector.CurrentState);

        // Speech rebounds before SettleWindow completes
        detector.ProcessLevel(0.60f, 0.30, BaseTime.AddMilliseconds(50));

        Assert.False(fired);
        Assert.Equal(ClapState.Idle, detector.CurrentState);
    }

    [Fact]
    public void ProcessLevel_RisingAmbientNoise_AdaptsBackgroundLevelSmoothly()
    {
        var detector = new ClapDetectorStateMachine();
        float initialBg = detector.BackgroundLevel;

        // Ambient noise jumps to 0.10 (> 2 * initial 0.001) but stays below threshold 0.30
        for (int i = 0; i < 200; i++)
        {
            detector.ProcessLevel(0.10f, 0.30, BaseTime.AddMilliseconds(i * 10));
        }

        Assert.Equal(ClapState.Idle, detector.CurrentState);
        Assert.True(detector.BackgroundLevel > initialBg * 10f, $"BackgroundLevel failed to adapt upward: {detector.BackgroundLevel}");
        Assert.True(detector.BackgroundLevel > 0.05f);
    }

    [Fact]
    public void ProcessLevel_TimeoutCheckedBeforeLevel_PreventsFalseClapAndPreservesValidClap()
    {
        // Case A: Attack timeout checked BEFORE level drop -> does not advance to Decay/Settle
        var detector1 = new ClapDetectorStateMachine();
        detector1.ProcessLevel(0.80f, 0.30, BaseTime);
        Assert.Equal(ClapState.Attack, detector1.CurrentState);

        // 50ms > AttackMaxMs (40ms): even though level dropped to 0.05, timeout returns to Idle
        detector1.ProcessLevel(0.05f, 0.30, BaseTime.AddMilliseconds(50));
        Assert.Equal(ClapState.Idle, detector1.CurrentState);

        // Case B: Settle timeout checked BEFORE new loud frame -> valid clap STILL fires
        var detector2 = new ClapDetectorStateMachine();
        bool fired = false;
        detector2.OnClapDetected += () => fired = true;

        detector2.ProcessLevel(0.80f, 0.30, BaseTime);
        detector2.ProcessLevel(0.10f, 0.30, BaseTime.AddMilliseconds(10)); // Fast-decay -> Settle
        Assert.Equal(ClapState.Settle, detector2.CurrentState);

        // 200ms > SettleWindowMs (150ms): loud frame arrives after settle window already passed
        detector2.ProcessLevel(0.90f, 0.30, BaseTime.AddMilliseconds(210));
        Assert.True(fired);
        Assert.Equal(ClapState.Idle, detector2.CurrentState);
    }

    [Fact]
    public void ProcessLevel_NegativeNaNAndInfinity_HandledSafely()
    {
        var detector = new ClapDetectorStateMachine();
        float bgBefore = detector.BackgroundLevel;

        detector.ProcessLevel(float.NaN, 0.30, BaseTime);
        detector.ProcessLevel(float.PositiveInfinity, 0.30, BaseTime.AddMilliseconds(10));
        detector.ProcessLevel(0.80f, double.NaN, BaseTime.AddMilliseconds(20));
        detector.ProcessLevel(-0.5f, 0.30, BaseTime.AddMilliseconds(30));

        Assert.Equal(ClapState.Idle, detector.CurrentState);
        Assert.True(float.IsFinite(detector.BackgroundLevel));
        Assert.True(detector.BackgroundLevel >= 0.0005f);
        Assert.True(detector.BackgroundLevel <= bgBefore + 0.001f);
    }

    [Fact]
    public void ProcessLevel_BackwardClockJump_DoesNotFreezeCooldownOrStates()
    {
        var detector = new ClapDetectorStateMachine();
        int claps = 0;
        detector.OnClapDetected += () => claps++;

        // First clap
        detector.ProcessLevel(0.80f, 0.30, BaseTime);
        detector.ProcessLevel(0.10f, 0.30, BaseTime.AddMilliseconds(10));
        detector.ProcessLevel(0.01f, 0.30, BaseTime.AddMilliseconds(170));
        Assert.Equal(1, claps);

        // Wall clock jumps backward by 10 seconds -> should not freeze cooldown
        DateTime jumpedBack = BaseTime.AddSeconds(-10);
        detector.ProcessLevel(0.80f, 0.30, jumpedBack);
        Assert.Equal(ClapState.Attack, detector.CurrentState);

        // Backward jump inside Attack resets state entry timestamp instead of timing out
        detector.ProcessLevel(0.10f, 0.30, jumpedBack.AddSeconds(-5));
        Assert.Equal(ClapState.Settle, detector.CurrentState);

        detector.ProcessLevel(0.01f, 0.30, jumpedBack.AddSeconds(-5).AddMilliseconds(160));
        Assert.Equal(2, claps);
    }

    [Fact]
    public void RealWorldSensitivity_HigherSensitivityDetectsComfortableNormalClap()
    {
        double highSensThreshold = ClapDetectorStateMachine.CalculateLinearThresholdFromSensitivity(85.0);
        double lowSensThreshold = ClapDetectorStateMachine.CalculateLinearThresholdFromSensitivity(15.0);
        Assert.True(highSensThreshold < 0.03, $"Expected high sensitivity threshold < 0.03, got {highSensThreshold}");
        Assert.True(lowSensThreshold > 0.35, $"Expected low sensitivity threshold > 0.35, got {lowSensThreshold}");

        var sensitiveDetector = new ClapDetectorStateMachine();
        sensitiveDetector.ApplyRealWorldSensitivity(85.0);
        bool highFired = false;
        sensitiveDetector.OnClapDetected += () => highFired = true;

        var strictDetector = new ClapDetectorStateMachine();
        strictDetector.ApplyRealWorldSensitivity(15.0);
        bool lowFired = false;
        strictDetector.OnClapDetected += () => lowFired = true;

        // Ambient room floor around 0.010, followed by a comfortable normal clap peaking at 0.06 with mild reverb tail
        for (int i = 0; i < 20; i++)
        {
            sensitiveDetector.ProcessLevel(0.010f, highSensThreshold, BaseTime.AddMilliseconds(i * 10));
            strictDetector.ProcessLevel(0.010f, lowSensThreshold, BaseTime.AddMilliseconds(i * 10));
        }

        DateTime t0 = BaseTime.AddMilliseconds(300);
        sensitiveDetector.ProcessLevel(0.060f, highSensThreshold, t0);
        sensitiveDetector.ProcessLevel(0.038f, highSensThreshold, t0.AddMilliseconds(20)); // Decay
        sensitiveDetector.ProcessLevel(0.020f, highSensThreshold, t0.AddMilliseconds(50)); // Settle (< 0.55 * 0.06)
        sensitiveDetector.ProcessLevel(0.012f, highSensThreshold, t0.AddMilliseconds(150)); // Settle complete

        strictDetector.ProcessLevel(0.060f, lowSensThreshold, t0);
        strictDetector.ProcessLevel(0.038f, lowSensThreshold, t0.AddMilliseconds(20));
        strictDetector.ProcessLevel(0.020f, lowSensThreshold, t0.AddMilliseconds(50));
        strictDetector.ProcessLevel(0.012f, lowSensThreshold, t0.AddMilliseconds(150));

        Assert.True(highFired, "Normal clap should trigger at 85% sensitivity.");
        Assert.False(lowFired, "Normal soft clap should NOT trigger at 15% sensitivity.");
    }
}
