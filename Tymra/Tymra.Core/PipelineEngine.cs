using System;
using System.Collections.Generic;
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
    string SoundName
);

public class PipelineEngine
{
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

        public NodeState(Guid id, string title, TimeSpan duration, double posX, double posY, string soundName = "Alert_01")
        {
            Id = id;
            Title = string.IsNullOrWhiteSpace(title) ? "Step" : title;
            TargetDuration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
            RemainingAtStart = TargetDuration;
            PositionX = posX;
            PositionY = posY;
            SoundName = string.IsNullOrWhiteSpace(soundName) ? "Alert_01" : soundName;
        }
    }

    private readonly Dictionary<Guid, NodeState> _nodes = new();
    private readonly object _lock = new();

    public event Action<PipelineNodeItem>? OnNodeCompleted;

    public Guid CreateNode(string title, TimeSpan duration, double posX = 100, double posY = 100, string soundName = "Alert_01", Guid? customId = null)
    {
        lock (_lock)
        {
            var id = customId ?? Guid.NewGuid();
            var node = new NodeState(id, title, duration, posX, posY, soundName);
            _nodes[node.Id] = node;
            return node.Id;
        }
    }

    public bool ConnectNodes(Guid sourceNodeId, Guid targetNodeId)
    {
        lock (_lock)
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

            if (duration < TimeSpan.Zero) duration = TimeSpan.Zero;
            if (duration > TimeSpan.FromDays(999)) duration = TimeSpan.FromDays(999);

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
                node.SoundName = string.IsNullOrWhiteSpace(soundName) ? "Alert_01" : soundName;
            }
        }
    }

    public void SetPosition(Guid nodeId, double posX, double posY)
    {
        lock (_lock)
        {
            if (_nodes.TryGetValue(nodeId, out var node))
            {
                node.PositionX = Math.Max(0, posX);
                node.PositionY = Math.Max(0, posY);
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
        lock (_lock)
        {
            if (!_nodes.TryGetValue(nodeId, out var node)) return;
            if (node.Status != PipelineNodeStatus.Running) return;

            long current = MonotonicClock.GetTimestampTicks();
            double elapsedSec = MonotonicClock.GetElapsedSeconds(node.StartTicks, current);
            TimeSpan elapsed = TimeSpan.FromSeconds(elapsedSec);

            node.RemainingAtStart = node.RemainingAtStart > elapsed
                ? node.RemainingAtStart - elapsed
                : TimeSpan.Zero;

            node.Status = PipelineNodeStatus.Paused;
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
        PipelineNodeItem? completedItem = null;
        lock (_lock)
        {
            if (!_nodes.TryGetValue(nodeId, out var node)) return;
            if (node.Status == PipelineNodeStatus.Completed) return;

            node.Status = PipelineNodeStatus.Completed;
            node.RemainingAtStart = TimeSpan.Zero;
            node.StartTicks = 0;

            completedItem = SnapshotNode(node, TimeSpan.Zero, 100.0);
            EvaluateBranchingAndTriggerDownstream(node);
        }

        if (completedItem != null)
        {
            OnNodeCompleted?.Invoke(completedItem);
        }
    }

    // Topological Time-Slice Simulator for accurate DAG cascade
    public void EvaluateDeltaTime(TimeSpan delta)
    {
        List<PipelineNodeItem> completedItems;
        lock (_lock)
        {
            completedItems = EvaluateDeltaTimeLocked(delta);
        }

        foreach (var item in completedItems)
        {
            OnNodeCompleted?.Invoke(item);
        }
    }

    private List<PipelineNodeItem> EvaluateDeltaTimeLocked(TimeSpan delta)
    {
        var completedItems = new List<PipelineNodeItem>();
        if (delta <= TimeSpan.Zero) return completedItems;

        TimeSpan remainingDelta = delta;

        while (remainingDelta > TimeSpan.Zero)
        {
            var runningNodes = _nodes.Values.Where(n => n.Status == PipelineNodeStatus.Running).ToList();
            if (runningNodes.Count == 0) break;

            // Find smallest remaining duration among active running nodes
            TimeSpan minRemaining = runningNodes.Min(n => n.RemainingAtStart);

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
                    node.RemainingAtStart -= minRemaining;
                }
                remainingDelta -= minRemaining;

                // Complete finished nodes and trigger their children
                foreach (var completedNode in runningNodes.Where(n => n.RemainingAtStart <= TimeSpan.Zero).ToList())
                {
                    completedNode.RemainingAtStart = TimeSpan.Zero;
                    completedNode.Status = PipelineNodeStatus.Completed;
                    completedNode.StartTicks = 0;

                    completedItems.Add(SnapshotNode(completedNode, TimeSpan.Zero, 100.0));
                    EvaluateBranchingAndTriggerDownstream(completedNode);
                }
            }
        }

        // Sync start ticks for nodes that remain running after simulation
        long nowTicks = MonotonicClock.GetTimestampTicks();
        foreach (var node in _nodes.Values.Where(n => n.Status == PipelineNodeStatus.Running))
        {
            node.StartTicks = nowTicks;
        }

        return completedItems;
    }

    public void RestoreGraph(List<PipelineNodeItem> loadedNodes, List<(Guid Source, Guid Target)> connections, long backgroundDeltaSeconds)
    {
        List<PipelineNodeItem> completedItems = new();
        lock (_lock)
        {
            _nodes.Clear();

            foreach (var n in loadedNodes)
            {
                var state = new NodeState(n.Id, n.Title, n.TargetDuration, n.PositionX, n.PositionY, n.SoundName)
                {
                    Status = n.Status,
                    RemainingAtStart = n.RemainingDuration,
                    ExecutablePath = n.ExecutablePath,
                    ExecutableArgs = n.ExecutableArgs,
                    SoundName = n.SoundName
                };

                _nodes[state.Id] = state;
            }

            foreach (var (sourceId, targetId) in connections)
            {
                if (_nodes.TryGetValue(sourceId, out var source) && _nodes.TryGetValue(targetId, out var target))
                {
                    if (!source.TargetNodeIds.Contains(targetId)) source.TargetNodeIds.Add(targetId);
                    if (!target.ParentNodeIds.Contains(sourceId)) target.ParentNodeIds.Add(sourceId);
                }
            }

            // Run topological simulation over the background elapsed seconds
            if (backgroundDeltaSeconds > 0)
            {
                completedItems = EvaluateDeltaTimeLocked(TimeSpan.FromSeconds(backgroundDeltaSeconds));
            }
            else
            {
                long nowTicks = MonotonicClock.GetTimestampTicks();
                foreach (var node in _nodes.Values.Where(n => n.Status == PipelineNodeStatus.Running))
                {
                    node.StartTicks = nowTicks;
                }
            }
        }

        foreach (var item in completedItems)
        {
            OnNodeCompleted?.Invoke(item);
        }
    }

    public PipelineNodeItem? GetNode(Guid id)
    {
        PipelineNodeItem? completedItem = null;
        PipelineNodeItem? result = null;
        lock (_lock)
        {
            if (!_nodes.TryGetValue(id, out var node)) return null;
            result = ComputeItem(node, out completedItem);
        }

        if (completedItem != null)
        {
            OnNodeCompleted?.Invoke(completedItem);
        }
        return result;
    }

    public IReadOnlyList<PipelineNodeItem> GetAllNodes()
    {
        var completedItems = new List<PipelineNodeItem>();
        var list = new List<PipelineNodeItem>();
        lock (_lock)
        {
            foreach (var node in _nodes.Values)
            {
                list.Add(ComputeItem(node, out var completed));
                if (completed != null) completedItems.Add(completed);
            }
        }

        foreach (var item in completedItems)
        {
            OnNodeCompleted?.Invoke(item);
        }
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
            if (!_nodes.TryGetValue(id, out var nodeToDelete)) return;

            foreach (var other in _nodes.Values)
            {
                other.TargetNodeIds.Remove(id);
                other.ParentNodeIds.Remove(id);
            }

            _nodes.Remove(id);
        }
    }

    private void EvaluateBranchingAndTriggerDownstream(NodeState completedNode)
    {
        foreach (var targetId in completedNode.TargetNodeIds)
        {
            if (_nodes.TryGetValue(targetId, out var targetNode))
            {
                bool allParentsDone = targetNode.ParentNodeIds.All(pId =>
                    _nodes.TryGetValue(pId, out var p) && p.Status == PipelineNodeStatus.Completed);

                if (allParentsDone && (targetNode.Status == PipelineNodeStatus.Idle || targetNode.Status == PipelineNodeStatus.Paused))
                {
                    targetNode.StartTicks = MonotonicClock.GetTimestampTicks();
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

    private PipelineNodeItem ComputeItem(NodeState node, out PipelineNodeItem? completedEventItem)
    {
        completedEventItem = null;
        TimeSpan remaining = node.RemainingAtStart;

        if (node.Status == PipelineNodeStatus.Running)
        {
            long current = MonotonicClock.GetTimestampTicks();
            double elapsedSec = MonotonicClock.GetElapsedSeconds(node.StartTicks, current);
            TimeSpan elapsed = TimeSpan.FromSeconds(elapsedSec);

            if (node.RemainingAtStart > elapsed)
            {
                remaining = node.RemainingAtStart - elapsed;
            }
            else
            {
                remaining = TimeSpan.Zero;
                node.RemainingAtStart = TimeSpan.Zero;
                node.Status = PipelineNodeStatus.Completed;
                node.StartTicks = 0;

                completedEventItem = SnapshotNode(node, TimeSpan.Zero, 100.0);
                EvaluateBranchingAndTriggerDownstream(node);
            }
        }

        double progress = 0.0;
        if (node.TargetDuration.TotalMilliseconds > 0)
        {
            double elapsedMs = node.TargetDuration.TotalMilliseconds - remaining.TotalMilliseconds;
            progress = Math.Clamp((elapsedMs / node.TargetDuration.TotalMilliseconds) * 100.0, 0.0, 100.0);
        }

        return SnapshotNode(node, remaining, progress);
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
            SoundName: node.SoundName
        );
    }
}