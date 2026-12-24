using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace Tymra.Core;

public enum PipelineNodeStatus
{
    Idle,
    Running,
    Paused,
    Completed,
    Failed
}

public enum PipelineTriggerMode
{
    WaitForAll = 0,
    FirstInputContinue = 1,
    FirstInputRestart = 2
}

public record PipelineConnectionItem(
    Guid SourceNodeId,
    Guid TargetNodeId
);

public record PipelineNodeItem(
    Guid Id,
    string Title,
    TimeSpan TargetDuration,
    TimeSpan RemainingDuration,
    double ProgressPercentage,
    PipelineNodeStatus Status,
    double PositionX,
    double PositionY,
    IReadOnlyList<Guid> TargetNodeIds,
    IReadOnlyList<Guid> ParentNodeIds,
    string ExecutablePath,
    string ExecutableArgs,
    string SoundName,
    PipelineTriggerMode TriggerMode = PipelineTriggerMode.WaitForAll
);

public class PipelineEngine
{
    private static readonly TimeSpan MaxDuration = TimeSpan.FromDays(999);
    private const double MaxSimulationDeltaSeconds = 864_000_000_000.0; // 10,000,000 days (< TimeSpan.MaxValue)

    private class NodeState
    {
        public Guid Id { get; }
        public string Title { get; set; } = "Step";
        public TimeSpan TargetDuration { get; set; }
        public TimeSpan RemainingAtStart { get; set; }
        public long StartTicks { get; set; }
        public PipelineNodeStatus Status { get; set; } = PipelineNodeStatus.Idle;

        public double PositionX { get; set; } = 100;
        public double PositionY { get; set; } = 100;

        public List<Guid> TargetNodeIds { get; } = new();
        public List<Guid> ParentNodeIds { get; } = new();

        public string ExecutablePath { get; set; } = "";
        public string ExecutableArgs { get; set; } = "";
        public string SoundName { get; set; } = "Alert_01";
        public PipelineTriggerMode TriggerMode { get; set; } = PipelineTriggerMode.WaitForAll;

        public NodeState(Guid id, string title, TimeSpan duration, double posX, double posY, string soundName = "Alert_01")
        {
            Id = id;
            Title = string.IsNullOrWhiteSpace(title) ? "Step" : title.Trim();
            TargetDuration = ClampDuration(duration);
            RemainingAtStart = TargetDuration;
            PositionX = ClampPosition(posX);
            PositionY = ClampPosition(posY);
            SoundName = NormalizeSoundName(soundName);
        }
    }

    private readonly Dictionary<Guid, NodeState> _nodes = new();
    private readonly object _lock = new();

    public event Action<PipelineNodeItem>? OnNodeCompleted;

    private static TimeSpan ClampDuration(TimeSpan duration)
    {
        if (duration < TimeSpan.Zero) return TimeSpan.Zero;
        if (duration > MaxDuration) return MaxDuration;
        return duration;
    }

    private static double ClampPosition(double pos)
    {
        return double.IsFinite(pos) ? Math.Max(0.0, pos) : 0.0;
    }

    private static string NormalizeSoundName(string? soundName)
    {
        return string.IsNullOrWhiteSpace(soundName) ? "Alert_01" : soundName.Trim();
    }

    public Guid CreateNode(string title, TimeSpan duration, double posX = 100, double posY = 100, string soundName = "Alert_01", Guid? customId = null)
    {
        lock (_lock)
        {
            var id = customId ?? Guid.NewGuid();

            if (_nodes.ContainsKey(id))
            {
                // Clean up dangling references in other nodes before replacing this ID
                foreach (var other in _nodes.Values)
                {
                    other.TargetNodeIds.Remove(id);
                    other.ParentNodeIds.Remove(id);
                }
            }

            var node = new NodeState(id, title, duration, posX, posY, soundName);
            _nodes[node.Id] = node;
            return node.Id;
        }
    }

    public bool ConnectNodes(Guid sourceNodeId, Guid targetNodeId)
    {
        lock (_lock)
        {
            return TryConnectNodesLocked(sourceNodeId, targetNodeId);
        }
    }

