using System;
using System.Collections.Generic;
using System.Linq;

namespace Tymra.Core;

public record StopwatchAlertRule(
    Guid Id,
    string Label,
    TimeSpan Interval,
    bool IsRelativeToLastAlert = false,
    bool IsRepeating = false,
    string SoundName = "Alert_01",
    bool IsEnabled = true
);

public record TriggeredStopwatchAlert(
    Guid StopwatchId,
    string StopwatchName,
    Guid RuleId,
    string Label,
    string SoundName,
    TimeSpan TriggerElapsed,
    TimeSpan ActualElapsed
);

public record StopwatchSessionItem(
    Guid Id,
    string Name,
    Dictionary<string, string> Metadata,
    TimeSpan TotalElapsed,
    bool IsRunning,
    IReadOnlyList<LapEntry> Laps,
    IReadOnlyList<StopwatchAlertRule>? AlertRules = null
);

public class MultiStopwatchEngine
{
    private class ManagedStopwatch
    {
        public Guid Id { get; }
        public string Name { get; set; }
        public Dictionary<string, string> Metadata { get; } = new();
        public StopwatchEngine Engine { get; } = new();
        public List<StopwatchAlertRule> AlertRules { get; } = new();
        public HashSet<Guid> FiredOneShotRules { get; } = new();
        public Dictionary<Guid, TimeSpan> NextTriggerByRuleId { get; } = new();
        public TimeSpan LastAlertElapsed { get; set; } = TimeSpan.Zero;

        public ManagedStopwatch(Guid id, string name)
        {
            Id = id;
            Name = string.IsNullOrWhiteSpace(name) ? "Stopwatch" : name.Trim();
        }
    }

    private readonly Dictionary<Guid, ManagedStopwatch> _instances = new();
    private readonly object _lock = new();

    public Guid CreateStopwatch(string name)
    {
        lock (_lock)
        {
            var id = Guid.NewGuid();
            var sw = new ManagedStopwatch(id, name);
            _instances[sw.Id] = sw;
            return sw.Id;
        }
    }

    public void RestoreStopwatchSession(
        Guid id,
        string name,
        TimeSpan totalElapsed,
        bool isRunning,
        List<LapEntry>? laps,
        IReadOnlyDictionary<string, string>? metadata = null,
        IEnumerable<StopwatchAlertRule>? alertRules = null)
    {
        lock (_lock)
        {
            var sw = new ManagedStopwatch(id, name);
            if (metadata != null)
            {
                foreach (var kvp in metadata)
                {
                    if (!string.IsNullOrWhiteSpace(kvp.Key))
                    {
                        sw.Metadata[kvp.Key.Trim()] = kvp.Value ?? "";
                    }
                }
            }

            sw.Engine.RestoreState(totalElapsed, isRunning, laps);

            if (alertRules != null)
            {
                TimeSpan currentElapsed = sw.Engine.GetElapsedTotal();
                foreach (var rule in alertRules)
                {
                    if (rule == null) continue;
                    var normalized = NormalizeRule(rule);
                    sw.AlertRules.Add(normalized);
                }

                InitializeAlertScheduleLocked(sw, currentElapsed, markPastAsFired: true);
            }

            _instances[id] = sw;
        }
    }

    public void RemoveStopwatch(Guid id)
    {
        lock (_lock)
        {
            if (_instances.TryGetValue(id, out var sw))
            {
                sw.Engine.Reset();
                _instances.Remove(id);
            }
        }
    }

    public void Start(Guid id)
    {
        lock (_lock)
        {
            if (_instances.TryGetValue(id, out var sw))
            {
                sw.Engine.Start();
            }
        }
    }

    public void Pause(Guid id)
    {
        lock (_lock)
        {
            if (_instances.TryGetValue(id, out var sw))
            {
                sw.Engine.Pause();
            }
        }
    }

    public void Reset(Guid id)
    {
        lock (_lock)
        {
            if (_instances.TryGetValue(id, out var sw))
            {
                sw.Engine.Reset();
                sw.FiredOneShotRules.Clear();
                sw.NextTriggerByRuleId.Clear();
                sw.LastAlertElapsed = TimeSpan.Zero;
                InitializeAlertScheduleLocked(sw, TimeSpan.Zero, markPastAsFired: false);
            }
        }
    }

