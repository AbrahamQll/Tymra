using System;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class ClapDetectorStateMachineTests
{
    [Fact]
    public void ProcessLevel_LowAmbientNoise_RemainsIdle()
    {
        var detector = new ClapDetectorStateMachine();
        DateTime now = DateTime.Now;

        for (int i = 0; i < 10; i++)
        {
            detector.ProcessLevel(0.002f, 0.30, now.AddMilliseconds(i * 10));
        }

        Assert.Equal(ClapState.Idle, detector.CurrentState);
    }

    [Fact]
    public void ProcessLevel_FullClapSequence_FiresOnClapDetected()
    {
        var detector = new ClapDetectorStateMachine();
        DateTime baseTime = new DateTime(2026, 8, 17, 12, 0, 0);

        bool fired = false;
        detector.OnClapDetected += () => fired = true;

        // Baseline quiet
        detector.ProcessLevel(0.001f, 0.30, baseTime);

        // 1. Idle -> Attack (Sharp spike to 0.80)
        detector.ProcessLevel(0.80f, 0.30, baseTime.AddMilliseconds(10));
        Assert.Equal(ClapState.Attack, detector.CurrentState);

        // 2. Attack -> Decay (Level drops quickly to 0.20)
        detector.ProcessLevel(0.20f, 0.30, baseTime.AddMilliseconds(20));
        Assert.Equal(ClapState.Decay, detector.CurrentState);

        // 3. Decay -> Settle (Level drops below DecayRatio)
        detector.ProcessLevel(0.05f, 0.30, baseTime.AddMilliseconds(30));
        Assert.Equal(ClapState.Settle, detector.CurrentState);

        // 4. Settle Window Passed -> Clap Confirmed!
        detector.ProcessLevel(0.001f, 0.30, baseTime.AddMilliseconds(200));

        Assert.True(fired);
        Assert.Equal(ClapState.Idle, detector.CurrentState);
    }

    [Fact]
    public void ProcessLevel_SustainedSpeech_FailsSettleCheck()
    {
        var detector = new ClapDetectorStateMachine();
        DateTime baseTime = new DateTime(2026, 8, 17, 12, 0, 0);

        bool fired = false;
        detector.OnClapDetected += () => fired = true;

        // Spike onset
        detector.ProcessLevel(0.80f, 0.30, baseTime);
        detector.ProcessLevel(0.20f, 0.30, baseTime.AddMilliseconds(20)); // Decay
        detector.ProcessLevel(0.05f, 0.30, baseTime.AddMilliseconds(30)); // Settle

        // Speech rebounds immediately before SettleWindow completes
        detector.ProcessLevel(0.60f, 0.30, baseTime.AddMilliseconds(50));

        Assert.False(fired);
        Assert.Equal(ClapState.Idle, detector.CurrentState);
    }
}