    private bool TryConnectNodesLocked(Guid sourceNodeId, Guid targetNodeId)
    {
        if (sourceNodeId == targetNodeId) return false;
        if (!_nodes.TryGetValue(sourceNodeId, out var source) || !_nodes.TryGetValue(targetNodeId, out var target)) return false;

        if (WouldCreateCycle(sourceNodeId, targetNodeId))
        {
            return false;
        }

        if (!source.TargetNodeIds.Contains(targetNodeId))
        {
            source.TargetNodeIds.Add(targetNodeId);
        }
        if (!target.ParentNodeIds.Contains(sourceNodeId))
        {
            target.ParentNodeIds.Add(sourceNodeId);
        }

        return true;
    }

    public void DisconnectNodes(Guid sourceNodeId, Guid targetNodeId)
    {
        lock (_lock)
        {
            if (_nodes.TryGetValue(sourceNodeId, out var source))
            {
                source.TargetNodeIds.Remove(targetNodeId);
            }
            if (_nodes.TryGetValue(targetNodeId, out var target))
            {
                target.ParentNodeIds.Remove(sourceNodeId);
            }
        }
    }

    public void SetDuration(Guid nodeId, TimeSpan duration)
    {
        lock (_lock)
        {
            if (!_nodes.TryGetValue(nodeId, out var node)) return;

            duration = ClampDuration(duration);
            node.TargetDuration = duration;
            node.RemainingAtStart = duration;
            node.Status = PipelineNodeStatus.Idle;
            node.StartTicks = 0;
        }
    }

    public void SetTimerSound(Guid nodeId, string soundName)
    {
        lock (_lock)
        {
            if (_nodes.TryGetValue(nodeId, out var node))
            {
                node.SoundName = NormalizeSoundName(soundName);
            }
        }
    }

    public void SetPosition(Guid nodeId, double posX, double posY)
    {
        lock (_lock)
        {
            if (_nodes.TryGetValue(nodeId, out var node))
            {
                node.PositionX = ClampPosition(posX);
                node.PositionY = ClampPosition(posY);
            }
        }
    }

    public void SetTitle(Guid nodeId, string title)
    {
        lock (_lock)
        {
            if (_nodes.TryGetValue(nodeId, out var node) && !string.IsNullOrWhiteSpace(title))
            {
                node.Title = title.Trim();
            }
        }
    }

    public void SetAutomation(Guid nodeId, string execPath, string execArgs)
    {
        lock (_lock)
        {
            if (_nodes.TryGetValue(nodeId, out var node))
            {
                node.ExecutablePath = execPath ?? "";
                node.ExecutableArgs = execArgs ?? "";
            }
        }
    }

    public void SetTriggerMode(Guid nodeId, PipelineTriggerMode triggerMode)
    {
        lock (_lock)
        {
            if (_nodes.TryGetValue(nodeId, out var node))
            {
                node.TriggerMode = Enum.IsDefined(typeof(PipelineTriggerMode), triggerMode)
                    ? triggerMode
                    : PipelineTriggerMode.WaitForAll;
            }
        }
    }

    public void StartNode(Guid nodeId)
    {
        lock (_lock)
        {
            if (!_nodes.TryGetValue(nodeId, out var node)) return;
            if (node.Status == PipelineNodeStatus.Running || node.RemainingAtStart <= TimeSpan.Zero) return;

            node.StartTicks = MonotonicClock.GetTimestampTicks();
            node.Status = PipelineNodeStatus.Running;
        }
    }

    public void PauseNode(Guid nodeId)
    {
        List<PipelineNodeItem>? completedItems = null;

        lock (_lock)
        {
            if (!_nodes.TryGetValue(nodeId, out var node)) return;
            if (node.Status != PipelineNodeStatus.Running) return;

            long current = MonotonicClock.GetTimestampTicks();
            double elapsedSec = MonotonicClock.GetElapsedSeconds(node.StartTicks, current);
            TimeSpan elapsed = TimeSpan.FromSeconds(elapsedSec);

            if (node.RemainingAtStart > elapsed)
            {
                node.RemainingAtStart -= elapsed;
                node.Status = PipelineNodeStatus.Paused;
                node.StartTicks = 0;
            }
            else
            {
                // Already finished before Pause was invoked; complete and cascade instead of wedging in Paused at 00:00
                long finishTicks = ComputeFinishTicks(node.StartTicks, node.RemainingAtStart, current);
                node.RemainingAtStart = TimeSpan.Zero;
                node.Status = PipelineNodeStatus.Completed;
                node.StartTicks = 0;

                completedItems = new List<PipelineNodeItem> { SnapshotNode(node, TimeSpan.Zero, 100.0) };
                TriggerDownstreamLocked(node, finishTicks, completedItems);
                AdvanceLiveRunningNodesLocked(current, completedItems);
            }
        }

        if (completedItems != null)
        {
            NotifyCompleted(completedItems);
        }
    }

