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

    public ClapState CurrentState => _state;
    public float BackgroundLevel => _backgroundLevel;

    public event Action? OnClapDetected;

    public void ProcessLevel(float level, double threshold, DateTime now)
    {
        switch (_state)
        {
            case ClapState.Idle:
                if (level < _backgroundLevel * 2f)
                {
                    _backgroundLevel += (level - _backgroundLevel) * 0.05f;
                    if (_backgroundLevel < 0.0005f) _backgroundLevel = 0.0005f;
                }

                bool cooldownOk = (now - _lastClapTime).TotalMilliseconds > 300;
                float onsetRatio = level / Math.Max(_backgroundLevel, 0.0005f);

                if (cooldownOk && level >= threshold && onsetRatio >= OnsetRatio)
                {
                    _state = ClapState.Attack;
                    _stateEnteredAt = now;
                    _transientPeak = level;
                }
                break;

            case ClapState.Attack:
                if (level > _transientPeak) _transientPeak = level;

                if (level < _transientPeak * 0.8f)
                {
                    _state = ClapState.Decay;
                    _stateEnteredAt = now;
                }
                else if ((now - _stateEnteredAt).TotalMilliseconds > AttackMaxMs)
                {
                    _state = ClapState.Idle;
                }
                break;

            case ClapState.Decay:
                if (level < _transientPeak * DecayRatio)
                {
                    _state = ClapState.Settle;
                    _stateEnteredAt = now;
                }
                else if ((now - _stateEnteredAt).TotalMilliseconds > DecayMaxMs)
                {
                    _state = ClapState.Idle;
                }
                break;

            case ClapState.Settle:
                if (level > _transientPeak * SettleRatio)
                {
                    _state = ClapState.Idle;
                }
                else if ((now - _stateEnteredAt).TotalMilliseconds > SettleWindowMs)
                {
                    _lastClapTime = now;
                    _state = ClapState.Idle;
                    OnClapDetected?.Invoke();
                }
                break;
        }
    }
}