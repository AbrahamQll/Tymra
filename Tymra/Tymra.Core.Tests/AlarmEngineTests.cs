using System;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class AlarmEngineTests
{
    [Fact]
    public void CalculateNextOccurrence_OneTimeAlarm_FutureToday_ReturnsToday()
    {
        var refUtc = new DateTime(2026, 8, 17, 10, 0, 0, DateTimeKind.Utc); // 10:00 AM
        var alarmTime = new TimeOnly(11, 0); // 11:00 AM

        DateTime next = AlarmEngine.CalculateNextOccurrence(alarmTime, AlarmDays.None, refUtc);
        Assert.Equal(new DateTime(2026, 8, 17, 11, 0, 0, DateTimeKind.Utc), next);
    }

    [Fact]
    public void CalculateNextOccurrence_OneTimeAlarm_PastToday_ReturnsTomorrow()
    {
        var refUtc = new DateTime(2026, 8, 17, 12, 0, 0, DateTimeKind.Utc); // 12:00 PM
        var alarmTime = new TimeOnly(10, 0); // 10:00 AM

        DateTime next = AlarmEngine.CalculateNextOccurrence(alarmTime, AlarmDays.None, refUtc);
        Assert.Equal(new DateTime(2026, 8, 18, 10, 0, 0, DateTimeKind.Utc), next);
    }

    [Fact]
    public void CalculateNextOccurrence_RecurringDays_FindsNextMatchingDay()
    {
        // Aug 17, 2026 is Monday. Set alarm for Wednesday (Aug 19).
        var refUtc = new DateTime(2026, 8, 17, 12, 0, 0, DateTimeKind.Utc);
        var alarmTime = new TimeOnly(8, 0);

        DateTime next = AlarmEngine.CalculateNextOccurrence(alarmTime, AlarmDays.Wednesday, refUtc);
        Assert.Equal(DayOfWeek.Wednesday, next.DayOfWeek);
        Assert.Equal(new DateTime(2026, 8, 19, 8, 0, 0, DateTimeKind.Utc), next);
    }

    [Fact]
    public void CheckAndTriggerAlarms_FiresMatchingAlarm()
    {
        var engine = new AlarmEngine();
        var refUtc = new DateTime(2026, 8, 17, 7, 0, 0, DateTimeKind.Utc);
        Guid id = engine.CreateAlarm("Morning Workout", new TimeOnly(7, 30), AlarmDays.None, referenceTime: refUtc);

        var triggerBefore = engine.CheckAndTriggerAlarms(refUtc.AddMinutes(15)); // 7:15 AM
        Assert.Empty(triggerBefore);

        var triggerAtTime = engine.CheckAndTriggerAlarms(refUtc.AddMinutes(30)); // 7:30 AM
        Assert.Single(triggerAtTime);
        Assert.Equal(id, triggerAtTime[0].Id);
        Assert.True(triggerAtTime[0].IsRinging);
    }

    [Fact]
    public void SnoozeAlarm_ReschedulesOccurrenceBySnoozeMinutes()
    {
        var engine = new AlarmEngine();
        var refUtc = new DateTime(2026, 8, 17, 7, 0, 0, DateTimeKind.Utc);
        Guid id = engine.CreateAlarm("Alarm", new TimeOnly(7, 0), AlarmDays.None, snoozeMinutes: 10, referenceTime: refUtc);

        engine.CheckAndTriggerAlarms(refUtc);
        engine.SnoozeAlarm(id, referenceTime: refUtc);

        var alarm = engine.GetAlarm(id);
        Assert.NotNull(alarm);
        Assert.False(alarm.IsRinging);
        Assert.Equal(refUtc.AddMinutes(10), alarm.NextOccurrence);
    }

    [Fact]
    public void ToggleAlarm_DisablesAndClearsOccurrence()
    {
        var engine = new AlarmEngine();
        var refUtc = new DateTime(2026, 8, 17, 7, 0, 0, DateTimeKind.Utc);
        Guid id = engine.CreateAlarm("Alarm", new TimeOnly(8, 0), AlarmDays.None, referenceTime: refUtc);

        engine.ToggleAlarm(id, false);

        var alarm = engine.GetAlarm(id);
        Assert.NotNull(alarm);
        Assert.False(alarm.IsEnabled);
        Assert.Null(alarm.NextOccurrence);
    }

    [Fact]
    public void RestoreAlarm_PreservesExplicitNextOccurrence()
    {
        var engine = new AlarmEngine();
        var snoozedTarget = new DateTime(2026, 8, 17, 7, 15, 0, DateTimeKind.Local);
        var item = new AlarmItem(
            Id: Guid.NewGuid(),
            Title: "Snoozed Alarm",
            TimeOfDay: new TimeOnly(7, 0),
            Days: AlarmDays.Everyday,
            SoundName: "Alert_01",
            IsEnabled: true,
            SnoozeMinutes: 10,
            NextOccurrence: snoozedTarget,
            IsRinging: false
        );

        engine.RestoreAlarm(item);
        var restored = engine.GetAlarm(item.Id);

        Assert.NotNull(restored);
        Assert.Equal(snoozedTarget, restored.NextOccurrence);
    }

    [Fact]
    public void SnoozeAlarm_ZeroOverride_FallsBackToAlarmSnoozeMinutes()
    {
        var engine = new AlarmEngine();
        var refUtc = new DateTime(2026, 8, 17, 7, 0, 0, DateTimeKind.Utc);
        Guid id = engine.CreateAlarm("Alarm", new TimeOnly(7, 0), AlarmDays.None, snoozeMinutes: 12, referenceTime: refUtc);

        engine.SnoozeAlarm(id, overrideSnoozeMinutes: 0, referenceTime: refUtc);
        Assert.Equal(refUtc.AddMinutes(12), engine.GetAlarm(id)!.NextOccurrence);
    }

    [Fact]
    public void UpdateAlarmDetails_ClearsIsRingingState()
    {
        var engine = new AlarmEngine();
        var refTime = new DateTime(2026, 8, 17, 7, 0, 0, DateTimeKind.Local);
        Guid id = engine.CreateAlarm("Alarm", new TimeOnly(7, 0), AlarmDays.None, referenceTime: refTime.AddMinutes(-1));

        engine.CheckAndTriggerAlarms(refTime);
        Assert.True(engine.GetAlarm(id)!.IsRinging);

        engine.UpdateAlarmDetails(id, "Updated", new TimeOnly(8, 0), AlarmDays.None, "Alert_01", 10);
        Assert.False(engine.GetAlarm(id)!.IsRinging);
    }
}