    public void ResetNode(Guid nodeId)
    {
        lock (_lock)
        {
            if (!_nodes.TryGetValue(nodeId, out var node)) return;

            node.Status = PipelineNodeStatus.Idle;
            node.RemainingAtStart = node.TargetDuration;
            node.StartTicks = 0;
        }
    }

    public void CompleteStepEarly(Guid nodeId)
    {
        List<PipelineNodeItem>? completedItems = null;
        lock (_lock)
        {
            if (!_nodes.TryGetValue(nodeId, out var node)) return;
            if (node.Status == PipelineNodeStatus.Completed) return;

            long nowTicks = MonotonicClock.GetTimestampTicks();
            node.Status = PipelineNodeStatus.Completed;
            node.RemainingAtStart = TimeSpan.Zero;
            node.StartTicks = 0;

            completedItems = new List<PipelineNodeItem> { SnapshotNode(node, TimeSpan.Zero, 100.0) };
            TriggerDownstreamLocked(node, nowTicks, completedItems);
        }

        if (completedItems != null)
        {
            NotifyCompleted(completedItems);
        }
    }

    // Topological Time-Slice Simulator for accurate DAG cascade
    public void EvaluateDeltaTime(TimeSpan delta)
    {
        List<PipelineNodeItem> completedItems;
        lock (_lock)
        {
            completedItems = EvaluateDeltaTimeLocked(delta, flushLiveElapsed: true);
        }

        NotifyCompleted(completedItems);
    }

    private List<PipelineNodeItem> EvaluateDeltaTimeLocked(TimeSpan delta, bool flushLiveElapsed)
    {
        var completedItems = new List<PipelineNodeItem>();
        long nowTicks = MonotonicClock.GetTimestampTicks();

        if (flushLiveElapsed)
        {
            // Flush live elapsed time on running nodes before applying synthetic delta
            AdvanceLiveRunningNodesLocked(nowTicks, completedItems);
            foreach (var node in _nodes.Values)
            {
                if (node.Status == PipelineNodeStatus.Running && node.StartTicks > 0)
                {
                    double elapsedSec = MonotonicClock.GetElapsedSeconds(node.StartTicks, nowTicks);
                    TimeSpan elapsed = TimeSpan.FromSeconds(elapsedSec);
                    node.RemainingAtStart = node.RemainingAtStart > elapsed
                        ? node.RemainingAtStart - elapsed
                        : TimeSpan.Zero;
                    node.StartTicks = nowTicks;
                }
            }
        }

        foreach (var node in _nodes.Values)
        {
            if (node.RemainingAtStart < TimeSpan.Zero)
            {
                node.RemainingAtStart = TimeSpan.Zero;
            }
        }

        CompleteZeroRemainingRunningNodesLocked(nowTicks, completedItems);

        TimeSpan remainingDelta = delta > TimeSpan.Zero ? delta : TimeSpan.Zero;

        while (remainingDelta > TimeSpan.Zero)
        {
            var runningNodes = _nodes.Values.Where(n => n.Status == PipelineNodeStatus.Running).ToList();
            if (runningNodes.Count == 0) break;

            // Find smallest remaining duration among active running nodes (guaranteed >= 0)
            TimeSpan minRemaining = runningNodes.Min(n => n.RemainingAtStart);
            if (minRemaining <= TimeSpan.Zero)
            {
                CompleteZeroRemainingRunningNodesLocked(nowTicks, completedItems);
                continue;
            }

            if (remainingDelta < minRemaining)
            {
                foreach (var node in runningNodes)
                {
                    node.RemainingAtStart -= remainingDelta;
                }
                remainingDelta = TimeSpan.Zero;
            }
            else
            {
                foreach (var node in runningNodes)
                {
                    node.RemainingAtStart = node.RemainingAtStart > minRemaining
                        ? node.RemainingAtStart - minRemaining
                        : TimeSpan.Zero;
                }
                remainingDelta -= minRemaining;

                CompleteZeroRemainingRunningNodesLocked(nowTicks, completedItems);
            }
        }

        // Sync start ticks for nodes that remain running after simulation
        nowTicks = MonotonicClock.GetTimestampTicks();
        foreach (var node in _nodes.Values.Where(n => n.Status == PipelineNodeStatus.Running))
        {
            node.StartTicks = nowTicks;
        }

        return completedItems;
    }

