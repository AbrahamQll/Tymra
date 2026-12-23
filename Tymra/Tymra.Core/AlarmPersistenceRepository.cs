using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace Tymra.Core;

public class AlarmPersistenceRepository
{
    private readonly string _connectionString;

    public AlarmPersistenceRepository(string dbPath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        };
        _connectionString = builder.ConnectionString;
    }

    public void SaveAlarm(AlarmItem alarm)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Alarms (Id, Title, TimeOfDayTicks, Days, SoundName, IsEnabled, SnoozeMinutes, TargetOccurrenceUnix)
            VALUES (@id, @title, @timeTicks, @days, @sound, @enabled, @snooze, @targetUnix)
            ON CONFLICT(Id) DO UPDATE SET
                Title = excluded.Title,
                TimeOfDayTicks = excluded.TimeOfDayTicks,
                Days = excluded.Days,
                SoundName = excluded.SoundName,
                IsEnabled = excluded.IsEnabled,
                SnoozeMinutes = excluded.SnoozeMinutes,
                TargetOccurrenceUnix = excluded.TargetOccurrenceUnix;
            """;

        long? targetUnix = alarm.NextOccurrence.HasValue
            ? new DateTimeOffset(AlarmEngine.ResolveValidLocalTime(alarm.NextOccurrence.Value, alarm.NextOccurrence.Value.Kind)).ToUnixTimeSeconds()
            : null;

        cmd.Parameters.AddWithValue("@id", alarm.Id.ToString());
        cmd.Parameters.AddWithValue("@title", alarm.Title);
        cmd.Parameters.AddWithValue("@timeTicks", alarm.TimeOfDay.Ticks);
        cmd.Parameters.AddWithValue("@days", (int)alarm.Days);
        cmd.Parameters.AddWithValue("@sound", string.IsNullOrWhiteSpace(alarm.SoundName) ? "Alert_01" : alarm.SoundName);
        cmd.Parameters.AddWithValue("@enabled", alarm.IsEnabled ? 1 : 0);
        cmd.Parameters.AddWithValue("@snooze", alarm.SnoozeMinutes);
        cmd.Parameters.AddWithValue("@targetUnix", (object?)targetUnix ?? DBNull.Value);

        cmd.ExecuteNonQuery();
    }

    public void UpdateAlarmEnabled(Guid id, bool isEnabled)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE Alarms SET IsEnabled = @enabled WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.Parameters.AddWithValue("@enabled", isEnabled ? 1 : 0);

        cmd.ExecuteNonQuery();
    }

    public void DeleteAlarm(Guid id)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM Alarms WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", id.ToString());

        cmd.ExecuteNonQuery();
    }

    public List<AlarmItem> LoadAllAlarms()
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        var list = new List<AlarmItem>();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, Title, TimeOfDayTicks, Days, SoundName, IsEnabled, SnoozeMinutes, TargetOccurrenceUnix FROM Alarms;";
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            Guid id = Guid.Parse(reader.GetString(0));
            string title = reader.IsDBNull(1) ? "Alarm" : reader.GetString(1);
            long ticks = reader.GetInt64(2);
            int daysInt = reader.GetInt32(3);
            string sound = reader.IsDBNull(4) ? "Alert_01" : reader.GetString(4);
            bool isEnabled = reader.GetInt32(5) == 1;
            int snooze = reader.GetInt32(6);

            var timeOfDay = new TimeOnly(ticks);
            var days = (AlarmDays)daysInt;

            long? savedTargetUnix = reader.IsDBNull(7) ? null : reader.GetInt64(7);
            DateTime? nextOccurrence = null;

            if (isEnabled)
            {
                if (savedTargetUnix.HasValue)
                {
                    nextOccurrence = DateTimeOffset.FromUnixTimeSeconds(savedTargetUnix.Value).LocalDateTime;
                }
                else
                {
                    nextOccurrence = AlarmEngine.CalculateNextOccurrence(timeOfDay, days, DateTime.Now);
                }
            }


            list.Add(new AlarmItem(
                Id: id,
                Title: title,
                TimeOfDay: timeOfDay,
                Days: days,
                SoundName: sound,
                IsEnabled: isEnabled,
                SnoozeMinutes: snooze,
                NextOccurrence: nextOccurrence,
                IsRinging: false
            ));
        }

        return list;
    }
}