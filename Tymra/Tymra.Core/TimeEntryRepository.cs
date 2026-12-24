using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace Tymra.Core;

public class TimeEntryRepository
{
    private readonly string _connectionString;

    public TimeEntryRepository(string dbPath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        };
        _connectionString = builder.ConnectionString;
    }

    public long Create(TimeEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);
        using var transaction = connection.BeginTransaction();

        long? endUnix = entry.EndTimestampUnix.HasValue
            ? Math.Max(entry.StartTimestampUnix, entry.EndTimestampUnix.Value)
            : null;

        // Enforce single-active-entry invariant consistent with WorkTrackingRepository
        if (!endUnix.HasValue)
        {
            long closeNow = Math.Max(entry.StartTimestampUnix, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            using var stopCmd = connection.CreateCommand();
            stopCmd.Transaction = transaction;
            stopCmd.CommandText = """
                UPDATE TimeEntries
                SET EndTimestampUnix = MAX(StartTimestampUnix, @closeNow)
                WHERE EndTimestampUnix IS NULL;
                """;
            stopCmd.Parameters.AddWithValue("@closeNow", closeNow);
            stopCmd.ExecuteNonQuery();
        }

        long newId;
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                INSERT INTO TimeEntries (ProjectName, TaskName, StartTimestampUnix, EndTimestampUnix, HourlyRate, IsBillable)
                VALUES (@projectName, @taskName, @startTimestampUnix, @endTimestampUnix, @hourlyRate, @isBillable);
                SELECT last_insert_rowid();
                """;

            cmd.Parameters.AddWithValue("@projectName", entry.ProjectName ?? "");
            cmd.Parameters.AddWithValue("@taskName", entry.TaskName ?? "");
            cmd.Parameters.AddWithValue("@startTimestampUnix", entry.StartTimestampUnix);
            cmd.Parameters.AddWithValue("@endTimestampUnix", (object?)endUnix ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@hourlyRate", double.IsFinite(entry.HourlyRate) ? entry.HourlyRate : 0.0);
            cmd.Parameters.AddWithValue("@isBillable", entry.IsBillable ? 1 : 0);

            newId = (long)cmd.ExecuteScalar()!;
        }

        transaction.Commit();
        return newId;
    }

    public void StopTimer(long id, long endTimestampUnix)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE TimeEntries
            SET EndTimestampUnix = MAX(StartTimestampUnix, @endTimestampUnix)
            WHERE Id = @id AND EndTimestampUnix IS NULL;
            """;

        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@endTimestampUnix", endTimestampUnix);

        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<TimeEntry> GetEntriesByRange(long startUnix, long endUnix)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, ProjectName, TaskName, StartTimestampUnix, EndTimestampUnix, HourlyRate, IsBillable
            FROM TimeEntries
            WHERE StartTimestampUnix <= @endUnix AND (EndTimestampUnix IS NULL OR EndTimestampUnix >= @startUnix)
            ORDER BY StartTimestampUnix DESC;
            """;

        cmd.Parameters.AddWithValue("@startUnix", startUnix);
        cmd.Parameters.AddWithValue("@endUnix", endUnix);

        using var reader = cmd.ExecuteReader();
        var entries = new List<TimeEntry>();

        while (reader.Read())
        {
            entries.Add(new TimeEntry(
                Id: reader.GetInt64(0),
                ProjectName: reader.IsDBNull(1) ? "" : reader.GetString(1),
                TaskName: reader.IsDBNull(2) ? "" : reader.GetString(2),
                StartTimestampUnix: reader.GetInt64(3),
                EndTimestampUnix: reader.IsDBNull(4) ? null : reader.GetInt64(4),
                HourlyRate: reader.GetDouble(5),
                IsBillable: reader.GetInt32(6) == 1
            ));
        }

        return entries;
    }
}