    private void CompleteZeroRemainingRunningNodesLocked(long activationTicks, List<PipelineNodeItem> completedItems)
    {
        bool anyCompleted;
        do
        {
            anyCompleted = false;
            var finished = _nodes.Values
                .Where(n => n.Status == PipelineNodeStatus.Running && n.RemainingAtStart <= TimeSpan.Zero)
                .ToList();

            foreach (var completedNode in finished)
            {
                completedNode.RemainingAtStart = TimeSpan.Zero;
                completedNode.Status = PipelineNodeStatus.Completed;
                completedNode.StartTicks = 0;

                completedItems.Add(SnapshotNode(completedNode, TimeSpan.Zero, 100.0));
                TriggerDownstreamLocked(completedNode, activationTicks, completedItems);
                anyCompleted = true;
            }
        } while (anyCompleted);
    }

    public void RestoreGraph(List<PipelineNodeItem> loadedNodes, List<(Guid Source, Guid Target)> connections, long backgroundDeltaSeconds)
    {
        List<PipelineNodeItem> completedItems;
        lock (_lock)
        {
            LoadNodesAndConnectionsLocked(loadedNodes, connections);

            long safeDeltaSeconds = Math.Max(0L, backgroundDeltaSeconds);
            TimeSpan delta = safeDeltaSeconds > 0
                ? TimeSpan.FromSeconds(Math.Min(safeDeltaSeconds, MaxSimulationDeltaSeconds))
                : TimeSpan.Zero;

            completedItems = EvaluateDeltaTimeLocked(delta, flushLiveElapsed: false);
        }

        NotifyCompleted(completedItems);
    }

