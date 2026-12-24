using System;
using System.Collections.Generic;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class PipelinePersistenceTests
{
    [Fact]
    public void SaveAndLoadGraph_PreservesNodesAndConnections()
    {
        using var db = TestDatabase.Create("pipe");
        var repo = new PipelinePersistenceRepository(db.DbPath);

        Guid n1 = Guid.NewGuid();
        Guid n2 = Guid.NewGuid();

        var node1 = new PipelineNodeItem(n1, "Prep Step", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), 0, PipelineNodeStatus.Idle, 100, 150, new List<Guid>(), new List<Guid>(), "run.exe", "--fast", "Chime");
        var node2 = new PipelineNodeItem(n2, "Cook Step", TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15), 0, PipelineNodeStatus.Idle, 300, 150, new List<Guid>(), new List<Guid>(), "", "", "Alert_01");

        long ts = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        repo.SaveNode(node1, ts);
        repo.SaveNode(node2, ts);
        repo.SaveConnection(n1, n2);

        var (loadedNodes, loadedConn, _) = repo.LoadGraph();

        Assert.Equal(2, loadedNodes.Count);
        Assert.Single(loadedConn);
        Assert.Equal(n1, loadedConn[0].Source);
        Assert.Equal(n2, loadedConn[0].Target);

        var loadedN1 = loadedNodes.Find(n => n.Id == n1)!;
        Assert.Equal("run.exe", loadedN1.ExecutablePath);
        Assert.Equal("--fast", loadedN1.ExecutableArgs);
        Assert.Equal("Chime", loadedN1.SoundName);
    }

    [Fact]
    public void SaveAndLoadGraph_PreservesTriggerMode()
    {
        using var db = TestDatabase.Create("pipe_mode");
        var repo = new PipelinePersistenceRepository(db.DbPath);

        Guid n1 = Guid.NewGuid();
        Guid n2 = Guid.NewGuid();
        repo.SaveNode(new PipelineNodeItem(n1, "Continue Node", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), 0, PipelineNodeStatus.Idle, 0, 0, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "Alert_01", PipelineTriggerMode.FirstInputContinue), 1700000000);
        repo.SaveNode(new PipelineNodeItem(n2, "Restart Node", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), 0, PipelineNodeStatus.Idle, 100, 0, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "Alert_01", PipelineTriggerMode.FirstInputRestart), 1700000000);

        var (nodes, _, _) = repo.LoadGraph();
        Assert.Equal(PipelineTriggerMode.FirstInputContinue, nodes.Find(n => n.Id == n1)!.TriggerMode);
        Assert.Equal(PipelineTriggerMode.FirstInputRestart, nodes.Find(n => n.Id == n2)!.TriggerMode);
    }

    [Fact]
    public void LoadGraph_PrefersRunningNodeTimestampOverNewerIdleNode()
    {
        using var db = TestDatabase.Create("pipe_ts");
        var repo = new PipelinePersistenceRepository(db.DbPath);

        long runningTs = 1700000100;
        long idleTs = 1700000900;

        var running = new PipelineNodeItem(Guid.NewGuid(), "Run", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(4), 20, PipelineNodeStatus.Running, 0, 0, new List<Guid>(), new List<Guid>(), "", "", "Alert_01");
        var idle = new PipelineNodeItem(Guid.NewGuid(), "Idle", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), 0, PipelineNodeStatus.Idle, 200, 0, new List<Guid>(), new List<Guid>(), "", "", "Alert_01");

        repo.SaveNode(running, runningTs);
        repo.SaveNode(idle, idleTs);

        var (_, _, effectiveLastUpdated) = repo.LoadGraph();
        Assert.Equal(runningTs, effectiveLastUpdated);
    }

    [Fact]
    public void LoadGraphWithTimestamps_ReturnsIndividualPerNodeTimestamps()
    {
        using var db = TestDatabase.Create("pipe_multi_ts");
        var repo = new PipelinePersistenceRepository(db.DbPath);

        Guid id1 = Guid.NewGuid();
        Guid id2 = Guid.NewGuid();
        long ts1 = 1700000100;
        long ts2 = 1700000500;

        repo.SaveNode(new PipelineNodeItem(id1, "Node 1", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(4), 20, PipelineNodeStatus.Running, 0, 0, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "Alert_01"), ts1);
        repo.SaveNode(new PipelineNodeItem(id2, "Node 2", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(4), 20, PipelineNodeStatus.Running, 100, 0, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "Alert_01"), ts2);

        var (nodes, _, nodeTimestamps, maxLastUpdated) = repo.LoadGraphWithTimestamps();

        Assert.Equal(2, nodes.Count);
        Assert.Equal(ts1, nodeTimestamps[id1]);
        Assert.Equal(ts2, nodeTimestamps[id2]);
        Assert.Equal(ts2, maxLastUpdated);
    }

    [Fact]
    public void UpdateNodePosition_DoesNotOverwriteLastUpdatedUnix()
    {
        using var db = TestDatabase.Create("pipe_pos");
        var repo = new PipelinePersistenceRepository(db.DbPath);

        long startedTs = 1700000100;
        Guid id = Guid.NewGuid();
        var running = new PipelineNodeItem(id, "Run", TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(10), 0, PipelineNodeStatus.Running, 100, 100, new List<Guid>(), new List<Guid>(), "", "", "Alert_01");
        repo.SaveNode(running, startedTs);

        repo.UpdateNodePosition(id, 420, 260, startedTs + 300);

        var (nodes, _, effectiveLastUpdated) = repo.LoadGraph();
        Assert.Single(nodes);
        Assert.Equal(420, nodes[0].PositionX);
        Assert.Equal(260, nodes[0].PositionY);
        Assert.Equal(startedTs, effectiveLastUpdated);
    }

    [Fact]
    public void DeleteNode_RemovesNodeAndConnectedEdges()
    {
        using var db = TestDatabase.Create("pipe_del");
        var repo = new PipelinePersistenceRepository(db.DbPath);

        Guid n1 = Guid.NewGuid();
        Guid n2 = Guid.NewGuid();
        repo.SaveNode(new PipelineNodeItem(n1, "A", TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30), 0, PipelineNodeStatus.Idle, 0, 0, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "Alert_01"), 1700000000);
        repo.SaveNode(new PipelineNodeItem(n2, "B", TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30), 0, PipelineNodeStatus.Idle, 100, 0, Array.Empty<Guid>(), Array.Empty<Guid>(), "", "", "Alert_01"), 1700000000);
        repo.SaveConnection(n1, n2);

        repo.DeleteNode(n1);

        var (nodes, connections, _) = repo.LoadGraph();
        Assert.Single(nodes);
        Assert.Equal(n2, nodes[0].Id);
        Assert.Empty(connections);
    }
}