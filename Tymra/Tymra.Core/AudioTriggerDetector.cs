using System;

namespace Tymra.Core;

public class AudioTriggerDetector
{
    private readonly object _lock = new();
    private long _lastTriggerTicks;
    private readonly long _cooldownTicks;

    public bool IsListening { get; private set; }
    public float PeakThreshold { get; set; }

    public event Action? OnPeakTriggered;

    public AudioTriggerDetector(float peakThreshold = 0.75f, int cooldownMs = 500)
    {
        PeakThreshold = Math.Clamp(peakThreshold, 0.05f, 1.0f);
        _cooldownTicks = cooldownMs * TimeSpan.TicksPerMillisecond;
    }

    public void StartListening()
    {
        lock (_lock)
        {
            IsListening = true;
            _lastTriggerTicks = 0;
        }
    }

    public void StopListening()
    {
        lock (_lock)
        {
            IsListening = false;
        }
    }

    public bool ProcessSamplePeak(float peakLevel, long currentTicks = 0)
    {
        Action? handler = null;
        lock (_lock)
        {
            if (!IsListening) return false;
            if (peakLevel >= PeakThreshold)
            {
                long now = currentTicks > 0 ? currentTicks : MonotonicClock.GetTimestampTicks();
                long elapsedTicks = now - _lastTriggerTicks;
                if (_lastTriggerTicks == 0 || elapsedTicks >= _cooldownTicks)
                {
                    _lastTriggerTicks = now;
                    handler = OnPeakTriggered;
                }
            }
        }
        handler?.Invoke();
        return handler != null;
    }
}