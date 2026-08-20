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

            var node1 = new PipelineNodeItem(n1, "Prep Step", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), 0, PipelineNodeStatus.Idle, 100, 150, new List<Guid>(), new List<Guid>(), new List<SubTimer>(), "", "");
            var node2 = new PipelineNodeItem(n2, "Cook Step", TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(15), 0, PipelineNodeStatus.Idle, 300, 150, new List<Guid>(), new List<Guid>(), new List<SubTimer>(), "", "");

            repo.SaveNode(node1, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            repo.SaveNode(node2, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            repo.SaveConnection(n1, n2);

            var (loadedNodes, loadedConn) = repo.LoadGraph();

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
}