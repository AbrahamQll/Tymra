using System;
using System.Collections.Generic;

namespace Tymra.Core;

[Flags]
public enum AlarmDays
{
    None = 0,
    Sunday = 1 << 0,
    Monday = 1 << 1,
    Tuesday = 1 << 2,
    Wednesday = 1 << 3,
    Thursday = 1 << 4,
    Friday = 1 << 5,
    Saturday = 1 << 6,
    Weekdays = Monday | Tuesday | Wednesday | Thursday | Friday,
    Weekends = Saturday | Sunday,
    Everyday = Weekdays | Weekends
}

public record AlarmItem(
    Guid Id,
    string Title,
    TimeOnly TimeOfDay,
    AlarmDays Days,
    string SoundName,
    bool IsEnabled,
    int SnoozeMinutes,
    DateTime? NextOccurrence,
    bool IsRinging,
    string TimeZoneId = "",
    string TimeZoneLabel = ""
);

public class AlarmEngine
{
    private class InternalAlarm
    {
        public Guid Id { get; }
        public string Title { get; set; }
        public TimeOnly TimeOfDay { get; set; }
        public AlarmDays Days { get; set; }
        public string SoundName { get; set; }
        public bool IsEnabled { get; set; } = true;
        public int SnoozeMinutes { get; set; } = 10;
        public DateTime? NextOccurrence { get; set; }
        public bool IsRinging { get; set; }
        public string TimeZoneId { get; set; } = "";
        public string TimeZoneLabel { get; set; } = "";

        public InternalAlarm(Guid id, string title, TimeOnly timeOfDay, AlarmDays days, string soundName, int snoozeMinutes, string timeZoneId = "", string timeZoneLabel = "")
        {
            Id = id;
            Title = string.IsNullOrWhiteSpace(title) ? "Alarm" : title.Trim();
            TimeOfDay = timeOfDay;
            Days = SanitizeDays(days);
            SoundName = string.IsNullOrWhiteSpace(soundName) ? "Alert_01" : soundName.Trim();
            SnoozeMinutes = snoozeMinutes <= 0 ? 10 : snoozeMinutes;
            TimeZoneId = string.IsNullOrWhiteSpace(timeZoneId) ? "" : timeZoneId.Trim();
            TimeZoneLabel = string.IsNullOrWhiteSpace(timeZoneLabel) ? "" : timeZoneLabel.Trim();
        }
    }

    private readonly Dictionary<Guid, InternalAlarm> _alarms = new();
    private readonly object _lock = new();

    public Guid CreateAlarm(string title, TimeOnly timeOfDay, AlarmDays days, string soundName = "Alert_01", int snoozeMinutes = 10, DateTime? referenceTime = null, Guid? customId = null, DateTime? explicitNextOccurrence = null, string timeZoneId = "", string timeZoneLabel = "")
    {
        lock (_lock)
        {
            var id = customId ?? Guid.NewGuid();
            var alarm = new InternalAlarm(id, title, timeOfDay, days, soundName, snoozeMinutes, timeZoneId, timeZoneLabel);
            DateTime refTime = referenceTime ?? DateTime.Now;
            alarm.NextOccurrence = explicitNextOccurrence ?? CalculateNextOccurrence(timeOfDay, alarm.Days, refTime, alarm.TimeZoneId);

            _alarms[alarm.Id] = alarm;
            return alarm.Id;
        }
    }

    public void RestoreAlarm(AlarmItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        lock (_lock)
        {
            AlarmDays validDays = SanitizeDays(item.Days);
            string tzId = string.IsNullOrWhiteSpace(item.TimeZoneId) ? "" : item.TimeZoneId.Trim();
            DateTime? nextOcc = null;
            if (item.IsEnabled)
            {
                nextOcc = item.NextOccurrence ?? CalculateNextOccurrence(item.TimeOfDay, validDays, DateTime.Now, tzId);
            }

            var alarm = new InternalAlarm(item.Id, item.Title, item.TimeOfDay, validDays, item.SoundName, item.SnoozeMinutes, tzId, item.TimeZoneLabel ?? "")
            {
                IsEnabled = item.IsEnabled,
                IsRinging = false,
                NextOccurrence = nextOcc
            };

            _alarms[alarm.Id] = alarm;
        }
    }

