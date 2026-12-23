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
    bool IsRinging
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

        public InternalAlarm(Guid id, string title, TimeOnly timeOfDay, AlarmDays days, string soundName, int snoozeMinutes)
        {
            Id = id;
            Title = string.IsNullOrWhiteSpace(title) ? "Alarm" : title;
            TimeOfDay = timeOfDay;
            Days = days;
            SoundName = string.IsNullOrWhiteSpace(soundName) ? "Alert_01" : soundName;
            SnoozeMinutes = snoozeMinutes <= 0 ? 10 : snoozeMinutes;
        }
    }

    private readonly Dictionary<Guid, InternalAlarm> _alarms = new();
    private readonly object _lock = new();

    public Guid CreateAlarm(string title, TimeOnly timeOfDay, AlarmDays days, string soundName = "Alert_01", int snoozeMinutes = 10, DateTime? referenceTime = null, Guid? customId = null, DateTime? explicitNextOccurrence = null)
    {
        lock (_lock)
        {
            var id = customId ?? Guid.NewGuid();
            var alarm = new InternalAlarm(id, title, timeOfDay, days, soundName, snoozeMinutes);
            DateTime refTime = referenceTime ?? DateTime.Now;
            alarm.NextOccurrence = explicitNextOccurrence ?? CalculateNextOccurrence(timeOfDay, days, refTime);

            _alarms[alarm.Id] = alarm;
            return alarm.Id;
        }
    }

    public void RestoreAlarm(AlarmItem item)
    {
        lock (_lock)
        {
            DateTime? nextOcc = null;
            if (item.IsEnabled)
            {
                nextOcc = item.NextOccurrence ?? CalculateNextOccurrence(item.TimeOfDay, item.Days, DateTime.Now);
            }

            var alarm = new InternalAlarm(item.Id, item.Title, item.TimeOfDay, item.Days, item.SoundName, item.SnoozeMinutes)
            {
                IsEnabled = item.IsEnabled,
                IsRinging = false,
                NextOccurrence = nextOcc
            };

            _alarms[alarm.Id] = alarm;
        }
    }

    public void UpdateAlarmDetails(Guid id, string title, TimeOnly timeOfDay, AlarmDays days, string soundName, int snoozeMinutes)
    {
        lock (_lock)
        {
            if (!_alarms.TryGetValue(id, out var alarm)) return;

            alarm.Title = string.IsNullOrWhiteSpace(title) ? "Alarm" : title.Trim();
            alarm.TimeOfDay = timeOfDay;
            alarm.Days = days;
            alarm.SoundName = string.IsNullOrWhiteSpace(soundName) ? "Alert_01" : soundName;
            alarm.SnoozeMinutes = snoozeMinutes <= 0 ? 10 : snoozeMinutes;
            alarm.IsRinging = false;

            if (alarm.IsEnabled)
            {
                alarm.NextOccurrence = CalculateNextOccurrence(alarm.TimeOfDay, alarm.Days, DateTime.Now);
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
                alarm.NextOccurrence = CalculateNextOccurrence(alarm.TimeOfDay, alarm.Days, refTime);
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

            alarm.IsRinging = false;
            int minutes = (overrideSnoozeMinutes.HasValue && overrideSnoozeMinutes.Value > 0)
                ? overrideSnoozeMinutes.Value
                : alarm.SnoozeMinutes;
            DateTime refTime = referenceTime ?? DateTime.Now;
            alarm.NextOccurrence = refTime.AddMinutes(minutes);
        }
    }

    public void DismissAlarm(Guid id, DateTime? referenceTime = null)
    {
        lock (_lock)
        {
            if (!_alarms.TryGetValue(id, out var alarm)) return;

            alarm.IsRinging = false;
            DateTime refTime = referenceTime ?? DateTime.Now;

            if (alarm.Days == AlarmDays.None)
            {
                alarm.IsEnabled = false;
                alarm.NextOccurrence = null;
            }
            else
            {
                alarm.NextOccurrence = CalculateNextOccurrence(alarm.TimeOfDay, alarm.Days, refTime.AddSeconds(1));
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

                if (currentLocalTime >= alarm.NextOccurrence.Value)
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
            var list = new List<AlarmItem>();
            foreach (var alarm in _alarms.Values)
            {
                list.Add(ToItem(alarm));
            }
            return list;
        }
    }

    public static DateTime CalculateNextOccurrence(TimeOnly alarmTime, AlarmDays days, DateTime referenceTime)
    {
        DateTime candidateDate = referenceTime.Date;
        DateTime candidateTime = candidateDate.Add(alarmTime.ToTimeSpan());

        if (days == AlarmDays.None)
        {
            DateTime raw = candidateTime > referenceTime ? candidateTime : candidateTime.AddDays(1);
            return ResolveValidLocalTime(raw, referenceTime.Kind);
        }

        for (int dayOffset = 0; dayOffset < 8; dayOffset++)
        {
            DateTime checkTime = ResolveValidLocalTime(candidateTime.AddDays(dayOffset), referenceTime.Kind);
            if (checkTime <= referenceTime) continue;

            AlarmDays dayFlag = GetFlagForDayOfWeek(checkTime.DayOfWeek);
            if ((days & dayFlag) != AlarmDays.None)
            {
                return checkTime;
            }
        }

        return ResolveValidLocalTime(candidateTime.AddDays(1), referenceTime.Kind);
    }

    public static DateTime ResolveValidLocalTime(DateTime candidate, DateTimeKind kind = DateTimeKind.Local)
    {
        if (kind == DateTimeKind.Utc) return candidate;

        var localTz = TimeZoneInfo.Local;
        DateTime unspecified = DateTime.SpecifyKind(candidate, DateTimeKind.Unspecified);
        if (!localTz.IsInvalidTime(unspecified))
        {
            return candidate;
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

        TimeSpan delta = nextOccurrence.Value - referenceTime;
        if (delta <= TimeSpan.Zero) return "Ringing now";

        if (delta.TotalDays >= 1)
        {
            int days = (int)delta.TotalDays;
            int hours = delta.Hours;
            return $"Rings in {days} day{(days > 1 ? "s" : "")} {hours} hr{(hours > 1 ? "s" : "")}";
        }

        if (delta.TotalHours >= 1)
        {
            int hours = (int)delta.TotalHours;
            int mins = delta.Minutes;
            return $"Rings in {hours} hr{(hours > 1 ? "s" : "")} {mins} min{(mins > 1 ? "s" : "")}";
        }

        if (delta.TotalSeconds < 60)
        {
            int secs = Math.Max(1, (int)Math.Ceiling(delta.TotalSeconds));
            return $"Rings in {secs} sec";
        }

        int totalMins = Math.Max(1, (int)delta.TotalMinutes);
        return $"Rings in {totalMins} minute{(totalMins > 1 ? "s" : "")}";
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
            IsRinging: alarm.IsRinging
        );
    }
}