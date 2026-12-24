using System;
using System.Collections.Generic;

namespace Tymra.Core;

public record StopwatchSessionItem(
    Guid Id,
    string Name,
    Dictionary<string, string> Metadata,
    TimeSpan TotalElapsed,
    bool IsRunning,
    IReadOnlyList<LapEntry> Laps
);

public class MultiStopwatchEngine
{
    private class ManagedStopwatch
    {
        public Guid Id { get; }
        public string Name { get; set; }
        public Dictionary<string, string> Metadata { get; } = new();
        public StopwatchEngine Engine { get; } = new();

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

    public void RestoreStopwatchSession(Guid id, string name, TimeSpan totalElapsed, bool isRunning, List<LapEntry>? laps, IReadOnlyDictionary<string, string>? metadata = null)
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
            Laps: sw.Engine.GetLaps()
        );
    }
}