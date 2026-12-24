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

        private int _days = 0;
        public int Days
        {
            get => _days;
            set
            {
                _days = Math.Clamp(value, 0, 999);
                OnPropertyChanged(nameof(Days));
                OnPropertyChanged(nameof(DaysDisplay));
            }
        }

        private int _hours = 0;
        public int Hours
        {
            get => _hours;
            set
            {
                _hours = Math.Clamp(value, 0, 23);
                OnPropertyChanged(nameof(Hours));
                OnPropertyChanged(nameof(HoursDisplay));
            }
        }

        private int _minutes = 5;
        public int Minutes
        {
            get => _minutes;
            set
            {
                _minutes = Math.Clamp(value, 0, 59);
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
                _seconds = Math.Clamp(value, 0, 59);
                OnPropertyChanged(nameof(Seconds));
                OnPropertyChanged(nameof(SecondsDisplay));
            }
        }

        public string DaysDisplay => $"{Days}";
        public string HoursDisplay => $"{Hours:D2}";
        public string MinutesDisplay => $"{Minutes:D2}";
        public string SecondsDisplay => $"{Seconds:D2}";

        public void NotifyDigitChanges()
        {
            OnPropertyChanged(nameof(Days));
            OnPropertyChanged(nameof(Hours));
            OnPropertyChanged(nameof(Minutes));
            OnPropertyChanged(nameof(Seconds));
            OnPropertyChanged(nameof(DaysDisplay));
            OnPropertyChanged(nameof(HoursDisplay));
            OnPropertyChanged(nameof(MinutesDisplay));
            OnPropertyChanged(nameof(SecondsDisplay));
        }

        private string _validationHintText = "";
        public string ValidationHintText
        {
            get => _validationHintText;
            set
            {
                _validationHintText = value;
                OnPropertyChanged(nameof(ValidationHintText));
                OnPropertyChanged(nameof(ValidationHintVisibility));
            }
        }

        public Visibility ValidationHintVisibility =>
            (!string.IsNullOrEmpty(ValidationHintText) && StepperVisibility == Visibility.Visible)
                ? Visibility.Visible
                : Visibility.Collapsed;

        private double _progressPercentage = 0.0;
        public double ProgressPercentage
        {
            get => _progressPercentage;
            set
            {
                _progressPercentage = value;
                OnPropertyChanged(nameof(ProgressPercentage));
                UpdateVisibilities();
            }
        }

        public Visibility ProgressRingVisibility => (IsRunning || ProgressPercentage > 0) ? Visibility.Visible : Visibility.Collapsed;
        public DateTime StatusHintUntilUtc { get; set; } = DateTime.MinValue;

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
            OnPropertyChanged(nameof(ValidationHintVisibility));
        }

        public Visibility RingingDisplayVisibility => IsExpired ? Visibility.Visible : Visibility.Collapsed;
        public Visibility RunningDisplayVisibility => ((IsRunning || ProgressPercentage > 0) && !IsExpired) ? Visibility.Visible : Visibility.Collapsed;
        public Visibility StepperVisibility => (!IsRunning && !IsExpired && ProgressPercentage <= 0) ? Visibility.Visible : Visibility.Collapsed;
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
        private bool _isSyncing;

        private static readonly SolidColorBrush RingingBrush = new(Windows.UI.Color.FromArgb(255, 255, 51, 75));
        private static readonly SolidColorBrush RingingGlowBgBrush = new(Windows.UI.Color.FromArgb(35, 255, 30, 60));
        private static readonly SolidColorBrush RingingDialGlowBrush = new(Windows.UI.Color.FromArgb(50, 255, 30, 60));

        private static readonly SolidColorBrush RunningTextBrush = new(Windows.UI.Color.FromArgb(255, 0, 200, 255));
        private static readonly SolidColorBrush RunningBorderBrush = new(Windows.UI.Color.FromArgb(255, 0, 180, 255));
        private static readonly SolidColorBrush RunningGlowBgBrush = new(Windows.UI.Color.FromArgb(30, 0, 180, 255));
        private static readonly SolidColorBrush RunningDialGlowBrush = new(Windows.UI.Color.FromArgb(45, 0, 180, 255));

        private static readonly SolidColorBrush PausedBrush = new(Windows.UI.Color.FromArgb(255, 255, 185, 0));
        private static readonly SolidColorBrush PausedGlowBgBrush = new(Windows.UI.Color.FromArgb(25, 255, 185, 0));
        private static readonly SolidColorBrush PausedDialGlowBrush = new(Windows.UI.Color.FromArgb(35, 255, 185, 0));

        private static readonly SolidColorBrush ReadyTextBrush = new(Windows.UI.Color.FromArgb(255, 130, 140, 155));
        private static readonly SolidColorBrush ReadyBorderBrush = new(Windows.UI.Color.FromArgb(140, 110, 120, 135));
        private static readonly SolidColorBrush ReadyGlowBgBrush = new(Windows.UI.Color.FromArgb(18, 128, 128, 128));
        private static readonly SolidColorBrush TransparentBrush = new(Windows.UI.Color.FromArgb(0, 0, 0, 0));

        public TimerPage()
        {
            this.InitializeComponent();
            this.NavigationCacheMode = NavigationCacheMode.Required;

            TimersGridView.ItemsSource = _cardViewModels;

            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _renderTimer.Tick += RenderTimer_Tick;
        }

        private void HandleItemDismissed(string type, Guid id)
        {
            if (type == "timer")
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    var vm = FindVm(id);
                    var updated = MainWindow.Current?.CountdownEngine.GetTimer(id);
                    if (vm != null && updated != null)
                    {
                        SyncVmImmediate(vm, updated);
                    }
                    else if (vm != null)
                    {
                        vm.IsExpired = false;
                        vm.IsRunning = false;
                        vm.ProgressPercentage = 0;
                        vm.PlayPauseGlyph = "\uE768";
                    }
                });
            }
        }

        private static void SyncVmImmediate(TimerCardViewModel vm, CountdownTimerItem updated)
        {
            vm.IsExpired = updated.IsExpired;
            vm.IsRunning = updated.IsRunning;
            vm.ProgressPercentage = updated.ProgressPercentage;
            vm.PlayPauseGlyph = updated.IsRunning ? "\uE769" : "\uE768";
            vm.ValidationHintText = "";
            UpdateVmTimeAndStatus(vm, updated);
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            StickyAlarmService.OnItemDismissed += HandleItemDismissed;
            RestoreAndSyncTimersFromDb();
            _renderTimer.Start();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            StickyAlarmService.OnItemDismissed -= HandleItemDismissed;
            _renderTimer.Stop();
            SoundManager.StopSound();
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
            var settings = MainWindow.Current?.SettingsRepository;
            string isInitialized = settings?.GetSetting("Timers_Initialized", "false") ?? "false";

            if (timers.Count > 0 && isInitialized == "false")
            {
                settings?.SetSetting("Timers_Initialized", "true");
            }
            else if (timers.Count == 0 && isInitialized == "false")
            {
                Guid id = engine.CreateTimer("Timer 1", TimeSpan.FromMinutes(5));
                PersistTimerToDb(id);
                settings?.SetSetting("Timers_Initialized", "true");
                timers = engine.GetAllTimers();
            }

            var availableSounds = SoundManager.GetAvailableSounds();

            _isSyncing = true;
            try
            {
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
            finally
            {
                _isSyncing = false;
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
                    if (DateTime.UtcNow < vm.StatusHintUntilUtc && !item.IsRunning && !item.IsExpired) continue;

                    if (!string.IsNullOrEmpty(vm.ValidationHintText))
                    {
                        vm.ValidationHintText = "";
                    }

                    bool stateChanged = vm.IsRunning != item.IsRunning || vm.IsExpired != item.IsExpired || Math.Abs(vm.ProgressPercentage - item.ProgressPercentage) > 0.001;
                    if (!stateChanged && !item.IsRunning && !item.IsExpired) continue;

                    vm.ProgressPercentage = item.ProgressPercentage;
                    vm.IsRunning = item.IsRunning;
                    vm.IsExpired = item.IsExpired;
                    vm.PlayPauseGlyph = item.IsRunning ? "\uE769" : "\uE768";
                    UpdateVmTimeAndStatus(vm, item);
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
                vm.StatusLabel = "RINGING!";
                vm.StatusBrush = RingingBrush;
                vm.CardBorderBrush = RingingBrush;
                vm.NeonGlowBackgroundBrush = RingingGlowBgBrush;
                vm.NeonDialGlowBrush = RingingDialGlowBrush;
            }
            else if (item.IsRunning)
            {
                vm.StatusLabel = "Running";
                vm.StatusBrush = RunningTextBrush;
                vm.CardBorderBrush = RunningBorderBrush;
                vm.NeonGlowBackgroundBrush = RunningGlowBgBrush;
                vm.NeonDialGlowBrush = RunningDialGlowBrush;
            }
            else if (item.ProgressPercentage > 0)
            {
                vm.StatusLabel = "Paused";
                vm.StatusBrush = PausedBrush;
                vm.CardBorderBrush = PausedBrush;
                vm.NeonGlowBackgroundBrush = PausedGlowBgBrush;
                vm.NeonDialGlowBrush = PausedDialGlowBrush;
            }
            else
            {
                vm.StatusLabel = "Ready";
                vm.StatusBrush = ReadyTextBrush;
                vm.CardBorderBrush = ReadyBorderBrush;
                vm.NeonGlowBackgroundBrush = ReadyGlowBgBrush;
                vm.NeonDialGlowBrush = TransparentBrush;
            }
        }

        private void CommitDuration(TimerCardViewModel vm)
        {
            vm.NotifyDigitChanges();
            TimeSpan duration = TimeSpan.FromDays(vm.Days) + TimeSpan.FromHours(vm.Hours) + TimeSpan.FromMinutes(vm.Minutes) + TimeSpan.FromSeconds(vm.Seconds);
            if (duration > TimeSpan.FromDays(999)) duration = TimeSpan.FromDays(999);
            if (duration > TimeSpan.Zero)
            {
                vm.ValidationHintText = "";
            }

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
                if (vm == null || vm.IsRunning || vm.IsExpired || vm.ProgressPercentage > 0) return;

                TimeSpan current = TimeSpan.FromDays(vm.Days) + TimeSpan.FromHours(vm.Hours) + TimeSpan.FromMinutes(vm.Minutes) + TimeSpan.FromSeconds(vm.Seconds);
                TimeSpan delta = TimeSpan.FromDays(dD) + TimeSpan.FromHours(dH) + TimeSpan.FromMinutes(dM) + TimeSpan.FromSeconds(dS);
                TimeSpan newTotal = current + delta;

                if (newTotal < TimeSpan.Zero) newTotal = TimeSpan.Zero;
                if (newTotal > TimeSpan.FromDays(999)) newTotal = TimeSpan.FromDays(999);

                vm.Days = (int)newTotal.TotalDays;
                vm.Hours = newTotal.Hours;
                vm.Minutes = newTotal.Minutes;
                vm.Seconds = newTotal.Seconds;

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
                int delta = e.GetCurrentPoint(fe).Properties.MouseWheelDelta;
                int step = delta > 0 ? 1 : -1;
                AdjustTime(sender, dD * step, dH * step, dM * step, dS * step);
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
                if (vm.IsRunning || vm.IsExpired || vm.ProgressPercentage > 0) { CloseParentFlyout(btn); return; }
                vm.Days = Math.Clamp(vm.Days, 0, 999);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectSetHours_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is TimerCardViewModel vm)
            {
                if (vm.IsRunning || vm.IsExpired || vm.ProgressPercentage > 0) { CloseParentFlyout(btn); return; }
                vm.Hours = Math.Clamp(vm.Hours, 0, 23);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectSetMinutes_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is TimerCardViewModel vm)
            {
                if (vm.IsRunning || vm.IsExpired || vm.ProgressPercentage > 0) { CloseParentFlyout(btn); return; }
                vm.Minutes = Math.Clamp(vm.Minutes, 0, 59);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectSetSeconds_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is TimerCardViewModel vm)
            {
                if (vm.IsRunning || vm.IsExpired || vm.ProgressPercentage > 0) { CloseParentFlyout(btn); return; }
                vm.Seconds = Math.Clamp(vm.Seconds, 0, 59);
                CommitDuration(vm);
                CloseParentFlyout(btn);
            }
        }

        private void DirectInput_KeyDown(object sender, KeyRoutedEventArgs e)
        {
            if (e.Key == Windows.System.VirtualKey.Enter && sender is TextBox tb && tb.DataContext is TimerCardViewModel vm)
            {
                if (vm.IsRunning || vm.IsExpired || vm.ProgressPercentage > 0)
                {
                    CloseParentFlyout(tb);
                    return;
                }

                string? field = tb.Tag?.ToString();
                // Read tb.Text directly because TwoWay binding hasn't committed yet on KeyDown.
                if (int.TryParse(tb.Text?.Trim(), out int parsed))
                {
                    switch (field)
                    {
                        case "Days": vm.Days = Math.Clamp(parsed, 0, 999); break;
                        case "Hours": vm.Hours = Math.Clamp(parsed, 0, 23); break;
                        case "Minutes": vm.Minutes = Math.Clamp(parsed, 0, 59); break;
                        case "Seconds": vm.Seconds = Math.Clamp(parsed, 0, 59); break;
                    }
                }

                // Write clamped value back BEFORE closing flyout so LostFocus never pushes unclamped text back.
                tb.Text = field switch
                {
                    "Days" => vm.Days.ToString(),
                    "Hours" => vm.Hours.ToString(),
                    "Minutes" => vm.Minutes.ToString(),
                    "Seconds" => vm.Seconds.ToString(),
                    _ => tb.Text
                };

                CommitDuration(vm);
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

        // Quick Preset Add Buttons
        private void QuickAdd1m_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 0, 1, 0);
        private void QuickAdd5m_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 0, 5, 0);
        private void QuickAdd15m_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 0, 15, 0);
        private void QuickAdd1h_Click(object sender, RoutedEventArgs e) => QuickAdd(sender, 0, 1, 0, 0);
        private void QuickClear_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id && FindVm(id) is TimerCardViewModel vm)
            {
                if (vm.IsRunning || vm.IsExpired || vm.ProgressPercentage > 0) return;
                vm.Days = 0; vm.Hours = 0; vm.Minutes = 0; vm.Seconds = 0;
                CommitDuration(vm);
            }
        }

        private void QuickAdd(object sender, int d, int h, int m, int s) => AdjustTime(sender, d, h, m, s);

        private void TitleTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb && tb.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                var vm = FindVm(id);
                if (string.IsNullOrWhiteSpace(tb.Text))
                {
                    var current = engine?.GetTimer(id);
                    if (vm != null && current != null)
                    {
                        vm.Title = current.Title;
                        tb.Text = current.Title;
                    }
                    return;
                }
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
            var createdItem = engine?.GetTimer(id);
            var newVm = new TimerCardViewModel
            {
                Id = id,
                Title = createdItem?.Title ?? $"Timer {count}",
                Minutes = 5,
                Seconds = 0,
                AvailableSounds = availableSounds
            };
            newVm.NotifyDigitChanges();
            if (createdItem != null)
            {
                UpdateVmTimeAndStatus(newVm, createdItem);
            }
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
                var vm = FindVm(id);
                if (engine == null || item == null) return;

                if (item.IsExpired)
                {
                    StickyAlarmService.RestartTimer(id);
                    var restarted = engine.GetTimer(id);
                    if (vm != null && restarted != null)
                    {
                        SyncVmImmediate(vm, restarted);
                    }
                    return;
                }

                if (!item.IsRunning)
                {
                    if (item.RemainingDuration <= TimeSpan.Zero)
                    {
                        if (vm != null)
                        {
                            vm.StatusLabel = "Set > 0s";
                            vm.ValidationHintText = "Set > 0s";
                            vm.StatusHintUntilUtc = DateTime.UtcNow.AddSeconds(2);
                        }
                        return;
                    }
                    engine.StartTimer(id);
                }
                else
                {
                    engine.PauseTimer(id);
                }

                PersistTimerToDb(id);
                var updated = engine.GetTimer(id);
                if (vm != null && updated != null)
                {
                    SyncVmImmediate(vm, updated);
                }
            }
        }

        private void ResetTimer_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                var item = engine?.GetTimer(id);
                if (engine == null || item == null) return;

                if (item.IsExpired)
                {
                    StickyAlarmService.DismissItem(id, "timer");
                }
                else
                {
                    engine.ResetTimer(id);
                    PersistTimerToDb(id);
                }

                var updated = engine.GetTimer(id);
                var vm = FindVm(id);
                if (vm != null && updated != null)
                {
                    SyncVmImmediate(vm, updated);
                }
            }
        }

        private void DismissRinging_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                StickyAlarmService.DismissItem(id, "timer");
                var updated = MainWindow.Current?.CountdownEngine.GetTimer(id);
                var vm = FindVm(id);
                if (vm != null && updated != null)
                {
                    SyncVmImmediate(vm, updated);
                }
                else if (vm != null)
                {
                    vm.IsExpired = false;
                    vm.IsRunning = false;
                    vm.ProgressPercentage = 0;
                    vm.PlayPauseGlyph = "\uE768";
                }
            }
        }

        private void SoundPicker_SoundChanged(object? sender, string soundName)
        {
            if (_isSyncing) return;
            if (sender is FrameworkElement fe && fe.Tag is Guid id)
            {
                var vm = FindVm(id);
                if (vm != null) vm.SelectedSound = soundName;
                var engine = MainWindow.Current?.CountdownEngine;
                var current = engine?.GetTimer(id);
                if (current != null && string.Equals(current.SoundName, soundName, StringComparison.Ordinal)) return;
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

                StickyAlarmService.DismissItem(id, "timer");
                engine?.DeleteTimer(id);
                repo?.DeleteTimer(id);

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