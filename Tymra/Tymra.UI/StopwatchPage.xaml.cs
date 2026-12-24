using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Navigation;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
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
        private bool _isLoadingDevices;
        private bool _isRestoringMicSettings = true;
        private bool _isPageActive;
        private bool _isDialogOpen;

        public StopwatchPage()
        {
            this.InitializeComponent();
            this.NavigationCacheMode = NavigationCacheMode.Required;
            MainWindow.Current?.RegisterStopwatchPage(this);

            StopwatchGridView.ItemsSource = _cardViewModels;
            DeviceComboBox.ItemsSource = _audioDevices;

            // Smooth 40FPS Render Loop (~25ms) - perfectly matches .ff centiseconds without UI thread lag
            _renderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(25) };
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

            RestoreMicSettings();
        }

        private void RestoreMicSettings()
        {
            _isRestoringMicSettings = true;
            try
            {
                var settings = MainWindow.Current?.SettingsRepository;
                if (settings != null)
                {
                    MuteToggle.IsOn = settings.GetIntSetting("Stopwatch_MicMuted", 0) == 1;
                    GainSlider.Value = Math.Clamp(settings.GetIntSetting("Stopwatch_MicGain", 100), 0, 200);
                    ClapThresholdSlider.Value = Math.Clamp(settings.GetIntSetting("Stopwatch_ClapThreshold", 30), 10, 90);
                    DetectionToggle.IsOn = settings.GetIntSetting("Stopwatch_MicDetectionEnabled", 1) == 1;
                }

                _micManager.SetMute(MuteToggle.IsOn);
                _micManager.UpdateGain(GainSlider.Value);
                _micManager.ClapThreshold = ClapThresholdSlider.Value / 100.0;
                _micManager.IsDetectionEnabled = DetectionToggle.IsOn;
                if (GainLabel != null) GainLabel.Text = $"{(int)GainSlider.Value}%";
                if (ClapThresholdLabel != null) ClapThresholdLabel.Text = $"{(int)ClapThresholdSlider.Value}%";
            }
            finally
            {
                _isRestoringMicSettings = false;
            }
        }

        private async Task LoadMicrophonesAsync()
        {
            if (_isLoadingDevices) return;
            _isLoadingDevices = true;
            try
            {
                var devices = await MicManager.GetAudioDevicesAsync();

                _audioDevices.Clear();
                foreach (var dev in devices)
                {
                    _audioDevices.Add(dev);
                }

                if (_audioDevices.Count > 0)
                {
                    DeviceComboBox.SelectedIndex = 0;
                    if (!_isPageActive) return;

                    if (DetectionToggle.IsOn && DeviceComboBox.SelectedItem is DeviceInformation first)
                    {
                        await _micManager.InitializeAudioGraphAsync(first);
                        if (!_isPageActive)
                        {
                            _micManager.StopAudioGraph();
                        }
                    }
                }
                else
                {
                    StatusText.Text = "No audio input devices found.";
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("STOPWATCH_MIC", $"Failed to enumerate microphones: {ex.Message}");
                StatusText.Text = $"Microphone error: {ex.Message}";
            }
            finally
            {
                _isLoadingDevices = false;
            }
        }

        private async void DeviceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isLoadingDevices || _isRestoringMicSettings || !_isPageActive) return;
            try
            {
                if (DetectionToggle.IsOn && DeviceComboBox.SelectedItem is DeviceInformation selected)
                {
                    await _micManager.InitializeAudioGraphAsync(selected);
                    if (!_isPageActive)
                    {
                        _micManager.StopAudioGraph();
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("STOPWATCH_MIC", $"Failed to switch microphone: {ex.Message}");
                StatusText.Text = $"Microphone error: {ex.Message}";
            }
        }

        private async void RefreshDevices_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                await LoadMicrophonesAsync();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("STOPWATCH_MIC", $"Failed to refresh microphones: {ex.Message}");
            }
        }

        private void MuteToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isRestoringMicSettings) return;
            _micManager.SetMute(MuteToggle.IsOn);
            MainWindow.Current?.SettingsRepository.SetIntSetting("Stopwatch_MicMuted", MuteToggle.IsOn ? 1 : 0);
        }

        private void GainSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (GainLabel != null) GainLabel.Text = $"{(int)e.NewValue}%";
            if (_isRestoringMicSettings) return;
            _micManager.UpdateGain(e.NewValue);
            MainWindow.Current?.SettingsRepository.SetIntSetting("Stopwatch_MicGain", (int)e.NewValue);
        }

        private void ClapThresholdSlider_ValueChanged(object sender, RangeBaseValueChangedEventArgs e)
        {
            if (ClapThresholdLabel != null) ClapThresholdLabel.Text = $"{(int)e.NewValue}%";
            if (_isRestoringMicSettings) return;
            _micManager.ClapThreshold = e.NewValue / 100.0;
            MainWindow.Current?.SettingsRepository.SetIntSetting("Stopwatch_ClapThreshold", (int)e.NewValue);
        }

        private void DetectionToggle_Toggled(object sender, RoutedEventArgs e)
        {
            if (_isRestoringMicSettings) return;

            _micManager.IsDetectionEnabled = DetectionToggle.IsOn;
            MainWindow.Current?.SettingsRepository.SetIntSetting("Stopwatch_MicDetectionEnabled", DetectionToggle.IsOn ? 1 : 0);

            if (!_isPageActive) return;

            if (DetectionToggle.IsOn)
            {
                if (!_isLoadingDevices && DeviceComboBox.SelectedItem is DeviceInformation selected)
                    _ = _micManager.InitializeAudioGraphAsync(selected);
                _ = _micManager.InitializeSpeechRecognizerAsync();
            }
            else
            {
                _micManager.StopAudioGraph();
                _micManager.StopSpeechRecognizer();
            }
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
                        vm.IsRunning = true;
                        vm.PlayPauseGlyph = "\uE769";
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
                            if (!session.IsRunning)
                            {
                                manager.Start(vm.Id);
                                vm.IsRunning = true;
                                vm.PlayPauseGlyph = "\uE769";
                            }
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
                            if (session.IsRunning)
                            {
                                manager.Pause(vm.Id);
                                vm.IsRunning = false;
                                vm.PlayPauseGlyph = "\uE768";
                                UpdateVmDisplay(vm, manager.GetStopwatch(vm.Id)?.TotalElapsed ?? TimeSpan.Zero);
                            }
                            break;

                        case "Reset":
                        case "Dobareh":
                            manager.Reset(vm.Id);
                            vm.IsRunning = false;
                            vm.PlayPauseGlyph = "\uE768";
                            vm.DisplayText = "00:00:00.00";
                            vm.LapItems.Clear();
                            break;
                    }
                    PersistSessionToDb(vm.Id, vm.Name);
                }
            }
        }

        public void Cleanup()
        {
            _isPageActive = false;
            _renderTimer.Stop();
            _micManager.Dispose();
        }

        protected override void OnNavigatedTo(NavigationEventArgs e)
        {
            base.OnNavigatedTo(e);
            _isPageActive = true;
            RestoreAndSyncSessionsFromDb();
            _renderTimer.Start();

            // Restore detection enabled flag and restart audio/speech monitoring only while on this page
            _micManager.IsDetectionEnabled = DetectionToggle.IsOn;
            if (_audioDevices.Count == 0)
            {
                _ = LoadMicrophonesAsync();
            }
            else if (!_isLoadingDevices && DetectionToggle.IsOn && DeviceComboBox.SelectedItem is DeviceInformation selected)
            {
                _ = _micManager.InitializeAudioGraphAsync(selected);
            }
            if (DetectionToggle.IsOn)
            {
                _ = _micManager.InitializeSpeechRecognizerAsync();
            }
        }

        protected override void OnNavigatedFrom(NavigationEventArgs e)
        {
            base.OnNavigatedFrom(e);
            _isPageActive = false;
            _renderTimer.Stop();
            _micManager.StopAudioGraph();
            _micManager.StopSpeechRecognizer();
            _micManager.IsDetectionEnabled = false;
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
                    long deltaSec = p.IsRunning ? Math.Max(0, nowUnix - p.StartTimestampUnix) : 0;
                    TimeSpan restoredElapsed = TimeSpan.FromSeconds(Math.Max(0, p.AccumulatedSeconds) + deltaSec);
                    manager.RestoreStopwatchSession(p.Id, p.Name, restoredElapsed, p.IsRunning, p.Laps, p.Metadata);
                }
            }

            SyncCardsFromEngine();
        }

        private void SyncCardsFromEngine()
        {
            var manager = MainWindow.Current?.MultiStopwatchEngine;
            if (manager == null) return;

            var sessions = manager.GetAllStopwatches();
            var settings = MainWindow.Current?.SettingsRepository;
            string isInitialized = settings?.GetSetting("Stopwatches_Initialized", "false") ?? "false";

            if (sessions.Count > 0 && isInitialized == "false")
            {
                settings?.SetSetting("Stopwatches_Initialized", "true");
            }
            else if (sessions.Count == 0 && isInitialized == "false")
            {
                Guid defaultId = manager.CreateStopwatch("Main Stopwatch");
                PersistSessionToDb(defaultId, "Main Stopwatch");
                settings?.SetSetting("Stopwatches_Initialized", "true");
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
            vm.DisplayText = $"{(int)total.TotalHours:D2}:{total.Minutes:D2}:{total.Seconds:D2}.{total.Milliseconds / 10:D2}";
        }

        private static void UpdateVmLaps(StopwatchCardViewModel vm, IReadOnlyList<LapEntry> laps)
        {
            vm.LapItems.Clear();
            for (int i = laps.Count - 1; i >= 0; i--)
            {
                var lap = laps[i];
                string lapTimeStr = FormatLapDuration(lap.LapDuration);
                string totalTimeStr = FormatLapDuration(lap.TotalDuration);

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

        private static string FormatLapDuration(TimeSpan span)
        {
            return $"{(int)span.TotalHours:D2}:{span.Minutes:D2}:{span.Seconds:D2}.{span.Milliseconds / 10:D2}";
        }

        private void NameTextBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is TextBox tb && tb.Tag is Guid id)
            {
                string newName = string.IsNullOrWhiteSpace(tb.Text) ? "Stopwatch" : tb.Text.Trim();
                MainWindow.Current?.MultiStopwatchEngine.SetName(id, newName);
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

        private async Task ShowInfoDialogAsync(string title, string content)
        {
            if (_isDialogOpen || this.XamlRoot == null) return;
            _isDialogOpen = true;
            try
            {
                var dialog = new ContentDialog
                {
                    Title = title,
                    Content = content,
                    CloseButtonText = "OK",
                    XamlRoot = this.XamlRoot
                };
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("STOPWATCH_DIALOG", $"Failed to display dialog '{title}': {ex.Message}");
            }
            finally
            {
                _isDialogOpen = false;
            }
        }

        private async void ExportCard_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                if (sender is Button btn && btn.Tag is Guid id)
                {
                    var manager = MainWindow.Current?.MultiStopwatchEngine;
                    if (manager == null || MainWindow.Current == null) return;

                    var session = manager.GetStopwatch(id);
                    if (session == null) return;
                    if (session.Laps.Count == 0)
                    {
                        await ShowInfoDialogAsync(
                            "No Laps to Export",
                            "Record at least one lap before exporting this stopwatch session.");
                        return;
                    }

                    var vm = FindVm(id);
                    string exportName = vm?.Name ?? session.Name;
                    var sessionToExport = session with { Name = exportName };
                    string safeFileBase = SanitizeFileName(exportName, "Stopwatch");

                    var savePicker = new FileSavePicker();
                    IntPtr hwnd = WindowNative.GetWindowHandle(MainWindow.Current);
                    InitializeWithWindow.Initialize(savePicker, hwnd);

                    savePicker.SuggestedStartLocation = PickerLocationId.DocumentsLibrary;
                    savePicker.FileTypeChoices.Add("CSV Spreadsheet", new List<string> { ".csv" });
                    savePicker.FileTypeChoices.Add("HTML Visual Report", new List<string> { ".html" });
                    savePicker.FileTypeChoices.Add("JSON Document", new List<string> { ".json" });
                    savePicker.FileTypeChoices.Add("Garmin TCX Activity", new List<string> { ".tcx" });

                    savePicker.SuggestedFileName = $"{safeFileBase}_Laps_{DateTime.Now.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}";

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
            catch (Exception ex)
            {
                AppLogger.LogError("STOPWATCH_EXPORT", $"Failed to export stopwatch laps: {ex.Message}");
                await ShowInfoDialogAsync("Export Failed", $"Could not save lap export file: {ex.Message}");
            }
        }

        private static string SanitizeFileName(string name, string fallback)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var chars = new char[name.Length];
            for (int i = 0; i < name.Length; i++)
            {
                chars[i] = Array.IndexOf(invalid, name[i]) >= 0 ? '_' : name[i];
            }
            string cleaned = new string(chars).Trim().Trim('.');
            return string.IsNullOrWhiteSpace(cleaned) ? fallback : cleaned;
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