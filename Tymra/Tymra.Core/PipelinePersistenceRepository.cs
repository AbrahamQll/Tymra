using System;
using System.Collections.Generic;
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
            Mode = SqliteOpenMode.ReadWrite
        };
        _connectionString = builder.ConnectionString;
    }

    public void SaveNode(PipelineNodeItem node, long lastUpdatedUnix)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO PipelineNodes (Id, Title, TargetDurationSeconds, RemainingDurationSeconds, Status, PositionX, PositionY, ExecutablePath, ExecutableArgs, LastUpdatedUnix)
            VALUES (@id, @title, @targetDurationSec, @remainingDurationSec, @status, @posX, @posY, @execPath, @execArgs, @lastUpdatedUnix)
            ON CONFLICT(Id) DO UPDATE SET
                Title = excluded.Title,
                TargetDurationSeconds = excluded.TargetDurationSeconds,
                RemainingDurationSeconds = excluded.RemainingDurationSeconds,
                Status = excluded.Status,
                PositionX = excluded.PositionX,
                PositionY = excluded.PositionY,
                ExecutablePath = excluded.ExecutablePath,
                ExecutableArgs = excluded.ExecutableArgs,
                LastUpdatedUnix = excluded.LastUpdatedUnix;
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

        cmd.ExecuteNonQuery();
    }

    public void SaveConnection(Guid sourceId, Guid targetId)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT OR IGNORE INTO PipelineConnections (SourceNodeId, TargetNodeId)
            VALUES (@sourceId, @targetId);
            """;

        cmd.Parameters.AddWithValue("@sourceId", sourceId.ToString());
        cmd.Parameters.AddWithValue("@targetId", targetId.ToString());

        cmd.ExecuteNonQuery();
    }

    public void DeleteNode(Guid id)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            DELETE FROM PipelineNodes WHERE Id = @id;
            DELETE FROM PipelineConnections WHERE SourceNodeId = @id OR TargetNodeId = @id;
            """;
        cmd.Parameters.AddWithValue("@id", id.ToString());

        cmd.ExecuteNonQuery();
    }

    public (List<PipelineNodeItem> Nodes, List<(Guid Source, Guid Target)> Connections) LoadGraph()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        var nodes = new List<PipelineNodeItem>();
        var connections = new List<(Guid Source, Guid Target)>();

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT Id, Title, TargetDurationSeconds, RemainingDurationSeconds, Status, PositionX, PositionY, ExecutablePath, ExecutableArgs FROM PipelineNodes;";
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

                nodes.Add(new PipelineNodeItem(
                    Id: id,
                    Title: title,
                    TargetDuration: TimeSpan.FromSeconds(targetSec),
                    RemainingDuration: TimeSpan.FromSeconds(remainingSec),
                    ProgressPercentage: targetSec > 0 ? ((targetSec - remainingSec) / targetSec) * 100.0 : 0.0,
                    Status: (PipelineNodeStatus)statusInt,
                    PositionX: posX,
                    PositionY: posY,
                    TargetNodeIds: new List<Guid>(),
                    ParentNodeIds: new List<Guid>(),
                    SubTimers: new List<SubTimer>(),
                    ExecutablePath: execPath,
                    ExecutableArgs: execArgs
                ));
            }
        }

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

        return (nodes, connections);
    }
}