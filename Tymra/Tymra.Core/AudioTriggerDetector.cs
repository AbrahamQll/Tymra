using System;
using System.Diagnostics;

namespace Tymra.Core;

public class AudioTriggerDetector
{
    private readonly object _lock = new();
    private bool _hasTriggered;
    private long _lastTriggerTicks;
    private readonly long _cooldownTicks;
    private bool _isListening;
    private float _peakThreshold;

    public bool IsListening
    {
        get
        {
            lock (_lock)
            {
                return _isListening;
            }
        }
    }

    public float PeakThreshold
    {
        get
        {
            lock (_lock)
            {
                return _peakThreshold;
            }
        }
        set
        {
            lock (_lock)
            {
                _peakThreshold = float.IsNaN(value) ? 0.75f : Math.Clamp(value, 0.05f, 1.0f);
            }
        }
    }

    public event Action? OnPeakTriggered;

    public AudioTriggerDetector(float peakThreshold = 0.75f, int cooldownMs = 500)
    {
        _peakThreshold = float.IsNaN(peakThreshold) ? 0.75f : Math.Clamp(peakThreshold, 0.05f, 1.0f);
        int clampedCooldownMs = Math.Max(0, cooldownMs);
        _cooldownTicks = (long)Math.Round(clampedCooldownMs * (Stopwatch.Frequency / 1000.0));
    }

    public void StartListening()
    {
        lock (_lock)
        {
            _isListening = true;
            _hasTriggered = false;
            _lastTriggerTicks = 0;
        }
    }

    public void StopListening()
    {
        lock (_lock)
        {
            _isListening = false;
        }
    }

    public bool ProcessSamplePeak(float peakLevel, long? currentTicks = null)
    {
        bool triggered = false;
        Action? handler = null;

        lock (_lock)
        {
            if (!_isListening || float.IsNaN(peakLevel)) return false;

            if (peakLevel >= _peakThreshold)
            {
                long now = currentTicks ?? MonotonicClock.GetTimestampTicks();
                if (!_hasTriggered || ((Int128)now - (Int128)_lastTriggerTicks) >= _cooldownTicks)
                {
                    _hasTriggered = true;
                    _lastTriggerTicks = now;
                    triggered = true;
                    handler = OnPeakTriggered;
                }
            }
        }

        if (triggered)
        {
            handler?.Invoke();
        }

        return triggered;
    }
}
