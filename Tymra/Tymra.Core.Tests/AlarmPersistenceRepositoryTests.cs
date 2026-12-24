using System;
using System.Linq;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class AlarmPersistenceRepositoryTests
{
    [Fact]
    public void SaveLoadUpsertAndDelete_RoundTripsAlarmStateAccurately()
    {
        using var db = TestDatabase.Create("alarm_persist");
        var repo = new AlarmPersistenceRepository(db.DbPath);

        Guid id1 = Guid.NewGuid();
        Guid id2 = Guid.NewGuid();
        DateTime target = new(2027, 5, 10, 7, 30, 0, DateTimeKind.Local);

        var alarm1 = new AlarmItem(id1, "Morning Run", new TimeOnly(7, 30), AlarmDays.Weekdays, "Chime", true, 15, target, false, "Asia/Tokyo", "Tokyo, Japan");
        var alarm2 = new AlarmItem(id2, "   ", new TimeOnly(22, 0), AlarmDays.None, "  ", false, 5, null, false);

        repo.SaveAlarm(alarm1);
        repo.SaveAlarm(alarm2);

        var loaded = repo.LoadAllAlarms();
        Assert.Equal(2, loaded.Count);

        var a1 = loaded.Single(a => a.Id == id1);
        Assert.Equal("Morning Run", a1.Title);
        Assert.Equal(new TimeOnly(7, 30), a1.TimeOfDay);
        Assert.Equal(AlarmDays.Weekdays, a1.Days);
        Assert.Equal("Chime", a1.SoundName);
        Assert.True(a1.IsEnabled);
        Assert.Equal(15, a1.SnoozeMinutes);
        Assert.Equal("Asia/Tokyo", a1.TimeZoneId);
        Assert.Equal("Tokyo, Japan", a1.TimeZoneLabel);
        Assert.NotNull(a1.NextOccurrence);
        Assert.Equal(new DateTimeOffset(target).ToUnixTimeSeconds(), new DateTimeOffset(a1.NextOccurrence.Value).ToUnixTimeSeconds());

        var a2 = loaded.Single(a => a.Id == id2);
        Assert.Equal("Alarm", a2.Title);
        Assert.Equal("Alert_01", a2.SoundName);
        Assert.False(a2.IsEnabled);
        Assert.Null(a2.NextOccurrence);

        // Upsert updates existing row
        repo.SaveAlarm(alarm1 with { Title = "Evening Jog", SnoozeMinutes = 20 });
        var updated = repo.LoadAllAlarms().Single(a => a.Id == id1);
        Assert.Equal("Evening Jog", updated.Title);
        Assert.Equal(20, updated.SnoozeMinutes);

        // Delete removes row
        repo.DeleteAlarm(id1);
        Assert.Single(repo.LoadAllAlarms());
        Assert.DoesNotContain(repo.LoadAllAlarms(), a => a.Id == id1);
    }

    [Fact]
    public void UpdateAlarmEnabled_ClearsStaleTargetOccurrenceUnixSoReEnableSchedulesFuture()
    {
        using var db = TestDatabase.Create("alarm_toggle");
        var repo = new AlarmPersistenceRepository(db.DbPath);

        Guid id = Guid.NewGuid();
        DateTime stalePastTarget = new(2020, 1, 1, 8, 0, 0, DateTimeKind.Local);
        repo.SaveAlarm(new AlarmItem(id, "Old Alarm", new TimeOnly(8, 0), AlarmDays.Everyday, "Alert_01", true, 10, stalePastTarget, false));

        // Disable -> clears TargetOccurrenceUnix in DB
        repo.UpdateAlarmEnabled(id, false);
        var disabled = repo.LoadAllAlarms().Single();
        Assert.False(disabled.IsEnabled);
        Assert.Null(disabled.NextOccurrence);

        // Re-enable -> must NOT resurrect 2020 timestamp; must compute a future NextOccurrence
        repo.UpdateAlarmEnabled(id, true);
        var reenabled = repo.LoadAllAlarms().Single();
        Assert.True(reenabled.IsEnabled);
        Assert.NotNull(reenabled.NextOccurrence);
        Assert.True(reenabled.NextOccurrence.Value > DateTime.Now.AddMinutes(-1));
    }

    [Fact]
    public void LoadAllAlarms_SkipsCorruptRowsWithoutFailingValidAlarms()
    {
        using var db = TestDatabase.Create("alarm_corrupt");
        var repo = new AlarmPersistenceRepository(db.DbPath);

        Guid validId = Guid.NewGuid();
        repo.SaveAlarm(new AlarmItem(validId, "Valid", new TimeOnly(9, 0), AlarmDays.None, "Alert_01", true, 10, null, false));

        // Inject corrupt rows directly into SQLite: invalid GUID & out-of-range TimeOfDayTicks
        using (var conn = DatabaseInitializer.OpenConnection(db.ConnectionString))
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO Alarms (Id, Title, TimeOfDayTicks, Days, SoundName, IsEnabled, SnoozeMinutes)
                VALUES ('not-a-guid', 'Bad Guid', 0, 0, 'Alert_01', 1, 10);
                INSERT INTO Alarms (Id, Title, TimeOfDayTicks, Days, SoundName, IsEnabled, SnoozeMinutes)
                VALUES (@badTicksId, 'Bad Ticks', 99999999999999, 0, 'Alert_01', 1, 10);
                """;
            cmd.Parameters.AddWithValue("@badTicksId", Guid.NewGuid().ToString());
            cmd.ExecuteNonQuery();
        }

        var loaded = repo.LoadAllAlarms();
        Assert.Single(loaded);
        Assert.Equal(validId, loaded[0].Id);
    }

    [Fact]
    public void SaveAlarm_Null_ThrowsArgumentNullException()
    {
        using var db = TestDatabase.Create("alarm_null");
        var repo = new AlarmPersistenceRepository(db.DbPath);

        Assert.Throws<ArgumentNullException>(() => repo.SaveAlarm(null!));
    }
}

