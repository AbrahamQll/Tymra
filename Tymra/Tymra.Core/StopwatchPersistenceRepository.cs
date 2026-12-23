using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace Tymra.Core;

public record PersistedStopwatchSession(
    Guid Id,
    string Name,
    long StartTimestampUnix,
    double AccumulatedSeconds,
    bool IsRunning,
    List<LapEntry> Laps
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
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var transaction = connection.BeginTransaction();

        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                INSERT INTO StopwatchSessions (Id, Name, StartTimestampUnix, AccumulatedSeconds, IsRunning)
                VALUES (@id, @name, @startUnix, @accumulatedSec, @isRunning)
                ON CONFLICT(Id) DO UPDATE SET
                    Name = excluded.Name,
                    StartTimestampUnix = excluded.StartTimestampUnix,
                    AccumulatedSeconds = excluded.AccumulatedSeconds,
                    IsRunning = excluded.IsRunning;
                """;

            cmd.Parameters.AddWithValue("@id", session.Id.ToString());
            cmd.Parameters.AddWithValue("@name", session.Name);
            cmd.Parameters.AddWithValue("@startUnix", startTimestampUnix);
            cmd.Parameters.AddWithValue("@accumulatedSec", session.TotalElapsed.TotalSeconds);
            cmd.Parameters.AddWithValue("@isRunning", session.IsRunning ? 1 : 0);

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
            lapCmd.Parameters.AddWithValue("@lapDurationSec", lap.LapDuration.TotalSeconds);
            lapCmd.Parameters.AddWithValue("@totalDurationSec", lap.TotalDuration.TotalSeconds);
            lapCmd.Parameters.AddWithValue("@isFastest", lap.IsFastest ? 1 : 0);
            lapCmd.Parameters.AddWithValue("@isSlowest", lap.IsSlowest ? 1 : 0);

            lapCmd.ExecuteNonQuery();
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

        var sessions = new List<PersistedStopwatchSession>();

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT Id, Name, StartTimestampUnix, AccumulatedSeconds, IsRunning FROM StopwatchSessions;";
            using var reader = cmd.ExecuteReader();

            while (reader.Read())
            {
                Guid id = Guid.Parse(reader.GetString(0));
                string name = reader.IsDBNull(1) ? "Stopwatch" : reader.GetString(1);
                long startUnix = reader.GetInt64(2);
                double accSec = reader.GetDouble(3);
                bool isRunning = reader.GetInt32(4) == 1;

                sessions.Add(new PersistedStopwatchSession(id, name, startUnix, accSec, isRunning, new List<LapEntry>()));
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
            lapCmd.CommandText = """
                SELECT SessionId, LapNumber, LapDurationSeconds, TotalDurationSeconds, IsFastest, IsSlowest
                FROM StopwatchLaps
                ORDER BY SessionId ASC, LapNumber ASC;
                """;

            using var lapReader = lapCmd.ExecuteReader();
            while (lapReader.Read())
            {
                if (!Guid.TryParse(lapReader.GetString(0), out Guid sessionId)) continue;
                if (!sessionsById.TryGetValue(sessionId, out var session)) continue;

                int lapNum = lapReader.GetInt32(1);
                double lapSec = lapReader.GetDouble(2);
                double totalSec = lapReader.GetDouble(3);
                bool isFastest = lapReader.GetInt32(4) == 1;
                bool isSlowest = lapReader.GetInt32(5) == 1;

                session.Laps.Add(new LapEntry(
                    LapNumber: lapNum,
                    LapTicks: (long)(lapSec * TimeSpan.TicksPerSecond),
                    TotalTicks: (long)(totalSec * TimeSpan.TicksPerSecond),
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