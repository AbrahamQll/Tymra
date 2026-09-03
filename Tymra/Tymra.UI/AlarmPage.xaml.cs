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
using System.IO;
using Tymra.Core;

namespace Tymra.UI
{
    public class AlarmCardViewModel : INotifyPropertyChanged
    {
        public Guid Id { get; set; }

        private string _title = "Alarm";
        public string Title
        {
            get => _title;
            set { _title = value; OnPropertyChanged(nameof(Title)); }
        }

        public int Hours { get; set; } = 7;
        public int Minutes { get; set; } = 0;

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
            OnPropertyChanged(nameof(HoursDisplay));
            OnPropertyChanged(nameof(MinutesDisplay));
            OnPropertyChanged(nameof(AmPmText));
        }

        public int SnoozeMinutes { get; set; } = 10;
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

        public IReadOnlyList<string> AvailableSounds { get; set; } = new List<string>();

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed partial class AlarmPage : Page
    {
        private readonly DispatcherTimer _tickerTimer;
        private readonly ObservableCollection<AlarmCardViewModel> _alarmViewModels = new();
        private readonly HashSet<Guid> _activeRingingAlarms = new();
        private AlarmPersistenceRepository? _repository;

        public AlarmPage()
        {
            this.InitializeComponent();

            AlarmsGridView.ItemsSource = _alarmViewModels;

            string dbPath = Path.Combine(AppContext.BaseDirectory, "tymra.db");
            _repository = new AlarmPersistenceRepository(dbPath);

            // 500ms ticker for live "Rings In..." calculations & alarm detection
            _tickerTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _tickerTimer.Tick += TickerTimer_Tick;

            StickyAlarmService.OnAlarmDismissed += () =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    foreach (var vm in _alarmViewModels)
                    {
                        if (vm.IsRinging)
                        {
                            var engine = MainWindow.Current?.AlarmEngine;
                            engine?.DismissAlarm(vm.Id);
                            vm.IsRinging = false;
                            PersistAlarmToDb(vm);
                        }
                    }
                    _activeRingingAlarms.Clear();
                });
            };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            RestoreAndSyncAlarmsFromDb();
            _tickerTimer.Start();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            _tickerTimer.Stop();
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
            if (alarms.Count == 0)
            {
                Guid id = engine.CreateAlarm("Morning Workout", new TimeOnly(7, 0), AlarmDays.Weekdays, "Alert_01", 10);
                var created = engine.GetAlarm(id);
                if (created != null) _repository?.SaveAlarm(created);
                alarms = engine.GetAllAlarms();
            }

            var availableSounds = SoundManager.GetAvailableSounds();

            _alarmViewModels.Clear();
            foreach (var a in alarms)
            {
                var vm = new AlarmCardViewModel
                {
                    Id = a.Id,
                    Title = a.Title,
                    Hours = a.TimeOfDay.Hour,
                    Minutes = a.TimeOfDay.Minute,
                    Days = a.Days,
                    IsEnabled = a.IsEnabled,
                    SnoozeMinutes = a.SnoozeMinutes,
                    SelectedSound = a.SoundName,
                    AvailableSounds = availableSounds
                };

                vm.NotifyDigitChanges();
                vm.NotifyDayStyles();
                UpdateVmTimeUntil(vm, a.NextOccurrence);
                UpdateVmStyles(vm);

                _alarmViewModels.Add(vm);
            }
        }

        private void TickerTimer_Tick(object? sender, object e)
        {
            var engine = MainWindow.Current?.AlarmEngine;
            if (engine == null) return;

            DateTime now = DateTime.Now;
            var triggered = engine.CheckAndTriggerAlarms(now);

            // Handle Triggered Ringing Alarms
            foreach (var item in triggered)
            {
                if (!_activeRingingAlarms.Contains(item.Id))
                {
                    _activeRingingAlarms.Add(item.Id);
                    StickyAlarmService.ShowStickyAlarmToast(item.Title, $"Alarm for {item.TimeOfDay:h:mm tt} is ringing!", item.SoundName);

                    var vm = FindVm(item.Id);
                    if (vm != null)
                    {
                        vm.IsRinging = true;
                        UpdateVmStyles(vm);
                    }
                }
            }

            // Update live "Rings in..." ticker across all cards
            foreach (var vm in _alarmViewModels)
            {
                var item = engine.GetAlarm(vm.Id);
                if (item != null)
                {
                    UpdateVmTimeUntil(vm, item.NextOccurrence);
                    UpdateVmStyles(vm);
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
        }

        private static void UpdateVmStyles(AlarmCardViewModel vm)
        {
            if (vm.IsRinging)
            {
                // Hot Pulsing Crimson Red Neon Halo
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 51, 75));
                vm.NeonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(35, 255, 30, 60));
                vm.AccentTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 51, 75));
                vm.RingsInBadgeBackground = new SolidColorBrush(Windows.UI.Color.FromArgb(50, 255, 30, 60));
                vm.RingsInTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 200, 200));
            }
            else if (vm.IsEnabled)
            {
                // Vibrant Electric Sapphire Cyan Neon Halo
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 180, 255));
                vm.NeonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(25, 0, 180, 255));
                vm.AccentTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 180, 255));
                vm.RingsInBadgeBackground = new SolidColorBrush(Windows.UI.Color.FromArgb(30, 0, 180, 255));
                vm.RingsInTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 200, 255));
            }
            else
            {
                // Deep Stealth Graphite Halo
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 55, 65, 80));
                vm.NeonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(10, 255, 255, 255));
                vm.AccentTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 140, 150, 165));
                vm.RingsInBadgeBackground = new SolidColorBrush(Windows.UI.Color.FromArgb(20, 255, 255, 255));
                vm.RingsInTextBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 150, 160, 175));
            }
        }

        private void CommitAlarm(AlarmCardViewModel vm)
        {
            vm.NotifyDigitChanges();
            var timeOfDay = new TimeOnly(vm.Hours, vm.Minutes);

            var engine = MainWindow.Current?.AlarmEngine;
            engine?.UpdateAlarmDetails(vm.Id, vm.Title, timeOfDay, vm.Days, vm.SelectedSound, vm.SnoozeMinutes);

            var item = engine?.GetAlarm(vm.Id);
            if (item != null)
            {
                UpdateVmTimeUntil(vm, item.NextOccurrence);
                UpdateVmStyles(vm);
                PersistAlarmToDb(vm);
            }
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

        private void AdjustTime(object sender, int dH, int dM)
        {
            if (sender is FrameworkElement fe && fe.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                vm.Hours = (vm.Hours + dH + 24) % 24;
                vm.Minutes = (vm.Minutes + dM + 60) % 60;
                CommitAlarm(vm);
            }
        }

        private void HoursPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 1, 0);
        private void MinutesPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 1);

        private void ApplyWheelDelta(object sender, PointerRoutedEventArgs e, int dH, int dM)
        {
            if (sender is FrameworkElement fe && fe.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                int delta = e.GetCurrentPoint(fe).Properties.MouseWheelDelta;
                int step = delta > 0 ? 1 : -1;

                vm.Hours = (vm.Hours + (dH * step) + 24) % 24;
                vm.Minutes = (vm.Minutes + (dM * step) + 60) % 60;

                CommitAlarm(vm);
                e.Handled = true;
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
            }
        }

        private void DirectSetMinutes_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                vm.Minutes = Math.Clamp(vm.Minutes, 0, 59);
                CommitAlarm(vm);
            }
        }

        private void DirectInput_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter && sender is TextBox tb && tb.DataContext is AlarmCardViewModel vm)
            {
                CommitAlarm(vm);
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

            var timeOfDay = new TimeOnly(targetTime.Hour, targetTime.Minute);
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
            if (sender is ToggleSwitch ts && ts.Tag is Guid id)
            {
                var engine = MainWindow.Current?.AlarmEngine;
                var vm = FindVm(id);
                if (engine == null || vm == null) return;

                engine.ToggleAlarm(id, ts.IsOn);
                var item = engine.GetAlarm(id);

                if (item != null)
                {
                    UpdateVmTimeUntil(vm, item.NextOccurrence);
                    UpdateVmStyles(vm);
                    _repository?.UpdateAlarmEnabled(id, ts.IsOn);
                }
            }
        }

        private void TitleTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb && tb.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                CommitAlarm(vm);
            }
        }

        private void SoundComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox cb && cb.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm && cb.SelectedItem is string soundName)
            {
                vm.SelectedSound = soundName;
                CommitAlarm(vm);
            }
        }

        private void SnoozeComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox cb && cb.Tag is Guid id && FindVm(id) is AlarmCardViewModel vm)
            {
                CommitAlarm(vm);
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
                _activeRingingAlarms.Remove(id);
                StickyAlarmService.StopAudio();

                vm.IsRinging = false;
                var item = engine.GetAlarm(id);
                if (item != null)
                {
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
                var engine = MainWindow.Current?.AlarmEngine;
                var vm = FindVm(id);
                if (engine == null || vm == null) return;

                engine.DismissAlarm(id);
                _activeRingingAlarms.Remove(id);
                StickyAlarmService.StopAudio();

                vm.IsRinging = false;
                var item = engine.GetAlarm(id);
                if (item != null)
                {
                    vm.IsEnabled = item.IsEnabled;
                    UpdateVmTimeUntil(vm, item.NextOccurrence);
                    UpdateVmStyles(vm);
                    PersistAlarmToDb(vm);
                }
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
                _activeRingingAlarms.Remove(id);
                StickyAlarmService.StopAudio();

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