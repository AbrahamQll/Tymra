using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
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

        private string _formattedRemainingTime = "0d 00h 00m 00s";
        public string FormattedRemainingTime
        {
            get => _formattedRemainingTime;
            set { _formattedRemainingTime = value; OnPropertyChanged(nameof(FormattedRemainingTime)); }
        }

        private double _days = 0;
        public double Days
        {
            get => _days;
            set { _days = value; OnPropertyChanged(nameof(Days)); }
        }

        private double _hours = 0;
        public double Hours
        {
            get => _hours;
            set { _hours = value; OnPropertyChanged(nameof(Hours)); }
        }

        private double _minutes = 5;
        public double Minutes
        {
            get => _minutes;
            set { _minutes = value; OnPropertyChanged(nameof(Minutes)); }
        }

        private double _seconds = 0;
        public double Seconds
        {
            get => _seconds;
            set { _seconds = value; OnPropertyChanged(nameof(Seconds)); }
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

        private bool _isExpired;
        public bool IsExpired
        {
            get => _isExpired;
            set { _isExpired = value; OnPropertyChanged(nameof(IsExpired)); }
        }

        private SolidColorBrush _statusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212));
        public SolidColorBrush StatusBrush
        {
            get => _statusBrush;
            set { _statusBrush = value; OnPropertyChanged(nameof(StatusBrush)); }
        }

        private string _selectedSound = "Default Chime";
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
        private readonly HashSet<Guid> _notifiedExpiredTimers = new();

        public TimerPage()
        {
            this.InitializeComponent();

            TimersGridView.ItemsSource = _cardViewModels;

            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _renderTimer.Tick += RenderTimer_Tick;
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
                    SelectedSound = t.SoundName,
                    Days = t.RemainingDuration.Days,
                    Hours = t.RemainingDuration.Hours,
                    Minutes = t.RemainingDuration.Minutes,
                    Seconds = t.RemainingDuration.Seconds,
                    PlayPauseGlyph = t.IsRunning ? "\uE769" : "\uE768",
                    AvailableSounds = availableSounds
                };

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
                    vm.PlayPauseGlyph = item.IsRunning ? "\uE769" : "\uE768";
                    UpdateVmTimeAndStatus(vm, item);

                    if (item.IsExpired && !_notifiedExpiredTimers.Contains(item.Id))
                    {
                        _notifiedExpiredTimers.Add(item.Id);
                        vm.IsExpired = true;

                        StickyAlarmService.ShowStickyAlarmToast(item.Title, "Timer Expired!", item.SoundName);
                    }
                    else if (!item.IsExpired)
                    {
                        _notifiedExpiredTimers.Remove(item.Id);
                    }
                }
            }
        }

        private static void UpdateVmTimeAndStatus(TimerCardViewModel vm, CountdownTimerItem item)
        {
            TimeSpan rem = item.RemainingDuration;
            vm.FormattedRemainingTime = rem.Days > 0
                ? $"{rem.Days}d {rem.Hours:D2}h {rem.Minutes:D2}m {rem.Seconds:D2}s"
                : $"{rem.Hours:D2}:{rem.Minutes:D2}:{rem.Seconds:D2}";

            if (item.IsExpired)
            {
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56)); // Red
            }
            else if (item.IsRunning)
            {
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212)); // Blue
            }
            else if (item.ProgressPercentage > 0)
            {
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 216, 180, 0)); // Yellow
            }
            else
            {
                vm.StatusBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 120, 212)); // Blue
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

        private void TimeInput_ValueChanged(NumberBox sender, NumberBoxValueChangedEventArgs args)
        {
            if (sender.Tag is Guid id)
            {
                var vm = FindVm(id);
                if (vm != null)
                {
                    TimeSpan newDuration = TimeSpan.FromDays(vm.Days) +
                                           TimeSpan.FromHours(vm.Hours) +
                                           TimeSpan.FromMinutes(vm.Minutes) +
                                           TimeSpan.FromSeconds(vm.Seconds);

                    var engine = MainWindow.Current?.CountdownEngine;
                    engine?.ResetTimer(id);
                    engine?.AdjustDuration(id, newDuration - engine.GetTimer(id)?.RemainingDuration ?? TimeSpan.Zero);
                }
            }
        }

        private void AddTimerButton_Click(object sender, RoutedEventArgs e)
        {
            var engine = MainWindow.Current?.CountdownEngine;
            int count = (engine?.GetAllTimers().Count ?? 0) + 1;
            engine?.CreateTimer($"Timer {count}", TimeSpan.FromMinutes(10));
            SyncCardsFromEngine();
        }

        private void StartPauseTimer_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                var item = engine?.GetTimer(id);
                if (engine == null || item == null) return;

                if (!item.IsRunning) engine.StartTimer(id);
                else engine.PauseTimer(id);
            }
        }

        private void ResetTimer_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var engine = MainWindow.Current?.CountdownEngine;
                engine?.ResetTimer(id);
                _notifiedExpiredTimers.Remove(id);
                StickyAlarmService.StopAudio();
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
                _notifiedExpiredTimers.Remove(id);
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