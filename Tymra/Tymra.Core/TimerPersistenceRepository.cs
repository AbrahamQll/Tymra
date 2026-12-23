using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace Tymra.Core;

public record PersistedTimerItem(
    Guid Id,
    string Title,
    TimeSpan InitialDuration,
    TimeSpan RemainingDuration,
    long StartTimestampUnix,
    bool IsRunning,
    string SoundName
);

public class TimerPersistenceRepository
{
    private readonly string _connectionString;

    public TimerPersistenceRepository(string dbPath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        };
        _connectionString = builder.ConnectionString;
    }

    public void SaveTimer(CountdownTimerItem timer, long startTimestampUnix)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO CountdownTimers (Id, Title, InitialDurationSeconds, RemainingDurationSeconds, StartTimestampUnix, IsRunning, SoundName)
            VALUES (@id, @title, @initialSec, @remainingSec, @startUnix, @isRunning, @sound)
            ON CONFLICT(Id) DO UPDATE SET
                Title = excluded.Title,
                InitialDurationSeconds = excluded.InitialDurationSeconds,
                RemainingDurationSeconds = excluded.RemainingDurationSeconds,
                StartTimestampUnix = excluded.StartTimestampUnix,
                IsRunning = excluded.IsRunning,
                SoundName = excluded.SoundName;
            """;

        cmd.Parameters.AddWithValue("@id", timer.Id.ToString());
        cmd.Parameters.AddWithValue("@title", timer.Title);
        cmd.Parameters.AddWithValue("@initialSec", timer.InitialDuration.TotalSeconds);
        cmd.Parameters.AddWithValue("@remainingSec", timer.RemainingDuration.TotalSeconds);
        cmd.Parameters.AddWithValue("@startUnix", startTimestampUnix);
        cmd.Parameters.AddWithValue("@isRunning", timer.IsRunning ? 1 : 0);
        cmd.Parameters.AddWithValue("@sound", timer.SoundName);

        cmd.ExecuteNonQuery();
    }

    public void DeleteTimer(Guid id)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM CountdownTimers WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.ExecuteNonQuery();
    }

    public List<PersistedTimerItem> LoadAllTimers()
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        var timers = new List<PersistedTimerItem>();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, Title, InitialDurationSeconds, RemainingDurationSeconds, StartTimestampUnix, IsRunning, SoundName FROM CountdownTimers;";
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            Guid id = Guid.Parse(reader.GetString(0));
            string title = reader.IsDBNull(1) ? "Timer" : reader.GetString(1);
            double initSec = reader.GetDouble(2);
            double remSec = reader.GetDouble(3);
            long startUnix = reader.GetInt64(4);
            bool isRunning = reader.GetInt32(5) == 1;
            string sound = reader.IsDBNull(6) ? "Alert_01" : reader.GetString(6);

            timers.Add(new PersistedTimerItem(
                Id: id,
                Title: title,
                InitialDuration: TimeSpan.FromSeconds(initSec),
                RemainingDuration: TimeSpan.FromSeconds(remSec),
                StartTimestampUnix: startUnix,
                IsRunning: isRunning,
                SoundName: sound
            ));
        }

        return timers;
    }
}