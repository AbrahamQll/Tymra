using System;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class AudioTriggerDetectorTests
{
    [Fact]
    public void ProcessSamplePeak_BelowThreshold_DoesNotTrigger()
    {
        var detector = new AudioTriggerDetector(peakThreshold: 0.8f);
        detector.StartListening();

        bool triggered = false;
        detector.OnPeakTriggered += () => triggered = true;

        bool result = detector.ProcessSamplePeak(0.5f, 100000);
        Assert.False(result);
        Assert.False(triggered);
    }

    [Fact]
    public void ProcessSamplePeak_AboveThreshold_TriggersEvent()
    {
        var detector = new AudioTriggerDetector(peakThreshold: 0.7f);
        detector.StartListening();

        bool triggered = false;
        detector.OnPeakTriggered += () => triggered = true;

        bool result = detector.ProcessSamplePeak(0.85f, 100000);
        Assert.True(result);
        Assert.True(triggered);
    }

    [Fact]
    public void ProcessSamplePeak_WithinCooldown_DebouncesTrigger()
    {
        var detector = new AudioTriggerDetector(peakThreshold: 0.7f, cooldownMs: 500);
        detector.StartListening();

        int triggerCount = 0;
        detector.OnPeakTriggered += () => triggerCount++;

        long startTicks = 10_000_000;
        detector.ProcessSamplePeak(0.9f, startTicks); // 1st clap
        detector.ProcessSamplePeak(0.9f, startTicks + (200 * TimeSpan.TicksPerMillisecond)); // 200ms later (in cooldown)

        Assert.Equal(1, triggerCount);
    }

    [Fact]
    public void ProcessSamplePeak_AfterCooldown_TriggersAgain()
    {
        var detector = new AudioTriggerDetector(peakThreshold: 0.7f, cooldownMs: 500);
        detector.StartListening();

        int triggerCount = 0;
        detector.OnPeakTriggered += () => triggerCount++;

        long startTicks = 10_000_000;
        detector.ProcessSamplePeak(0.9f, startTicks); // 1st clap
        detector.ProcessSamplePeak(0.9f, startTicks + (600 * TimeSpan.TicksPerMillisecond)); // 600ms later (cooldown passed)

        Assert.Equal(2, triggerCount);
    }

    [Fact]
    public void StopListening_IgnoresPeaks()
    {
        var detector = new AudioTriggerDetector(peakThreshold: 0.5f);
        detector.StartListening();
        detector.StopListening();

        bool result = detector.ProcessSamplePeak(0.9f, 10000);
        Assert.False(result);
    }
}