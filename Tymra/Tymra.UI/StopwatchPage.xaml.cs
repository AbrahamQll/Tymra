using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using Tymra.Core;
using Windows.Devices.Enumeration;
using Windows.Storage.Pickers;
using WinRT.Interop;

namespace Tymra.UI
{
    public record LapDisplayItem(
        int LapNumber,
        string FormattedLapNumber,
        string FormattedLapTime,
        string FormattedTotalTime,
        Visibility IsFastestVisibility,
        Visibility IsSlowestVisibility
    );

    public class StopwatchCardViewModel : INotifyPropertyChanged
    {
        public Guid Id { get; set; }

        private string _name = "Stopwatch";
        public string Name
        {
            get => _name;
            set { _name = value; OnPropertyChanged(nameof(Name)); }
        }

        private string _displayText = "00:00:00.00";
        public string DisplayText
        {
            get => _displayText;
            set { _displayText = value; OnPropertyChanged(nameof(DisplayText)); }
        }

        private string _playPauseGlyph = "\uE768";
        public string PlayPauseGlyph
        {
            get => _playPauseGlyph;
            set { _playPauseGlyph = value; OnPropertyChanged(nameof(PlayPauseGlyph)); }
        }

        private bool _isRunning;
        public bool IsRunning
        {
            get => _isRunning;
            set { _isRunning = value; OnPropertyChanged(nameof(IsRunning)); }
        }

        private bool _isAudioTriggerEnabled = false;
        public bool IsAudioTriggerEnabled
        {
            get => _isAudioTriggerEnabled;
            set { _isAudioTriggerEnabled = value; OnPropertyChanged(nameof(IsAudioTriggerEnabled)); }
        }

        public ObservableCollection<LapDisplayItem> LapItems { get; } = new();

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnPropertyChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    public sealed partial class StopwatchPage : Page
    {
        private readonly DispatcherTimer _renderTimer;
        private readonly ObservableCollection<StopwatchCardViewModel> _cardViewModels = new();
        private readonly ObservableCollection<DeviceInformation> _audioDevices = new();
        private readonly MicManager _micManager = new();

        public StopwatchPage()
        {
            this.InitializeComponent();

            StopwatchGridView.ItemsSource = _cardViewModels;
            DeviceComboBox.ItemsSource = _audioDevices;

            // 120FPS Render Loop (~8ms)
            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(8) };
            _renderTimer.Tick += RenderTimer_Tick;

            _micManager.OnAudioLevelUpdated += level =>
            {
                DispatcherQueue.TryEnqueue(() => AudioLevelMeter.Value = level);
            };

            _micManager.OnStatusChanged += status =>
            {
                DispatcherQueue.TryEnqueue(() => StatusText.Text = status);
            };

            _micManager.OnClapDetected += () =>
            {
                DispatcherQueue.TryEnqueue(() => TriggerAllActiveMicStopwatches());
            };

            _micManager.OnVoiceCommandRecognized += command =>
            {
                DispatcherQueue.TryEnqueue(() => HandleVoiceCommand(command));
            };

            _ = LoadMicrophonesAsync();
            _ = _micManager.InitializeSpeechRecognizerAsync();
        }

        private async Task LoadMicrophonesAsync()
        {
            _audioDevices.Clear();
            var devices = await MicManager.GetAudioDevicesAsync();
            foreach (var dev in devices)
            {
                _audioDevices.Add(dev);
            }

            if (_audioDevices.Count > 0)
            {
                DeviceComboBox.SelectedIndex = 0;
            }
            else
            {
                StatusText.Text = "No audio input devices found.";
            }
        }

