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
        ArgumentNullException.ThrowIfNull(alarm);

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Alarms (Id, Title, TimeOfDayTicks, Days, SoundName, IsEnabled, SnoozeMinutes, TargetOccurrenceUnix, TimeZoneId, TimeZoneLabel)
            VALUES (@id, @title, @timeTicks, @days, @sound, @enabled, @snooze, @targetUnix, @tzId, @tzLabel)
            ON CONFLICT(Id) DO UPDATE SET
                Title = excluded.Title,
                TimeOfDayTicks = excluded.TimeOfDayTicks,
                Days = excluded.Days,
                SoundName = excluded.SoundName,
                IsEnabled = excluded.IsEnabled,
                SnoozeMinutes = excluded.SnoozeMinutes,
                TargetOccurrenceUnix = excluded.TargetOccurrenceUnix,
                TimeZoneId = excluded.TimeZoneId,
                TimeZoneLabel = excluded.TimeZoneLabel;
            """;

        long? targetUnix = alarm.NextOccurrence.HasValue
            ? new DateTimeOffset(AlarmEngine.ResolveValidLocalTime(alarm.NextOccurrence.Value, alarm.NextOccurrence.Value.Kind)).ToUnixTimeSeconds()
            : null;

        cmd.Parameters.AddWithValue("@id", alarm.Id.ToString());
        cmd.Parameters.AddWithValue("@title", string.IsNullOrWhiteSpace(alarm.Title) ? "Alarm" : alarm.Title);
        cmd.Parameters.AddWithValue("@timeTicks", alarm.TimeOfDay.Ticks);
        cmd.Parameters.AddWithValue("@days", (int)alarm.Days);
        cmd.Parameters.AddWithValue("@sound", string.IsNullOrWhiteSpace(alarm.SoundName) ? "Alert_01" : alarm.SoundName);
        cmd.Parameters.AddWithValue("@enabled", alarm.IsEnabled ? 1 : 0);
        cmd.Parameters.AddWithValue("@snooze", alarm.SnoozeMinutes);
        cmd.Parameters.AddWithValue("@targetUnix", (object?)targetUnix ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@tzId", alarm.TimeZoneId ?? "");
        cmd.Parameters.AddWithValue("@tzLabel", alarm.TimeZoneLabel ?? "");

        cmd.ExecuteNonQuery();
    }

    public void UpdateAlarmEnabled(Guid id, bool isEnabled)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        // Clear TargetOccurrenceUnix on toggle so disabling removes any target and
        // re-enabling recalculates the next future occurrence rather than resurrecting a past timestamp.
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE Alarms SET IsEnabled = @enabled, TargetOccurrenceUnix = NULL WHERE Id = @id;";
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
        long minUnix = DateTimeOffset.MinValue.ToUnixTimeSeconds();
        long maxUnix = DateTimeOffset.MaxValue.ToUnixTimeSeconds();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, Title, TimeOfDayTicks, Days, SoundName, IsEnabled, SnoozeMinutes, TargetOccurrenceUnix, TimeZoneId, TimeZoneLabel FROM Alarms;";
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            if (reader.IsDBNull(0) || !Guid.TryParse(reader.GetString(0), out Guid id))
            {
                continue;
            }

            long ticks = reader.GetInt64(2);
            if (ticks < 0 || ticks >= TimeSpan.TicksPerDay)
            {
                continue;
            }

            string rawTitle = reader.IsDBNull(1) ? "" : reader.GetString(1);
            string title = string.IsNullOrWhiteSpace(rawTitle) ? "Alarm" : rawTitle;
            int daysInt = reader.GetInt32(3);
            string rawSound = reader.IsDBNull(4) ? "" : reader.GetString(4);
            string sound = string.IsNullOrWhiteSpace(rawSound) ? "Alert_01" : rawSound;
            bool isEnabled = reader.GetInt32(5) == 1;
            int snooze = reader.GetInt32(6);
            string tzId = reader.IsDBNull(8) ? "" : reader.GetString(8);
            string tzLabel = reader.IsDBNull(9) ? "" : reader.GetString(9);

            var timeOfDay = new TimeOnly(ticks);
            var days = (AlarmDays)daysInt;

            long? savedTargetUnix = reader.IsDBNull(7) ? null : reader.GetInt64(7);
            DateTime? nextOccurrence = null;

            if (isEnabled)
            {
                if (savedTargetUnix.HasValue && savedTargetUnix.Value >= minUnix && savedTargetUnix.Value <= maxUnix)
                {
                    nextOccurrence = DateTimeOffset.FromUnixTimeSeconds(savedTargetUnix.Value).LocalDateTime;
                }
                else
                {
                    nextOccurrence = AlarmEngine.CalculateNextOccurrence(timeOfDay, days, DateTime.Now, tzId);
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
                IsRinging: false,
                TimeZoneId: tzId,
                TimeZoneLabel: tzLabel
            ));
        }

        return list;
    }
}
