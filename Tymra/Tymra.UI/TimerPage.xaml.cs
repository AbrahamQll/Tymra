using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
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

        public int Hours { get; set; } = 0;
        public int Minutes { get; set; } = 5;
        public int Seconds { get; set; } = 0;

        public string HoursDisplay => $"{Hours:D2}";
        public string MinutesDisplay => $"{Minutes:D2}";
        public string SecondsDisplay => $"{Seconds:D2}";

        public void NotifyDigitChanges()
        {
            OnPropertyChanged(nameof(HoursDisplay));
            OnPropertyChanged(nameof(MinutesDisplay));
            OnPropertyChanged(nameof(SecondsDisplay));
        }

        private double _progressPercentage = 0.0;
        public double ProgressPercentage
        {
            get => _progressPercentage;
            set { _progressPercentage = value; OnPropertyChanged(nameof(ProgressPercentage)); }
        }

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
                OnPropertyChanged(nameof(StepperVisibility));
                OnPropertyChanged(nameof(RunningDisplayVisibility));
            }
        }

        public Visibility StepperVisibility => IsRunning ? Visibility.Collapsed : Visibility.Visible;
        public Visibility RunningDisplayVisibility => IsRunning ? Visibility.Visible : Visibility.Collapsed;

        private bool _isExpired;
        public bool IsExpired
        {
            get => _isExpired;
            set { _isExpired = value; OnPropertyChanged(nameof(IsExpired)); }
        }

        private Visibility _dismissButtonVisibility = Visibility.Collapsed;
        public Visibility DismissButtonVisibility
        {
            get => _dismissButtonVisibility;
            set { _dismissButtonVisibility = value; OnPropertyChanged(nameof(DismissButtonVisibility)); }
        }

        private SolidColorBrush _statusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
        public SolidColorBrush StatusBrush
        {
            get => _statusBrush;
            set { _statusBrush = value; OnPropertyChanged(nameof(StatusBrush)); }
        }

        private SolidColorBrush _cardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 60, 60, 60));
        public SolidColorBrush CardBorderBrush
        {
            get => _cardBorderBrush;
            set { _cardBorderBrush = value; OnPropertyChanged(nameof(CardBorderBrush)); }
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
                            vm.DismissButtonVisibility = Visibility.Collapsed;
                        }
                    }
                });
            };
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            SyncCardsFromEngine();
            _renderTimer.Start();
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            _renderTimer.Stop();
        }

        private void SyncCardsFromEngine()
        {
            var engine = MainWindow.Current?.CountdownEngine;
            if (engine == null) return;

            var timers = engine.GetAllTimers();
            if (timers.Count == 0)
            {
                engine.CreateTimer("Timer 1", TimeSpan.FromMinutes(5));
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
                    vm.PlayPauseGlyph = item.IsRunning ? "\uE769" : "\uE768";
                    UpdateVmTimeAndStatus(vm, item);

                    if (item.IsExpired)
                    {
                        vm.IsExpired = true;
                        vm.DismissButtonVisibility = Visibility.Visible;

                        if (!_activeRingingTimers.Contains(item.Id))
                        {
                            _activeRingingTimers.Add(item.Id);
                            StickyAlarmService.ShowStickyAlarmToast(item.Title, "Timer Finished!", item.SoundName);
                        }
                    }
                    else
                    {
                        _activeRingingTimers.Remove(item.Id);
                        vm.IsExpired = false;
                        vm.DismissButtonVisibility = Visibility.Collapsed;
                    }
                }
            }
        }

        private static void UpdateVmTimeAndStatus(TimerCardViewModel vm, CountdownTimerItem item)
        {
            TimeSpan rem = item.RemainingDuration;
            vm.FormattedRemainingTime = $"{rem.Hours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}";

            if (item.IsExpired)
            {
                vm.StatusLabel = "RINGING!";
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56));
            }
            else if (item.IsRunning)
            {
                vm.StatusLabel = "Running";
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
            }
            else
            {
                vm.StatusLabel = item.ProgressPercentage > 0 ? "Paused" : "Ready";
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 128, 128, 128));
                vm.CardBorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 60, 60, 60));
            }
        }

        private void CommitDuration(TimerCardViewModel vm)
        {
            if (vm.Hours == 0 && vm.Minutes == 0 && vm.Seconds == 0)
            {
                vm.Seconds = 5;
            }

            vm.NotifyDigitChanges();
            TimeSpan duration = new TimeSpan(vm.Hours, vm.Minutes, vm.Seconds);

            var engine = MainWindow.Current?.CountdownEngine;
            engine?.SetDuration(vm.Id, duration);

            vm.FormattedRemainingTime = $"{duration.Hours:D2}:{duration.Minutes:D2}:{duration.Seconds:D2}";
            _activeRingingTimers.Remove(vm.Id);
            StickyAlarmService.StopAudio();
        }

        // Stepper Up / Down Handlers
        private void IncHours_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 1, 0, 0);
        private void DecHours_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, -1, 0, 0);
        private void IncMinutes_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 1, 0);
        private void DecMinutes_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, -1, 0);
        private void IncSeconds_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, 5);
        private void DecSeconds_Click(object sender, RoutedEventArgs e) => AdjustTime(sender, 0, 0, -5);

        private void AdjustTime(object sender, int dH, int dM, int dS)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var vm = FindVm(id);
                if (vm == null || vm.IsRunning) return;

                vm.Hours = Math.Clamp(vm.Hours + dH, 0, 99);
                vm.Minutes = (vm.Minutes + dM + 60) % 60;
                vm.Seconds = (vm.Seconds + dS + 60) % 60;

                CommitDuration(vm);
            }
        }

        // 1-Tap Quick Presets
        private void Preset1m_Click(object sender, RoutedEventArgs e) => ApplyPreset(sender, 0, 1, 0);
        private void Preset5m_Click(object sender, RoutedEventArgs e) => ApplyPreset(sender, 0, 5, 0);
        private void Preset15m_Click(object sender, RoutedEventArgs e) => ApplyPreset(sender, 0, 15, 0);
        private void Preset25m_Click(object sender, RoutedEventArgs e) => ApplyPreset(sender, 0, 25, 0);
        private void Preset45m_Click(object sender, RoutedEventArgs e) => ApplyPreset(sender, 0, 45, 0);
        private void Preset1h_Click(object sender, RoutedEventArgs e) => ApplyPreset(sender, 1, 0, 0);

        private void ApplyPreset(object sender, int h, int m, int s)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var vm = FindVm(id);
                if (vm == null || vm.IsRunning) return;

                vm.Hours = h;
                vm.Minutes = m;
                vm.Seconds = s;

                CommitDuration(vm);
            }
        }

        private void TitleTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb && tb.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                engine?.SetTitle(id, tb.Text);
            }
        }

        private void AddTimerButton_Click(object sender, RoutedEventArgs e)
        {
            var engine = MainWindow.Current?.CountdownEngine;
            int count = (engine?.GetAllTimers().Count ?? 0) + 1;
            engine?.CreateTimer($"Timer {count}", TimeSpan.FromMinutes(5));
            SyncCardsFromEngine();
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
            }
        }

        private void ResetTimer_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                engine?.ResetTimer(id);
                _activeRingingTimers.Remove(id);
                StickyAlarmService.StopAudio();

                var vm = FindVm(id);
                if (vm != null)
                {
                    vm.DismissButtonVisibility = Visibility.Collapsed;
                }
            }
        }

        private void DismissRinging_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                engine?.DismissExpired(id);
                _activeRingingTimers.Remove(id);
                StickyAlarmService.StopAudio();

                var vm = FindVm(id);
                if (vm != null)
                {
                    vm.DismissButtonVisibility = Visibility.Collapsed;
                }
            }
        }

        private void SoundComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (sender is ComboBox cb && cb.Tag is Guid id && cb.SelectedItem is string soundName)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                engine?.SetTimerSound(id, soundName);
            }
        }

        private void DeleteTimer_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                engine?.DeleteTimer(id);
                _activeRingingTimers.Remove(id);
                StickyAlarmService.StopAudio();
                SyncCardsFromEngine();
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