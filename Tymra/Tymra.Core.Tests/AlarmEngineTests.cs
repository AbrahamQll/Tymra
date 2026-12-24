using System;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class AlarmEngineTests
{
    [Fact]
    public void CalculateNextOccurrence_OneTimeAlarm_FutureToday_ReturnsToday()
    {
        var refUtc = new DateTime(2026, 8, 17, 10, 0, 0, DateTimeKind.Utc);
        var alarmTime = new TimeOnly(11, 0);

        DateTime next = AlarmEngine.CalculateNextOccurrence(alarmTime, AlarmDays.None, refUtc);
        Assert.Equal(new DateTime(2026, 8, 17, 11, 0, 0, DateTimeKind.Utc), next);
    }

    [Fact]
    public void CalculateNextOccurrence_OneTimeAlarm_PastToday_ReturnsTomorrow()
    {
        var refUtc = new DateTime(2026, 8, 17, 12, 0, 0, DateTimeKind.Utc);
        var alarmTime = new TimeOnly(10, 0);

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
    public void CalculateNextOccurrence_InvalidHighDayBits_SanitizedToOneTime()
    {
        var refUtc = new DateTime(2026, 8, 17, 10, 0, 0, DateTimeKind.Utc);
        DateTime next = AlarmEngine.CalculateNextOccurrence(new TimeOnly(11, 0), (AlarmDays)128, refUtc);

        Assert.Equal(new DateTime(2026, 8, 17, 11, 0, 0, DateTimeKind.Utc), next);
    }

    [Fact]
    public void CheckAndTriggerAlarms_FiresMatchingAlarm()
    {
        var engine = new AlarmEngine();
        var refUtc = new DateTime(2026, 8, 17, 7, 0, 0, DateTimeKind.Utc);
        Guid id = engine.CreateAlarm("Morning Workout", new TimeOnly(7, 30), AlarmDays.None, referenceTime: refUtc);

        var triggerBefore = engine.CheckAndTriggerAlarms(refUtc.AddMinutes(15));
        Assert.Empty(triggerBefore);

        var triggerAtTime = engine.CheckAndTriggerAlarms(refUtc.AddMinutes(30));
        Assert.Single(triggerAtTime);
        Assert.Equal(id, triggerAtTime[0].Id);
        Assert.True(triggerAtTime[0].IsRinging);
    }

    [Fact]
    public void SnoozeAlarm_WhenRinging_ClearsRingingAndReschedulesBySnoozeMinutes()
    {
        var engine = new AlarmEngine();
        var createTime = new DateTime(2026, 8, 17, 6, 55, 0, DateTimeKind.Utc);
        var ringTime = new DateTime(2026, 8, 17, 7, 0, 0, DateTimeKind.Utc);
        Guid id = engine.CreateAlarm("Alarm", new TimeOnly(7, 0), AlarmDays.None, snoozeMinutes: 10, referenceTime: createTime);

        var triggered = engine.CheckAndTriggerAlarms(ringTime);
        Assert.Single(triggered);
        Assert.True(engine.GetAlarm(id)!.IsRinging);

        engine.SnoozeAlarm(id, referenceTime: ringTime);

        var alarm = engine.GetAlarm(id);
        Assert.NotNull(alarm);
        Assert.False(alarm.IsRinging);
        Assert.Equal(ringTime.AddMinutes(10), alarm.NextOccurrence);
    }

    [Fact]
    public void DismissAlarm_OneTime_DisablesAndClearsOccurrence()
    {
        var engine = new AlarmEngine();
        var createTime = new DateTime(2026, 8, 17, 6, 55, 0, DateTimeKind.Utc);
        var ringTime = new DateTime(2026, 8, 17, 7, 0, 0, DateTimeKind.Utc);
        Guid id = engine.CreateAlarm("One-Time", new TimeOnly(7, 0), AlarmDays.None, referenceTime: createTime);

        engine.CheckAndTriggerAlarms(ringTime);
        Assert.True(engine.GetAlarm(id)!.IsRinging);

        engine.DismissAlarm(id, referenceTime: ringTime);

        var alarm = engine.GetAlarm(id)!;
        Assert.False(alarm.IsRinging);
        Assert.False(alarm.IsEnabled);
        Assert.Null(alarm.NextOccurrence);
    }

    [Fact]
    public void DismissAlarm_Recurring_StaysEnabledAndSchedulesNextMatchingDay()
    {
        var engine = new AlarmEngine();
        // Monday Aug 17, 2026 -> recurring Mon & Wed
        var createTime = new DateTime(2026, 8, 17, 6, 55, 0, DateTimeKind.Utc);
        var ringTime = new DateTime(2026, 8, 17, 7, 0, 0, DateTimeKind.Utc);
        Guid id = engine.CreateAlarm("Standup", new TimeOnly(7, 0), AlarmDays.Monday | AlarmDays.Wednesday, referenceTime: createTime);

        engine.CheckAndTriggerAlarms(ringTime);
        Assert.True(engine.GetAlarm(id)!.IsRinging);

        engine.DismissAlarm(id, referenceTime: ringTime);

        var alarm = engine.GetAlarm(id)!;
        Assert.False(alarm.IsRinging);
        Assert.True(alarm.IsEnabled);
        Assert.Equal(new DateTime(2026, 8, 19, 7, 0, 0, DateTimeKind.Utc), alarm.NextOccurrence);
    }

    [Fact]
    public void SnoozeAndDismiss_OnDisabledAlarm_AreNoOps()
    {
        var engine = new AlarmEngine();
        var refUtc = new DateTime(2026, 8, 17, 7, 0, 0, DateTimeKind.Utc);
        Guid id = engine.CreateAlarm("Disabled", new TimeOnly(8, 0), AlarmDays.Everyday, referenceTime: refUtc);

        engine.ToggleAlarm(id, false);
        Assert.Null(engine.GetAlarm(id)!.NextOccurrence);

        engine.SnoozeAlarm(id, overrideSnoozeMinutes: 5, referenceTime: refUtc);
        Assert.Null(engine.GetAlarm(id)!.NextOccurrence);
        Assert.False(engine.GetAlarm(id)!.IsEnabled);

        engine.DismissAlarm(id, referenceTime: refUtc);
        Assert.Null(engine.GetAlarm(id)!.NextOccurrence);
        Assert.False(engine.GetAlarm(id)!.IsEnabled);
    }

    [Fact]
    public void DeleteAlarm_RemovesFromEngine()
    {
        var engine = new AlarmEngine();
        Guid id = engine.CreateAlarm("Temp", new TimeOnly(9, 0), AlarmDays.None);

        Assert.NotNull(engine.GetAlarm(id));
        engine.DeleteAlarm(id);
        Assert.Null(engine.GetAlarm(id));
        Assert.Empty(engine.GetAllAlarms());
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

    [Fact]
    public void FormatTimeUntil_HandlesEdgeCasesAndZeroSubUnitsCleanly()
    {
        var now = new DateTime(2026, 8, 17, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal("Alarm is off", AlarmEngine.FormatTimeUntil(null, now));
        Assert.Equal("Ringing now", AlarmEngine.FormatTimeUntil(now, now));
        Assert.Equal("Ringing now", AlarmEngine.FormatTimeUntil(now.AddSeconds(-5), now));

        // 59.4s previously printed "Rings in 60 sec"; must now print "Rings in 1 minute"
        Assert.Equal("Rings in 1 minute", AlarmEngine.FormatTimeUntil(now.AddSeconds(59.4), now));
        Assert.Equal("Rings in 30 sec", AlarmEngine.FormatTimeUntil(now.AddSeconds(30), now));
        Assert.Equal("Rings in 1 minute", AlarmEngine.FormatTimeUntil(now.AddMinutes(1), now));
        Assert.Equal("Rings in 5 minutes", AlarmEngine.FormatTimeUntil(now.AddMinutes(5), now));

        // Zero sub-units omitted
        Assert.Equal("Rings in 1 hr", AlarmEngine.FormatTimeUntil(now.AddHours(1), now));
        Assert.Equal("Rings in 2 hrs 15 mins", AlarmEngine.FormatTimeUntil(now.AddHours(2).AddMinutes(15), now));
        Assert.Equal("Rings in 2 days", AlarmEngine.FormatTimeUntil(now.AddDays(2), now));
        Assert.Equal("Rings in 1 day 3 hrs", AlarmEngine.FormatTimeUntil(now.AddDays(1).AddHours(3), now));
    }

    [Fact]
    public void ResolveValidLocalTime_AppliesRequestedKindAndReturnsValidLocalTime()
    {
        var unspecifiedCandidate = new DateTime(2026, 8, 17, 9, 30, 0, DateTimeKind.Unspecified);
        DateTime resolvedLocal = AlarmEngine.ResolveValidLocalTime(unspecifiedCandidate, DateTimeKind.Local);
        Assert.Equal(DateTimeKind.Local, resolvedLocal.Kind);
        Assert.False(TimeZoneInfo.Local.IsInvalidTime(DateTime.SpecifyKind(resolvedLocal, DateTimeKind.Unspecified)));

        DateTime resolvedUtc = AlarmEngine.ResolveValidLocalTime(unspecifiedCandidate, DateTimeKind.Utc);
        Assert.Equal(DateTimeKind.Utc, resolvedUtc.Kind);

        DateTime localRef = new DateTime(2026, 8, 17, 9, 0, 0, DateTimeKind.Local);
        DateTime nextLocal = AlarmEngine.CalculateNextOccurrence(new TimeOnly(9, 30), AlarmDays.None, localRef);
        Assert.Equal(DateTimeKind.Local, nextLocal.Kind);
        Assert.Equal(new DateTime(2026, 8, 17, 9, 30, 0, DateTimeKind.Local), nextLocal);
    }

    [Fact]
    public void CalculateNextOccurrence_WithWorldTimeZone_SchedulesExactUtcInstantForRemoteCity()
    {
        // Reference: 2026-08-17 00:00:00 UTC -> In Asia/Tokyo (UTC+9), it is 09:00:00 on Aug 17
        var refUtc = new DateTime(2026, 8, 17, 0, 0, 0, DateTimeKind.Utc);

        // Set alarm for 10:30 AM Tokyo time -> must fire at 01:30:00 UTC on Aug 17
        DateTime nextUtc = AlarmEngine.CalculateNextOccurrence(new TimeOnly(10, 30), AlarmDays.None, refUtc, "Asia/Tokyo");
        Assert.Equal(new DateTime(2026, 8, 17, 1, 30, 0, DateTimeKind.Utc), nextUtc);

        // Set alarm for 08:00 AM Tokyo time (already passed today in Tokyo) -> must fire next day at 23:00 UTC on Aug 17 (= Aug 18 08:00 JST)
        DateTime nextDayUtc = AlarmEngine.CalculateNextOccurrence(new TimeOnly(8, 0), AlarmDays.None, refUtc, "Asia/Tokyo");
        Assert.Equal(new DateTime(2026, 8, 17, 23, 0, 0, DateTimeKind.Utc), nextDayUtc);
    }

    [Fact]
    public void SetAlarmTimeZone_UpdatesZoneAndRecalculatesOccurrence()
    {
        var engine = new AlarmEngine();
        var refUtc = new DateTime(2026, 8, 17, 12, 0, 0, DateTimeKind.Utc);
        Guid id = engine.CreateAlarm("Tokyo Standup", new TimeOnly(9, 0), AlarmDays.Everyday, referenceTime: refUtc, timeZoneId: "UTC", timeZoneLabel: "UTC");

        engine.SetAlarmTimeZone(id, "Asia/Tokyo", "Tokyo, Japan", refUtc);
        var alarm = engine.GetAlarm(id)!;

        Assert.Equal("Asia/Tokyo", alarm.TimeZoneId);
        Assert.Equal("Tokyo, Japan", alarm.TimeZoneLabel);
        // 12:00 UTC is 21:00 JST -> next 09:00 JST is 00:00 UTC next day (Aug 18)
        Assert.Equal(new DateTime(2026, 8, 18, 0, 0, 0, DateTimeKind.Utc), alarm.NextOccurrence);
    }
}
