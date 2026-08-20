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
            Mode = SqliteOpenMode.ReadWrite
        };
        _connectionString = builder.ConnectionString;
    }

    public long Create(TimeEntry entry)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO TimeEntries (ProjectName, TaskName, StartTimestampUnix, EndTimestampUnix, HourlyRate, IsBillable)
            VALUES (@projectName, @taskName, @startTimestampUnix, @endTimestampUnix, @hourlyRate, @isBillable);
            SELECT last_insert_rowid();
            """;

        cmd.Parameters.AddWithValue("@projectName", entry.ProjectName);
        cmd.Parameters.AddWithValue("@taskName", entry.TaskName);
        cmd.Parameters.AddWithValue("@startTimestampUnix", entry.StartTimestampUnix);
        cmd.Parameters.AddWithValue("@endTimestampUnix", (object?)entry.EndTimestampUnix ?? System.DBNull.Value);
        cmd.Parameters.AddWithValue("@hourlyRate", entry.HourlyRate);
        cmd.Parameters.AddWithValue("@isBillable", entry.IsBillable ? 1 : 0);

        return (long)cmd.ExecuteScalar()!;
    }

    public void StopTimer(long id, long endTimestampUnix)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE TimeEntries 
            SET EndTimestampUnix = @endTimestampUnix 
            WHERE Id = @id AND EndTimestampUnix IS NULL;
            """;

        cmd.Parameters.AddWithValue("@id", id);
        cmd.Parameters.AddWithValue("@endTimestampUnix", endTimestampUnix);

        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<TimeEntry> GetEntriesByRange(long startUnix, long endUnix)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, ProjectName, TaskName, StartTimestampUnix, EndTimestampUnix, HourlyRate, IsBillable
            FROM TimeEntries
            WHERE StartTimestampUnix >= @startUnix AND StartTimestampUnix <= @endUnix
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
                ProjectName: reader.GetString(1),
                TaskName: reader.GetString(2),
                StartTimestampUnix: reader.GetInt64(3),
                EndTimestampUnix: reader.IsDBNull(4) ? null : reader.GetInt64(4),
                HourlyRate: reader.GetDouble(5),
                IsBillable: reader.GetInt32(6) == 1
            ));
        }

        return entries;
    }
}