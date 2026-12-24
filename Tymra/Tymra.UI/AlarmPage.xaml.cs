using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using Tymra.Core;

namespace Tymra.UI
{
    public record CityTimeZoneSuggestion(string DisplayName, CityRecord City);

    public class AlarmCardViewModel : INotifyPropertyChanged
    {
        public Guid Id { get; set; }

        private string _title = "Alarm";
        public string Title
        {
            get => _title;
            set { _title = value; OnPropertyChanged(nameof(Title)); }
        }

        private int _hours = 7;
        public int Hours
        {
            get => _hours;
            set
            {
                int clamped = Math.Clamp(value, 0, 23);
                _hours = clamped;
                OnPropertyChanged(nameof(Hours));
                OnPropertyChanged(nameof(HoursDisplay));
                OnPropertyChanged(nameof(AmPmText));
            }
        }

        private int _minutes = 0;
        public int Minutes
        {
            get => _minutes;
            set
            {
                int clamped = Math.Clamp(value, 0, 59);
                _minutes = clamped;
                OnPropertyChanged(nameof(Minutes));
                OnPropertyChanged(nameof(MinutesDisplay));
            }
        }

        private int _seconds = 0;
        public int Seconds
        {
            get => _seconds;
            set
            {
                int clamped = Math.Clamp(value, 0, 59);
                _seconds = clamped;
                OnPropertyChanged(nameof(Seconds));
                OnPropertyChanged(nameof(SecondsDisplay));
            }
        }

        public string SecondsDisplay => $"{Seconds:D2}";
        public string HoursDisplay => $"{Hours:D2}";
        public string MinutesDisplay => $"{Minutes:D2}";
        public string AmPmText => Hours >= 12 ? "PM" : "AM";

        private AlarmDays _days = AlarmDays.Weekdays;
        public AlarmDays Days
        {
            get => _days;
            set
            {
                _days = value;
                OnPropertyChanged(nameof(Days));
                NotifyDayStyles();
            }
        }

        private bool _isEnabled = true;
        public bool IsEnabled
        {
            get => _isEnabled;
            set
            {
                _isEnabled = value;
                OnPropertyChanged(nameof(IsEnabled));
            }
        }

        private bool _isRinging;
        public bool IsRinging
        {
            get => _isRinging;
            set
            {
                _isRinging = value;
                OnPropertyChanged(nameof(IsRinging));
                OnPropertyChanged(nameof(RingingActionsVisibility));
            }
        }

        public Visibility RingingActionsVisibility => IsRinging ? Visibility.Visible : Visibility.Collapsed;

        private string _timeUntilText = "Calculating...";
        public string TimeUntilText
        {
            get => _timeUntilText;
            set { _timeUntilText = value; OnPropertyChanged(nameof(TimeUntilText)); }
        }

