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
using Tymra.Core;

namespace Tymra.UI
{
    public class TimerCardViewModel : INotifyPropertyChanged
    {
        public Guid Id { get; set; }

        private string _title = "Timer";
        public string Title
        {
            get => _title;
            set { _title = value; OnPropertyChanged(nameof(Title)); }
        }

        private string _formattedRemainingTime = "00:05:00";
        public string FormattedRemainingTime
        {
            get => _formattedRemainingTime;
            set { _formattedRemainingTime = value; OnPropertyChanged(nameof(FormattedRemainingTime)); }
        }

        public int Days { get; set; } = 0;
        public int Hours { get; set; } = 0;
        public int Minutes { get; set; } = 5;
        public int Seconds { get; set; } = 0;

        public string DaysDisplay => $"{Days}";
        public string HoursDisplay => $"{Hours:D2}";
        public string MinutesDisplay => $"{Minutes:D2}";
        public string SecondsDisplay => $"{Seconds:D2}";

        public void NotifyDigitChanges()
        {
            OnPropertyChanged(nameof(DaysDisplay));
            OnPropertyChanged(nameof(HoursDisplay));
            OnPropertyChanged(nameof(MinutesDisplay));
            OnPropertyChanged(nameof(SecondsDisplay));
        }

        private double _progressPercentage = 0.0;
        public double ProgressPercentage
        {
            get => _progressPercentage;
            set
            {
                _progressPercentage = value;
                OnPropertyChanged(nameof(ProgressPercentage));
                OnPropertyChanged(nameof(ProgressRingVisibility));
            }
        }

        public Visibility ProgressRingVisibility => (IsRunning || ProgressPercentage > 0.5) ? Visibility.Visible : Visibility.Collapsed;

        private string _playPauseGlyph = "\uE768";
        public string PlayPauseGlyph
        {
            get => _playPauseGlyph;
            set { _playPauseGlyph = value; OnPropertyChanged(nameof(PlayPauseGlyph)); }
        }

        private string _statusLabel = "Ready";
        public string StatusLabel
        {
            get => _statusLabel;
            set { _statusLabel = value; OnPropertyChanged(nameof(StatusLabel)); }
        }

        private bool _isRunning;
        public bool IsRunning
        {
            get => _isRunning;
            set
            {
                _isRunning = value;
                OnPropertyChanged(nameof(IsRunning));
                UpdateVisibilities();
            }
        }

        private bool _isExpired;
        public bool IsExpired
        {
            get => _isExpired;
            set
            {
                _isExpired = value;
                OnPropertyChanged(nameof(IsExpired));
                UpdateVisibilities();
            }
        }

        private void UpdateVisibilities()
        {
            OnPropertyChanged(nameof(RingingDisplayVisibility));
            OnPropertyChanged(nameof(RunningDisplayVisibility));
            OnPropertyChanged(nameof(StepperVisibility));
            OnPropertyChanged(nameof(DismissButtonVisibility));
            OnPropertyChanged(nameof(ProgressRingVisibility));
        }

        public Visibility RingingDisplayVisibility => IsExpired ? Visibility.Visible : Visibility.Collapsed;
        public Visibility RunningDisplayVisibility => (IsRunning && !IsExpired) ? Visibility.Visible : Visibility.Collapsed;
        public Visibility StepperVisibility => (!IsRunning && !IsExpired) ? Visibility.Visible : Visibility.Collapsed;
        public Visibility DismissButtonVisibility => IsExpired ? Visibility.Visible : Visibility.Collapsed;

