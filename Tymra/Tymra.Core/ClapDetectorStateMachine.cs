using System;

namespace Tymra.Core;

public enum ClapState
{
    Idle,
    Attack,
    Decay,
    Settle
}

public class ClapDetectorStateMachine
{
    private readonly object _lock = new();
    private ClapState _state = ClapState.Idle;
    private DateTime _stateEnteredAt;
    private float _transientPeak = 0f;
    private float _backgroundLevel = 0.001f;
    private DateTime _lastClapTime = DateTime.MinValue;

    public float OnsetRatio { get; set; } = 6.0f;
    public double AttackMaxMs { get; set; } = 40;
    public float DecayRatio { get; set; } = 0.30f;
    public double DecayMaxMs { get; set; } = 90;
    public double SettleWindowMs { get; set; } = 150;
    public float SettleRatio { get; set; } = 0.35f;

    /// <summary>
    /// Maps a user-facing 0-100% sensitivity slider (higher = easier to trigger with a light clap)
    /// onto a perceptual linear peak amplitude threshold matching a sqrt audio level meter.
    /// </summary>
    public static double CalculateLinearThresholdFromSensitivity(double sensitivityPercent)
    {
        double clamped = double.IsFinite(sensitivityPercent) ? Math.Clamp(sensitivityPercent, 0.0, 100.0) : 65.0;
        double normalized = (100.0 - clamped) / 100.0; // 0.0 = max sensitivity, 1.0 = min sensitivity
        // Perceptual curve: 100% -> ~0.008 (~9% meter), 65% -> ~0.062 (~25% meter), 0% -> ~0.558 (~75% meter)
        return 0.008 + Math.Pow(normalized, 2.2) * 0.55;
    }

    /// <summary>
    /// Returns the approximate visual meter percentage (0-100 on sqrt meter) at which a clap triggers.
    /// </summary>
    public static double CalculateMeterTriggerPercent(double sensitivityPercent)
    {
        double linear = CalculateLinearThresholdFromSensitivity(sensitivityPercent);
        return Math.Clamp(Math.Sqrt(linear) * 100.0, 0.0, 100.0);
    }

    /// <summary>
    /// Tunes onset ratio and room-reverb envelope tolerances for real-world microphones based on sensitivity (0-100%).
    /// </summary>
    public void ApplyRealWorldSensitivity(double sensitivityPercent)
    {
        double clamped = double.IsFinite(sensitivityPercent) ? Math.Clamp(sensitivityPercent, 0.0, 100.0) : 65.0;
        double normalized = (100.0 - clamped) / 100.0;

        lock (_lock)
        {
            // Higher sensitivity lowers the required spike-over-background ratio so normal claps trigger comfortably
            // even with mild room/USB-mic noise floors, while low sensitivity demands sharp loud claps.
            OnsetRatio = (float)(1.8 + normalized * 3.7); // 1.8x at 100%, ~3.1x at 65%, 5.5x at 0%
            AttackMaxMs = 80.0;
            DecayRatio = 0.55f;
            DecayMaxMs = 180.0;
            SettleWindowMs = 80.0;
            SettleRatio = 0.60f;
        }
    }

    public ClapState CurrentState
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
    }

    public float BackgroundLevel
    {
        get
        {
            lock (_lock)
            {
                return _backgroundLevel;
            }
        }
    }

    public event Action? OnClapDetected;

    public void ProcessLevel(float level, double threshold, DateTime now)
    {
        if (!float.IsFinite(level) || !double.IsFinite(threshold))
        {
            return;
        }

        if (level < 0f) level = 0f;

        Action? clapHandler = null;

        lock (_lock)
        {
            switch (_state)
            {
                case ClapState.Idle:
                {
                    bool cooldownOk;
                    if (_lastClapTime == DateTime.MinValue)
                    {
                        cooldownOk = true;
                    }
                    else
                    {
                        double sinceClapMs = (now - _lastClapTime).TotalMilliseconds;
                        if (sinceClapMs < 0)
                        {
                            // Backward wall-clock jump: reset reference instead of freezing cooldown
                            _lastClapTime = DateTime.MinValue;
                            cooldownOk = true;
                        }
                        else
                        {
                            cooldownOk = sinceClapMs > 300;
                        }
                    }

                    float onsetRatio = level / Math.Max(_backgroundLevel, 0.0005f);

                    if (cooldownOk && level >= threshold && onsetRatio >= OnsetRatio)
                    {
                        _state = ClapState.Attack;
                        _stateEnteredAt = now;
                        _transientPeak = level;
                    }
                    else
                    {
                        // Asymmetric EMA: faster downward/normal tracking (0.05), slow upward tracking (0.01)
                        // so sustained ambient noise increases adapt smoothly instead of freezing low forever.
                        float alpha = level <= _backgroundLevel * 2f ? 0.05f : 0.01f;
                        _backgroundLevel += (level - _backgroundLevel) * alpha;
                        if (_backgroundLevel < 0.0005f) _backgroundLevel = 0.0005f;
                    }
                    break;
                }

                case ClapState.Attack:
                {
                    double elapsedMs = GetSafeElapsedMs(_stateEnteredAt, now, out bool clockMovedBack);
                    if (clockMovedBack) _stateEnteredAt = now;

                    if (elapsedMs > AttackMaxMs)
                    {
                        _state = ClapState.Idle;
                    }
                    else if (level > _transientPeak)
                    {
                        _transientPeak = level;
                    }
                    else if (level < _transientPeak * DecayRatio)
                    {
                        // Single-frame fast-decay fallthrough directly to Settle
                        _state = ClapState.Settle;
                        _stateEnteredAt = now;
                    }
                    else if (level < _transientPeak * 0.8f)
                    {
                        _state = ClapState.Decay;
                        _stateEnteredAt = now;
                    }
                    break;
                }

                case ClapState.Decay:
                {
                    double elapsedMs = GetSafeElapsedMs(_stateEnteredAt, now, out bool clockMovedBack);
                    if (clockMovedBack) _stateEnteredAt = now;

                    if (elapsedMs > DecayMaxMs)
                    {
                        _state = ClapState.Idle;
                    }
                    else if (level < _transientPeak * DecayRatio)
                    {
                        _state = ClapState.Settle;
                        _stateEnteredAt = now;
                    }
                    break;
                }

                case ClapState.Settle:
                {
                    double elapsedMs = GetSafeElapsedMs(_stateEnteredAt, now, out bool clockMovedBack);
                    if (clockMovedBack) _stateEnteredAt = now;

                    if (elapsedMs > SettleWindowMs)
                    {
                        _lastClapTime = now;
                        _state = ClapState.Idle;
                        clapHandler = OnClapDetected;
                    }
                    else if (level > _transientPeak * SettleRatio)
                    {
                        _state = ClapState.Idle;
                    }
                    break;
                }
            }
        }

        clapHandler?.Invoke();
    }

    private static double GetSafeElapsedMs(DateTime enteredAt, DateTime now, out bool clockMovedBack)
    {
        double elapsedMs = (now - enteredAt).TotalMilliseconds;
        if (elapsedMs < 0)
        {
            clockMovedBack = true;
            return 0;
        }

        clockMovedBack = false;
        return elapsedMs;
    }
}