    public void UpdateAlarmDetails(Guid id, string title, TimeOnly timeOfDay, AlarmDays days, string soundName, int snoozeMinutes, string? timeZoneId = null, string? timeZoneLabel = null)
    {
        lock (_lock)
        {
            if (!_alarms.TryGetValue(id, out var alarm)) return;

            alarm.Title = string.IsNullOrWhiteSpace(title) ? "Alarm" : title.Trim();
            alarm.TimeOfDay = timeOfDay;
            alarm.Days = SanitizeDays(days);
            alarm.SoundName = string.IsNullOrWhiteSpace(soundName) ? "Alert_01" : soundName.Trim();
            alarm.SnoozeMinutes = snoozeMinutes <= 0 ? 10 : snoozeMinutes;
            if (timeZoneId != null) alarm.TimeZoneId = timeZoneId.Trim();
            if (timeZoneLabel != null) alarm.TimeZoneLabel = timeZoneLabel.Trim();
            alarm.IsRinging = false;

            if (alarm.IsEnabled)
            {
                alarm.NextOccurrence = CalculateNextOccurrence(alarm.TimeOfDay, alarm.Days, DateTime.Now, alarm.TimeZoneId);
            }
        }
    }

    public void SetAlarmTimeZone(Guid id, string timeZoneId, string timeZoneLabel, DateTime? referenceTime = null)
    {
        lock (_lock)
        {
            if (!_alarms.TryGetValue(id, out var alarm)) return;

            alarm.TimeZoneId = string.IsNullOrWhiteSpace(timeZoneId) ? "" : timeZoneId.Trim();
            alarm.TimeZoneLabel = string.IsNullOrWhiteSpace(timeZoneLabel) ? "" : timeZoneLabel.Trim();
            alarm.IsRinging = false;

            if (alarm.IsEnabled)
            {
                DateTime refTime = referenceTime ?? DateTime.Now;
                alarm.NextOccurrence = CalculateNextOccurrence(alarm.TimeOfDay, alarm.Days, refTime, alarm.TimeZoneId);
            }
        }
    }

    public void ToggleAlarm(Guid id, bool isEnabled, DateTime? referenceTime = null)
    {
        lock (_lock)
        {
            if (!_alarms.TryGetValue(id, out var alarm)) return;

            alarm.IsEnabled = isEnabled;
            alarm.IsRinging = false;

            if (isEnabled)
            {
                DateTime refTime = referenceTime ?? DateTime.Now;
                alarm.NextOccurrence = CalculateNextOccurrence(alarm.TimeOfDay, alarm.Days, refTime, alarm.TimeZoneId);
            }
            else
            {
                alarm.NextOccurrence = null;
            }
        }
    }

    public void DeleteAlarm(Guid id)
    {
        lock (_lock)
        {
            _alarms.Remove(id);
        }
    }

    public void SnoozeAlarm(Guid id, int? overrideSnoozeMinutes = null, DateTime? referenceTime = null)
    {
        lock (_lock)
        {
            if (!_alarms.TryGetValue(id, out var alarm)) return;
            if (!alarm.IsEnabled)
            {
                alarm.IsRinging = false;
                return;
            }

            alarm.IsRinging = false;
            int minutes = (overrideSnoozeMinutes.HasValue && overrideSnoozeMinutes.Value > 0)
                ? overrideSnoozeMinutes.Value
                : alarm.SnoozeMinutes;

            DateTime refTime = referenceTime ?? DateTime.Now;
            if (refTime.Kind == DateTimeKind.Utc)
            {
                alarm.NextOccurrence = refTime.AddMinutes(minutes);
            }
            else
            {
                DateTimeOffset refOffset = ToSafeDateTimeOffset(refTime);
                DateTime targetLocal = refOffset.ToUniversalTime().AddMinutes(minutes).ToLocalTime().DateTime;
                alarm.NextOccurrence = refTime.Kind == DateTimeKind.Unspecified
                    ? DateTime.SpecifyKind(targetLocal, DateTimeKind.Unspecified)
                    : targetLocal;
            }
        }
    }