        // Multi-Layer Automotive LED Neon Underglow Brushes
        private Brush _cardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 60, 70, 85));
        public Brush CardBorderBrush
        {
            get => _cardBorderBrush;
            set { _cardBorderBrush = value; OnPropertyChanged(nameof(CardBorderBrush)); }
        }

        private Brush _neonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(15, 255, 255, 255));
        public Brush NeonGlowBackgroundBrush
        {
            get => _neonGlowBackgroundBrush;
            set { _neonGlowBackgroundBrush = value; OnPropertyChanged(nameof(NeonGlowBackgroundBrush)); }
        }

        private Brush _neonDialGlowBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
        public Brush NeonDialGlowBrush
        {
            get => _neonDialGlowBrush;
            set { _neonDialGlowBrush = value; OnPropertyChanged(nameof(NeonDialGlowBrush)); }
        }

        private SolidColorBrush _statusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 180, 255));
        public SolidColorBrush StatusBrush
        {
            get => _statusBrush;
            set { _statusBrush = value; OnPropertyChanged(nameof(StatusBrush)); }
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

    public sealed partial class TimerPage : Page
    {
        private readonly DispatcherTimer _renderTimer;
        private readonly ObservableCollection<TimerCardViewModel> _cardViewModels = new();
        private readonly HashSet<Guid> _activeRingingTimers = new();

        public TimerPage()
        {
            this.InitializeComponent();

            TimersGridView.ItemsSource = _cardViewModels;

            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(30) };
            _renderTimer.Tick += RenderTimer_Tick;

            StickyAlarmService.OnAlarmDismissed += () =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    foreach (var vm in _cardViewModels)
                    {
                        if (vm.IsExpired)
                        {
                            var engine = MainWindow.Current?.CountdownEngine;
                            engine?.DismissExpired(vm.Id);
                            vm.IsExpired = false;
                            PersistTimerToDb(vm.Id);
                        }
                    }
                    _activeRingingTimers.Clear();
                });
            };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            RestoreAndSyncTimersFromDb();
            _renderTimer.Start();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            _renderTimer.Stop();
        }

        private void RestoreAndSyncTimersFromDb()
        {
            var engine = MainWindow.Current?.CountdownEngine;
            var repo = MainWindow.Current?.TimerRepository;
            if (engine == null || repo == null) return;

            var persisted = repo.LoadAllTimers();
            if (persisted.Count > 0 && engine.GetAllTimers().Count == 0)
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                foreach (var p in persisted)
                {
                    long deltaSec = p.IsRunning ? Math.Max(0, nowUnix - p.StartTimestampUnix) : 0;
                    engine.RestoreTimer(p.Id, p.Title, p.InitialDuration, p.RemainingDuration, p.IsRunning, p.SoundName, deltaSec);
                }
            }

            SyncCardsFromEngine();
        }

        private void SyncCardsFromEngine()
        {
            var engine = MainWindow.Current?.CountdownEngine;
            if (engine == null) return;

            var timers = engine.GetAllTimers();
            if (timers.Count == 0)
            {
                Guid id = engine.CreateTimer("Timer 1", TimeSpan.FromMinutes(5));
                PersistTimerToDb(id);
                timers = engine.GetAllTimers();
            }

            var availableSounds = SoundManager.GetAvailableSounds();

            _cardViewModels.Clear();
            foreach (var t in timers)
            {
                var vm = new TimerCardViewModel
                {
                    Id = t.Id,
                    Title = t.Title,
                    ProgressPercentage = t.ProgressPercentage,
                    IsExpired = t.IsExpired,
                    IsRunning = t.IsRunning,
                    SelectedSound = t.SoundName,
                    Days = t.InitialDuration.Days,
                    Hours = t.InitialDuration.Hours,
                    Minutes = t.InitialDuration.Minutes,
                    Seconds = t.InitialDuration.Seconds,
                    PlayPauseGlyph = t.IsRunning ? "\uE769" : "\uE768",
                    AvailableSounds = availableSounds
                };

                vm.NotifyDigitChanges();
                UpdateVmTimeAndStatus(vm, t);
                _cardViewModels.Add(vm);
            }
        }

        private void PersistTimerToDb(Guid id)
        {
            var engine = MainWindow.Current?.CountdownEngine;
            var repo = MainWindow.Current?.TimerRepository;
            if (engine == null || repo == null) return;

            var timer = engine.GetTimer(id);
            if (timer != null)
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                repo.SaveTimer(timer, nowUnix);
            }
        }

        private void RenderTimer_Tick(object? sender, object e)
        {
            var engine = MainWindow.Current?.CountdownEngine;
            if (engine == null) return;

            foreach (var vm in _cardViewModels)
            {
                var item = engine.GetTimer(vm.Id);
                if (item != null)
                {
                    vm.ProgressPercentage = item.ProgressPercentage;
                    vm.IsRunning = item.IsRunning;
                    vm.IsExpired = item.IsExpired;
                    vm.PlayPauseGlyph = item.IsRunning ? "\uE769" : "\uE768";
                    UpdateVmTimeAndStatus(vm, item);

                    if (item.IsExpired)
                    {
                        if (!_activeRingingTimers.Contains(item.Id))
                        {
                            _activeRingingTimers.Add(item.Id);
                            StickyAlarmService.ShowStickyAlarmToast(item.Title, "Timer Finished!", item.SoundName);
                            PersistTimerToDb(item.Id);
                        }
                    }
                    else
                    {
                        _activeRingingTimers.Remove(item.Id);
                    }
                }
            }
        }

        private static void UpdateVmTimeAndStatus(TimerCardViewModel vm, CountdownTimerItem item)
        {
            TimeSpan rem = item.RemainingDuration;
            vm.FormattedRemainingTime = rem.Days > 0
                ? $"{rem.Days}d {rem.Hours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}"
                : $"{rem.Hours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}";

            if (item.IsExpired)
            {
                // Pulsing Crimson Red Neon Chassis Underglow
                vm.StatusLabel = "RINGING!";
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 51, 75));
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 51, 75));
                vm.NeonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(35, 255, 30, 60));
                vm.NeonDialGlowBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(50, 255, 30, 60));
            }
            else if (item.IsRunning)
            {
                // Electric Cyber Cyan Neon Chassis Underglow
                vm.StatusLabel = "Running";
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 200, 255));
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 180, 255));
                vm.NeonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(30, 0, 180, 255));
                vm.NeonDialGlowBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(45, 0, 180, 255));
            }
            else if (item.ProgressPercentage > 0)
            {
                // Solar Amber / Gold Suspended Neon Chassis Underglow
                vm.StatusLabel = "Paused";
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 185, 0));
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 185, 0));
                vm.NeonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(25, 255, 185, 0));
                vm.NeonDialGlowBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(35, 255, 185, 0));
            }
            else
            {
                // Deep Stealth Graphite Metallic Underglow
                vm.StatusLabel = "Ready";
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 150, 160, 175));
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 55, 65, 80));
                vm.NeonGlowBackgroundBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(12, 255, 255, 255));
                vm.NeonDialGlowBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(0, 0, 0, 0));
            }
        }

        private void CommitDuration(TimerCardViewModel vm)
        {
            vm.NotifyDigitChanges();
            TimeSpan duration = TimeSpan.FromDays(vm.Days) + TimeSpan.FromHours(vm.Hours) + TimeSpan.FromMinutes(vm.Minutes) + TimeSpan.FromSeconds(vm.Seconds);

            var engine = MainWindow.Current?.CountdownEngine;
            engine?.SetDuration(vm.Id, duration);

            PersistTimerToDb(vm.Id);
        }

        // Exact 1-Unit Precision Stepper Handlers with RepeatButton support
        private void IncDays_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 1, 0, 0, 0);
        private void DecDays_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, -1, 0, 0, 0);
        private void IncHours_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 1, 0, 0);
        private void DecHours_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, -1, 0, 0);
        private void IncMinutes_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, 1, 0);
        private void DecMinutes_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, -1, 0);
        private void IncSeconds_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, 0, 1);
        private void DecSeconds_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, 0, -1);

        private void AdjustTime(object sender, int dD, int dH, int dM, int dS)
        {
            if (sender is FrameworkElement fe && fe.Tag is Guid id)
            {
                var vm = FindVm(id);
                if (vm == null || vm.IsRunning || vm.IsExpired) return;

                vm.Days = Math.Clamp(vm.Days + dD, 0, 999);
                vm.Hours = (vm.Hours + dH + 24) % 24;
                vm.Minutes = (vm.Minutes + dM + 60) % 60;
                vm.Seconds = (vm.Seconds + dS + 60) % 60;

                CommitDuration(vm);
            }
        }

        // Mouse Wheel Scrolling
        private void DaysPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 1, 0, 0, 0);
        private void HoursPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 1, 0, 0);
        private void MinutesPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 0, 1, 0);
        private void SecondsPod_PointerWheelChanged(object sender, PointerRoutedEventArgs e) => ApplyWheelDelta(sender, e, 0, 0, 0, 1);

        private void ApplyWheelDelta(object sender, PointerRoutedEventArgs e, int dD, int dH, int dM, int dS)
        {
            if (sender is FrameworkElement fe && fe.Tag is Guid id)
            {
                var vm = FindVm(id);
                if (vm == null || vm.IsRunning || vm.IsExpired) return;

                int delta = e.GetCurrentPoint(fe).Properties.MouseWheelDelta;
                int step = delta > 0 ? 1 : -1;

                vm.Days = Math.Clamp(vm.Days + (dD * step), 0, 999);
                vm.Hours = (vm.Hours + (dH * step) + 24) % 24;
                vm.Minutes = (vm.Minutes + (dM * step) + 60) % 60;
                vm.Seconds = (vm.Seconds + (dS * step) + 60) % 60;

                CommitDuration(vm);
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

        private void DirectSetDays_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is TimerCardViewModel vm)
            {
                vm.Days = Math.Clamp(vm.Days, 0, 999);
                CommitDuration(vm);
            }
        }

        private void DirectSetHours_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is TimerCardViewModel vm)
            {
                vm.Hours = Math.Clamp(vm.Hours, 0, 23);
                CommitDuration(vm);
            }
        }

        private void DirectSetMinutes_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is TimerCardViewModel vm)
            {
                vm.Minutes = Math.Clamp(vm.Minutes, 0, 59);
                CommitDuration(vm);
            }
        }

        private void DirectSetSeconds_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is TimerCardViewModel vm)
            {
                vm.Seconds = Math.Clamp(vm.Seconds, 0, 59);
                CommitDuration(vm);
            }
        }

        private void DirectInput_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter && sender is TextBox tb && tb.DataContext is TimerCardViewModel vm)
            {
                CommitDuration(vm);
            }
        }

        // Quick Preset Add Buttons
        private void QuickAdd1m_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 0, 1, 0);
        private void QuickAdd5m_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 0, 5, 0);
        private void QuickAdd15m_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 0, 15, 0);
        private void QuickAdd1h_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 1, 0, 0);
        private void QuickClear_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is TimerCardViewModel vm)
            {
                if (vm.IsRunning || vm.IsExpired) return;
                vm.Days = 0; vm.Hours = 0; vm.Minutes = 0; vm.Seconds = 0;
                CommitDuration(vm);
            }
        }

        private void QuickAdd(object sender, int d, int h, int m, int s)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is TimerCardViewModel vm)
            {
                if (vm.IsRunning || vm.IsExpired) return;
                vm.Days = Math.Clamp(vm.Days + d, 0, 999);
                vm.Hours = (vm.Hours + h + 24) % 24;
                vm.Minutes = (vm.Minutes + m + 60) % 60;
                vm.Seconds = (vm.Seconds + s + 60) % 60;
                CommitDuration(vm);
            }
        }

        private void TitleTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb && tb.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                engine?.SetTitle(id, tb.Text);
                PersistTimerToDb(id);
            }
        }

        // FAB: Add timer and auto-scroll directly to it
        private void AddTimerButton_Click(object sender, RoutedEventArgs e)
        {
            var engine = MainWindow.Current?.CountdownEngine;
            int count = (engine?.GetAllTimers().Count ?? 0) + 1;
            Guid id = engine?.CreateTimer($"Timer {count}", TimeSpan.FromMinutes(5)) ?? Guid.NewGuid();
            PersistTimerToDb(id);

            var availableSounds = SoundManager.GetAvailableSounds();
            var newVm = new TimerCardViewModel
            {
                Id = id,
                Title = $"Timer {count}",
                Minutes = 5,
                Seconds = 0,
                AvailableSounds = availableSounds
            };
            newVm.NotifyDigitChanges();
            _cardViewModels.Add(newVm);

            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, () =>
            {
                TimersGridView.ScrollIntoView(newVm, ScrollIntoViewAlignment.Leading);
            });
        }

        private void StartPauseTimer_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                var item = engine?.GetTimer(id);
                if (engine == null || item == null) return;

                if (!item.IsRunning)
                {
                    engine.StartTimer(id);
                }
                else
                {
                    engine.PauseTimer(id);
                }

                PersistTimerToDb(id);
            }
        }

        private void ResetTimer_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                engine?.ResetTimer(id);
                _activeRingingTimers.Remove(id);

                if (_activeRingingTimers.Count == 0)
                {
                    StickyAlarmService.StopAudio();
                }

                PersistTimerToDb(id);
                var vm = FindVm(id);
                if (vm != null) vm.IsExpired = false;
            }
        }

        private void DismissRinging_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                engine?.DismissExpired(id);
                _activeRingingTimers.Remove(id);

                if (_activeRingingTimers.Count == 0)
                {
                    StickyAlarmService.StopAudio();
                }
                else
                {
                    var nextId = _activeRingingTimers.GetEnumerator();
                    if (nextId.MoveNext() && engine?.GetTimer(nextId.Current) is CountdownTimerItem nextItem)
                    {
                        StickyAlarmService.PlayLoopingAudio(nextItem.SoundName);
                    }
                }

                PersistTimerToDb(id);
                var vm = FindVm(id);
                if (vm != null) vm.IsExpired = false;
            }
        }

        private void SoundComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox cb && cb.Tag is Guid id && cb.SelectedItem is string soundName)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                engine?.SetTimerSound(id, soundName);
                PersistTimerToDb(id);
            }
        }

        private void DeleteTimer_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                var repo = MainWindow.Current?.TimerRepository;
                engine?.DeleteTimer(id);
                repo?.DeleteTimer(id);
                _activeRingingTimers.Remove(id);

                if (_activeRingingTimers.Count == 0)
                {
                    StickyAlarmService.StopAudio();
                }

                var vm = FindVm(id);
                if (vm != null) _cardViewModels.Remove(vm);
            }
        }

        private TimerCardViewModel? FindVm(Guid id)
        {
            foreach (var vm in _cardViewModels)
            {
                if (vm.Id == id) return vm;
            }
            return null;
        }
    }
}