        // Multi-Layer LED Neon Underglow Brushes
        private Brush _cardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 180, 255));
        public Brush CardBorderBrush
        {
            get => _cardBorderBrush;
            set { _cardBorderBrush = value; OnPropertyChanged(nameof(CardBorderBrush)); }
        }

        private Brush _neonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(20, 0, 180, 255));
        public Brush NeonGlowBackgroundBrush
        {
            get => _neonGlowBackgroundBrush;
            set { _neonGlowBackgroundBrush = value; OnPropertyChanged(nameof(NeonGlowBackgroundBrush)); }
        }

        private Brush _accentTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 180, 255));
        public Brush AccentTextBrush
        {
            get => _accentTextBrush;
            set { _accentTextBrush = value; OnPropertyChanged(nameof(AccentTextBrush)); }
        }

        private Brush _ringsInBadgeBackground = new SolidColorBrush(Windows.UI.Color.FromArgb(30, 0, 180, 255));
        public Brush RingsInBadgeBackground
        {
            get => _ringsInBadgeBackground;
            set { _ringsInBadgeBackground = value; OnPropertyChanged(nameof(RingsInBadgeBackground)); }
        }

        private Brush _ringsInTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 200, 255));
        public Brush RingsInTextBrush
        {
            get => _ringsInTextBrush;
            set { _ringsInTextBrush = value; OnPropertyChanged(nameof(RingsInTextBrush)); }
        }

        // Day Pill Tags and Styles
        public string SunTag => $"{Id}|Sunday";
        public string MonTag => $"{Id}|Monday";
        public string TueTag => $"{Id}|Tuesday";
        public string WedTag => $"{Id}|Wednesday";
        public string ThuTag => $"{Id}|Thursday";
        public string FriTag => $"{Id}|Friday";
        public string SatTag => $"{Id}|Saturday";

        public Style? SunStyle => (Days & AlarmDays.Sunday) != 0 ? (Application.Current.Resources["AccentButtonStyle"] as Style) : null;
        public Style? MonStyle => (Days & AlarmDays.Monday) != 0 ? (Application.Current.Resources["AccentButtonStyle"] as Style) : null;
        public Style? TueStyle => (Days & AlarmDays.Tuesday) != 0 ? (Application.Current.Resources["AccentButtonStyle"] as Style) : null;
        public Style? WedStyle => (Days & AlarmDays.Wednesday) != 0 ? (Application.Current.Resources["AccentButtonStyle"] as Style) : null;
        public Style? ThuStyle => (Days & AlarmDays.Thursday) != 0 ? (Application.Current.Resources["AccentButtonStyle"] as Style) : null;
        public Style? FriStyle => (Days & AlarmDays.Friday) != 0 ? (Application.Current.Resources["AccentButtonStyle"] as Style) : null;
        public Style? SatStyle => (Days & AlarmDays.Saturday) != 0 ? (Application.Current.Resources["AccentButtonStyle"] as Style) : null;

        public void NotifyDayStyles()
        {
            OnPropertyChanged(nameof(SunStyle));
            OnPropertyChanged(nameof(MonStyle));
            OnPropertyChanged(nameof(TueStyle));
            OnPropertyChanged(nameof(WedStyle));
            OnPropertyChanged(nameof(ThuStyle));
            OnPropertyChanged(nameof(FriStyle));
            OnPropertyChanged(nameof(SatStyle));
        }

        public void NotifyDigitChanges()
        {
            OnPropertyChanged(nameof(Hours));
            OnPropertyChanged(nameof(Minutes));
            OnPropertyChanged(nameof(Seconds));
            OnPropertyChanged(nameof(HoursDisplay));
            OnPropertyChanged(nameof(MinutesDisplay));
            OnPropertyChanged(nameof(AmPmText));
            OnPropertyChanged(nameof(SecondsDisplay));
        }

        private int _snoozeMinutes = 10;
        public int SnoozeMinutes
        {
            get => _snoozeMinutes;
            set
            {
                _snoozeMinutes = value;
                OnPropertyChanged(nameof(SnoozeMinutes));
                OnPropertyChanged(nameof(SnoozeButtonText));
            }
        }

        public string SnoozeButtonText => $"Snooze (+{SnoozeMinutes}m)";

        public int SnoozeIndex
        {
            get => SnoozeMinutes switch { 5 => 0, 15 => 2, _ => 1 };
            set => SnoozeMinutes = value switch { 0 => 5, 2 => 15, _ => 10 };
        }

        private string _selectedSound = "Alert_01";
        public string SelectedSound
        {
            get => _selectedSound;
            set { _selectedSound = value; OnPropertyChanged(nameof(SelectedSound)); }
        }

        private string _timeZoneId = "";
        public string TimeZoneId
        {
            get => _timeZoneId;
            set
            {
                _timeZoneId = value ?? "";
                OnPropertyChanged(nameof(TimeZoneId));
                OnPropertyChanged(nameof(TimeZoneDisplayText));
                OnPropertyChanged(nameof(LocalEquivalentVisibility));
            }
        }

        private string _timeZoneLabel = "";
        public string TimeZoneLabel
        {
            get => _timeZoneLabel;
            set
            {
                _timeZoneLabel = value ?? "";
                OnPropertyChanged(nameof(TimeZoneLabel));
                OnPropertyChanged(nameof(TimeZoneDisplayText));
            }
        }

        public string TimeZoneDisplayText
        {
            get
            {
                if (string.IsNullOrWhiteSpace(TimeZoneId))
                {
                    return "Local Time";
                }

                string label = string.IsNullOrWhiteSpace(TimeZoneLabel) ? TimeZoneId : TimeZoneLabel;
                var tz = AlarmEngine.ResolveAlarmTimeZone(TimeZoneId);
                TimeSpan off = tz.GetUtcOffset(DateTime.UtcNow);
                string sign = off >= TimeSpan.Zero ? "+" : "-";
                string offStr = off.Minutes == 0
                    ? $"UTC{sign}{Math.Abs(off.Hours)}"
                    : $"UTC{sign}{Math.Abs(off.Hours)}:{Math.Abs(off.Minutes):D2}";
                return $"{label} ({offStr})";
            }
        }

        private string _localEquivalentText = "";
        public string LocalEquivalentText
        {
            get => _localEquivalentText;
            set
            {
                _localEquivalentText = value ?? "";
                OnPropertyChanged(nameof(LocalEquivalentText));
                OnPropertyChanged(nameof(LocalEquivalentVisibility));
            }
        }

        public Visibility LocalEquivalentVisibility =>
            (!string.IsNullOrWhiteSpace(TimeZoneId) && !string.IsNullOrWhiteSpace(LocalEquivalentText))
                ? Visibility.Visible
                : Visibility.Collapsed;

        public IReadOnlyList<string> AvailableSounds { get; set; } = new List<string>();

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed partial class AlarmPage : Page
    {
        private readonly DispatcherTimer _tickerTimer;
        private readonly ObservableCollection<AlarmCardViewModel> _alarmViewModels = new();
        private AlarmPersistenceRepository? _repository;
        private bool _isSyncing;
        private bool _isDialogOpen;

        // Cached brushes to avoid per-tick allocations
        private static readonly SolidColorBrush RingingBorderBrush = new(Windows.UI.Color.FromArgb(255, 255, 51, 75));
        private static readonly SolidColorBrush RingingGlowBrush = new(Windows.UI.Color.FromArgb(35, 255, 30, 60));
        private static readonly SolidColorBrush RingingBadgeBgBrush = new(Windows.UI.Color.FromArgb(50, 255, 30, 60));
        private static readonly SolidColorBrush RingingBadgeTextBrush = new(Windows.UI.Color.FromArgb(255, 255, 200, 200));

        private static readonly SolidColorBrush EnabledBorderBrush = new(Windows.UI.Color.FromArgb(255, 0, 180, 255));
        private static readonly SolidColorBrush EnabledGlowBrush = new(Windows.UI.Color.FromArgb(25, 0, 180, 255));
        private static readonly SolidColorBrush EnabledBadgeBgBrush = new(Windows.UI.Color.FromArgb(30, 0, 180, 255));
        private static readonly SolidColorBrush EnabledBadgeTextBrush = new(Windows.UI.Color.FromArgb(255, 0, 200, 255));

        private static readonly SolidColorBrush DisabledBorderBrush = new(Windows.UI.Color.FromArgb(140, 110, 120, 135));
        private static readonly SolidColorBrush DisabledGlowBrush = new(Windows.UI.Color.FromArgb(18, 128, 128, 128));
        private static readonly SolidColorBrush DisabledAccentTextBrush = new(Windows.UI.Color.FromArgb(255, 130, 140, 155));
        private static readonly SolidColorBrush DisabledBadgeBgBrush = new(Windows.UI.Color.FromArgb(28, 128, 128, 128));
        private static readonly SolidColorBrush DisabledBadgeTextBrush = new(Windows.UI.Color.FromArgb(255, 120, 130, 145));

        public AlarmPage()
        {
            this.InitializeComponent();

            AlarmsGridView.ItemsSource = _alarmViewModels;

            _repository = MainWindow.Current?.AlarmRepository;

            // 500ms ticker for updating live card countdowns while on this page
            _tickerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _tickerTimer.Tick += TickerTimer_Tick;
        }

        private void HandleItemDismissed(string type, Guid id)
        {
            if (type != "alarm") return;
            DispatcherQueue.TryEnqueue(() =>
            {
                var vm = FindVm(id);
                if (vm != null)
                {
                    var engine = MainWindow.Current?.AlarmEngine;
                    var updated = engine?.GetAlarm(id);
                    vm.IsRinging = false;
                    if (updated != null)
                    {
                        // Persist any metadata edits (Title/Sound/Snooze) made while the alarm was ringing
                        string desiredTitle = string.IsNullOrWhiteSpace(vm.Title) ? updated.Title : vm.Title.Trim();
                        string desiredSound = string.IsNullOrWhiteSpace(vm.SelectedSound) ? updated.SoundName : vm.SelectedSound.Trim();
                        int desiredSnooze = vm.SnoozeMinutes > 0 ? vm.SnoozeMinutes : updated.SnoozeMinutes;
                        if (engine != null &&
                            (!string.Equals(updated.Title, desiredTitle, StringComparison.Ordinal) ||
                             !string.Equals(updated.SoundName, desiredSound, StringComparison.Ordinal) ||
                             updated.SnoozeMinutes != desiredSnooze))
                        {
                            var patched = updated with { Title = desiredTitle, SoundName = desiredSound, SnoozeMinutes = desiredSnooze };
                            engine.RestoreAlarm(patched);
                            updated = engine.GetAlarm(id) ?? patched;
                            _repository?.SaveAlarm(updated);
                        }

                        vm.IsEnabled = updated.IsEnabled;
                        UpdateVmTimeUntil(vm, updated.NextOccurrence);
                    }
                    UpdateVmStyles(vm);
                }
            });
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            _repository = MainWindow.Current?.AlarmRepository;
            StickyAlarmService.OnItemDismissed += HandleItemDismissed;
            RestoreAndSyncAlarmsFromDb();
            _tickerTimer.Start();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            StickyAlarmService.OnItemDismissed -= HandleItemDismissed;
            _tickerTimer.Stop();
            SoundManager.StopSound();
        }

        private void RestoreAndSyncAlarmsFromDb()
        {
            var engine = MainWindow.Current?.AlarmEngine;
            if (engine == null || _repository == null) return;

            var persisted = _repository.LoadAllAlarms();
            if (persisted.Count > 0 && engine.GetAllAlarms().Count == 0)
            {
                foreach (var p in persisted)
                {
                    engine.RestoreAlarm(p);
                }
            }

            SyncCardsFromEngine();
        }

        private void SyncCardsFromEngine()
        {
            var engine = MainWindow.Current?.AlarmEngine;
            if (engine == null) return;

            var alarms = engine.GetAllAlarms();
            var settings = MainWindow.Current?.SettingsRepository;
            string isInitialized = settings?.GetSetting("Alarm_Initialized", "false") ?? "false";

            if (alarms.Count > 0 && isInitialized == "false")
            {
                settings?.SetSetting("Alarm_Initialized", "true");
            }
            else if (alarms.Count == 0 && isInitialized == "false")
            {
                Guid id = engine.CreateAlarm("Morning Workout", new TimeOnly(7, 0), AlarmDays.Weekdays, "Alert_01", 10);
                var created = engine.GetAlarm(id);
                if (created != null) _repository?.SaveAlarm(created);
                settings?.SetSetting("Alarm_Initialized", "true");
                alarms = engine.GetAllAlarms();
            }

            var availableSounds = SoundManager.GetAvailableSounds();

            _isSyncing = true;
            try
            {
                _alarmViewModels.Clear();
                foreach (var a in alarms)
                {
                    var vm = new AlarmCardViewModel
                    {
                        Id = a.Id,
                        Title = a.Title,
                        Hours = a.TimeOfDay.Hour,
                        Minutes = a.TimeOfDay.Minute,
                        Seconds = a.TimeOfDay.Second,
                        Days = a.Days,
                        IsEnabled = a.IsEnabled,
                        IsRinging = a.IsRinging,
                        SnoozeMinutes = a.SnoozeMinutes,
                        SelectedSound = a.SoundName,
                        TimeZoneId = a.TimeZoneId,
                        TimeZoneLabel = a.TimeZoneLabel,
                        AvailableSounds = availableSounds
                    };

                    vm.NotifyDigitChanges();
                    vm.NotifyDayStyles();
                    UpdateVmTimeUntil(vm, a.NextOccurrence);
                    UpdateVmStyles(vm);

                    _alarmViewModels.Add(vm);
                }
            }
            finally
            {
                _isSyncing = false;
            }
        }

        private void TickerTimer_Tick(object? sender, object e)
        {
            var engine = MainWindow.Current?.AlarmEngine;
            if (engine == null) return;

            // Update live "Rings in..." ticker and ringing state across all cards
            foreach (var vm in _alarmViewModels)
            {
                var item = engine.GetAlarm(vm.Id);
                if (item != null)
                {
                    bool stateChanged = vm.IsRinging != item.IsRinging || vm.IsEnabled != item.IsEnabled;
                    vm.IsRinging = item.IsRinging;
                    vm.IsEnabled = item.IsEnabled;
                    UpdateVmTimeUntil(vm, item.NextOccurrence);
                    if (stateChanged)
                    {
                        UpdateVmStyles(vm);
                    }
                }
            }
        }

        private static void UpdateVmTimeUntil(AlarmCardViewModel vm, DateTime? nextOccurrence)
        {
            if (vm.IsRinging)
            {
                vm.TimeUntilText = "RINGING NOW!";
            }
            else
            {
                vm.TimeUntilText = AlarmEngine.FormatTimeUntil(nextOccurrence, DateTime.Now);
            }

            if (!string.IsNullOrWhiteSpace(vm.TimeZoneId) && nextOccurrence.HasValue)
            {
                DateTime localOcc = nextOccurrence.Value.Kind == DateTimeKind.Utc
                    ? nextOccurrence.Value.ToLocalTime()
                    : nextOccurrence.Value;
                vm.LocalEquivalentText = string.Create(
                    CultureInfo.InvariantCulture,
                    $"Rings locally: {localOcc:ddd, MMM d · h:mm:ss tt}");
            }
            else
            {
                vm.LocalEquivalentText = "";
            }
        }

        private static void UpdateVmStyles(AlarmCardViewModel vm)
        {
            if (vm.IsRinging)
            {
                vm.CardBorderBrush = RingingBorderBrush;
                vm.NeonGlowBackgroundBrush = RingingGlowBrush;
                vm.AccentTextBrush = RingingBorderBrush;
                vm.RingsInBadgeBackground = RingingBadgeBgBrush;
                vm.RingsInTextBrush = RingingBadgeTextBrush;
            }
            else if (vm.IsEnabled)
            {
                vm.CardBorderBrush = EnabledBorderBrush;
                vm.NeonGlowBackgroundBrush = EnabledGlowBrush;
                vm.AccentTextBrush = EnabledBorderBrush;
                vm.RingsInBadgeBackground = EnabledBadgeBgBrush;
                vm.RingsInTextBrush = EnabledBadgeTextBrush;
            }
            else
            {
                vm.CardBorderBrush = DisabledBorderBrush;
                vm.NeonGlowBackgroundBrush = DisabledGlowBrush;
                vm.AccentTextBrush = DisabledAccentTextBrush;
                vm.RingsInBadgeBackground = DisabledBadgeBgBrush;
                vm.RingsInTextBrush = DisabledBadgeTextBrush;
            }
        }

        private void CommitAlarm(AlarmCardViewModel vm)
        {
            vm.NotifyDigitChanges();
            var timeOfDay = new TimeOnly(Math.Clamp(vm.Hours, 0, 23), Math.Clamp(vm.Minutes, 0, 59), Math.Clamp(vm.Seconds, 0, 59));

            var engine = MainWindow.Current?.AlarmEngine;
            engine?.UpdateAlarmDetails(vm.Id, vm.Title, timeOfDay, vm.Days, vm.SelectedSound, vm.SnoozeMinutes);

            var item = engine?.GetAlarm(vm.Id);
            if (item != null)
            {
                if (vm.IsRinging)
                {
                    StickyAlarmService.ClearRingingItem(vm.Id);
                    vm.IsRinging = false;
                }
                UpdateVmTimeUntil(vm, item.NextOccurrence);
                UpdateVmStyles(vm);
                PersistAlarmToDb(vm);
            }
        }

        private void CommitMetadataOnly(AlarmCardViewModel vm)
        {
            var engine = MainWindow.Current?.AlarmEngine;
            var current = engine?.GetAlarm(vm.Id);
            if (engine == null || current == null) return;

            string title = string.IsNullOrWhiteSpace(vm.Title) ? current.Title : vm.Title.Trim();
            string sound = string.IsNullOrWhiteSpace(vm.SelectedSound) ? current.SoundName : vm.SelectedSound.Trim();
            int snooze = vm.SnoozeMinutes > 0 ? vm.SnoozeMinutes : current.SnoozeMinutes;

            if (string.Equals(current.Title, title, StringComparison.Ordinal) &&
                string.Equals(current.SoundName, sound, StringComparison.Ordinal) &&
                current.SnoozeMinutes == snooze)
            {
                return;
            }

            var updated = current with { Title = title, SoundName = sound, SnoozeMinutes = snooze };

            // If currently ringing, keep engine ringing state intact so editing Snooze/Title/Sound
            // does not silence the alarm; Snooze/Dismiss will reconcile the engine state.
            if (current.IsRinging || vm.IsRinging)
            {
                _repository?.SaveAlarm(updated);
                return;
            }

            // Preserve NextOccurrence (active snooze or explicit Chronos future date) via RestoreAlarm.
            engine.RestoreAlarm(updated);
            var persisted = engine.GetAlarm(vm.Id) ?? updated;
            _repository?.SaveAlarm(persisted);
        }

        private void PersistAlarmToDb(AlarmCardViewModel vm)
        {
            var engine = MainWindow.Current?.AlarmEngine;
            var item = engine?.GetAlarm(vm.Id);
            if (item != null)
            {
                _repository?.SaveAlarm(item);
            }
        }

        // Stepper Handlers with RepeatButton
        private void IncHours_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 1, 0);
        private void DecHours_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, -1, 0);
        private void IncMinutes_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 1);
        private void DecMinutes_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, -1);
        private void IncSeconds_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, 1);
        private void DecSeconds_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, -1);
        private void AdjustTime(object sender, int dH, int dM, int dS = 0)
        {
            if (sender is FrameworkElement fe && fe.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                vm.Hours = ((vm.Hours + dH) % 24 + 24) % 24;
                vm.Minutes = ((vm.Minutes + dM) % 60 + 60) % 60;
                vm.Seconds = ((vm.Seconds + dS) % 60 + 60) % 60;
                CommitAlarm(vm);
            }
        }

        private void HoursPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 1, 0);
        private void MinutesPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 1);
        private void SecondsPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 0, 1);
        private void ApplyWheelDelta(object sender, PointerRoutedEventArgs e, int dH, int dM, int dS = 0)
        {
            if (sender is FrameworkElement fe && fe.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                int delta = e.GetCurrentPoint(fe).Properties.MouseWheelDelta;
                int step = delta > 0 ? 1 : -1;

                vm.Hours = ((vm.Hours + (dH * step)) % 24 + 24) % 24;
                vm.Minutes = ((vm.Minutes + (dM * step)) % 60 + 60) % 60;
                vm.Seconds = ((vm.Seconds + (dS * step)) % 60 + 60) % 60;

                CommitAlarm(vm);
                e.Handled = true;
            }
        }

        private void DirectSetSeconds_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                vm.Seconds = Math.Clamp(vm.Seconds, 0, 59);
                CommitAlarm(vm);
                CloseParentFlyout(btn);
            }
        }

        private void Pod_Tapped(object sender, TappedRoutedEventArgs e)
        {
            if (sender is FrameworkElement fe)
            {
                FlyoutBase.ShowAttachedFlyout(fe);
            }
        }

        private void DirectSetHours_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                vm.Hours = Math.Clamp(vm.Hours, 0, 23);
                CommitAlarm(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectSetMinutes_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                vm.Minutes = Math.Clamp(vm.Minutes, 0, 59);
                CommitAlarm(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectInput_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter && sender is TextBox tb && tb.DataContext is AlarmCardViewModel vm)
            {
                string? field = tb.Tag?.ToString();
                if (int.TryParse(tb.Text?.Trim(), out int parsed))
                {
                    switch (field)
                    {
                        case "Hours": vm.Hours = Math.Clamp(parsed, 0, 23); break;
                        case "Minutes": vm.Minutes = Math.Clamp(parsed, 0, 59); break;
                        case "Seconds": vm.Seconds = Math.Clamp(parsed, 0, 59); break;
                    }
                }

                // Write clamped value back BEFORE closing flyout so LostFocus never pushes unclamped text back.
                tb.Text = field switch
                {
                    "Hours" => vm.Hours.ToString(),
                    "Minutes" => vm.Minutes.ToString(),
                    "Seconds" => vm.Seconds.ToString(),
                    _ => tb.Text
                };

                CommitAlarm(vm);
                CloseParentFlyout(tb);
            }
        }

        private static void CloseParentFlyout(FrameworkElement element)
        {
            DependencyObject current = element;
            while (current != null && current is not FlyoutPresenter)
            {
                current = VisualTreeHelper.GetParent(current);
            }
            if (current is FlyoutPresenter presenter && presenter.Parent is Popup popup)
            {
                popup.IsOpen = false;
            }
        }

        // Day Pill Toggles
        private void ToggleDay_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is string tag)
            {
                string[] parts = tag.Split('|');
                if (parts.Length == 2 && Guid.TryParse(parts[0], out Guid id) && Enum.TryParse(parts[1], out AlarmDays dayFlag))
                {
                    var vm = FindVm(id);
                    if (vm != null)
                    {
                        vm.Days ^= dayFlag; // Toggle day bitflag
                        CommitAlarm(vm);
                    }
                }
            }
        }

        // 1-Tap Day Macro Chips
        private void MacroWeekdays_Click(object sender, RoutedEventArgs e) => ApplyDayMacro(sender, AlarmDays.Weekdays);
        private void MacroWeekends_Click(object sender, RoutedEventArgs e) => ApplyDayMacro(sender, AlarmDays.Weekends);
        private void MacroEveryday_Click(object sender, RoutedEventArgs e) => ApplyDayMacro(sender, AlarmDays.Everyday);
        private void MacroOnce_Click(object sender, RoutedEventArgs e) => ApplyDayMacro(sender, AlarmDays.None);

        private void ApplyDayMacro(object sender, AlarmDays macro)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                vm.Days = macro;
                CommitAlarm(vm);
            }
        }

        // Smart Sleep & Nap Preset Generators
        private void Nap20m_Click(object sender, RoutedEventArgs e) => CreatePresetAlarm("Power Nap (20m)", DateTime.Now.AddMinutes(20), AlarmDays.None);
        private void Nap45m_Click(object sender, RoutedEventArgs e) => CreatePresetAlarm("Refresh Nap (45m)", DateTime.Now.AddMinutes(45), AlarmDays.None);
        private void Sleep8h_Click(object sender, RoutedEventArgs e) => CreatePresetAlarm("Full Sleep (8h)", DateTime.Now.AddHours(8), AlarmDays.None);
        private void Wake7am_Click(object sender, RoutedEventArgs e) => CreatePresetAlarm("Morning Alarm", DateTime.Today.AddHours(7), AlarmDays.Weekdays);

        private void CreatePresetAlarm(string title, DateTime targetTime, AlarmDays days)
        {
            var engine = MainWindow.Current?.AlarmEngine;
            if (engine == null) return;

            // Preserve seconds so relative nap/sleep presets (20m, 45m, 8h) match the exact duration.
            var timeOfDay = new TimeOnly(targetTime.Hour, targetTime.Minute, targetTime.Second);
            Guid id = engine.CreateAlarm(title, timeOfDay, days, "Alert_01", 10);

            var created = engine.GetAlarm(id);
            if (created != null) _repository?.SaveAlarm(created);

            SyncCardsFromEngine();

            var newVm = FindVm(id);
            if (newVm != null)
            {
                DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                {
                    AlarmsGridView.ScrollIntoView(newVm, ScrollIntoViewAlignment.Leading);
                });
            }
        }

        // Card Settings & Actions
        private void AlarmToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            if (sender is ToggleSwitch ts && ts.Tag is Guid id)
            {
                var engine = MainWindow.Current?.AlarmEngine;
                var vm = FindVm(id);
                if (engine == null || vm == null) return;

                var before = engine.GetAlarm(id);
                if (before != null && before.IsEnabled == ts.IsOn) return;

                engine.ToggleAlarm(id, ts.IsOn);
                var item = engine.GetAlarm(id);

                if (item != null)
                {
                    if (!ts.IsOn) StickyAlarmService.ClearRingingItem(id);
                    vm.IsRinging = item.IsRinging;
                    UpdateVmTimeUntil(vm, item.NextOccurrence);
                    UpdateVmStyles(vm);
                    PersistAlarmToDb(vm);
                }
            }
        }

        private void TitleTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (_isSyncing) return;
            if (sender is TextBox tb && tb.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                var current = MainWindow.Current?.AlarmEngine.GetAlarm(id);
                if (string.IsNullOrWhiteSpace(tb.Text))
                {
                    if (current != null)
                    {
                        vm.Title = current.Title;
                        tb.Text = current.Title;
                    }
                    return;
                }

                string trimmed = tb.Text.Trim();
                if (current != null && string.Equals(current.Title, trimmed, StringComparison.Ordinal))
                {
                    if (!string.Equals(tb.Text, trimmed, StringComparison.Ordinal))
                    {
                        vm.Title = trimmed;
                        tb.Text = trimmed;
                    }
                    return;
                }

                vm.Title = trimmed;
                CommitMetadataOnly(vm);
            }
        }

        private async void PickAlarmTimeZone_Click(object sender, RoutedEventArgs e)
        {
            if (_isDialogOpen || this.XamlRoot == null) return;
            if (sender is not Button btn || btn.Tag is not Guid id || FindVm(id) is not AlarmCardViewModel vm) return;

            _isDialogOpen = true;
            try
            {
                var engine = MainWindow.Current?.AlarmEngine;
                var cityDb = MainWindow.Current?.CityDatabase;
                if (engine == null) return;

                if (cityDb != null && !cityDb.IsLoaded)
                {
                    _ = cityDb.InitializeAsync();
                }

                string selectedTzId = vm.TimeZoneId;
                string selectedTzLabel = vm.TimeZoneLabel;

                var currentSelectionText = new TextBlock
                {
                    Text = $"Selected: {(string.IsNullOrWhiteSpace(selectedTzId) ? "Local System Time" : (string.IsNullOrWhiteSpace(selectedTzLabel) ? selectedTzId : $"{selectedTzLabel} ({selectedTzId})"))}",
                    FontSize = 12,
                    FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
                    TextWrapping = TextWrapping.Wrap
                };

                void UpdateSelection(string tzId, string tzLabel)
                {
                    selectedTzId = tzId;
                    selectedTzLabel = tzLabel;
                    currentSelectionText.Text = string.IsNullOrWhiteSpace(tzId)
                        ? "Selected: Local System Time"
                        : $"Selected: {(string.IsNullOrWhiteSpace(tzLabel) ? tzId : $"{tzLabel} ({tzId})")}";
                }

                var citySearch = new AutoSuggestBox
                {
                    Header = "Search Any World City",
                    PlaceholderText = "Type a city name (e.g., Tokyo, London, New York, Dubai)...",
                    TextMemberPath = "DisplayName",
                    QueryIcon = new SymbolIcon(Symbol.Find)
                };

                citySearch.TextChanged += (s, args) =>
                {
                    if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput || cityDb == null || !cityDb.IsLoaded) return;
                    string q = s.Text.Trim();
                    if (q.Length >= 2)
                    {
                        s.ItemsSource = cityDb.SearchCities(q, 10)
                            .Select(c => new CityTimeZoneSuggestion($"{c.CityName}, {c.CountryName} ({c.TimeZoneId})", c))
                            .ToList();
                    }
                    else
                    {
                        s.ItemsSource = null;
                    }
                };

                citySearch.SuggestionChosen += (_, args) =>
                {
                    if (args.SelectedItem is CityTimeZoneSuggestion suggestion)
                    {
                        var chosen = suggestion.City;
                        UpdateSelection(chosen.TimeZoneId, $"{chosen.CityName}, {chosen.CountryName}");
                    }
                };

                var quickChoices = new List<(string Label, string TzId, string DisplayLabel)>
                {
                    ("🖥️ Local System Time", "", "")
                };

                var pinnedCities = MainWindow.Current?.WorldClockEngine.GetScrubbedCities(DateTime.UtcNow);
                if (pinnedCities != null)
                {
                    foreach (var c in pinnedCities)
                    {
                        quickChoices.Add(($"📍 {c.CityName}, {c.CountryName} ({c.OffsetLabel})", c.TimeZoneId, $"{c.CityName}, {c.CountryName}"));
                    }
                }

                var commonZones = new (string Label, string TzId)[]
                {
                    ("UTC (Coordinated Universal Time)", "UTC"),
                    ("New York (Eastern Time)", "America/New_York"),
                    ("Los Angeles (Pacific Time)", "America/Los_Angeles"),
                    ("London (GMT/BST)", "Europe/London"),
                    ("Paris / Berlin (CET/CEST)", "Europe/Paris"),
                    ("Dubai (GST)", "Asia/Dubai"),
                    ("Tehran (IRST)", "Asia/Tehran"),
                    ("Tokyo (JST)", "Asia/Tokyo"),
                    ("Singapore (SGT)", "Asia/Singapore"),
                    ("Sydney (AEST/AEDT)", "Australia/Sydney")
                };

                foreach (var (label, tzId) in commonZones)
                {
                    if (!quickChoices.Any(q => string.Equals(q.TzId, tzId, StringComparison.OrdinalIgnoreCase)))
                    {
                        quickChoices.Add(($"🌐 {label}", tzId, label));
                    }
                }

                var quickList = new ListView
                {
                    MaxHeight = 200,
                    SelectionMode = ListViewSelectionMode.Single,
                    ItemsSource = quickChoices.Select(q => q.Label).ToList()
                };

                int initialIdx = quickChoices.FindIndex(q => string.Equals(q.TzId, vm.TimeZoneId, StringComparison.OrdinalIgnoreCase));
                if (initialIdx >= 0) quickList.SelectedIndex = initialIdx;

                quickList.SelectionChanged += (_, _) =>
                {
                    if (quickList.SelectedIndex >= 0 && quickList.SelectedIndex < quickChoices.Count)
                    {
                        var picked = quickChoices[quickList.SelectedIndex];
                        UpdateSelection(picked.TzId, picked.DisplayLabel);
                    }
                };

                var panel = new StackPanel
                {
                    Spacing = 10,
                    Width = 360,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = "Choose a city or time zone for this alarm. The alarm clock time and recurring days will follow that location's local time (including its DST rules).",
                            FontSize = 12,
                            TextWrapping = TextWrapping.Wrap
                        },
                        citySearch,
                        new TextBlock { Text = "Quick Select (Local, Pinned Cities & Common Zones):", FontSize = 11, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                        quickList,
                        currentSelectionText
                    }
                };

                var dialog = new ContentDialog
                {
                    Title = "Alarm Time Zone / World City",
                    Content = panel,
                    PrimaryButtonText = "Apply",
                    CloseButtonText = "Cancel",
                    DefaultButton = ContentDialogButton.Primary,
                    XamlRoot = this.XamlRoot
                };

                if (await dialog.ShowAsync() == ContentDialogResult.Primary)
                {
                    engine.SetAlarmTimeZone(vm.Id, selectedTzId, selectedTzLabel);
                    var updated = engine.GetAlarm(vm.Id);
                    if (updated != null)
                    {
                        if (vm.IsRinging)
                        {
                            StickyAlarmService.ClearRingingItem(vm.Id);
                            vm.IsRinging = false;
                        }
                        vm.TimeZoneId = updated.TimeZoneId;
                        vm.TimeZoneLabel = updated.TimeZoneLabel;
                        UpdateVmTimeUntil(vm, updated.NextOccurrence);
                        UpdateVmStyles(vm);
                        PersistAlarmToDb(vm);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("ALARM_TZ", $"PickAlarmTimeZone_Click failed: {ex.Message}");
            }
            finally
            {
                _isDialogOpen = false;
            }
        }

        private void SoundPicker_SoundChanged(object? sender, string soundName)
        {
            if (_isSyncing) return;
            if (sender is FrameworkElement fe && fe.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                var current = MainWindow.Current?.AlarmEngine.GetAlarm(id);
                if (current != null && string.Equals(current.SoundName, soundName, StringComparison.Ordinal)) return;
                vm.SelectedSound = soundName;
                CommitMetadataOnly(vm);
            }
        }

        private void SnoozeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isSyncing) return;
            if (sender is ComboBox cb && cb.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm && cb.SelectedIndex >= 0)
            {
                // Sync directly from SelectedIndex in case SelectionChanged fires before TwoWay binding updates VM
                vm.SnoozeIndex = cb.SelectedIndex;
                var current = MainWindow.Current?.AlarmEngine.GetAlarm(id);
                if (current != null && current.SnoozeMinutes == vm.SnoozeMinutes) return;
                CommitMetadataOnly(vm);
            }
        }

        private void SnoozeAlarm_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.AlarmEngine;
                var vm = FindVm(id);
                if (engine == null || vm == null) return;

                engine.SnoozeAlarm(id, vm.SnoozeMinutes);
                StickyAlarmService.ClearRingingItem(id);

                vm.IsRinging = false;
                var item = engine.GetAlarm(id);
                if (item != null)
                {
                    // Apply any Title/Sound/Snooze metadata edited while ringing without altering snoozed NextOccurrence.
                    string desiredTitle = string.IsNullOrWhiteSpace(vm.Title) ? item.Title : vm.Title.Trim();
                    string desiredSound = string.IsNullOrWhiteSpace(vm.SelectedSound) ? item.SoundName : vm.SelectedSound.Trim();
                    int desiredSnooze = vm.SnoozeMinutes > 0 ? vm.SnoozeMinutes : item.SnoozeMinutes;
                    if (!string.Equals(item.Title, desiredTitle, StringComparison.Ordinal) ||
                        !string.Equals(item.SoundName, desiredSound, StringComparison.Ordinal) ||
                        item.SnoozeMinutes != desiredSnooze)
                    {
                        engine.RestoreAlarm(item with { Title = desiredTitle, SoundName = desiredSound, SnoozeMinutes = desiredSnooze });
                        item = engine.GetAlarm(id) ?? item;
                    }

                    UpdateVmTimeUntil(vm, item.NextOccurrence);
                    UpdateVmStyles(vm);
                    PersistAlarmToDb(vm);
                }
            }
        }

        private void DismissAlarm_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                StickyAlarmService.DismissItem(id, "alarm");
                var vm = FindVm(id);
                if (vm != null) vm.IsRinging = false;
            }
        }

        private void AddAlarmButton_Click(object sender, RoutedEventArgs e)
        {
            var engine = MainWindow.Current?.AlarmEngine;
            int count = (engine?.GetAllAlarms().Count ?? 0) + 1;
            Guid id = engine?.CreateAlarm($"Alarm {count}", new TimeOnly(7, 30), AlarmDays.None, "Alert_01", 10) ?? Guid.NewGuid();

            var item = engine?.GetAlarm(id);
            if (item != null) _repository?.SaveAlarm(item);

            SyncCardsFromEngine();

            var newVm = FindVm(id);
            if (newVm != null)
            {
                DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
                {
                    AlarmsGridView.ScrollIntoView(newVm, ScrollIntoViewAlignment.Leading);
                });
            }
        }

        private void DeleteAlarm_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.AlarmEngine;
                engine?.DeleteAlarm(id);
                _repository?.DeleteAlarm(id);
                StickyAlarmService.ClearRingingItem(id);

                var vm = FindVm(id);
                if (vm != null) _alarmViewModels.Remove(vm);
            }
        }

        private AlarmCardViewModel? FindVm(Guid id)
        {
            foreach (var vm in _alarmViewModels)
            {
                if (vm.Id == id) return vm;
            }
            return null;
        }
    }
}