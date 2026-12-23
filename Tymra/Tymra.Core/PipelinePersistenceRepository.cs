using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace Tymra.Core;

public class PipelinePersistenceRepository
{
    private readonly string _connectionString;

    public PipelinePersistenceRepository(string dbPath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        };
        _connectionString = builder.ConnectionString;
    }

    public void SaveNode(PipelineNodeItem node, long lastUpdatedUnix)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO PipelineNodes (Id, Title, TargetDurationSeconds, RemainingDurationSeconds, Status, PositionX, PositionY, ExecutablePath, ExecutableArgs, LastUpdatedUnix, SoundName)
            VALUES (@id, @title, @targetDurationSec, @remainingDurationSec, @status, @posX, @posY, @execPath, @execArgs, @lastUpdatedUnix, @soundName)
            ON CONFLICT(Id) DO UPDATE SET
                Title = excluded.Title,
                TargetDurationSeconds = excluded.TargetDurationSeconds,
                RemainingDurationSeconds = excluded.RemainingDurationSeconds,
                Status = excluded.Status,
                PositionX = excluded.PositionX,
                PositionY = excluded.PositionY,
                ExecutablePath = excluded.ExecutablePath,
                ExecutableArgs = excluded.ExecutableArgs,
                LastUpdatedUnix = excluded.LastUpdatedUnix,
                SoundName = excluded.SoundName;
            """;

        cmd.Parameters.AddWithValue("@id", node.Id.ToString());
        cmd.Parameters.AddWithValue("@title", node.Title);
        cmd.Parameters.AddWithValue("@targetDurationSec", node.TargetDuration.TotalSeconds);
        cmd.Parameters.AddWithValue("@remainingDurationSec", node.RemainingDuration.TotalSeconds);
        cmd.Parameters.AddWithValue("@status", (int)node.Status);
        cmd.Parameters.AddWithValue("@posX", node.PositionX);
        cmd.Parameters.AddWithValue("@posY", node.PositionY);
        cmd.Parameters.AddWithValue("@execPath", node.ExecutablePath);
        cmd.Parameters.AddWithValue("@execArgs", node.ExecutableArgs);
        cmd.Parameters.AddWithValue("@lastUpdatedUnix", lastUpdatedUnix);
        cmd.Parameters.AddWithValue("@soundName", string.IsNullOrWhiteSpace(node.SoundName) ? "Alert_01" : node.SoundName);

        cmd.ExecuteNonQuery();
    }

    public void UpdateNodePosition(Guid id, double posX, double posY, long lastUpdatedUnix = 0)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        // Intentionally do NOT overwrite LastUpdatedUnix here: dragging a running node
        // must not reset the elapsed time baseline used for offline catch-up on restart.
        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE PipelineNodes 
            SET PositionX = @posX, PositionY = @posY 
            WHERE Id = @id;
            """;

        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.Parameters.AddWithValue("@posX", posX);
        cmd.Parameters.AddWithValue("@posY", posY);

        cmd.ExecuteNonQuery();
    }

    public void SaveConnection(Guid sourceId, Guid targetId)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO PipelineConnections (SourceNodeId, TargetNodeId)
            VALUES (@sourceId, @targetId);
            """;

        cmd.Parameters.AddWithValue("@sourceId", sourceId.ToString());
        cmd.Parameters.AddWithValue("@targetId", targetId.ToString());

        cmd.ExecuteNonQuery();
    }

    public void DeleteConnection(Guid sourceId, Guid targetId)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            DELETE FROM PipelineConnections 
            WHERE SourceNodeId = @sourceId AND TargetNodeId = @targetId;
            """;

        cmd.Parameters.AddWithValue("@sourceId", sourceId.ToString());
        cmd.Parameters.AddWithValue("@targetId", targetId.ToString());

        cmd.ExecuteNonQuery();
    }

    public void DeleteNode(Guid id)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var transaction = connection.BeginTransaction();

        using (var deleteConnsCmd = connection.CreateCommand())
        {
            deleteConnsCmd.Transaction = transaction;
            deleteConnsCmd.CommandText = "DELETE FROM PipelineConnections WHERE SourceNodeId = @id OR TargetNodeId = @id;";
            deleteConnsCmd.Parameters.AddWithValue("@id", id.ToString());
            deleteConnsCmd.ExecuteNonQuery();
        }

        using (var deleteNodeCmd = connection.CreateCommand())
        {
            deleteNodeCmd.Transaction = transaction;
            deleteNodeCmd.CommandText = "DELETE FROM PipelineNodes WHERE Id = @id;";
            deleteNodeCmd.Parameters.AddWithValue("@id", id.ToString());
            deleteNodeCmd.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public (List<PipelineNodeItem> Nodes, List<(Guid Source, Guid Target)> Connections, long LastUpdatedUnix) LoadGraph()
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        var nodesDict = new Dictionary<Guid, (string Title, double TargetSec, double RemSec, int Status, double PosX, double PosY, string ExecPath, string ExecArgs, string SoundName)>();
        var connections = new List<(Guid Source, Guid Target)>();
        long maxLastUpdatedUnix = 0;
        long maxRunningLastUpdatedUnix = 0;

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT Id, Title, TargetDurationSeconds, RemainingDurationSeconds, Status, PositionX, PositionY, ExecutablePath, ExecutableArgs, LastUpdatedUnix, SoundName FROM PipelineNodes;";
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                Guid id = Guid.Parse(reader.GetString(0));
                string title = reader.GetString(1);
                double targetSec = reader.GetDouble(2);
                double remainingSec = reader.GetDouble(3);
                int statusInt = reader.GetInt32(4);
                double posX = reader.GetDouble(5);
                double posY = reader.GetDouble(6);
                string execPath = reader.GetString(7);
                string execArgs = reader.GetString(8);
                long lastUpdated = reader.GetInt64(9);
                string soundName = reader.IsDBNull(10) ? "Alert_01" : reader.GetString(10);

                if (lastUpdated > maxLastUpdatedUnix) maxLastUpdatedUnix = lastUpdated;
                if (statusInt == (int)PipelineNodeStatus.Running && lastUpdated > maxRunningLastUpdatedUnix)
                {
                    maxRunningLastUpdatedUnix = lastUpdated;
                }

                nodesDict[id] = (title, targetSec, remainingSec, statusInt, posX, posY, execPath, execArgs, soundName);
            }
        }

        long effectiveLastUpdated = maxRunningLastUpdatedUnix > 0 ? maxRunningLastUpdatedUnix : maxLastUpdatedUnix;

        using (var connCmd = connection.CreateCommand())
        {
            connCmd.CommandText = "SELECT SourceNodeId, TargetNodeId FROM PipelineConnections;";
            using var connReader = connCmd.ExecuteReader();

            while (connReader.Read())
            {
                Guid sourceId = Guid.Parse(connReader.GetString(0));
                Guid targetId = Guid.Parse(connReader.GetString(1));
                connections.Add((sourceId, targetId));
            }
        }

        var targetsMap = new Dictionary<Guid, List<Guid>>();
        var parentsMap = new Dictionary<Guid, List<Guid>>();

        foreach (var id in nodesDict.Keys)
        {
            targetsMap[id] = new List<Guid>();
            parentsMap[id] = new List<Guid>();
        }

        foreach (var (src, tgt) in connections)
        {
            if (targetsMap.ContainsKey(src)) targetsMap[src].Add(tgt);
            if (parentsMap.ContainsKey(tgt)) parentsMap[tgt].Add(src);
        }

        var nodes = new List<PipelineNodeItem>();
        foreach (var (id, data) in nodesDict)
        {
            double progress = data.TargetSec > 0
                ? Math.Clamp(((data.TargetSec - data.RemSec) / data.TargetSec) * 100.0, 0.0, 100.0)
                : 0.0;

            nodes.Add(new PipelineNodeItem(
                Id: id,
                Title: data.Title,
                TargetDuration: TimeSpan.FromSeconds(data.TargetSec),
                RemainingDuration: TimeSpan.FromSeconds(data.RemSec),
                ProgressPercentage: progress,
                Status: (PipelineNodeStatus)data.Status,
                PositionX: data.PosX,
                PositionY: data.PosY,
                TargetNodeIds: targetsMap[id],
                ParentNodeIds: parentsMap[id],
                ExecutablePath: data.ExecPath,
                ExecutableArgs: data.ExecArgs,
                SoundName: data.SoundName
            ));
        }

        return (nodes, connections, effectiveLastUpdated);
    }
}