    public void DismissAlarm(Guid id, DateTime? referenceTime = null)
    {
        lock (_lock)
        {
            if (!_alarms.TryGetValue(id, out var alarm)) return;

            alarm.IsRinging = false;
            if (!alarm.IsEnabled)
            {
                alarm.NextOccurrence = null;
                return;
            }

            DateTime refTime = referenceTime ?? DateTime.Now;

            if (alarm.Days == AlarmDays.None)
            {
                alarm.IsEnabled = false;
                alarm.NextOccurrence = null;
            }
            else
            {
                DateTime nextRef = refTime.Kind == DateTimeKind.Utc
                    ? refTime.AddSeconds(1)
                    : ToSafeDateTimeOffset(refTime).ToUniversalTime().AddSeconds(1).ToLocalTime().DateTime;
                if (refTime.Kind == DateTimeKind.Unspecified)
                {
                    nextRef = DateTime.SpecifyKind(nextRef, DateTimeKind.Unspecified);
                }

                alarm.NextOccurrence = CalculateNextOccurrence(alarm.TimeOfDay, alarm.Days, nextRef, alarm.TimeZoneId);
            }
        }
    }

    public IReadOnlyList<AlarmItem> CheckAndTriggerAlarms(DateTime currentLocalTime)
    {
        lock (_lock)
        {
            var triggered = new List<AlarmItem>();

            foreach (var alarm in _alarms.Values)
            {
                if (!alarm.IsEnabled || alarm.NextOccurrence == null || alarm.IsRinging) continue;

                bool isDue = (currentLocalTime.Kind == DateTimeKind.Utc && alarm.NextOccurrence.Value.Kind == DateTimeKind.Utc)
                    ? currentLocalTime >= alarm.NextOccurrence.Value
                    : ToSafeDateTimeOffset(currentLocalTime) >= ToSafeDateTimeOffset(alarm.NextOccurrence.Value);

                if (isDue)
                {
                    alarm.IsRinging = true;
                    triggered.Add(ToItem(alarm));
                }
            }

            return triggered;
        }
    }

    public AlarmItem? GetAlarm(Guid id)
    {
        lock (_lock)
        {
            if (!_alarms.TryGetValue(id, out var alarm)) return null;
            return ToItem(alarm);
        }
    }

    public IReadOnlyList<AlarmItem> GetAllAlarms()
    {
        lock (_lock)
        {
            var list = new List<AlarmItem>(_alarms.Count);
            foreach (var alarm in _alarms.Values)
            {
                list.Add(ToItem(alarm));
            }
            return list;
        }
    }

    public static TimeZoneInfo ResolveAlarmTimeZone(string? timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return TimeZoneInfo.Local;
        }