        private async void DeviceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DeviceComboBox.SelectedItem is DeviceInformation selected)
            {
                await _micManager.InitializeAudioGraphAsync(selected);
            }
        }

        private async void RefreshDevices_Click(object sender, RoutedEventArgs e)
        {
            await LoadMicrophonesAsync();
        }

        private void MuteToggle_Toggled(object sender, RoutedEventArgs e)
        {
            _micManager.SetMute(MuteToggle.IsOn);
        }

        private void GainSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (GainLabel != null) GainLabel.Text = $"{(int)e.NewValue}%";
            _micManager.UpdateGain(e.NewValue);
        }

        private void ClapThresholdSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            _micManager.ClapThreshold = e.NewValue / 100.0;
            if (ClapThresholdLabel != null) ClapThresholdLabel.Text = $"{(int)e.NewValue}%";
        }

        private void DetectionToggle_Toggled(object sender, RoutedEventArgs e)
        {
            _micManager.IsDetectionEnabled = DetectionToggle.IsOn;
        }

        private void TriggerAllActiveMicStopwatches()
        {
            var manager = MainWindow.Current?.MultiStopwatchEngine;
            if (manager == null) return;

            foreach (var vm in _cardViewModels)
            {
                if (vm.IsAudioTriggerEnabled)
                {
                    var session = manager.GetStopwatch(vm.Id);
                    if (session == null) continue;

                    if (!session.IsRunning)
                    {
                        manager.Start(vm.Id);
                    }
                    else
                    {
                        manager.RecordLap(vm.Id);
                        var updated = manager.GetStopwatch(vm.Id);
                        if (updated != null) UpdateVmLaps(vm, updated.Laps);
                    }
                    PersistSessionToDb(vm.Id, vm.Name);
                }
            }
        }

        private void HandleVoiceCommand(string phrase)
        {
            var manager = MainWindow.Current?.MultiStopwatchEngine;
            if (manager == null) return;

            foreach (var vm in _cardViewModels)
            {
                if (vm.IsAudioTriggerEnabled)
                {
                    var session = manager.GetStopwatch(vm.Id);
                    if (session == null) continue;

                    switch (phrase)
                    {
                        case "Start":
                        case "Shoroo":
                        case "Shuru":
                            if (!session.IsRunning) manager.Start(vm.Id);
                            break;

                        case "Lap":
                        case "Doreh":
                        case "Dora":
                            if (session.IsRunning)
                            {
                                manager.RecordLap(vm.Id);
                                var updated = manager.GetStopwatch(vm.Id);
                                if (updated != null) UpdateVmLaps(vm, updated.Laps);
                            }
                            break;

                        case "Stop":
                        case "End":
                        case "Vaysta":
                        case "Waysta":
                        case "Tavaghof":
                        case "Tamam":
                            if (session.IsRunning) manager.Pause(vm.Id);
                            break;

                        case "Reset":
                        case "Dobareh":
                            manager.Reset(vm.Id);
                            vm.DisplayText = "00:00:00.00";
                            vm.LapItems.Clear();
                            break;
                    }
                    PersistSessionToDb(vm.Id, vm.Name);
                }
            }
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            RestoreAndSyncSessionsFromDb();
            _renderTimer.Start();

            // Seamlessly restart audio monitoring upon returning to page
            if (DeviceComboBox.SelectedItem is DeviceInformation selected)
            {
                _ = _micManager.InitializeAudioGraphAsync(selected);
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            _renderTimer.Stop();
            _micManager.StopAudioGraph();
        }

        private void RestoreAndSyncSessionsFromDb()
        {
            var manager = MainWindow.Current?.MultiStopwatchEngine;
            var repo = MainWindow.Current?.StopwatchRepository;
            if (manager == null || repo == null) return;

            var persisted = repo.LoadAllSessions();
            if (persisted.Count > 0 && manager.GetAllStopwatches().Count == 0)
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                foreach (var p in persisted)
                {
                    TimeSpan restoredElapsed = TimeSpan.FromSeconds(p.AccumulatedSeconds + (p.IsRunning ? (nowUnix - p.StartTimestampUnix) : 0));
                    manager.RestoreStopwatchSession(p.Id, p.Name, restoredElapsed, p.IsRunning, p.Laps);
                }
            }

            SyncCardsFromEngine();
        }

        private void SyncCardsFromEngine()
        {
            var manager = MainWindow.Current?.MultiStopwatchEngine;
            if (manager == null) return;

            var sessions = manager.GetAllStopwatches();
            if (sessions.Count == 0)
            {
                manager.CreateStopwatch("Main Stopwatch");
                sessions = manager.GetAllStopwatches();
            }

            // Preserve existing card mic trigger states across refreshes
            var micStateMap = new Dictionary<Guid, bool>();
            var nameMap = new Dictionary<Guid, string>();
            foreach (var existingVm in _cardViewModels)
            {
                micStateMap[existingVm.Id] = existingVm.IsAudioTriggerEnabled;
                nameMap[existingVm.Id] = existingVm.Name;
            }

            _cardViewModels.Clear();
            foreach (var session in sessions)
            {
                bool wasEnabled = micStateMap.TryGetValue(session.Id, out bool state) && state;
                string displayName = nameMap.TryGetValue(session.Id, out string? customName) ? customName : session.Name;

                var vm = new StopwatchCardViewModel
                {
                    Id = session.Id,
                    Name = displayName,
                    IsRunning = session.IsRunning,
                    IsAudioTriggerEnabled = wasEnabled,
                    PlayPauseGlyph = session.IsRunning ? "\uE769" : "\uE768"
                };

                UpdateVmDisplay(vm, session.TotalElapsed);
                UpdateVmLaps(vm, session.Laps);

                _cardViewModels.Add(vm);
            }
        }

        private void PersistSessionToDb(Guid id, string? overrideName = null)
        {
            var manager = MainWindow.Current?.MultiStopwatchEngine;
            var repo = MainWindow.Current?.StopwatchRepository;
            if (manager == null || repo == null) return;

            var session = manager.GetStopwatch(id);
            if (session != null)
            {
                long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                var toSave = string.IsNullOrWhiteSpace(overrideName) ? session : session with { Name = overrideName };
                repo.SaveSession(toSave, nowUnix);
            }
        }

        private void RenderTimer_Tick(object? sender, object e)
        {
            var manager = MainWindow.Current?.MultiStopwatchEngine;
            if (manager == null) return;

            // Only format and re-render cards that are actively running (zero idle CPU waste)
            foreach (var vm in _cardViewModels)
            {
                if (vm.IsRunning)
                {
                    var session = manager.GetStopwatch(vm.Id);
                    if (session != null)
                    {
                        UpdateVmDisplay(vm, session.TotalElapsed);
                    }
                }
            }
        }

        private static void UpdateVmDisplay(StopwatchCardViewModel vm, TimeSpan total)
        {
            vm.DisplayText = total.ToString(@"hh\:mm\:ss\.ff");
        }

        private static void UpdateVmLaps(StopwatchCardViewModel vm, IReadOnlyList<LapEntry> laps)
        {
            vm.LapItems.Clear();
            for (int i = laps.Count - 1; i >= 0; i--)
            {
                var lap = laps[i];
                string lapTimeStr = lap.LapDuration.ToString(@"hh\:mm\:ss\.ff");
                string totalTimeStr = lap.TotalDuration.ToString(@"hh\:mm\:ss\.ff");

                vm.LapItems.Add(new LapDisplayItem(
                    LapNumber: lap.LapNumber,
                    FormattedLapNumber: $"Lap {lap.LapNumber}",
                    FormattedLapTime: lapTimeStr,
                    FormattedTotalTime: totalTimeStr,
                    IsFastestVisibility: lap.IsFastest ? Visibility.Visible : Visibility.Collapsed,
                    IsSlowestVisibility: lap.IsSlowest ? Visibility.Visible : Visibility.Collapsed
                ));
            }
        }

        private void NameTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb && tb.Tag is Guid id)
            {
                string newName = string.IsNullOrWhiteSpace(tb.Text) ? "Stopwatch" : tb.Text.Trim();
                var vm = FindVm(id);
                if (vm != null)
                {
                    vm.Name = newName;
                }
                PersistSessionToDb(id, newName);
            }
        }

        private void AddStopwatchButton_Click(object sender, RoutedEventArgs e)
        {
            var manager = MainWindow.Current?.MultiStopwatchEngine;
            if (manager == null) return;

            int count = manager.GetAllStopwatches().Count + 1;
            string name = $"Stopwatch {count}";
            Guid id = manager.CreateStopwatch(name);
            PersistSessionToDb(id, name);
            SyncCardsFromEngine();
        }

        private void DeleteCardButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var manager = MainWindow.Current?.MultiStopwatchEngine;
                var repo = MainWindow.Current?.StopwatchRepository;
                manager?.RemoveStopwatch(id);
                repo?.DeleteSession(id);
                SyncCardsFromEngine();
            }
        }

        private void StartPauseCard_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var manager = MainWindow.Current?.MultiStopwatchEngine;
                var session = manager?.GetStopwatch(id);
                var vm = FindVm(id);
                if (manager == null || session == null || vm == null) return;

                if (!session.IsRunning)
                {
                    manager.Start(id);
                    vm.IsRunning = true;
                    vm.PlayPauseGlyph = "\uE769";
                }
                else
                {
                    manager.Pause(id);
                    vm.IsRunning = false;
                    vm.PlayPauseGlyph = "\uE768";
                    UpdateVmDisplay(vm, manager.GetStopwatch(id)?.TotalElapsed ?? TimeSpan.Zero);
                }

                PersistSessionToDb(id, vm.Name);
            }
        }

        private void LapCard_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var manager = MainWindow.Current?.MultiStopwatchEngine;
                manager?.RecordLap(id);

                var session = manager?.GetStopwatch(id);
                var vm = FindVm(id);
                if (session != null && vm != null)
                {
                    UpdateVmLaps(vm, session.Laps);
                    PersistSessionToDb(id, vm.Name);
                }
            }
        }

        private void ResetCard_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var manager = MainWindow.Current?.MultiStopwatchEngine;
                manager?.Reset(id);

                var vm = FindVm(id);
                if (vm != null)
                {
                    vm.IsRunning = false;
                    vm.PlayPauseGlyph = "\uE768";
                    vm.DisplayText = "00:00:00.00";
                    vm.LapItems.Clear();
                    PersistSessionToDb(id, vm.Name);
                }
            }
        }

        private async void ExportCard_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is Guid id)
            {
                var manager = MainWindow.Current?.MultiStopwatchEngine;
                if (manager == null || MainWindow.Current == null) return;

                var session = manager.GetStopwatch(id);
                if (session == null || session.Laps.Count == 0) return;

                var vm = FindVm(id);
                string exportName = vm?.Name ?? session.Name;
                var sessionToExport = session with { Name = exportName };

                var savePicker = new FileSavePicker();
                IntPtr hwnd = WindowNative.GetWindowHandle(MainWindow.Current);
                InitializeWithWindow.Initialize(savePicker, hwnd);

                savePicker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
                savePicker.FileTypeChoices.Add("CSV Spreadsheet", new List<string> { ".csv" });
                savePicker.FileTypeChoices.Add("HTML Visual Report", new List<string> { ".html" });
                savePicker.FileTypeChoices.Add("JSON Document", new List<string> { ".json" });
                savePicker.FileTypeChoices.Add("Garmin TCX Activity", new List<string> { ".tcx" });

                savePicker.SuggestedFileName = $"{exportName}_Laps_{DateTime.Now:yyyyMMdd}";

                var file = await savePicker.PickSaveFileAsync();
                if (file != null)
                {
                    string ext = Path.GetExtension(file.Path).ToLowerInvariant();
                    string content = ext switch
                    {
                        ".json" => StopwatchExporter.ExportToJson(sessionToExport),
                        ".tcx" => StopwatchExporter.ExportToTcx(sessionToExport),
                        ".html" => StopwatchExporter.ExportToHtmlReport(sessionToExport),
                        _ => StopwatchExporter.ExportToCsv(sessionToExport)
                    };

                    await File.WriteAllTextAsync(file.Path, content, System.Text.Encoding.UTF8);
                    Debug.WriteLine($"[Export] File written to {file.Path}");
                }
            }
        }

        private StopwatchCardViewModel? FindVm(Guid id)
        {
            foreach (var vm in _cardViewModels)
            {
                if (vm.Id == id) return vm;
            }
            return null;
        }
    }
}