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
    DateTime? NextOccurrenceUtc,
    bool IsRinging
);

public class AlarmEngine
{
    private class InternalAlarm
    {
        public Guid Id { get; } = Guid.NewGuid();
        public string Title { get; set; }
        public TimeOnly TimeOfDay { get; set; }
        public AlarmDays Days { get; set; }
        public string SoundName { get; set; }
        public bool IsEnabled { get; set; } = true;
        public int SnoozeMinutes { get; set; } = 10;
        public DateTime? NextOccurrenceUtc { get; set; }
        public bool IsRinging { get; set; }

        public InternalAlarm(string title, TimeOnly timeOfDay, AlarmDays days, string soundName, int snoozeMinutes)
        {
            Title = string.IsNullOrWhiteSpace(title) ? "Alarm" : title;
            TimeOfDay = timeOfDay;
            Days = days;
            SoundName = string.IsNullOrWhiteSpace(soundName) ? "Chimes" : soundName;
            SnoozeMinutes = snoozeMinutes <= 0 ? 10 : snoozeMinutes;
        }
    }

    private readonly Dictionary<Guid, InternalAlarm> _alarms = new();
    private readonly object _lock = new();

    public Guid CreateAlarm(string title, TimeOnly timeOfDay, AlarmDays days, string soundName = "Chimes", int snoozeMinutes = 10, DateTime? referenceUtc = null)
    {
        lock (_lock)
        {
            var alarm = new InternalAlarm(title, timeOfDay, days, soundName, snoozeMinutes);
            DateTime refTime = referenceUtc ?? DateTime.UtcNow;
            alarm.NextOccurrenceUtc = CalculateNextOccurrence(timeOfDay, days, refTime);

            _alarms[alarm.Id] = alarm;
            return alarm.Id;
        }
    }

    public void ToggleAlarm(Guid id, bool isEnabled, DateTime? referenceUtc = null)
    {
        lock (_lock)
        {
            if (!_alarms.TryGetValue(id, out var alarm)) return;

            alarm.IsEnabled = isEnabled;
            alarm.IsRinging = false;

            if (isEnabled)
            {
                DateTime refTime = referenceUtc ?? DateTime.UtcNow;
                alarm.NextOccurrenceUtc = CalculateNextOccurrence(alarm.TimeOfDay, alarm.Days, refTime);
            }
            else
            {
                alarm.NextOccurrenceUtc = null;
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

    public void SnoozeAlarm(Guid id, DateTime? referenceUtc = null)
    {
        lock (_lock)
        {
            if (!_alarms.TryGetValue(id, out var alarm)) return;

            alarm.IsRinging = false;
            DateTime refTime = referenceUtc ?? DateTime.UtcNow;
            alarm.NextOccurrenceUtc = refTime.AddMinutes(alarm.SnoozeMinutes);
        }
    }

    public void DismissAlarm(Guid id, DateTime? referenceUtc = null)
    {
        lock (_lock)
        {
            if (!_alarms.TryGetValue(id, out var alarm)) return;

            alarm.IsRinging = false;
            if (alarm.Days == AlarmDays.None)
            {
                alarm.IsEnabled = false;
                alarm.NextOccurrenceUtc = null;
            }
            else
            {
                DateTime refTime = referenceUtc ?? DateTime.UtcNow;
                alarm.NextOccurrenceUtc = CalculateNextOccurrence(alarm.TimeOfDay, alarm.Days, refTime.AddSeconds(1));
            }
        }
    }

    public IReadOnlyList<AlarmItem> CheckAndTriggerAlarms(DateTime currentUtc)
    {
        lock (_lock)
        {
            var triggered = new List<AlarmItem>();

            foreach (var alarm in _alarms.Values)
            {
                if (!alarm.IsEnabled || alarm.NextOccurrenceUtc == null) continue;

                if (currentUtc >= alarm.NextOccurrenceUtc.Value)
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

    public static DateTime CalculateNextOccurrence(TimeOnly alarmTime, AlarmDays days, DateTime referenceUtc)
    {
        DateTime candidateDate = referenceUtc.Date;
        DateTime candidateTime = candidateDate.Add(alarmTime.ToTimeSpan());

        if (days == AlarmDays.None)
        {
            return candidateTime > referenceUtc ? candidateTime : candidateTime.AddDays(1);
        }

        for (int dayOffset = 0; dayOffset < 8; dayOffset++)
        {
            DateTime checkTime = candidateTime.AddDays(dayOffset);
            if (checkTime <= referenceUtc) continue;

            AlarmDays dayFlag = GetFlagForDayOfWeek(checkTime.DayOfWeek);
            if ((days & dayFlag) != AlarmDays.None)
            {
                return checkTime;
            }
        }

        return candidateTime.AddDays(1);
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
            NextOccurrenceUtc: alarm.NextOccurrenceUtc,
            IsRinging: alarm.IsRinging
        );
    }
}