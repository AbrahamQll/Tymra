using System;
using System.Collections.Generic;
using System.Linq;

namespace Tymra.Core;

public enum PipelineNodeStatus
{
    Idle,
    Running,
    Completed,
    Failed
}

public record SubTimer(
    Guid Id,
    string Title,
    TimeSpan InitialDuration,
    TimeSpan RemainingDuration,
    bool IsRunning,
    bool IsCompleted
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
    IReadOnlyList<SubTimer> SubTimers,
    string ExecutablePath,
    string ExecutableArgs
);

public class PipelineEngine
{
    private class NodeState
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string Title { get; set; } = "Pipeline Step";
        public TimeSpan TargetDuration { get; set; }
        public TimeSpan RemainingDuration { get; set; }
        public long StartTicks { get; set; }
        public PipelineNodeStatus Status { get; set; } = PipelineNodeStatus.Idle;

        public double PositionX { get; set; } = 100;
        public double PositionY { get; set; } = 100;

        public List<Guid> TargetNodeIds { get; } = new();
        public List<Guid> ParentNodeIds { get; } = new();
        public List<SubTimer> SubTimers { get; } = new();

        public string ExecutablePath { get; set; } = "";
        public string ExecutableArgs { get; set; } = "";

        public NodeState(string title, TimeSpan duration)
        {
            Title = string.IsNullOrWhiteSpace(title) ? "Step" : title;
            TargetDuration = duration < TimeSpan.Zero ? TimeSpan.Zero : duration;
            RemainingDuration = TargetDuration;
        }
    }

    private readonly Dictionary<Guid, NodeState> _nodes = new();
    private readonly object _lock = new();

    public Guid CreateNode(string title, TimeSpan duration, double posX = 100, double posY = 100)
    {
        lock (_lock)
        {
            var node = new NodeState(title, duration) { PositionX = posX, PositionY = posY };
            _nodes[node.Id] = node;
            return node.Id;
        }
    }

    public void ConnectNodes(Guid sourceNodeId, Guid targetNodeId)
    {
        lock (_lock)
        {
            if (_nodes.TryGetValue(sourceNodeId, out var source) && _nodes.TryGetValue(targetNodeId, out var target))
            {
                if (!source.TargetNodeIds.Contains(targetNodeId))
                {
                    source.TargetNodeIds.Add(targetNodeId);
                }
                if (!target.ParentNodeIds.Contains(sourceNodeId))
                {
                    target.ParentNodeIds.Add(sourceNodeId);
                }
            }
        }
    }

    public void AddSubTimer(Guid parentNodeId, string title, TimeSpan duration)
    {
        lock (_lock)
        {
            if (_nodes.TryGetValue(parentNodeId, out var node))
            {
                node.SubTimers.Add(new SubTimer(
                    Id: Guid.NewGuid(),
                    Title: title,
                    InitialDuration: duration,
                    RemainingDuration: duration,
                    IsRunning: false,
                    IsCompleted: false
                ));
            }
        }
    }

    public void StartNode(Guid nodeId)
    {
        lock (_lock)
        {
            if (!_nodes.TryGetValue(nodeId, out var node)) return;
            if (node.Status == PipelineNodeStatus.Running || node.RemainingDuration <= TimeSpan.Zero) return;

            node.StartTicks = MonotonicClock.GetTimestampTicks();
            node.Status = PipelineNodeStatus.Running;
        }
    }

    public void CompleteStepEarly(Guid nodeId)
    {
        lock (_lock)
        {
            if (!_nodes.TryGetValue(nodeId, out var node)) return;

            node.Status = PipelineNodeStatus.Completed;
            node.RemainingDuration = TimeSpan.Zero;

            EvaluateBranchingAndTriggerDownstream(node);
        }
    }

    public void EvaluateDeltaTime(TimeSpan delta)
    {
        lock (_lock)
        {
            if (delta <= TimeSpan.Zero) return;

            foreach (var node in _nodes.Values.Where(n => n.Status == PipelineNodeStatus.Running).ToList())
            {
                if (delta < node.RemainingDuration)
                {
                    node.RemainingDuration -= delta;
                }
                else
                {
                    node.RemainingDuration = TimeSpan.Zero;
                    node.Status = PipelineNodeStatus.Completed;
                    EvaluateBranchingAndTriggerDownstream(node);
                }
            }
        }
    }

    public PipelineNodeItem? GetNode(Guid id)
    {
        lock (_lock)
        {
            if (!_nodes.TryGetValue(id, out var node)) return null;
            return ComputeItem(node);
        }
    }

    public IReadOnlyList<PipelineNodeItem> GetAllNodes()
    {
        lock (_lock)
        {
            var list = new List<PipelineNodeItem>();
            foreach (var node in _nodes.Values)
            {
                list.Add(ComputeItem(node));
            }
            return list;
        }
    }

    private void EvaluateBranchingAndTriggerDownstream(NodeState completedNode)
    {
        foreach (var targetId in completedNode.TargetNodeIds)
        {
            if (_nodes.TryGetValue(targetId, out var targetNode))
            {
                // Join / Merge Logic: Check if ALL parent input nodes are completed
                bool allParentsDone = targetNode.ParentNodeIds.All(pId =>
                    _nodes.TryGetValue(pId, out var p) && p.Status == PipelineNodeStatus.Completed);

                if (allParentsDone && targetNode.Status == PipelineNodeStatus.Idle)
                {
                    targetNode.StartTicks = MonotonicClock.GetTimestampTicks();
                    targetNode.Status = PipelineNodeStatus.Running;
                }
            }
        }
    }

    private PipelineNodeItem ComputeItem(NodeState node)
    {
        TimeSpan remaining = node.RemainingDuration;

        if (node.Status == PipelineNodeStatus.Running)
        {
            long current = MonotonicClock.GetTimestampTicks();
            double elapsedSec = MonotonicClock.GetElapsedSeconds(node.StartTicks, current);
            TimeSpan elapsed = TimeSpan.FromSeconds(elapsedSec);

            remaining = node.RemainingDuration > elapsed
                ? node.RemainingDuration - elapsed
                : TimeSpan.Zero;

            if (remaining == TimeSpan.Zero)
            {
                node.RemainingDuration = TimeSpan.Zero;
                node.Status = PipelineNodeStatus.Completed;
                EvaluateBranchingAndTriggerDownstream(node);
            }
        }

        double progress = 0.0;
        if (node.TargetDuration.TotalMilliseconds > 0)
        {
            double elapsedMs = node.TargetDuration.TotalMilliseconds - remaining.TotalMilliseconds;
            progress = Math.Clamp((elapsedMs / node.TargetDuration.TotalMilliseconds) * 100.0, 0.0, 100.0);
        }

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
            SubTimers: node.SubTimers.ToList(),
            ExecutablePath: node.ExecutablePath,
            ExecutableArgs: node.ExecutableArgs
        );
    }
}