        return WorldClockEngine.ResolveTimeZone(timeZoneId);
    }

    public static DateTime CalculateNextOccurrence(TimeOnly alarmTime, AlarmDays days, DateTime referenceTime)
        => CalculateNextOccurrence(alarmTime, days, referenceTime, null);

    public static DateTime CalculateNextOccurrence(TimeOnly alarmTime, AlarmDays days, DateTime referenceTime, string? timeZoneId)
    {
        AlarmDays validDays = SanitizeDays(days);

        if (!string.IsNullOrWhiteSpace(timeZoneId))
        {
            TimeZoneInfo targetTz = ResolveAlarmTimeZone(timeZoneId);
            DateTime refUtc = referenceTime.Kind == DateTimeKind.Utc
                ? referenceTime
                : ToSafeDateTimeOffset(referenceTime).UtcDateTime;

            DateTime refInZone = TimeZoneInfo.ConvertTimeFromUtc(refUtc, targetTz);
            DateTime baseCandidateInZone = refInZone.Date.Add(alarmTime.ToTimeSpan());

            DateTime ConvertTargetWallClockToResult(DateTime wallClockInZone)
            {
                DateTime resolvedWall = ResolveValidTimeInZone(wallClockInZone, targetTz);
                TimeSpan offset = targetTz.GetUtcOffset(resolvedWall);
                DateTime utcInstant = new DateTimeOffset(resolvedWall, offset).UtcDateTime;

                return referenceTime.Kind switch
                {
                    DateTimeKind.Utc => utcInstant,
                    DateTimeKind.Unspecified => DateTime.SpecifyKind(utcInstant.ToLocalTime(), DateTimeKind.Unspecified),
                    _ => utcInstant.ToLocalTime()
                };
            }

            if (validDays == AlarmDays.None)
            {
                DateTime todayResolved = ResolveValidTimeInZone(baseCandidateInZone, targetTz);
                DateTime todayUtc = new DateTimeOffset(todayResolved, targetTz.GetUtcOffset(todayResolved)).UtcDateTime;
                DateTime chosenWall = todayUtc > refUtc ? todayResolved : baseCandidateInZone.AddDays(1);
                return ConvertTargetWallClockToResult(chosenWall);
            }

            for (int dayOffset = 0; dayOffset < 8; dayOffset++)
            {
                DateTime candidateWall = ResolveValidTimeInZone(baseCandidateInZone.AddDays(dayOffset), targetTz);
                DateTime candidateUtc = new DateTimeOffset(candidateWall, targetTz.GetUtcOffset(candidateWall)).UtcDateTime;
                if (candidateUtc <= refUtc) continue;

                AlarmDays dayFlag = GetFlagForDayOfWeek(candidateWall.DayOfWeek);
                if ((validDays & dayFlag) != AlarmDays.None)
                {
                    return ConvertTargetWallClockToResult(candidateWall);
                }
            }

            return ConvertTargetWallClockToResult(baseCandidateInZone.AddDays(1));
        }

        DateTime candidateDate = referenceTime.Date;
        DateTime candidateTime = candidateDate.Add(alarmTime.ToTimeSpan());

        if (validDays == AlarmDays.None)
        {
            DateTime raw = candidateTime > referenceTime ? candidateTime : candidateTime.AddDays(1);
            return ResolveValidLocalTime(raw, referenceTime.Kind);
        }

        for (int dayOffset = 0; dayOffset < 8; dayOffset++)
        {
            DateTime checkTime = ResolveValidLocalTime(candidateTime.AddDays(dayOffset), referenceTime.Kind);
            if (checkTime <= referenceTime) continue;

            AlarmDays dayFlag = GetFlagForDayOfWeek(checkTime.DayOfWeek);
            if ((validDays & dayFlag) != AlarmDays.None)
            {
                return checkTime;
            }
        }

        return ResolveValidLocalTime(candidateTime.AddDays(1), referenceTime.Kind);
    }

    public static DateTime ResolveValidTimeInZone(DateTime candidate, TimeZoneInfo tz)
    {
        DateTime unspecified = DateTime.SpecifyKind(candidate, DateTimeKind.Unspecified);
        if (!tz.IsInvalidTime(unspecified))
        {
            return unspecified;
        }

        for (int m = 1; m <= 180; m++)
        {
            DateTime shifted = unspecified.AddMinutes(m);
            if (!tz.IsInvalidTime(shifted))
            {
                return shifted;
            }
        }

        return unspecified.AddHours(1);
    }

    public static DateTime ResolveValidLocalTime(DateTime candidate, DateTimeKind kind = DateTimeKind.Local)
    {
        if (kind == DateTimeKind.Utc)
        {
            return candidate.Kind == DateTimeKind.Utc
                ? candidate
                : DateTime.SpecifyKind(candidate, DateTimeKind.Utc);
        }

        var localTz = TimeZoneInfo.Local;
        DateTime unspecified = DateTime.SpecifyKind(candidate, DateTimeKind.Unspecified);
        if (!localTz.IsInvalidTime(unspecified))
        {
            return candidate.Kind == kind
                ? candidate
                : DateTime.SpecifyKind(candidate, kind);
        }

        // Advance past DST spring-forward gap in 1-minute increments (gaps are typically 30-60 mins).
        for (int m = 1; m <= 180; m++)
        {
            DateTime shifted = unspecified.AddMinutes(m);
            if (!localTz.IsInvalidTime(shifted))
            {
                return DateTime.SpecifyKind(shifted, kind);
            }
        }

        return DateTime.SpecifyKind(unspecified.AddHours(1), kind);
    }

    public static string FormatTimeUntil(DateTime? nextOccurrence, DateTime referenceTime)
    {
        if (nextOccurrence == null) return "Alarm is off";

        TimeSpan delta = (nextOccurrence.Value.Kind == DateTimeKind.Utc && referenceTime.Kind == DateTimeKind.Utc)
            ? nextOccurrence.Value - referenceTime
            : ToSafeDateTimeOffset(nextOccurrence.Value) - ToSafeDateTimeOffset(referenceTime);

        if (delta <= TimeSpan.Zero) return "Ringing now";

        if (delta.TotalDays >= 1)
        {
            int days = (int)delta.TotalDays;
            int hours = delta.Hours;
            return hours == 0
                ? $"Rings in {days} day{(days > 1 ? "s" : "")}"
                : $"Rings in {days} day{(days > 1 ? "s" : "")} {hours} hr{(hours > 1 ? "s" : "")}";
        }

        if (delta.TotalHours >= 1)
        {
            int hours = (int)delta.TotalHours;
            int mins = delta.Minutes;
            return mins == 0
                ? $"Rings in {hours} hr{(hours > 1 ? "s" : "")}"
                : $"Rings in {hours} hr{(hours > 1 ? "s" : "")} {mins} min{(mins > 1 ? "s" : "")}";
        }

        if (delta.TotalSeconds < 60)
        {
            int secs = Math.Max(1, (int)Math.Ceiling(delta.TotalSeconds));
            if (secs >= 60) return "Rings in 1 minute";
            return $"Rings in {secs} sec";
        }

        int totalMins = Math.Max(1, (int)delta.TotalMinutes);
        return $"Rings in {totalMins} minute{(totalMins > 1 ? "s" : "")}";
    }

    private static AlarmDays SanitizeDays(AlarmDays days) => days & AlarmDays.Everyday;

    private static DateTimeOffset ToSafeDateTimeOffset(DateTime dt)
    {
        if (dt.Kind == DateTimeKind.Utc)
        {
            return new DateTimeOffset(dt, TimeSpan.Zero);
        }

        var localTz = TimeZoneInfo.Local;
        DateTime unspecified = DateTime.SpecifyKind(dt, DateTimeKind.Unspecified);
        if (localTz.IsInvalidTime(unspecified))
        {
            dt = ResolveValidLocalTime(dt, DateTimeKind.Local);
        }

        return new DateTimeOffset(dt);
    }

    private static AlarmDays GetFlagForDayOfWeek(DayOfWeek day)
    {
        return day switch
        {
            DayOfWeek.Sunday => AlarmDays.Sunday,
            DayOfWeek.Monday => AlarmDays.Monday,
            DayOfWeek.Tuesday => AlarmDays.Tuesday,
            DayOfWeek.Wednesday => AlarmDays.Wednesday,
            DayOfWeek.Thursday => AlarmDays.Thursday,
            DayOfWeek.Friday => AlarmDays.Friday,
            DayOfWeek.Saturday => AlarmDays.Saturday,
            _ => AlarmDays.None
        };
    }

    private static AlarmItem ToItem(InternalAlarm alarm)
    {
        return new AlarmItem(
            Id: alarm.Id,
            Title: alarm.Title,
            TimeOfDay: alarm.TimeOfDay,
            Days: alarm.Days,
            SoundName: alarm.SoundName,
            IsEnabled: alarm.IsEnabled,
            SnoozeMinutes: alarm.SnoozeMinutes,
            NextOccurrence: alarm.NextOccurrence,
            IsRinging: alarm.IsRinging,
            TimeZoneId: alarm.TimeZoneId,
            TimeZoneLabel: alarm.TimeZoneLabel
        );
    }
}