    public void RestoreGraphWithTimestamps(
        List<PipelineNodeItem> loadedNodes,
        List<(Guid Source, Guid Target)> connections,
        IReadOnlyDictionary<Guid, long> nodeLastUpdatedUnix,
        long nowUnix)
    {
        var completedItems = new List<PipelineNodeItem>();

        lock (_lock)
        {
            LoadNodesAndConnectionsLocked(loadedNodes, connections);

            var runningStartUnix = new Dictionary<Guid, double>();
            foreach (var node in _nodes.Values)
            {
                if (node.Status == PipelineNodeStatus.Running)
                {
                    long ts = (nodeLastUpdatedUnix != null && nodeLastUpdatedUnix.TryGetValue(node.Id, out var savedTs))
                        ? Math.Min(savedTs, nowUnix)
                        : nowUnix;
                    runningStartUnix[node.Id] = ts;
                }
            }

            // Event-driven chronological topological catch-up
            while (true)
            {
                NodeState? earliest = null;
                double earliestFinishUnix = double.PositiveInfinity;

                foreach (var node in _nodes.Values)
                {
                    if (node.Status != PipelineNodeStatus.Running) continue;

                    double startUnix = runningStartUnix.TryGetValue(node.Id, out var s) ? s : nowUnix;
                    double finishUnix = startUnix + Math.Max(0.0, node.RemainingAtStart.TotalSeconds);

                    if (finishUnix <= nowUnix && finishUnix < earliestFinishUnix)
                    {
                        earliest = node;
                        earliestFinishUnix = finishUnix;
                    }
                }

                if (earliest == null) break;

                earliest.RemainingAtStart = TimeSpan.Zero;
                earliest.Status = PipelineNodeStatus.Completed;
                earliest.StartTicks = 0;
                runningStartUnix.Remove(earliest.Id);

                completedItems.Add(SnapshotNode(earliest, TimeSpan.Zero, 100.0));

                var cascadeQueue = new Queue<NodeState>();
                cascadeQueue.Enqueue(earliest);
                while (cascadeQueue.Count > 0)
                {
                    var finished = cascadeQueue.Dequeue();
                    foreach (var targetId in finished.TargetNodeIds)
                    {
                        if (!_nodes.TryGetValue(targetId, out var targetNode)) continue;

                        bool shouldTrigger;
                        bool restartFull = false;

                        switch (targetNode.TriggerMode)
                        {
                            case PipelineTriggerMode.FirstInputContinue:
                                shouldTrigger = targetNode.Status == PipelineNodeStatus.Idle || targetNode.Status == PipelineNodeStatus.Paused;
                                break;

                            case PipelineTriggerMode.FirstInputRestart:
                                shouldTrigger = true;
                                restartFull = targetNode.Status == PipelineNodeStatus.Running || targetNode.Status == PipelineNodeStatus.Completed;
                                break;

                            default: // WaitForAll
                                bool allParentsDone = targetNode.ParentNodeIds.All(pId =>
                                    _nodes.TryGetValue(pId, out var p) && p.Status == PipelineNodeStatus.Completed);
                                shouldTrigger = allParentsDone && (targetNode.Status == PipelineNodeStatus.Idle || targetNode.Status == PipelineNodeStatus.Paused);
                                break;
                        }

                        if (!shouldTrigger) continue;

                        if (restartFull)
                        {
                            targetNode.RemainingAtStart = targetNode.TargetDuration;
                        }

                        if (targetNode.RemainingAtStart <= TimeSpan.Zero)
                        {
                            targetNode.RemainingAtStart = TimeSpan.Zero;
                            targetNode.Status = PipelineNodeStatus.Completed;
                            targetNode.StartTicks = 0;
                            runningStartUnix.Remove(targetNode.Id);
                            completedItems.Add(SnapshotNode(targetNode, TimeSpan.Zero, 100.0));
                            cascadeQueue.Enqueue(targetNode);
                        }
                        else
                        {
                            targetNode.Status = PipelineNodeStatus.Running;
                            runningStartUnix[targetNode.Id] = earliestFinishUnix;
                        }
                    }
                }
            }

            long nowTicks = MonotonicClock.GetTimestampTicks();
            foreach (var node in _nodes.Values)
            {
                if (node.Status != PipelineNodeStatus.Running) continue;

                double startUnix = runningStartUnix.TryGetValue(node.Id, out var s) ? s : nowUnix;
                double elapsedSec = Math.Max(0.0, nowUnix - startUnix);
                double remSec = Math.Max(0.0, node.RemainingAtStart.TotalSeconds - elapsedSec);
                node.RemainingAtStart = TimeSpan.FromSeconds(remSec);
                node.StartTicks = nowTicks;
            }
        }

        NotifyCompleted(completedItems);
    }

    private void LoadNodesAndConnectionsLocked(List<PipelineNodeItem>? loadedNodes, List<(Guid Source, Guid Target)>? connections)
    {
        _nodes.Clear();

        if (loadedNodes != null)
        {
            foreach (var n in loadedNodes)
            {
                if (n == null) continue;
                var state = new NodeState(n.Id, n.Title, n.TargetDuration, n.PositionX, n.PositionY, n.SoundName)
                {
                    Status = n.Status,
                    RemainingAtStart = ClampDuration(n.RemainingDuration),
                    ExecutablePath = n.ExecutablePath ?? "",
                    ExecutableArgs = n.ExecutableArgs ?? "",
                    TriggerMode = Enum.IsDefined(typeof(PipelineTriggerMode), n.TriggerMode) ? n.TriggerMode : PipelineTriggerMode.WaitForAll,
                    StartTicks = 0
                };

                _nodes[state.Id] = state;
            }
        }

        if (connections != null)
        {
            foreach (var (sourceId, targetId) in connections)
            {
                TryConnectNodesLocked(sourceId, targetId);
            }
        }
    }

    public PipelineNodeItem? GetNode(Guid id)
    {
        var completedItems = new List<PipelineNodeItem>();
        PipelineNodeItem? result = null;
        lock (_lock)
        {
            if (!_nodes.ContainsKey(id)) return null;

            long nowTicks = MonotonicClock.GetTimestampTicks();
            AdvanceLiveRunningNodesLocked(nowTicks, completedItems);

            if (_nodes.TryGetValue(id, out var node))
            {
                result = ComputeSnapshotAtTicksLocked(node, nowTicks);
            }
        }

        NotifyCompleted(completedItems);
        return result;
    }

