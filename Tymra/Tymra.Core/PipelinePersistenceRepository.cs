using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace Tymra.Core;

public class PipelinePersistenceRepository
{
    private const double MaxDurationSeconds = 999.0 * 86400.0;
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
        ArgumentNullException.ThrowIfNull(node);

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO PipelineNodes (Id, Title, TargetDurationSeconds, RemainingDurationSeconds, Status, PositionX, PositionY, ExecutablePath, ExecutableArgs, LastUpdatedUnix, SoundName, TriggerMode)
            VALUES (@id, @title, @targetDurationSec, @remainingDurationSec, @status, @posX, @posY, @execPath, @execArgs, @lastUpdatedUnix, @soundName, @triggerMode)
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
                SoundName = excluded.SoundName,
                TriggerMode = excluded.TriggerMode;
            """;

        cmd.Parameters.AddWithValue("@id", node.Id.ToString());
        cmd.Parameters.AddWithValue("@title", string.IsNullOrWhiteSpace(node.Title) ? "Step" : node.Title);
        cmd.Parameters.AddWithValue("@targetDurationSec", Math.Clamp(node.TargetDuration.TotalSeconds, 0.0, MaxDurationSeconds));
        cmd.Parameters.AddWithValue("@remainingDurationSec", Math.Clamp(node.RemainingDuration.TotalSeconds, 0.0, MaxDurationSeconds));
        cmd.Parameters.AddWithValue("@status", (int)node.Status);
        cmd.Parameters.AddWithValue("@posX", double.IsFinite(node.PositionX) ? node.PositionX : 100.0);
        cmd.Parameters.AddWithValue("@posY", double.IsFinite(node.PositionY) ? node.PositionY : 100.0);
        cmd.Parameters.AddWithValue("@execPath", node.ExecutablePath ?? "");
        cmd.Parameters.AddWithValue("@execArgs", node.ExecutableArgs ?? "");
        cmd.Parameters.AddWithValue("@lastUpdatedUnix", lastUpdatedUnix);
        cmd.Parameters.AddWithValue("@soundName", string.IsNullOrWhiteSpace(node.SoundName) ? "Alert_01" : node.SoundName);
        cmd.Parameters.AddWithValue("@triggerMode", (int)node.TriggerMode);

        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Updates only the visual canvas coordinates of a node.
    /// <paramref name="lastUpdatedUnix"/> is retained for backwards compatibility and intentionally not written
    /// so dragging a running node never resets the elapsed-time catch-up baseline.
    /// </summary>
    public void UpdateNodePosition(Guid id, double posX, double posY, long lastUpdatedUnix = 0)
    {
        _ = lastUpdatedUnix;

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE PipelineNodes
            SET PositionX = @posX, PositionY = @posY
            WHERE Id = @id;
            """;

        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.Parameters.AddWithValue("@posX", double.IsFinite(posX) ? posX : 100.0);
        cmd.Parameters.AddWithValue("@posY", double.IsFinite(posY) ? posY : 100.0);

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
        var (nodes, connections, _, effectiveLastUpdated) = LoadGraphWithTimestamps();
        return (nodes, connections, effectiveLastUpdated);
    }

    public (List<PipelineNodeItem> Nodes, List<(Guid Source, Guid Target)> Connections, Dictionary<Guid, long> NodeLastUpdatedUnix, long MaxLastUpdatedUnix) LoadGraphWithTimestamps()
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        // Single read transaction guarantees a consistent snapshot of nodes and connections.
        using var transaction = connection.BeginTransaction();

        var nodesDict = new Dictionary<Guid, (string Title, double TargetSec, double RemSec, int Status, double PosX, double PosY, string ExecPath, string ExecArgs, string SoundName, PipelineTriggerMode TriggerMode)>();
        var nodeLastUpdatedUnix = new Dictionary<Guid, long>();
        var connections = new List<(Guid Source, Guid Target)>();
        long maxLastUpdatedUnix = 0;
        long maxRunningLastUpdatedUnix = 0;

        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = "SELECT Id, Title, TargetDurationSeconds, RemainingDurationSeconds, Status, PositionX, PositionY, ExecutablePath, ExecutableArgs, LastUpdatedUnix, SoundName, TriggerMode FROM PipelineNodes;";
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                if (reader.IsDBNull(0) || !Guid.TryParse(reader.GetString(0), out Guid id))
                {
                    continue;
                }

                string rawTitle = reader.IsDBNull(1) ? "" : reader.GetString(1);
                string title = string.IsNullOrWhiteSpace(rawTitle) ? "Step" : rawTitle;
                double rawTargetSec = reader.GetDouble(2);
                double rawRemSec = reader.GetDouble(3);
                double targetSec = double.IsFinite(rawTargetSec) ? Math.Clamp(rawTargetSec, 0.0, MaxDurationSeconds) : 0.0;
                double remainingSec = double.IsFinite(rawRemSec) ? Math.Clamp(rawRemSec, 0.0, MaxDurationSeconds) : 0.0;
                int statusInt = reader.GetInt32(4);
                double rawPosX = reader.GetDouble(5);
                double rawPosY = reader.GetDouble(6);
                double posX = double.IsFinite(rawPosX) ? rawPosX : 100.0;
                double posY = double.IsFinite(rawPosY) ? rawPosY : 100.0;
                string execPath = reader.IsDBNull(7) ? "" : reader.GetString(7);
                string execArgs = reader.IsDBNull(8) ? "" : reader.GetString(8);
                long lastUpdated = reader.IsDBNull(9) ? 0L : reader.GetInt64(9);
                string rawSound = reader.IsDBNull(10) ? "" : reader.GetString(10);
                string soundName = string.IsNullOrWhiteSpace(rawSound) ? "Alert_01" : rawSound;
                int rawTriggerMode = reader.IsDBNull(11) ? 0 : reader.GetInt32(11);
                var triggerMode = Enum.IsDefined(typeof(PipelineTriggerMode), rawTriggerMode)
                    ? (PipelineTriggerMode)rawTriggerMode
                    : PipelineTriggerMode.WaitForAll;

                if (lastUpdated > maxLastUpdatedUnix) maxLastUpdatedUnix = lastUpdated;
                if (statusInt == (int)PipelineNodeStatus.Running && lastUpdated > maxRunningLastUpdatedUnix)
                {
                    maxRunningLastUpdatedUnix = lastUpdated;
                }

                nodesDict[id] = (title, targetSec, remainingSec, statusInt, posX, posY, execPath, execArgs, soundName, triggerMode);
                nodeLastUpdatedUnix[id] = lastUpdated;
            }
        }

        long effectiveLastUpdated = maxRunningLastUpdatedUnix > 0 ? maxRunningLastUpdatedUnix : maxLastUpdatedUnix;

        using (var connCmd = connection.CreateCommand())
        {
            connCmd.Transaction = transaction;
            connCmd.CommandText = "SELECT SourceNodeId, TargetNodeId FROM PipelineConnections;";
            using var connReader = connCmd.ExecuteReader();

            while (connReader.Read())
            {
                if (connReader.IsDBNull(0) || !Guid.TryParse(connReader.GetString(0), out Guid sourceId)) continue;
                if (connReader.IsDBNull(1) || !Guid.TryParse(connReader.GetString(1), out Guid targetId)) continue;

                // Validate both endpoints exist and reject self-loops to avoid dangling references.
                if (sourceId == targetId || !nodesDict.ContainsKey(sourceId) || !nodesDict.ContainsKey(targetId))
                {
                    continue;
                }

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
            targetsMap[src].Add(tgt);
            parentsMap[tgt].Add(src);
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
                SoundName: data.SoundName,
                TriggerMode: data.TriggerMode
            ));
        }

        return (nodes, connections, nodeLastUpdatedUnix, effectiveLastUpdated);
    }
}
