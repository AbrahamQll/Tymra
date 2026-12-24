using System;
using System.Diagnostics;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class AudioTriggerDetectorTests
{
    private static long MsToStopwatchTicks(double ms) =>
        (long)Math.Round(ms * (Stopwatch.Frequency / 1000.0));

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
    public void ProcessSamplePeak_WithoutSubscribers_ReturnsTrueOnTriggerAndRespectsCooldown()
    {
        var detector = new AudioTriggerDetector(peakThreshold: 0.6f, cooldownMs: 500);
        detector.StartListening();

        long t0 = 5_000_000;
        Assert.True(detector.ProcessSamplePeak(0.8f, t0));
        Assert.False(detector.ProcessSamplePeak(0.8f, t0 + MsToStopwatchTicks(250)));
        Assert.True(detector.ProcessSamplePeak(0.8f, t0 + MsToStopwatchTicks(500)));
    }

    [Fact]
    public void ProcessSamplePeak_StopwatchFrequencyCooldown_DebouncesAndRetriggersAccurately()
    {
        var detector = new AudioTriggerDetector(peakThreshold: 0.7f, cooldownMs: 500);
        detector.StartListening();

        int triggerCount = 0;
        detector.OnPeakTriggered += () => triggerCount++;

        long startTicks = 10_000_000;
        Assert.True(detector.ProcessSamplePeak(0.9f, startTicks));
        Assert.False(detector.ProcessSamplePeak(0.9f, startTicks + MsToStopwatchTicks(490)));
        Assert.Equal(1, triggerCount);

        Assert.True(detector.ProcessSamplePeak(0.9f, startTicks + MsToStopwatchTicks(500)));
        Assert.Equal(2, triggerCount);
    }

    [Fact]
    public void PeakThreshold_SetterAndConstructor_ClampValuesAndHandleNaN()
    {
        var detector = new AudioTriggerDetector(peakThreshold: 0.01f, cooldownMs: -100);
        Assert.Equal(0.05f, detector.PeakThreshold);

        detector.PeakThreshold = 2.5f;
        Assert.Equal(1.0f, detector.PeakThreshold);

        detector.PeakThreshold = -0.5f;
        Assert.Equal(0.05f, detector.PeakThreshold);

        detector.PeakThreshold = float.NaN;
        Assert.Equal(0.75f, detector.PeakThreshold);

        // Negative cooldown clamped to 0 allows immediate re-trigger at same tick
        detector.StartListening();
        Assert.True(detector.ProcessSamplePeak(0.9f, 100));
        Assert.True(detector.ProcessSamplePeak(0.9f, 100));
    }

    [Fact]
    public void ProcessSamplePeak_ZeroAndNegativeCurrentTicks_AndNaNPeakHandledSafely()
    {
        var detector = new AudioTriggerDetector(peakThreshold: 0.5f, cooldownMs: 200);
        detector.StartListening();

        Assert.False(detector.ProcessSamplePeak(float.NaN, 0));
        Assert.True(detector.ProcessSamplePeak(0.8f, 0));
        Assert.False(detector.ProcessSamplePeak(0.8f, MsToStopwatchTicks(50)));
        Assert.True(detector.ProcessSamplePeak(0.8f, MsToStopwatchTicks(250)));

        detector.StartListening();
        Assert.True(detector.ProcessSamplePeak(0.8f, -1_000_000));
    }

    [Fact]
    public void StopListening_IgnoresPeaks()
    {
        var detector = new AudioTriggerDetector(peakThreshold: 0.5f);
        detector.StartListening();
        Assert.True(detector.IsListening);

        detector.StopListening();
        Assert.False(detector.IsListening);

        bool result = detector.ProcessSamplePeak(0.9f, 10000);
        Assert.False(result);
    }
}