    public IReadOnlyList<PipelineNodeItem> GetAllNodes()
    {
        var completedItems = new List<PipelineNodeItem>();
        var list = new List<PipelineNodeItem>();
        lock (_lock)
        {
            long nowTicks = MonotonicClock.GetTimestampTicks();
            AdvanceLiveRunningNodesLocked(nowTicks, completedItems);

            list.Capacity = _nodes.Count;
            foreach (var node in _nodes.Values)
            {
                list.Add(ComputeSnapshotAtTicksLocked(node, nowTicks));
            }
        }

        NotifyCompleted(completedItems);
        return list;
    }

    public IReadOnlyList<PipelineConnectionItem> GetAllConnections()
    {
        lock (_lock)
        {
            var connections = new List<PipelineConnectionItem>();
            foreach (var node in _nodes.Values)
            {
                foreach (var targetId in node.TargetNodeIds)
                {
                    connections.Add(new PipelineConnectionItem(node.Id, targetId));
                }
            }
            return connections;
        }
    }

    public void DeleteNode(Guid id)
    {
        lock (_lock)
        {
            if (!_nodes.ContainsKey(id)) return;

            foreach (var other in _nodes.Values)
            {
                other.TargetNodeIds.Remove(id);
                other.ParentNodeIds.Remove(id);
            }

            _nodes.Remove(id);
        }
    }

    private void AdvanceLiveRunningNodesLocked(long nowTicks, List<PipelineNodeItem> completedItems)
    {
        while (true)
        {
            NodeState? earliest = null;
            long earliestFinishTicks = long.MaxValue;

            foreach (var node in _nodes.Values)
            {
                if (node.Status != PipelineNodeStatus.Running) continue;

                if (node.RemainingAtStart <= TimeSpan.Zero)
                {
                    long zeroFinish = node.StartTicks > 0 ? Math.Min(node.StartTicks, nowTicks) : nowTicks;
                    if (earliest == null || zeroFinish < earliestFinishTicks)
                    {
                        earliest = node;
                        earliestFinishTicks = zeroFinish;
                    }
                    continue;
                }

                double elapsedSec = MonotonicClock.GetElapsedSeconds(node.StartTicks, nowTicks);
                if (elapsedSec >= node.RemainingAtStart.TotalSeconds)
                {
                    long finishTicks = ComputeFinishTicks(node.StartTicks, node.RemainingAtStart, nowTicks);
                    if (earliest == null || finishTicks < earliestFinishTicks)
                    {
                        earliest = node;
                        earliestFinishTicks = finishTicks;
                    }
                }
            }

            if (earliest == null) break;

            earliest.RemainingAtStart = TimeSpan.Zero;
            earliest.Status = PipelineNodeStatus.Completed;
            earliest.StartTicks = 0;

            completedItems.Add(SnapshotNode(earliest, TimeSpan.Zero, 100.0));
            TriggerDownstreamLocked(earliest, earliestFinishTicks, completedItems);
        }
    }

    private static long ComputeFinishTicks(long startTicks, TimeSpan remainingAtStart, long maxTicks)
    {
        double durTicksDouble = remainingAtStart.TotalSeconds * Stopwatch.Frequency;
        if (!double.IsFinite(durTicksDouble) || durTicksDouble <= 0)
        {
            return Math.Min(startTicks > 0 ? startTicks : maxTicks, maxTicks);
        }

        long durTicks = durTicksDouble >= long.MaxValue ? long.MaxValue : (long)Math.Round(durTicksDouble);
        Int128 finish = (Int128)startTicks + (Int128)durTicks;
        if (finish > maxTicks) return maxTicks;
        if (finish < long.MinValue) return long.MinValue;
        return (long)finish;
    }

