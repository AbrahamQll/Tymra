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

        private string _alertSummaryText = "";
        public string AlertSummaryText
        {
            get => _alertSummaryText;
            set
            {
                _alertSummaryText = value ?? "";
                OnPropertyChanged(nameof(AlertSummaryText));
                OnPropertyChanged(nameof(AlertSummaryVisibility));
            }
        }

        public Visibility AlertSummaryVisibility => string.IsNullOrWhiteSpace(AlertSummaryText) ? Visibility.Collapsed : Visibility.Visible;
        public DateTime AlertBannerUntilUtc { get; set; } = DateTime.MinValue;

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
                DispatcherQueue.TryEnqueue(() =>
                {
                    StatusText.Text = $"👏 Clap detected! ({DateTime.Now.ToString("h:mm:ss tt", CultureInfo.InvariantCulture)})";
                    TriggerAllActiveMicStopwatches();
                });
            };

            _micManager.OnVoiceCommandRecognized += command =>
            {
                DispatcherQueue.TryEnqueue(() => HandleVoiceCommand(command));
            };

            _micManager.OnAudioDevicesChanged += () =>
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    if (_isPageActive)
                    {
                        _ = LoadMicrophonesAsync(preserveCurrentIfStillAvailable: true);
                    }
                });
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
                    GainSlider.Value = Math.Clamp(settings.GetIntSetting("Stopwatch_MicGain", 100), 0, 300);
                    ClapThresholdSlider.Value = Math.Clamp(settings.GetIntSetting("Stopwatch_ClapSensitivity", 65), 0, 100);
                    DetectionToggle.IsOn = settings.GetIntSetting("Stopwatch_MicDetectionEnabled", 1) == 1;
                }

                _micManager.SetMute(MuteToggle.IsOn);
                _micManager.UpdateGain(GainSlider.Value);
                _micManager.ClapSensitivityPercent = ClapThresholdSlider.Value;
                _micManager.IsDetectionEnabled = DetectionToggle.IsOn;
                if (GainLabel != null) GainLabel.Text = $"{(int)GainSlider.Value}%";
                UpdateClapSensitivityLabel(ClapThresholdSlider.Value);
            }
            finally
            {
                _isRestoringMicSettings = false;
            }
        }

        private void UpdateClapSensitivityLabel(double sensitivityPercent)
        {
            if (ClapThresholdLabel == null) return;
            int sens = (int)Math.Round(sensitivityPercent);
            int triggerMeter = (int)Math.Round(ClapDetectorStateMachine.CalculateMeterTriggerPercent(sensitivityPercent));
            ClapThresholdLabel.Text = $"{sens}% (Trigger > {triggerMeter}%)";
        }

        private async Task LoadMicrophonesAsync(bool preserveCurrentIfStillAvailable = false)
        {
            if (_isLoadingDevices) return;
            _isLoadingDevices = true;
            try
            {
                string? previousSelectedId = (DeviceComboBox.SelectedItem as DeviceInformation)?.Id
                    ?? MainWindow.Current?.SettingsRepository.GetSetting("Stopwatch_MicDeviceId", "");

                var devices = await MicManager.GetAudioDevicesAsync();

                _audioDevices.Clear();
                foreach (var dev in devices)
                {
                    _audioDevices.Add(dev);
                }

                if (_audioDevices.Count > 0)
                {
                    int targetIndex = 0;
                    if (!string.IsNullOrWhiteSpace(previousSelectedId))
                    {
                        for (int i = 0; i < _audioDevices.Count; i++)
                        {
                            if (string.Equals(_audioDevices[i].Id, previousSelectedId, StringComparison.OrdinalIgnoreCase))
                            {
                                targetIndex = i;
                                break;
                            }
                        }
                    }

                    bool sameDeviceActive = preserveCurrentIfStillAvailable
                        && !string.IsNullOrWhiteSpace(previousSelectedId)
                        && string.Equals(_audioDevices[targetIndex].Id, previousSelectedId, StringComparison.OrdinalIgnoreCase);

                    DeviceComboBox.SelectedIndex = targetIndex;
                    if (!_isPageActive) return;

                    if (DetectionToggle.IsOn && !sameDeviceActive && DeviceComboBox.SelectedItem is DeviceInformation chosen)
                    {
                        await _micManager.InitializeAudioGraphAsync(chosen);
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
                if (DeviceComboBox.SelectedItem is DeviceInformation selected)
                {
                    MainWindow.Current?.SettingsRepository.SetSetting("Stopwatch_MicDeviceId", selected.Id);
                    if (DetectionToggle.IsOn)
                    {
                        await _micManager.InitializeAudioGraphAsync(selected);
                        if (!_isPageActive)
                        {
                            _micManager.StopAudioGraph();
                        }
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
            UpdateClapSensitivityLabel(e.NewValue);
            if (_isRestoringMicSettings) return;
            _micManager.ClapSensitivityPercent = e.NewValue;
            MainWindow.Current?.SettingsRepository.SetIntSetting("Stopwatch_ClapSensitivity", (int)Math.Round(e.NewValue));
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

            // Always refresh audio capture devices on arrival (detects USB headsets plugged in since launch)
            // and watch for live plug/unplug events while on this page.
            _micManager.IsDetectionEnabled = DetectionToggle.IsOn;
            _micManager.StartDeviceWatcher();
            _ = LoadMicrophonesAsync(preserveCurrentIfStillAvailable: false);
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
            _micManager.StopDeviceWatcher();
            _micManager.StopAudioGraph();
            _micManager.StopSpeechRecognizer();
            _micManager.IsDetectionEnabled = false;
            SoundManager.StopSound();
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
                    manager.RestoreStopwatchSession(p.Id, p.Name, restoredElapsed, p.IsRunning, p.Laps, p.Metadata, p.AlertRules);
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
                UpdateVmAlertSummary(vm, manager);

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

                    var triggeredAlerts = manager.CheckAlerts(vm.Id);
                    foreach (var alert in triggeredAlerts)
                    {
                        SoundManager.PlaySound(alert.SoundName);
                        string atStr = FormatAlertElapsed(alert.TriggerElapsed);
                        NotificationService.SendTimerToast($"⏱ {alert.StopwatchName}", $"Reached {atStr} — {alert.Label}");
                        vm.AlertSummaryText = $"🔔 {alert.Label} ({atStr})";
                        vm.AlertBannerUntilUtc = DateTime.UtcNow.AddSeconds(5);
                    }

                    if (DateTime.UtcNow >= vm.AlertBannerUntilUtc)
                    {
                        UpdateVmAlertSummary(vm, manager);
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

        private static string FormatAlertElapsed(TimeSpan span)
        {
            return string.Create(CultureInfo.InvariantCulture, $"{(int)span.TotalHours:D2}:{span.Minutes:D2}:{span.Seconds:D2}");
        }

        private static void UpdateVmAlertSummary(StopwatchCardViewModel vm, MultiStopwatchEngine manager)
        {
            var session = manager.GetStopwatch(vm.Id);
            int totalRules = session?.AlertRules?.Count ?? 0;
            if (totalRules == 0)
            {
                vm.AlertSummaryText = "";
                return;
            }

            var (nextElapsed, nextLabel) = manager.GetNextAlert(vm.Id);
            if (nextElapsed.HasValue)
            {
                vm.AlertSummaryText = $"Next: {FormatAlertElapsed(nextElapsed.Value)} ({nextLabel})";
            }
            else
            {
                vm.AlertSummaryText = $"{totalRules} alert{(totalRules == 1 ? "" : "s")} completed";
            }
        }

        private static Microsoft.UI.Xaml.Input.InputScope CreateNumberInputScope()
        {
            var scope = new Microsoft.UI.Xaml.Input.InputScope();
            scope.Names.Add(new Microsoft.UI.Xaml.Input.InputScopeName(Microsoft.UI.Xaml.Input.InputScopeNameValue.Number));
            return scope;
        }

        private async void ConfigureAlerts_Click(object sender, RoutedEventArgs e)
        {
            if (_isDialogOpen || this.XamlRoot == null) return;
            if (sender is not Button btn || btn.Tag is not Guid stopwatchId) return;

            _isDialogOpen = true;
            Action? playbackChangedHandler = null;
            try
            {
                var manager = MainWindow.Current?.MultiStopwatchEngine;
                var vm = FindVm(stopwatchId);
                if (manager == null || vm == null) return;

                var availableSounds = SoundManager.GetAvailableSounds();
                string defaultSound = availableSounds.Count > 1 ? availableSounds[1] : "Alert_01";

                var rulesListPanel = new StackPanel { Spacing = 6 };
                var rulePreviewButtons = new List<(string SoundName, FontIcon Icon, Button Btn)>();
                var emptyRulesText = new TextBlock
                {
                    Text = "No alerts configured yet. Add fixed milestones (e.g., 10m, 18m) or recurring reminders below.",
                    FontSize = 11,
                    TextWrapping = TextWrapping.Wrap,
                    Opacity = 0.75
                };

                void RefreshRulePreviewIcons()
                {
                    foreach (var (soundName, icon, previewButton) in rulePreviewButtons)
                    {
                        bool playing = SoundManager.IsSoundPlaying(soundName);
                        bool paused = SoundManager.IsSoundPaused(soundName);
                        icon.Glyph = playing ? "\uE769" : "\uE768";
                        ToolTipService.SetToolTip(previewButton, playing ? "Pause sample" : (paused ? "Resume sample" : "Play sample"));
                    }
                }

                void RebuildRulesUi()
                {
                    rulesListPanel.Children.Clear();
                    rulePreviewButtons.Clear();
                    var currentSession = manager.GetStopwatch(stopwatchId);
                    var rules = currentSession?.AlertRules ?? Array.Empty<StopwatchAlertRule>();
                    emptyRulesText.Visibility = rules.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

                    foreach (var rule in rules)
                    {
                        var row = new Grid
                        {
                            ColumnSpacing = 6,
                            Padding = new Thickness(8, 6, 8, 6),
                            CornerRadius = new CornerRadius(6)
                        };
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                        string modeDesc = (rule.IsRelativeToLastAlert, rule.IsRepeating) switch
                        {
                            (true, true) => $"Every +{FormatAlertElapsed(rule.Interval)} after last reminder",
                            (true, false) => $"+{FormatAlertElapsed(rule.Interval)} after last reminder (once)",
                            (false, true) => $"Every {FormatAlertElapsed(rule.Interval)} (fixed interval)",
                            _ => $"At elapsed {FormatAlertElapsed(rule.Interval)}"
                        };

                        var infoStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                        infoStack.Children.Add(new TextBlock { Text = rule.Label, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 12 });
                        infoStack.Children.Add(new TextBlock { Text = $"{modeDesc} · Tone: {rule.SoundName}", FontSize = 10, Opacity = 0.75 });
                        Grid.SetColumn(infoStack, 0);

                        string ruleSound = rule.SoundName;
                        var previewIcon = new FontIcon { Glyph = SoundManager.IsSoundPlaying(ruleSound) ? "\uE769" : "\uE768", FontSize = 11 };
                        var previewBtn = new Button
                        {
                            Width = 30,
                            Height = 30,
                            Padding = new Thickness(0),
                            CornerRadius = new CornerRadius(15),
                            Content = previewIcon
                        };
                        ToolTipService.SetToolTip(previewBtn, "Play / Pause sample");
                        previewBtn.Click += (_, _) =>
                        {
                            SoundManager.TogglePlayPause(ruleSound);
                            RefreshRulePreviewIcons();
                        };
                        Grid.SetColumn(previewBtn, 1);
                        rulePreviewButtons.Add((ruleSound, previewIcon, previewBtn));

                        var deleteBtn = new Button
                        {
                            Width = 30,
                            Height = 30,
                            Padding = new Thickness(0),
                            CornerRadius = new CornerRadius(15),
                            Content = new FontIcon { Glyph = "\uE74D", FontSize = 11 }
                        };
                        ToolTipService.SetToolTip(deleteBtn, "Remove Alert");
                        Guid ruleId = rule.Id;
                        deleteBtn.Click += (_, _) =>
                        {
                            manager.RemoveAlertRule(stopwatchId, ruleId);
                            PersistSessionToDb(stopwatchId, vm.Name);
                            UpdateVmAlertSummary(vm, manager);
                            RebuildRulesUi();
                        };
                        Grid.SetColumn(deleteBtn, 2);

                        row.Children.Add(infoStack);
                        row.Children.Add(previewBtn);
                        row.Children.Add(deleteBtn);
                        rulesListPanel.Children.Add(row);
                    }
                }

                RebuildRulesUi();

                playbackChangedHandler = () => DispatcherQueue?.TryEnqueue(RefreshRulePreviewIcons);
                SoundManager.OnPlaybackStateChanged += playbackChangedHandler;

                var modeCombo = new ComboBox
                {
                    Header = "Reminder Type",
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                    Items =
                    {
                        new ComboBoxItem { Content = "At specific elapsed time (e.g., 10m, 18m)" },
                        new ComboBoxItem { Content = "Repeat every X after last reminder" },
                        new ComboBoxItem { Content = "Once at +X after last reminder" },
                        new ComboBoxItem { Content = "Repeat at fixed interval from 00:00" }
                    }
                };
                modeCombo.SelectedIndex = 0;

                var hoursBox = new TextBox { Header = "Hours", Text = "0", InputScope = CreateNumberInputScope() };
                var minsBox = new TextBox { Header = "Minutes", Text = "10", InputScope = CreateNumberInputScope() };
                var secsBox = new TextBox { Header = "Seconds", Text = "0", InputScope = CreateNumberInputScope() };

                var timeGrid = new Grid { ColumnSpacing = 8 };
                timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                timeGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                Grid.SetColumn(hoursBox, 0);
                Grid.SetColumn(minsBox, 1);
                Grid.SetColumn(secsBox, 2);
                timeGrid.Children.Add(hoursBox);
                timeGrid.Children.Add(minsBox);
                timeGrid.Children.Add(secsBox);

                var labelBox = new TextBox
                {
                    Header = "Label (Optional)",
                    PlaceholderText = "e.g., 10 min checkpoint"
                };

                var soundPicker = new SoundPickerControl
                {
                    AvailableSounds = availableSounds,
                    SelectedSound = defaultSound,
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                var soundSection = new StackPanel
                {
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock { Text = "Alert Tone", FontSize = 12 },
                        soundPicker
                    }
                };

                var errorText = new TextBlock
                {
                    Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56)),
                    FontSize = 11,
                    Visibility = Visibility.Collapsed
                };

                var addRuleBtn = new Button
                {
                    Content = "+ Add Alert Rule",
                    HorizontalAlignment = HorizontalAlignment.Stretch
                };
                addRuleBtn.Click += (_, _) =>
                {
                    errorText.Visibility = Visibility.Collapsed;
                    if (!int.TryParse(hoursBox.Text?.Trim(), out int h)) h = 0;
                    if (!int.TryParse(minsBox.Text?.Trim(), out int m)) m = 0;
                    if (!int.TryParse(secsBox.Text?.Trim(), out int s)) s = 0;

                    h = Math.Clamp(h, 0, 999);
                    m = Math.Clamp(m, 0, 59);
                    s = Math.Clamp(s, 0, 59);

                    TimeSpan interval = new TimeSpan(h, m, s);
                    if (interval <= TimeSpan.Zero)
                    {
                        errorText.Text = "Please enter a duration greater than 0 seconds.";
                        errorText.Visibility = Visibility.Visible;
                        return;
                    }

                    bool isRelative = modeCombo.SelectedIndex is 1 or 2;
                    bool isRepeating = modeCombo.SelectedIndex is 1 or 3;
                    string chosenSound = string.IsNullOrWhiteSpace(soundPicker.SelectedSound) ? defaultSound : soundPicker.SelectedSound;

                    var newRule = new StopwatchAlertRule(
                        Id: Guid.NewGuid(),
                        Label: labelBox.Text?.Trim() ?? "",
                        Interval: interval,
                        IsRelativeToLastAlert: isRelative,
                        IsRepeating: isRepeating,
                        SoundName: chosenSound,
                        IsEnabled: true
                    );

                    manager.AddAlertRule(stopwatchId, newRule);
                    PersistSessionToDb(stopwatchId, vm.Name);
                    UpdateVmAlertSummary(vm, manager);
                    labelBox.Text = "";
                    RebuildRulesUi();
                };

                var content = new ScrollViewer
                {
                    MaxHeight = 460,
                    Width = 380,
                    Content = new StackPanel
                    {
                        Spacing = 10,
                        Children =
                        {
                            new TextBlock { Text = "Active Alert Rules:", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 12 },
                            emptyRulesText,
                            rulesListPanel,
                            new Border { Height = 1, Opacity = 0.2, Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255, 128, 128, 128)), Margin = new Thickness(0, 4, 0, 4) },
                            new TextBlock { Text = "Add New Milestone or Interval Reminder:", FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, FontSize = 12 },
                            modeCombo,
                            timeGrid,
                            labelBox,
                            soundSection,
                            errorText,
                            addRuleBtn
                        }
                    }
                };

                var dialog = new ContentDialog
                {
                    Title = $"Stopwatch Alerts — {vm.Name}",
                    Content = content,
                    CloseButtonText = "Done",
                    XamlRoot = this.XamlRoot
                };
                await dialog.ShowAsync();
            }
            catch (Exception ex)
            {
                AppLogger.LogError("STOPWATCH_ALERTS", $"ConfigureAlerts_Click failed: {ex}");
            }
            finally
            {
                if (playbackChangedHandler != null)
                {
                    SoundManager.OnPlaybackStateChanged -= playbackChangedHandler;
                }
                SoundManager.StopSound();
                _isDialogOpen = false;
            }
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
                    vm.AlertBannerUntilUtc = DateTime.MinValue;
                    if (manager != null) UpdateVmAlertSummary(vm, manager);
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