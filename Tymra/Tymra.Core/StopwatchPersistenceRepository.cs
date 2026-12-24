using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Tymra.Core;

public record PersistedStopwatchSession(
    Guid Id,
    string Name,
    long StartTimestampUnix,
    double AccumulatedSeconds,
    bool IsRunning,
    List<LapEntry> Laps,
    Dictionary<string, string>? Metadata = null,
    List<StopwatchAlertRule>? AlertRules = null
);

public class StopwatchPersistenceRepository
{
    private readonly string _connectionString;

    public StopwatchPersistenceRepository(string dbPath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        };
        _connectionString = builder.ConnectionString;
    }

    public void SaveSession(StopwatchSessionItem session, long startTimestampUnix)
    {
        ArgumentNullException.ThrowIfNull(session);

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var transaction = connection.BeginTransaction();

        string metadataJson = JsonSerializer.Serialize(
            session.Metadata ?? (IReadOnlyDictionary<string, string>)new Dictionary<string, string>());
        string alertRulesJson = JsonSerializer.Serialize(
            session.AlertRules ?? (IReadOnlyList<StopwatchAlertRule>)Array.Empty<StopwatchAlertRule>());

        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                INSERT INTO StopwatchSessions (Id, Name, StartTimestampUnix, AccumulatedSeconds, IsRunning, MetadataJson, AlertRulesJson)
                VALUES (@id, @name, @startUnix, @accumulatedSec, @isRunning, @metadataJson, @alertRulesJson)
                ON CONFLICT(Id) DO UPDATE SET
                    Name = excluded.Name,
                    StartTimestampUnix = excluded.StartTimestampUnix,
                    AccumulatedSeconds = excluded.AccumulatedSeconds,
                    IsRunning = excluded.IsRunning,
                    MetadataJson = excluded.MetadataJson,
                    AlertRulesJson = excluded.AlertRulesJson;
                """;

            cmd.Parameters.AddWithValue("@id", session.Id.ToString());
            cmd.Parameters.AddWithValue("@name", string.IsNullOrWhiteSpace(session.Name) ? "Stopwatch" : session.Name);
            cmd.Parameters.AddWithValue("@startUnix", startTimestampUnix);
            cmd.Parameters.AddWithValue("@accumulatedSec", Math.Max(0.0, session.TotalElapsed.TotalSeconds));
            cmd.Parameters.AddWithValue("@isRunning", session.IsRunning ? 1 : 0);
            cmd.Parameters.AddWithValue("@metadataJson", metadataJson);
            cmd.Parameters.AddWithValue("@alertRulesJson", alertRulesJson);

            cmd.ExecuteNonQuery();
        }

        // Replace Laps
        using (var deleteCmd = connection.CreateCommand())
        {
            deleteCmd.Transaction = transaction;
            deleteCmd.CommandText = "DELETE FROM StopwatchLaps WHERE SessionId = @id;";
            deleteCmd.Parameters.AddWithValue("@id", session.Id.ToString());
            deleteCmd.ExecuteNonQuery();
        }

        if (session.Laps != null)
        {
            foreach (var lap in session.Laps)
            {
                using var lapCmd = connection.CreateCommand();
                lapCmd.Transaction = transaction;
                lapCmd.CommandText = """
                    INSERT INTO StopwatchLaps (SessionId, LapNumber, LapDurationSeconds, TotalDurationSeconds, IsFastest, IsSlowest)
                    VALUES (@sessionId, @lapNumber, @lapDurationSec, @totalDurationSec, @isFastest, @isSlowest);
                    """;

                lapCmd.Parameters.AddWithValue("@sessionId", session.Id.ToString());
                lapCmd.Parameters.AddWithValue("@lapNumber", lap.LapNumber);
                lapCmd.Parameters.AddWithValue("@lapDurationSec", Math.Max(0.0, lap.LapDuration.TotalSeconds));
                lapCmd.Parameters.AddWithValue("@totalDurationSec", Math.Max(0.0, lap.TotalDuration.TotalSeconds));
                lapCmd.Parameters.AddWithValue("@isFastest", lap.IsFastest ? 1 : 0);
                lapCmd.Parameters.AddWithValue("@isSlowest", lap.IsSlowest ? 1 : 0);

                lapCmd.ExecuteNonQuery();
            }
        }

        transaction.Commit();
    }

    public void DeleteSession(Guid id)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM StopwatchSessions WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    public List<PersistedStopwatchSession> LoadAllSessions()
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        // Single read transaction guarantees a consistent WAL snapshot across sessions and laps.
        using var transaction = connection.BeginTransaction();

        var sessions = new List<PersistedStopwatchSession>();

        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = "SELECT Id, Name, StartTimestampUnix, AccumulatedSeconds, IsRunning, MetadataJson, AlertRulesJson FROM StopwatchSessions;";
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                if (reader.IsDBNull(0) || !Guid.TryParse(reader.GetString(0), out Guid id))
                {
                    continue;
                }

                string rawName = reader.IsDBNull(1) ? "" : reader.GetString(1);
                string name = string.IsNullOrWhiteSpace(rawName) ? "Stopwatch" : rawName;
                long startUnix = reader.GetInt64(2);
                double rawAccSec = reader.GetDouble(3);
                double accSec = double.IsFinite(rawAccSec) ? Math.Max(0.0, rawAccSec) : 0.0;
                bool isRunning = reader.GetInt32(4) == 1;
                string? metadataJson = reader.IsDBNull(5) ? null : reader.GetString(5);
                string? alertRulesJson = reader.IsDBNull(6) ? null : reader.GetString(6);

                Dictionary<string, string> metadata;
                try
                {
                    metadata = !string.IsNullOrWhiteSpace(metadataJson)
                        ? JsonSerializer.Deserialize<Dictionary<string, string>>(metadataJson) ?? new Dictionary<string, string>()
                        : new Dictionary<string, string>();
                }
                catch
                {
                    metadata = new Dictionary<string, string>();
                }

                List<StopwatchAlertRule> alertRules;
                try
                {
                    alertRules = !string.IsNullOrWhiteSpace(alertRulesJson)
                        ? JsonSerializer.Deserialize<List<StopwatchAlertRule>>(alertRulesJson) ?? new List<StopwatchAlertRule>()
                        : new List<StopwatchAlertRule>();
                }
                catch
                {
                    alertRules = new List<StopwatchAlertRule>();
                }

                sessions.Add(new PersistedStopwatchSession(id, name, startUnix, accSec, isRunning, new List<LapEntry>(), metadata, alertRules));
            }
        }

        var sessionsById = new Dictionary<Guid, PersistedStopwatchSession>();
        foreach (var s in sessions)
        {
            sessionsById[s.Id] = s;
        }

        if (sessionsById.Count > 0)
        {
            using var lapCmd = connection.CreateCommand();
            lapCmd.Transaction = transaction;
            lapCmd.CommandText = """
                SELECT SessionId, LapNumber, LapDurationSeconds, TotalDurationSeconds, IsFastest, IsSlowest
                FROM StopwatchLaps
                ORDER BY SessionId ASC, LapNumber ASC;
                """;

            using var lapReader = lapCmd.ExecuteReader();
            while (lapReader.Read())
            {
                if (lapReader.IsDBNull(0) || !Guid.TryParse(lapReader.GetString(0), out Guid sessionId)) continue;
                if (!sessionsById.TryGetValue(sessionId, out var session)) continue;

                int lapNum = lapReader.GetInt32(1);
                double rawLapSec = lapReader.GetDouble(2);
                double rawTotalSec = lapReader.GetDouble(3);
                double lapSec = double.IsFinite(rawLapSec) ? Math.Max(0.0, rawLapSec) : 0.0;
                double totalSec = double.IsFinite(rawTotalSec) ? Math.Max(0.0, rawTotalSec) : 0.0;
                bool isFastest = lapReader.GetInt32(4) == 1;
                bool isSlowest = lapReader.GetInt32(5) == 1;

                session.Laps.Add(new LapEntry(
                    LapNumber: lapNum,
                    LapTicks: (long)Math.Round(lapSec * Stopwatch.Frequency),
                    TotalTicks: (long)Math.Round(totalSec * Stopwatch.Frequency),
                    LapDuration: TimeSpan.FromSeconds(lapSec),
                    TotalDuration: TimeSpan.FromSeconds(totalSec),
                    IsFastest: isFastest,
                    IsSlowest: isSlowest
                ));
            }
        }

        return sessions;
    }
}