    private void TriggerDownstreamLocked(NodeState completedNode, long activationTicks, List<PipelineNodeItem> completedItems)
    {
        var queue = new Queue<NodeState>();
        queue.Enqueue(completedNode);

        while (queue.Count > 0)
        {
            var finished = queue.Dequeue();
            foreach (var targetId in finished.TargetNodeIds)
            {
                if (!_nodes.TryGetValue(targetId, out var targetNode)) continue;

                bool shouldTrigger;
                bool restartFull = false;

                switch (targetNode.TriggerMode)
                {
                    case PipelineTriggerMode.FirstInputContinue:
                        shouldTrigger = targetNode.Status == PipelineNodeStatus.Idle || targetNode.Status == PipelineNodeStatus.Paused;
                        break;

                    case PipelineTriggerMode.FirstInputRestart:
                        shouldTrigger = true;
                        restartFull = targetNode.Status == PipelineNodeStatus.Running || targetNode.Status == PipelineNodeStatus.Completed;
                        break;

                    default: // WaitForAll
                        bool allParentsDone = targetNode.ParentNodeIds.All(pId =>
                            _nodes.TryGetValue(pId, out var p) && p.Status == PipelineNodeStatus.Completed);
                        shouldTrigger = allParentsDone && (targetNode.Status == PipelineNodeStatus.Idle || targetNode.Status == PipelineNodeStatus.Paused);
                        break;
                }

                if (!shouldTrigger) continue;

                if (restartFull)
                {
                    targetNode.RemainingAtStart = targetNode.TargetDuration;
                }

                if (targetNode.RemainingAtStart <= TimeSpan.Zero)
                {
                    targetNode.RemainingAtStart = TimeSpan.Zero;
                    targetNode.Status = PipelineNodeStatus.Completed;
                    targetNode.StartTicks = 0;
                    completedItems.Add(SnapshotNode(targetNode, TimeSpan.Zero, 100.0));
                    queue.Enqueue(targetNode);
                }
                else
                {
                    targetNode.StartTicks = activationTicks;
                    targetNode.Status = PipelineNodeStatus.Running;
                }
            }
        }
    }

    private bool WouldCreateCycle(Guid sourceId, Guid targetId)
    {
        var visited = new HashSet<Guid>();
        var queue = new Queue<Guid>();
        queue.Enqueue(targetId);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (current == sourceId) return true;

            if (visited.Add(current) && _nodes.TryGetValue(current, out var node))
            {
                foreach (var next in node.TargetNodeIds)
                {
                    queue.Enqueue(next);
                }
            }
        }

        return false;
    }

    private static PipelineNodeItem ComputeSnapshotAtTicksLocked(NodeState node, long nowTicks)
    {
        TimeSpan remaining = node.RemainingAtStart;

        if (node.Status == PipelineNodeStatus.Running)
        {
            double elapsedSec = MonotonicClock.GetElapsedSeconds(node.StartTicks, nowTicks);
            TimeSpan elapsed = TimeSpan.FromSeconds(elapsedSec);
            remaining = node.RemainingAtStart > elapsed
                ? node.RemainingAtStart - elapsed
                : TimeSpan.Zero;
        }

        double progress = 0.0;
        if (node.TargetDuration.TotalMilliseconds > 0)
        {
            double elapsedMs = node.TargetDuration.TotalMilliseconds - remaining.TotalMilliseconds;
            progress = Math.Clamp((elapsedMs / node.TargetDuration.TotalMilliseconds) * 100.0, 0.0, 100.0);
        }
        else if (node.Status == PipelineNodeStatus.Completed)
        {
            progress = 100.0;
        }

        return SnapshotNode(node, remaining, progress);
    }

    private void NotifyCompleted(List<PipelineNodeItem> completedItems)
    {
        var handler = OnNodeCompleted;
        if (handler == null) return;

        foreach (var item in completedItems)
        {
            handler.Invoke(item);
        }
    }

    private static PipelineNodeItem SnapshotNode(NodeState node, TimeSpan remaining, double progress)
    {
        return new PipelineNodeItem(
            Id: node.Id,
            Title: node.Title,
            TargetDuration: node.TargetDuration,
            RemainingDuration: remaining,
            ProgressPercentage: progress,
            Status: node.Status,
            PositionX: node.PositionX,
            PositionY: node.PositionY,
            TargetNodeIds: node.TargetNodeIds.ToList(),
            ParentNodeIds: node.ParentNodeIds.ToList(),
            ExecutablePath: node.ExecutablePath,
            ExecutableArgs: node.ExecutableArgs,
            SoundName: node.SoundName,
            TriggerMode: node.TriggerMode
        );
    }
}