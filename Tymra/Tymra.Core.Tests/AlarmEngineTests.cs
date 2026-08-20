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
        Guid id = engine.CreateAlarm("Morning Workout", new TimeOnly(7, 30), AlarmDays.None, referenceUtc: refUtc);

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
        Guid id = engine.CreateAlarm("Alarm", new TimeOnly(7, 0), AlarmDays.None, snoozeMinutes: 10, referenceUtc: refUtc);

        engine.CheckAndTriggerAlarms(refUtc);
        engine.SnoozeAlarm(id, referenceUtc: refUtc);

        var alarm = engine.GetAlarm(id);
        Assert.NotNull(alarm);
        Assert.False(alarm.IsRinging);
        Assert.Equal(refUtc.AddMinutes(10), alarm.NextOccurrenceUtc);
    }

    [Fact]
    public void ToggleAlarm_DisablesAndClearsOccurrence()
    {
        var engine = new AlarmEngine();
        var refUtc = new DateTime(2026, 8, 17, 7, 0, 0, DateTimeKind.Utc);
        Guid id = engine.CreateAlarm("Alarm", new TimeOnly(8, 0), AlarmDays.None, referenceUtc: refUtc);

        engine.ToggleAlarm(id, false);

        var alarm = engine.GetAlarm(id);
        Assert.NotNull(alarm);
        Assert.False(alarm.IsEnabled);
        Assert.Null(alarm.NextOccurrenceUtc);
    }
}