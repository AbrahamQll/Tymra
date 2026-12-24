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
    private const double MaxDurationSeconds = 999.0 * 86400.0;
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
        ArgumentNullException.ThrowIfNull(timer);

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
        cmd.Parameters.AddWithValue("@title", string.IsNullOrWhiteSpace(timer.Title) ? "Timer" : timer.Title);
        cmd.Parameters.AddWithValue("@initialSec", Math.Clamp(timer.InitialDuration.TotalSeconds, 0.0, MaxDurationSeconds));
        cmd.Parameters.AddWithValue("@remainingSec", Math.Clamp(timer.RemainingDuration.TotalSeconds, 0.0, MaxDurationSeconds));
        cmd.Parameters.AddWithValue("@startUnix", startTimestampUnix);
        cmd.Parameters.AddWithValue("@isRunning", timer.IsRunning ? 1 : 0);
        cmd.Parameters.AddWithValue("@sound", string.IsNullOrWhiteSpace(timer.SoundName) ? "Alert_01" : timer.SoundName);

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
            if (reader.IsDBNull(0) || !Guid.TryParse(reader.GetString(0), out Guid id))
            {
                continue;
            }

            string rawTitle = reader.IsDBNull(1) ? "" : reader.GetString(1);
            string title = string.IsNullOrWhiteSpace(rawTitle) ? "Timer" : rawTitle;

            double rawInitSec = reader.GetDouble(2);
            double rawRemSec = reader.GetDouble(3);
            double initSec = double.IsFinite(rawInitSec) ? Math.Clamp(rawInitSec, 0.0, MaxDurationSeconds) : 0.0;
            double remSec = double.IsFinite(rawRemSec) ? Math.Clamp(rawRemSec, 0.0, MaxDurationSeconds) : 0.0;

            long startUnix = reader.GetInt64(4);
            bool isRunning = reader.GetInt32(5) == 1;
            string rawSound = reader.IsDBNull(6) ? "" : reader.GetString(6);
            string sound = string.IsNullOrWhiteSpace(rawSound) ? "Alert_01" : rawSound;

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