    public LapEntry? RecordLap(Guid id)
    {
        lock (_lock)
        {
            if (_instances.TryGetValue(id, out var sw))
            {
                return sw.Engine.RecordLap();
            }
            return null;
        }
    }

    public void SetName(Guid id, string name)
    {
        lock (_lock)
        {
            if (_instances.TryGetValue(id, out var sw) && !string.IsNullOrWhiteSpace(name))
            {
                sw.Name = name.Trim();
            }
        }
    }

    public void SetMetadata(Guid id, string key, string value)
    {
        lock (_lock)
        {
            if (_instances.TryGetValue(id, out var sw) && !string.IsNullOrWhiteSpace(key))
            {
                sw.Metadata[key.Trim()] = value ?? "";
            }
        }
    }

    public Guid AddAlertRule(Guid stopwatchId, StopwatchAlertRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        lock (_lock)
        {
            if (!_instances.TryGetValue(stopwatchId, out var sw)) return Guid.Empty;

            var normalized = NormalizeRule(rule.Id == Guid.Empty ? rule with { Id = Guid.NewGuid() } : rule);
            sw.AlertRules.Add(normalized);
            ScheduleSingleRuleLocked(sw, normalized, sw.Engine.GetElapsedTotal(), markPastAsFired: true);
            return normalized.Id;
        }
    }

    public void UpdateAlertRule(Guid stopwatchId, StopwatchAlertRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);

