using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Data.Sqlite;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class PipelinePersistenceTests
{
    [Fact]
    public void SaveAndLoadGraph_PreservesNodesAndConnections()
    {
        string dbName = $"test_pipe_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);
            var repo = new PipelinePersistenceRepository(dbName);

            Guid n1 = Guid.NewGuid();
            Guid n2 = Guid.NewGuid();

            var node1 = new PipelineNodeItem(n1, "Prep Step", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), 0, PipelineNodeStatus.Idle, 100, 150, new List<Guid>(), new List<Guid>(), "", "", "Alert_01");
            var node2 = new PipelineNodeItem(n2, "Cook Step", TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15), 0, PipelineNodeStatus.Idle, 300, 150, new List<Guid>(), new List<Guid>(), "", "", "Alert_01");

            repo.SaveNode(node1, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            repo.SaveNode(node2, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            repo.SaveConnection(n1, n2);

            var (loadedNodes, loadedConn, _) = repo.LoadGraph();

            Assert.Equal(2, loadedNodes.Count);
            Assert.Single(loadedConn);
            Assert.Equal(n1, loadedConn[0].Source);
            Assert.Equal(n2, loadedConn[0].Target);
        }
        finally
        {
            if (File.Exists(dbName))
            {
                SqliteConnection.ClearAllPools();
                File.Delete(dbName);
            }
        }
    }

    [Fact]
    public void LoadGraph_PrefersRunningNodeTimestampOverNewerIdleNode()
    {
        string dbName = $"test_pipe_ts_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);
            var repo = new PipelinePersistenceRepository(dbName);

            long runningTs = 1700000100;
            long idleTs = 1700000900;

            var running = new PipelineNodeItem(Guid.NewGuid(), "Run", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(4), 20, PipelineNodeStatus.Running, 0, 0, new List<Guid>(), new List<Guid>(), "", "", "Alert_01");
            var idle = new PipelineNodeItem(Guid.NewGuid(), "Idle", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), 0, PipelineNodeStatus.Idle, 200, 0, new List<Guid>(), new List<Guid>(), "", "", "Alert_01");

            repo.SaveNode(running, runningTs);
            repo.SaveNode(idle, idleTs);

            var (_, _, effectiveLastUpdated) = repo.LoadGraph();
            Assert.Equal(runningTs, effectiveLastUpdated);
        }
        finally
        {
            if (File.Exists(dbName))
            {
                SqliteConnection.ClearAllPools();
                File.Delete(dbName);
            }
        }
    }

    [Fact]
    public void UpdateNodePosition_DoesNotOverwriteLastUpdatedUnix()
    {
        string dbName = $"test_pipe_pos_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);
            var repo = new PipelinePersistenceRepository(dbName);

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
        finally
        {
            if (File.Exists(dbName))
            {
                SqliteConnection.ClearAllPools();
                File.Delete(dbName);
            }
        }
    }
}