        lock (_lock)
        {
            if (!_instances.TryGetValue(stopwatchId, out var sw)) return;

            int idx = sw.AlertRules.FindIndex(r => r.Id == rule.Id);
            if (idx < 0) return;

            var normalized = NormalizeRule(rule);
            sw.AlertRules[idx] = normalized;
            sw.FiredOneShotRules.Remove(normalized.Id);
            sw.NextTriggerByRuleId.Remove(normalized.Id);
            ScheduleSingleRuleLocked(sw, normalized, sw.Engine.GetElapsedTotal(), markPastAsFired: true);
        }
    }

    public void RemoveAlertRule(Guid stopwatchId, Guid ruleId)
    {
        lock (_lock)
        {
            if (!_instances.TryGetValue(stopwatchId, out var sw)) return;

            sw.AlertRules.RemoveAll(r => r.Id == ruleId);
            sw.FiredOneShotRules.Remove(ruleId);
            sw.NextTriggerByRuleId.Remove(ruleId);
        }
    }

    public void SetAlertRules(Guid stopwatchId, IEnumerable<StopwatchAlertRule> rules)
    {
        ArgumentNullException.ThrowIfNull(rules);

        lock (_lock)
        {
            if (!_instances.TryGetValue(stopwatchId, out var sw)) return;

            sw.AlertRules.Clear();
            sw.FiredOneShotRules.Clear();
            sw.NextTriggerByRuleId.Clear();

            foreach (var r in rules)
            {
                if (r == null) continue;
                sw.AlertRules.Add(NormalizeRule(r));
            }

            InitializeAlertScheduleLocked(sw, sw.Engine.GetElapsedTotal(), markPastAsFired: true);
        }
    }

    public (TimeSpan? NextElapsed, string? NextLabel) GetNextAlert(Guid stopwatchId)
    {
        lock (_lock)
        {
            if (!_instances.TryGetValue(stopwatchId, out var sw)) return (null, null);

            StopwatchAlertRule? earliestRule = null;
            TimeSpan earliest = TimeSpan.MaxValue;

            foreach (var rule in sw.AlertRules)
            {
                if (!rule.IsEnabled || rule.Interval <= TimeSpan.Zero) continue;
                if (!rule.IsRepeating && sw.FiredOneShotRules.Contains(rule.Id)) continue;

                if (sw.NextTriggerByRuleId.TryGetValue(rule.Id, out TimeSpan nextAt) && nextAt < earliest)
                {
                    earliest = nextAt;
                    earliestRule = rule;
                }
            }

            return earliestRule != null ? (earliest, earliestRule.Label) : (null, null);
        }
    }

    public IReadOnlyList<TriggeredStopwatchAlert> CheckAlerts(Guid stopwatchId)
    {
        lock (_lock)
        {
            if (!_instances.TryGetValue(stopwatchId, out var sw)) return Array.Empty<TriggeredStopwatchAlert>();
            return EvaluateAlertsLocked(sw, sw.Engine.GetElapsedTotal());
        }
    }

    public IReadOnlyList<TriggeredStopwatchAlert> CheckAlertsAtElapsed(Guid stopwatchId, TimeSpan elapsed)
    {
        lock (_lock)
        {
            if (!_instances.TryGetValue(stopwatchId, out var sw)) return Array.Empty<TriggeredStopwatchAlert>();
            return EvaluateAlertsLocked(sw, elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed);
        }
    }

    public IReadOnlyList<TriggeredStopwatchAlert> CheckAllAlerts()
    {
        lock (_lock)
        {
            var triggered = new List<TriggeredStopwatchAlert>();
            foreach (var sw in _instances.Values)
            {
                if (!sw.Engine.IsRunning || sw.AlertRules.Count == 0) continue;
                var hits = EvaluateAlertsLocked(sw, sw.Engine.GetElapsedTotal());
                if (hits.Count > 0) triggered.AddRange(hits);
            }
            return triggered;
        }
    }

    private static List<TriggeredStopwatchAlert> EvaluateAlertsLocked(ManagedStopwatch sw, TimeSpan currentElapsed)
    {
        var triggered = new List<TriggeredStopwatchAlert>();
        if (sw.AlertRules.Count == 0 || currentElapsed <= TimeSpan.Zero) return triggered;

        const int maxIterations = 256;
        int iterations = 0;

        while (iterations++ < maxIterations)
        {
            StopwatchAlertRule? dueRule = null;
            TimeSpan earliestTrigger = TimeSpan.MaxValue;

            foreach (var rule in sw.AlertRules)
            {
                if (!rule.IsEnabled || rule.Interval <= TimeSpan.Zero) continue;
                if (!rule.IsRepeating && sw.FiredOneShotRules.Contains(rule.Id)) continue;

                if (!sw.NextTriggerByRuleId.TryGetValue(rule.Id, out TimeSpan nextAt))
                {
                    nextAt = rule.IsRelativeToLastAlert ? sw.LastAlertElapsed + rule.Interval : rule.Interval;
                    sw.NextTriggerByRuleId[rule.Id] = nextAt;
                }

                if (nextAt <= currentElapsed && nextAt < earliestTrigger)
                {
                    earliestTrigger = nextAt;
                    dueRule = rule;
                }
            }

            if (dueRule == null) break;

            triggered.Add(new TriggeredStopwatchAlert(
                StopwatchId: sw.Id,
                StopwatchName: sw.Name,
                RuleId: dueRule.Id,
                Label: dueRule.Label,
                SoundName: dueRule.SoundName,
                TriggerElapsed: earliestTrigger,
                ActualElapsed: currentElapsed
            ));

            sw.LastAlertElapsed = earliestTrigger;

            if (!dueRule.IsRepeating)
            {
                sw.FiredOneShotRules.Add(dueRule.Id);
                sw.NextTriggerByRuleId.Remove(dueRule.Id);
            }
            else if (!dueRule.IsRelativeToLastAlert)
            {
                // Fixed repeating interval advances by whole multiples of Interval
                sw.NextTriggerByRuleId[dueRule.Id] = earliestTrigger + dueRule.Interval;
            }

            // Reschedule all active relative-to-last-alert rules from the new LastAlertElapsed anchor
            foreach (var other in sw.AlertRules)
            {
                if (!other.IsEnabled || !other.IsRelativeToLastAlert || other.Interval <= TimeSpan.Zero) continue;
                if (!other.IsRepeating && sw.FiredOneShotRules.Contains(other.Id)) continue;
                sw.NextTriggerByRuleId[other.Id] = sw.LastAlertElapsed + other.Interval;
            }
        }

        return triggered;
    }

    private static void InitializeAlertScheduleLocked(ManagedStopwatch sw, TimeSpan currentElapsed, bool markPastAsFired)
    {
        sw.FiredOneShotRules.Clear();
        sw.NextTriggerByRuleId.Clear();

        if (!markPastAsFired || currentElapsed <= TimeSpan.Zero)
        {
            sw.LastAlertElapsed = TimeSpan.Zero;
            foreach (var rule in sw.AlertRules)
            {
                ScheduleSingleRuleLocked(sw, rule, TimeSpan.Zero, markPastAsFired: false);
            }
            return;
        }

        // Fast-forward silently through already-elapsed triggers on restore so old alerts don't spam on startup
        sw.LastAlertElapsed = TimeSpan.Zero;
        foreach (var rule in sw.AlertRules)
        {
            if (rule.IsEnabled && rule.Interval > TimeSpan.Zero)
            {
                sw.NextTriggerByRuleId[rule.Id] = rule.Interval;
            }
        }

        _ = EvaluateAlertsLocked(sw, currentElapsed);
    }

    private static void ScheduleSingleRuleLocked(ManagedStopwatch sw, StopwatchAlertRule rule, TimeSpan currentElapsed, bool markPastAsFired)
    {
        if (!rule.IsEnabled || rule.Interval <= TimeSpan.Zero)
        {
            sw.NextTriggerByRuleId.Remove(rule.Id);
            return;
        }

        if (rule.IsRelativeToLastAlert)
        {
            TimeSpan anchor = sw.LastAlertElapsed;
            TimeSpan candidate = anchor + rule.Interval;
            if (markPastAsFired && candidate <= currentElapsed)
            {
                candidate = currentElapsed + rule.Interval;
            }
            sw.NextTriggerByRuleId[rule.Id] = candidate;
            return;
        }

        if (!rule.IsRepeating)
        {
            if (markPastAsFired && rule.Interval <= currentElapsed)
            {
                sw.FiredOneShotRules.Add(rule.Id);
                sw.NextTriggerByRuleId.Remove(rule.Id);
            }
            else
            {
                sw.NextTriggerByRuleId[rule.Id] = rule.Interval;
            }
            return;
        }

        // Fixed repeating interval
        TimeSpan next = rule.Interval;
        if (markPastAsFired && next <= currentElapsed)
        {
            long periods = (long)(currentElapsed.Ticks / rule.Interval.Ticks) + 1;
            long nextTicks = periods * rule.Interval.Ticks;
            next = nextTicks > 0 ? TimeSpan.FromTicks(nextTicks) : currentElapsed + rule.Interval;
        }
        sw.NextTriggerByRuleId[rule.Id] = next;
    }

    private static StopwatchAlertRule NormalizeRule(StopwatchAlertRule rule)
    {
        Guid id = rule.Id == Guid.Empty ? Guid.NewGuid() : rule.Id;
        TimeSpan interval = rule.Interval < TimeSpan.Zero ? TimeSpan.Zero : rule.Interval;
        string sound = string.IsNullOrWhiteSpace(rule.SoundName) ? "Alert_01" : rule.SoundName.Trim();
        string label = string.IsNullOrWhiteSpace(rule.Label)
            ? FormatDefaultRuleLabel(interval, rule.IsRelativeToLastAlert, rule.IsRepeating)
            : rule.Label.Trim();

        return rule with
        {
            Id = id,
            Label = label,
            Interval = interval,
            SoundName = sound
        };
    }

    private static string FormatDefaultRuleLabel(TimeSpan interval, bool isRelative, bool isRepeating)
    {
        string dur = interval.TotalHours >= 1
            ? $"{(int)interval.TotalHours}h {interval.Minutes}m" + (interval.Seconds > 0 ? $" {interval.Seconds}s" : "")
            : interval.TotalMinutes >= 1
                ? $"{interval.Minutes}m" + (interval.Seconds > 0 ? $" {interval.Seconds}s" : "")
                : $"{interval.Seconds}s";

        if (isRelative && isRepeating) return $"Every {dur} after last alert";
        if (isRelative) return $"+{dur} after last alert";
        if (isRepeating) return $"Every {dur}";
        return $"At {dur}";
    }

    public StopwatchSessionItem? GetStopwatch(Guid id)
    {
        lock (_lock)
        {
            if (!_instances.TryGetValue(id, out var sw)) return null;
            return ToItem(sw);
        }
    }

    public IReadOnlyList<StopwatchSessionItem> GetAllStopwatches()
    {
        lock (_lock)
        {
            var list = new List<StopwatchSessionItem>(_instances.Count);
            foreach (var sw in _instances.Values)
            {
                list.Add(ToItem(sw));
            }
            return list;
        }
    }

    private static StopwatchSessionItem ToItem(ManagedStopwatch sw)
    {
        return new StopwatchSessionItem(
            Id: sw.Id,
            Name: sw.Name,
            Metadata: new Dictionary<string, string>(sw.Metadata),
            TotalElapsed: sw.Engine.GetElapsedTotal(),
            IsRunning: sw.Engine.IsRunning,
            Laps: sw.Engine.GetLaps(),
            AlertRules: sw.AlertRules.ToList()
        );
    }
}