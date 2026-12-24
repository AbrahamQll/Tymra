using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Tymra.Core;

namespace Tymra.UI
{
    public sealed partial class MainWindow : Window
    {
        public static new MainWindow? Current { get; private set; }
        public static event Action? OnMainWindowClosing;

        public string? InitialNavigationTag { get; set; }
        public int CurrentThemeIndex { get; private set; }
        public int CurrentColorModeIndex { get; private set; }
        public event Action<int, int>? OnThemeChanged;

        public MultiStopwatchEngine MultiStopwatchEngine { get; }
        public StopwatchEngine StopwatchEngine { get; }
        public CountdownTimerEngine CountdownEngine { get; }
        public PipelineEngine PipelineEngine { get; }
        public AlarmEngine AlarmEngine { get; }
        public WorldClockEngine WorldClockEngine { get; }
        public CityDatabaseService CityDatabase { get; } = new();
        public MultiPeerNtpEngine NtpEngine { get; } = new();
        public DateTime LastNtpCheckUtc { get; set; } = DateTime.MinValue;
        public NtpConsensusResult? LastNtpResult { get; set; }
        public Win32WindowTracker WindowTracker { get; } = new();
        public WorkTimeEntry? PendingResumeEntry { get; set; }
        public HashSet<Guid> NotifiedCompletedPipelineNodes { get; } = new();
        public event Action? OnActiveEntryExternallyChanged;

        public void NotifyActiveEntryChanged() => OnActiveEntryExternallyChanged?.Invoke();

        private readonly DispatcherTimer _masterSupervisorTimer;
        private readonly Dictionary<Guid, long> _expiredTimerOriginalUnix = new();
        private readonly Dictionary<Guid, PipelineNodeStatus> _lastKnownPipelineStatuses = new();
        private readonly Dictionary<Guid, long> _offlineCompletedPipelineUnix = new();
        private StopwatchPage? _stopwatchPageRef;

        public void RegisterStopwatchPage(StopwatchPage page) => _stopwatchPageRef = page;

        public WorkTrackingRepository WorkRepository { get; }
        public TimeEntryRepository Repository { get; }
        public TaskTimerManager TaskTimerManager { get; }
        public TaskTimerManager TimerManager => TaskTimerManager;

        public StopwatchPersistenceRepository StopwatchRepository { get; }
        public PipelinePersistenceRepository PipelineRepository { get; }
        public TimerPersistenceRepository TimerRepository { get; }
        public AlarmPersistenceRepository AlarmRepository { get; }
        public WorldCityPersistenceRepository WorldCityRepository { get; }
        public AppSettingsRepository SettingsRepository { get; }

        public MainWindow() : this(null)
        {
        }

        public MainWindow(string? initialNavigationTag)
        {
            this.InitializeComponent();
            Current = this;
            InitialNavigationTag = initialNavigationTag;

            // Set official Taskbar & Alt+Tab window icon
            string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico");
            if (File.Exists(iconPath))
            {
                this.AppWindow.SetIcon(iconPath);
            }

            string dbPath = App.DatabasePath;

            DatabaseInitializer.Initialize(dbPath);

            SettingsRepository = new AppSettingsRepository(dbPath);
            WorkRepository = new WorkTrackingRepository(dbPath);
            Repository = new TimeEntryRepository(dbPath);
            TaskTimerManager = new TaskTimerManager(Repository);

            StopwatchRepository = new StopwatchPersistenceRepository(dbPath);
            PipelineRepository = new PipelinePersistenceRepository(dbPath);
            TimerRepository = new TimerPersistenceRepository(dbPath);
            AlarmRepository = new AlarmPersistenceRepository(dbPath);
            WorldCityRepository = new WorldCityPersistenceRepository(dbPath);

            MultiStopwatchEngine = new MultiStopwatchEngine();
            StopwatchEngine = new StopwatchEngine();
            CountdownEngine = new CountdownTimerEngine();
            PipelineEngine = new PipelineEngine();
            AlarmEngine = new AlarmEngine();
            WorldClockEngine = new WorldClockEngine();

            // 1. Read user grace period settings
            int activeGraceSec = SettingsRepository.GetIntSetting("StartupActiveRingGraceSec", 120); // Default: 2 mins
            int missedGraceSec = SettingsRepository.GetIntSetting("StartupMissedGraceSec", 1800);   // Default: 30 mins
            bool notifyMissed = SettingsRepository.GetIntSetting("NotifyMissedAlerts", 1) == 1;

            long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

            // 2. Pre-load alarms from SQLite with Missed/Grace evaluation
            var loadedAlarms = AlarmRepository.LoadAllAlarms();
            AppLogger.LogInfo("STARTUP_ALARMS", $"Evaluating {loadedAlarms.Count} alarm(s) on startup. nowUnix={nowUnix}");

            foreach (var alarm in loadedAlarms)
            {
                if (alarm.IsEnabled && alarm.NextOccurrence.HasValue)
                {
                    long targetUnix = new DateTimeOffset(AlarmEngine.ResolveValidLocalTime(alarm.NextOccurrence.Value, alarm.NextOccurrence.Value.Kind)).ToUnixTimeSeconds();
                    long overdueSec = nowUnix - targetUnix;

                    if (overdueSec > 0)
                    {
                        if (overdueSec <= activeGraceSec)
                        {
                            AppLogger.LogInfo("STARTUP_ALARMS", $"Alarm '{alarm.Title}' overdue by {overdueSec}s (within active grace). Triggering ring!");
                            AlarmEngine.RestoreAlarm(alarm with { NextOccurrence = DateTime.Now.AddSeconds(-1) });
                        }
                        else if (overdueSec <= missedGraceSec && notifyMissed)
                        {
                            AppLogger.LogInfo("STARTUP_ALARMS", $"Alarm '{alarm.Title}' missed by {overdueSec / 60}m. Sending Missed Alert.");
                            string schedTime = alarm.NextOccurrence.Value.ToString("h:mm:ss tt", CultureInfo.InvariantCulture);
                            NotificationService.SendTimerToast("⚠️ Missed Alarm", $"Alarm '{alarm.Title}' was scheduled for {schedTime} ({Math.Max(1, overdueSec / 60)}m ago).");

                            // Advance recurring or disable one-time
                            if (alarm.Days == AlarmDays.None)
                            {
                                var disabledAlarm = alarm with { IsEnabled = false, NextOccurrence = null };
                                AlarmEngine.RestoreAlarm(disabledAlarm);
                                AlarmRepository.SaveAlarm(disabledAlarm);
                            }
                            else
                            {
                                // Clear NextOccurrence so RestoreAlarm calculates the next FUTURE occurrence
                                // instead of preserving the overdue timestamp and ringing again 1s later.
                                AlarmEngine.RestoreAlarm(alarm with { NextOccurrence = null });
                                var nextItem = AlarmEngine.GetAlarm(alarm.Id);
                                if (nextItem != null) AlarmRepository.SaveAlarm(nextItem);
                            }
                        }
                        else
                        {
                            AppLogger.LogInfo("STARTUP_ALARMS", $"Alarm '{alarm.Title}' overdue by >{missedGraceSec / 60}m ({overdueSec / 60}m). Silent reset.");
                            if (alarm.Days == AlarmDays.None)
                            {
                                var disabledAlarm = alarm with { IsEnabled = false, NextOccurrence = null };
                                AlarmEngine.RestoreAlarm(disabledAlarm);
                                AlarmRepository.SaveAlarm(disabledAlarm);
                            }
                            else
                            {
                                AlarmEngine.RestoreAlarm(alarm with { NextOccurrence = null });
                                var nextItem = AlarmEngine.GetAlarm(alarm.Id);
                                if (nextItem != null) AlarmRepository.SaveAlarm(nextItem);
                            }
                        }
                        continue;
                    }
                }

                AlarmEngine.RestoreAlarm(alarm);
            }

            // 3. Pre-load countdown timers from SQLite with Missed/Grace evaluation
            var loadedTimers = TimerRepository.LoadAllTimers();
            AppLogger.LogInfo("STARTUP_TIMERS", $"Evaluating {loadedTimers.Count} timer(s) on startup.");

            foreach (var p in loadedTimers)
            {
                if (p.IsRunning)
                {
                    long targetExpiryUnix = p.StartTimestampUnix + (long)p.RemainingDuration.TotalSeconds;
                    long overdueSec = nowUnix - targetExpiryUnix;

                    AppLogger.LogDebug("STARTUP_TIMERS",
                        $"Timer '{p.Title}' (Id: {p.Id}): InitialSec={p.InitialDuration.TotalSeconds}, " +
                        $"RemSec={p.RemainingDuration.TotalSeconds}, StartUnix={p.StartTimestampUnix}, OverdueSec={overdueSec}");

                    if (overdueSec > 0)
                    {
                        if (overdueSec <= activeGraceSec)
                        {
                            AppLogger.LogInfo("STARTUP_TIMERS", $"Timer '{p.Title}' overdue by {overdueSec}s (within active grace). Triggering ring!");
                            _expiredTimerOriginalUnix[p.Id] = targetExpiryUnix;
                            CountdownEngine.RestoreTimer(p.Id, p.Title, p.InitialDuration, TimeSpan.Zero, isRunning: false, p.SoundName);
                            TimerRepository.SaveTimer(CountdownEngine.GetTimer(p.Id)!, targetExpiryUnix);
                        }
                        else if (overdueSec <= missedGraceSec && notifyMissed)
                        {
                            AppLogger.LogInfo("STARTUP_TIMERS", $"Timer '{p.Title}' missed by {overdueSec / 60}m. Sending Missed Alert.");
                            NotificationService.SendTimerToast("⚠️ Missed Timer", $"Timer '{p.Title}' finished {Math.Max(1, overdueSec / 60)}m ago while app was closed.");
                            CountdownEngine.RestoreTimer(p.Id, p.Title, p.InitialDuration, p.InitialDuration, isRunning: false, p.SoundName);
                            TimerRepository.SaveTimer(CountdownEngine.GetTimer(p.Id)!, nowUnix);
                        }
                        else
                        {
                            AppLogger.LogInfo("STARTUP_TIMERS", $"Timer '{p.Title}' overdue by >{missedGraceSec / 60}m. Silent reset.");
                            CountdownEngine.RestoreTimer(p.Id, p.Title, p.InitialDuration, p.InitialDuration, isRunning: false, p.SoundName);
                            TimerRepository.SaveTimer(CountdownEngine.GetTimer(p.Id)!, nowUnix);
                        }
                        continue;
                    }

                    // Clamp deltaSec >= 0 so backward clock adjustments cannot add time past InitialDuration
                    long deltaSec = Math.Max(0, nowUnix - p.StartTimestampUnix);
                    CountdownEngine.RestoreTimer(p.Id, p.Title, p.InitialDuration, p.RemainingDuration, isRunning: true, p.SoundName, deltaSec);
                }
                else if (p.RemainingDuration <= TimeSpan.Zero && p.InitialDuration > TimeSpan.Zero)
                {
                    // Previously expired while running: preserve original expiry timestamp so grace window never resets on relaunch
                    long overdueSec = Math.Max(0, nowUnix - p.StartTimestampUnix);
                    if (overdueSec <= activeGraceSec)
                    {
                        _expiredTimerOriginalUnix[p.Id] = p.StartTimestampUnix;
                        CountdownEngine.RestoreTimer(p.Id, p.Title, p.InitialDuration, TimeSpan.Zero, isRunning: false, p.SoundName);
                    }
                    else
                    {
                        if (overdueSec <= missedGraceSec && notifyMissed)
                        {
                            NotificationService.SendTimerToast("⚠️ Missed Timer", $"Timer '{p.Title}' finished {Math.Max(1, overdueSec / 60)}m ago while app was closed.");
                        }
                        CountdownEngine.RestoreTimer(p.Id, p.Title, p.InitialDuration, p.InitialDuration, isRunning: false, p.SoundName);
                        TimerRepository.SaveTimer(CountdownEngine.GetTimer(p.Id)!, nowUnix);
                    }
                }
                else
                {
                    CountdownEngine.RestoreTimer(p.Id, p.Title, p.InitialDuration, p.RemainingDuration, isRunning: false, p.SoundName);
                }
            }

            // 3b. Pre-load pipeline graph with per-node timestamps & missed/grace evaluation
            var (persistedNodes, persistedConns, nodeTimestamps, _) = PipelineRepository.LoadGraphWithTimestamps();
            if (persistedNodes.Count > 0)
            {
                var previousStatuses = persistedNodes.ToDictionary(n => n.Id, n => n.Status);
                var offlineCompletionUnix = ComputeOfflineCompletionUnix(persistedNodes, persistedConns, nodeTimestamps, nowUnix);

                PipelineEngine.RestoreGraphWithTimestamps(persistedNodes, persistedConns, nodeTimestamps, nowUnix);

                foreach (var node in PipelineEngine.GetAllNodes())
                {
                    bool hadPrev = previousStatuses.TryGetValue(node.Id, out var prevStatus);
                    _lastKnownPipelineStatuses[node.Id] = node.Status;

                    if (node.Status == PipelineNodeStatus.Completed)
                    {
                        if (hadPrev && prevStatus == PipelineNodeStatus.Completed)
                        {
                            NotifiedCompletedPipelineNodes.Add(node.Id);
                        }
                        else
                        {
                            long finishUnix = offlineCompletionUnix.TryGetValue(node.Id, out var fu) ? fu : nowUnix;
                            long overdueSec = Math.Max(0, nowUnix - finishUnix);

                            if (overdueSec <= activeGraceSec)
                            {
                                // Within active grace: let supervisor ring it and keep original completion timestamp
                                AppLogger.LogInfo("STARTUP_PIPELINES", $"Pipeline step '{node.Title}' finished {overdueSec}s ago (within active grace). Triggering ring!");
                                _offlineCompletedPipelineUnix[node.Id] = finishUnix;
                                PipelineRepository.SaveNode(node, finishUnix);
                            }
                            else if (overdueSec <= missedGraceSec && notifyMissed)
                            {
                                AppLogger.LogInfo("STARTUP_PIPELINES", $"Pipeline step '{node.Title}' missed by {overdueSec / 60}m. Sending Missed Alert.");
                                NotifiedCompletedPipelineNodes.Add(node.Id);
                                NotificationService.SendTimerToast("⚠️ Missed Pipeline Step", $"Step '{node.Title}' completed {Math.Max(1, overdueSec / 60)}m ago while Tymra was closed.");
                                PipelineRepository.SaveNode(node, finishUnix);
                            }
                            else
                            {
                                AppLogger.LogInfo("STARTUP_PIPELINES", $"Pipeline step '{node.Title}' overdue by {overdueSec / 60}m. Silent mark.");
                                NotifiedCompletedPipelineNodes.Add(node.Id);
                                PipelineRepository.SaveNode(node, finishUnix);
                            }
                        }
                    }
                    else if (node.Status == PipelineNodeStatus.Running)
                    {
                        bool statusChanged = !hadPrev || prevStatus != PipelineNodeStatus.Running;
                        bool timestampAdvanced = !nodeTimestamps.TryGetValue(node.Id, out var savedTs) || savedTs < nowUnix;
                        if (statusChanged || timestampAdvanced)
                        {
                            PipelineRepository.SaveNode(node, nowUnix);
                        }
                    }
                }
            }

            // 3c. Pre-load stopwatches from SQLite so background milestone/interval alerts work across all tabs
            var loadedStopwatches = StopwatchRepository.LoadAllSessions();
            foreach (var p in loadedStopwatches)
            {
                long deltaSec = p.IsRunning ? Math.Max(0, nowUnix - p.StartTimestampUnix) : 0;
                TimeSpan restoredElapsed = TimeSpan.FromSeconds(Math.Max(0, p.AccumulatedSeconds) + deltaSec);
                MultiStopwatchEngine.RestoreStopwatchSession(p.Id, p.Name, restoredElapsed, p.IsRunning, p.Laps, p.Metadata, p.AlertRules);
            }

            // 4. Master Supervisor Ticker
            _masterSupervisorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            var notifiedTimers = new HashSet<Guid>();

            _masterSupervisorTimer.Tick += (s, e) =>
            {
                long tickUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

                // Track last external active window for Auto-Detect
                WindowTracker.SampleForegroundWindow();

                // Alarms Check
                var ringingAlarms = AlarmEngine.CheckAndTriggerAlarms(DateTime.Now);
                foreach (var alarm in ringingAlarms)
                {
                    AppLogger.LogInfo("SUPERVISOR_ALARM", $"Alarm '{alarm.Title}' ringing!");
                    StickyAlarmService.ShowAlarmNotification(alarm.Id, alarm.Title, alarm.TimeOfDay, alarm.SoundName);
                }

                // Timers Check
                foreach (var timer in CountdownEngine.GetAllTimers())
                {
                    if (timer.IsExpired)
                    {
                        if (notifiedTimers.Add(timer.Id))
                        {
                            AppLogger.LogInfo("SUPERVISOR_TIMER", $"Timer '{timer.Title}' expired!");
                            StickyAlarmService.ShowTimerNotification(timer.Id, timer.Title, timer.SoundName);

                            // Preserve original expiry timestamp if restored already expired on startup
                            long expiryUnix = _expiredTimerOriginalUnix.TryGetValue(timer.Id, out long origUnix)
                                ? origUnix
                                : tickUnix;
                            _expiredTimerOriginalUnix[timer.Id] = expiryUnix;
                            TimerRepository.SaveTimer(timer, expiryUnix);
                        }
                    }
                    else
                    {
                        notifiedTimers.Remove(timer.Id);
                        _expiredTimerOriginalUnix.Remove(timer.Id);
                    }
                }

                // Stopwatches Milestone & Interval Alerts Check (works even when user is on another tab)
                var triggeredStopwatchAlerts = MultiStopwatchEngine.CheckAllAlerts();
                foreach (var alert in triggeredStopwatchAlerts)
                {
                    AppLogger.LogInfo("SUPERVISOR_STOPWATCH", $"Stopwatch '{alert.StopwatchName}' alert '{alert.Label}' triggered at {alert.TriggerElapsed}.");
                    SoundManager.PlaySound(alert.SoundName);
                    string atStr = string.Create(CultureInfo.InvariantCulture, $"{(int)alert.TriggerElapsed.TotalHours:D2}:{alert.TriggerElapsed.Minutes:D2}:{alert.TriggerElapsed.Seconds:D2}");
                    NotificationService.SendTimerToast($"⏱ {alert.StopwatchName}", $"Reached {atStr} — {alert.Label}");
                }

                // Pipelines Check (runs even when user is not on PipelinesPage)
                var allNodes = PipelineEngine.GetAllNodes();
                var activeIds = new HashSet<Guid>(allNodes.Count);

                foreach (var node in allNodes)
                {
                    activeIds.Add(node.Id);
                    bool hadPrev = _lastKnownPipelineStatuses.TryGetValue(node.Id, out var prevStatus);
                    _lastKnownPipelineStatuses[node.Id] = node.Status;

                    if (node.Status == PipelineNodeStatus.Running && (!hadPrev || prevStatus != PipelineNodeStatus.Running))
                    {
                        if (hadPrev && prevStatus == PipelineNodeStatus.Completed)
                        {
                            NotifiedCompletedPipelineNodes.Remove(node.Id);
                            StickyAlarmService.ClearRingingItem(node.Id);
                        }
                        // Persist newly running nodes (including auto-started/restarted downstream children) immediately
                        AppLogger.LogDebug("SUPERVISOR_PIPELINE", $"Persisting newly running pipeline node '{node.Title}'.");
                        PipelineRepository.SaveNode(node, tickUnix);
                    }

                    if (node.Status == PipelineNodeStatus.Completed)
                    {
                        if (NotifiedCompletedPipelineNodes.Add(node.Id))
                        {
                            AppLogger.LogInfo("SUPERVISOR_PIPELINE", $"Pipeline node '{node.Title}' completed!");
                            StickyAlarmService.ShowPipelineNotification(node.Id, $"Workflow: {node.Title}", node.SoundName);

                            long saveUnix = _offlineCompletedPipelineUnix.TryGetValue(node.Id, out long origUnix)
                                ? origUnix
                                : tickUnix;
                            _offlineCompletedPipelineUnix.Remove(node.Id);
                            PipelineRepository.SaveNode(node, saveUnix);

                            if (!string.IsNullOrWhiteSpace(node.ExecutablePath))
                            {
                                string execPath = node.ExecutablePath;
                                string execArgs = node.ExecutableArgs;
                                _ = System.Threading.Tasks.Task.Run(() => PipelinesPage.ExecuteAutomationScript(execPath, execArgs));
                            }
                        }
                    }
                    else
                    {
                        NotifiedCompletedPipelineNodes.Remove(node.Id);
                        _offlineCompletedPipelineUnix.Remove(node.Id);
                    }
                }

                // Prune deleted pipeline nodes from tracking dictionary
                if (_lastKnownPipelineStatuses.Count > activeIds.Count)
                {
                    var staleIds = _lastKnownPipelineStatuses.Keys.Where(id => !activeIds.Contains(id)).ToList();
                    foreach (var staleId in staleIds)
                    {
                        _lastKnownPipelineStatuses.Remove(staleId);
                        _offlineCompletedPipelineUnix.Remove(staleId);
                    }
                }
            };
            _masterSupervisorTimer.Start();
            AppLogger.LogInfo("SUPERVISOR", "Master supervisor ticker started (Interval: 1s).");

            if (Content is FrameworkElement rootElement)
            {
                rootElement.ActualThemeChanged += RootElement_ActualThemeChanged;
            }

            this.Closed += MainWindow_Closed;

            // Restore saved backdrop and color mode
            int savedTheme = SettingsRepository.GetIntSetting("SelectedThemeIndex", 0);
            int savedColorMode = SettingsRepository.GetIntSetting("SelectedColorMode", 0);
            ApplyTheme(savedTheme, savedColorMode);
        }

        private static Dictionary<Guid, long> ComputeOfflineCompletionUnix(
            List<PipelineNodeItem> persistedNodes,
            List<(Guid Source, Guid Target)> persistedConns,
            Dictionary<Guid, long> nodeTimestamps,
            long nowUnix)
        {
            var completedUnix = new Dictionary<Guid, long>();
            var simStatus = new Dictionary<Guid, PipelineNodeStatus>(persistedNodes.Count);
            var simTarget = new Dictionary<Guid, double>(persistedNodes.Count);
            var simRem = new Dictionary<Guid, double>(persistedNodes.Count);
            var simMode = new Dictionary<Guid, PipelineTriggerMode>(persistedNodes.Count);
            var simStart = new Dictionary<Guid, double>();
            var targets = new Dictionary<Guid, List<Guid>>(persistedNodes.Count);
            var parents = new Dictionary<Guid, List<Guid>>(persistedNodes.Count);

            foreach (var n in persistedNodes)
            {
                simStatus[n.Id] = n.Status;
                simTarget[n.Id] = Math.Max(0.0, n.TargetDuration.TotalSeconds);
                simRem[n.Id] = Math.Max(0.0, n.RemainingDuration.TotalSeconds);
                simMode[n.Id] = n.TriggerMode;
                targets[n.Id] = new List<Guid>();
                parents[n.Id] = new List<Guid>();
                if (n.Status == PipelineNodeStatus.Running)
                {
                    long ts = nodeTimestamps.TryGetValue(n.Id, out var savedTs) ? Math.Min(savedTs, nowUnix) : nowUnix;
                    simStart[n.Id] = ts;
                }
            }

            foreach (var (src, tgt) in persistedConns)
            {
                if (src != tgt && targets.ContainsKey(src) && parents.ContainsKey(tgt))
                {
                    if (!targets[src].Contains(tgt)) targets[src].Add(tgt);
                    if (!parents[tgt].Contains(src)) parents[tgt].Add(src);
                }
            }

            while (true)
            {
                Guid earliestId = Guid.Empty;
                double earliestFinish = double.PositiveInfinity;

                foreach (var (id, status) in simStatus)
                {
                    if (status != PipelineNodeStatus.Running) continue;
                    double start = simStart.TryGetValue(id, out var s) ? s : nowUnix;
                    double finish = start + simRem[id];
                    if (finish <= nowUnix && finish < earliestFinish)
                    {
                        earliestId = id;
                        earliestFinish = finish;
                    }
                }

                if (earliestId == Guid.Empty) break;

                simStatus[earliestId] = PipelineNodeStatus.Completed;
                simRem[earliestId] = 0.0;
                simStart.Remove(earliestId);
                completedUnix[earliestId] = (long)Math.Floor(earliestFinish);

                var cascadeQueue = new Queue<Guid>();
                cascadeQueue.Enqueue(earliestId);
                while (cascadeQueue.Count > 0)
                {
                    var finishedId = cascadeQueue.Dequeue();
                    foreach (var tgtId in targets[finishedId])
                    {
                        bool shouldTrigger;
                        bool restartFull = false;
                        switch (simMode[tgtId])
                        {
                            case PipelineTriggerMode.FirstInputContinue:
                                shouldTrigger = simStatus[tgtId] == PipelineNodeStatus.Idle || simStatus[tgtId] == PipelineNodeStatus.Paused;
                                break;
                            case PipelineTriggerMode.FirstInputRestart:
                                shouldTrigger = true;
                                restartFull = simStatus[tgtId] == PipelineNodeStatus.Running || simStatus[tgtId] == PipelineNodeStatus.Completed;
                                break;
                            default:
                                bool allParentsDone = parents[tgtId].All(p => simStatus[p] == PipelineNodeStatus.Completed);
                                shouldTrigger = allParentsDone && (simStatus[tgtId] == PipelineNodeStatus.Idle || simStatus[tgtId] == PipelineNodeStatus.Paused);
                                break;
                        }

                        if (!shouldTrigger) continue;
                        if (restartFull) simRem[tgtId] = simTarget[tgtId];

                        if (simRem[tgtId] <= 0.0)
                        {
                            simStatus[tgtId] = PipelineNodeStatus.Completed;
                            simStart.Remove(tgtId);
                            completedUnix[tgtId] = (long)Math.Floor(earliestFinish);
                            cascadeQueue.Enqueue(tgtId);
                        }
                        else
                        {
                            simStatus[tgtId] = PipelineNodeStatus.Running;
                            simStart[tgtId] = earliestFinish;
                        }
                    }
                }
            }

            return completedUnix;
        }

        private void RootElement_ActualThemeChanged(FrameworkElement sender, object args)
        {
            if (CurrentColorModeIndex == 0 && CurrentThemeIndex is not (4 or 5 or 6))
            {
                ApplyTheme(CurrentThemeIndex, CurrentColorModeIndex);
            }
        }

        private void MainWindow_Closed(object sender, WindowEventArgs args)
        {
            try
            {
                _masterSupervisorTimer.Stop();

                if (Content is FrameworkElement rootElement)
                {
                    rootElement.ActualThemeChanged -= RootElement_ActualThemeChanged;
                }

                try { OnMainWindowClosing?.Invoke(); } catch { }

                // Navigate ContentFrame away so the active page's OnNavigatedFrom runs and detaches timers/events
                try
                {
                    ContentFrame.Navigate(typeof(Page));
                    ContentFrame.BackStack.Clear();
                    ContentFrame.Content = null;
                }
                catch { }

                _stopwatchPageRef?.Cleanup();
                StickyAlarmService.StopAudio();
                StickyAlarmService.Unregister();
                SoundManager.Dispose();
            }
            catch { }
            finally
            {
                Current = null;
            }
        }

        private void NavView_Loaded(object sender, RoutedEventArgs e)
        {
            // Honor cold-boot notification target if provided, otherwise restore last active tab from SQLite
            string savedTab;
            if (!string.IsNullOrWhiteSpace(InitialNavigationTag))
            {
                savedTab = InitialNavigationTag;
                InitialNavigationTag = null;
            }
            else
            {
                savedTab = SettingsRepository.GetSetting("LastActiveTab", "Dashboard");
            }

            if (savedTab == "Settings")
            {
                NavView.SelectedItem = NavView.SettingsItem;
                ContentFrame.Navigate(typeof(SettingsPage));
                return;
            }

            NavigationViewItem? targetItem = null;
            foreach (var item in NavView.MenuItems.OfType<NavigationViewItem>())
            {
                if (item.Tag?.ToString() == savedTab)
                {
                    targetItem = item;
                    break;
                }
            }

            targetItem ??= NavView.MenuItems.OfType<NavigationViewItem>().FirstOrDefault();
            if (targetItem != null)
            {
                NavView.SelectedItem = targetItem;
                NavigateToTag(targetItem.Tag?.ToString() ?? "Dashboard");
            }
        }

        private void NavView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
        {
            if (args.IsSettingsInvoked)
            {
                SettingsRepository.SetSetting("LastActiveTab", "Settings");
                ContentFrame.Navigate(typeof(SettingsPage));
                return;
            }

            if (args.InvokedItemContainer is NavigationViewItem item && item.Tag != null)
            {
                string tag = item.Tag.ToString() ?? "Dashboard";
                SettingsRepository.SetSetting("LastActiveTab", tag);
                NavigateToTag(tag);
            }
        }

        public void NavigateToTag(string tag)
        {
            SettingsRepository.SetSetting("LastActiveTab", tag);

            if (tag == "Settings")
            {
                NavView.SelectedItem = NavView.SettingsItem;
                ContentFrame.Navigate(typeof(SettingsPage));
                return;
            }

            foreach (var item in NavView.MenuItems.OfType<NavigationViewItem>())
            {
                if (string.Equals(item.Tag?.ToString(), tag, StringComparison.Ordinal))
                {
                    NavView.SelectedItem = item;
                    break;
                }
            }

            switch (tag)
            {
                // Core Precision Clocks
                case "Timer":
                    ContentFrame.Navigate(typeof(TimerPage));
                    break;
                case "Pipelines":
                    ContentFrame.Navigate(typeof(PipelinesPage));
                    break;
                case "Alarm":
                    ContentFrame.Navigate(typeof(AlarmPage));
                    break;
                case "Stopwatch":
                    ContentFrame.Navigate(typeof(StopwatchPage));
                    break;
                case "WorldClock":
                    ContentFrame.Navigate(typeof(WorldClockPage));
                    break;

                // Work & Project Tracking Suite
                case "Dashboard":
                    ContentFrame.Navigate(typeof(DashboardPage));
                    break;
                case "Tracker":
                    ContentFrame.Navigate(typeof(TrackerPage));
                    break;
                case "Timesheet":
                    ContentFrame.Navigate(typeof(TimesheetPage));
                    break;
                case "Reports":
                    ContentFrame.Navigate(typeof(ReportsPage));
                    break;
                case "Projects":
                    ContentFrame.Navigate(typeof(ProjectsPage));
                    break;

                default:
                    ContentFrame.Navigate(typeof(DashboardPage));
                    break;
            }
        }

        public void ApplyTheme(int themeIndex, int colorModeIndex)
        {
            CurrentThemeIndex = themeIndex;
            CurrentColorModeIndex = colorModeIndex;

            // 1. Color Mode (System Default, Dark, Light)
            var elementTheme = colorModeIndex switch
            {
                1 => ElementTheme.Dark,
                2 => ElementTheme.Light,
                _ => ElementTheme.Default
            };

            if (Content is FrameworkElement rootElement)
            {
                rootElement.RequestedTheme = elementTheme;
            }

            bool isDark = elementTheme switch
            {
                ElementTheme.Dark => true,
                ElementTheme.Light => false,
                _ => (Content is FrameworkElement fe && fe.ActualTheme != ElementTheme.Default)
                    ? fe.ActualTheme == ElementTheme.Dark
                    : Application.Current.RequestedTheme == ApplicationTheme.Dark
            };

            // 2. Backdrop Materials & Solid Theme Modes
            var rootGrid = Content as FrameworkElement;
            if (rootGrid is Control ctrl)
            {
                ctrl.Background = null;
            }
            else if (rootGrid is Microsoft.UI.Xaml.Controls.Panel panel)
            {
                panel.Background = null;
            }

            switch (themeIndex)
            {
                case 0: // Mica Base
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
                    break;
                case 1: // Mica Alt
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
                    break;
                case 2: // Desktop Acrylic
                    this.SystemBackdrop = new DesktopAcrylicBackdrop();
                    break;
                case 3: // Thin Acrylic (lighter translucent tint)
                    this.SystemBackdrop = new DesktopAcrylicBackdrop();
                    if (rootGrid is Control thinCtrl)
                    {
                        thinCtrl.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(40, isDark ? (byte)20 : (byte)245, isDark ? (byte)20 : (byte)245, isDark ? (byte)28 : (byte)250));
                    }
                    break;
                case 4: // OLED Stealth Black (Zero Glare / Solid)
                    this.SystemBackdrop = null;
                    if (rootGrid != null) rootGrid.RequestedTheme = ElementTheme.Dark;
                    if (rootGrid is Control oledCtrl) oledCtrl.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 0, 0, 0));
                    break;
                case 5: // Cyberpunk Obsidian (Deep Night Glow)
                    this.SystemBackdrop = null;
                    if (rootGrid != null) rootGrid.RequestedTheme = ElementTheme.Dark;
                    if (rootGrid is Control cyberCtrl) cyberCtrl.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 11, 13, 22));
                    break;
                case 6: // Studio Minimal Light (Clean Daylight)
                    this.SystemBackdrop = null;
                    if (rootGrid != null) rootGrid.RequestedTheme = ElementTheme.Light;
                    if (rootGrid is Control studioCtrl) studioCtrl.Background = new SolidColorBrush(Windows.UI.Color.FromArgb(255, 245, 246, 248));
                    break;
                default:
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
                    break;
            }

            // 3. Explicitly sync ALL titlebar background, foreground, and button colors so caption buttons
            // never become invisible (white-on-white or dark-on-dark) when app theme differs from OS theme.
            bool effectiveDark = themeIndex is 4 or 5 || (themeIndex != 6 && isDark);
            ApplyTitleBarThemeColors(this.AppWindow.TitleBar, themeIndex, effectiveDark);

            OnThemeChanged?.Invoke(themeIndex, colorModeIndex);
        }

        internal static void ApplyTitleBarThemeColors(Microsoft.UI.Windowing.AppWindowTitleBar titleBar, int themeIndex, bool effectiveDark)
        {
            Windows.UI.Color bgColor = themeIndex switch
            {
                4 => Windows.UI.Color.FromArgb(255, 0, 0, 0),
                5 => Windows.UI.Color.FromArgb(255, 11, 13, 22),
                6 => Windows.UI.Color.FromArgb(255, 245, 246, 248),
                _ => effectiveDark
                    ? Windows.UI.Color.FromArgb(255, 32, 32, 32)
                    : Windows.UI.Color.FromArgb(255, 243, 243, 243)
            };

            Windows.UI.Color fgColor = effectiveDark
                ? Windows.UI.Color.FromArgb(255, 255, 255, 255)
                : Windows.UI.Color.FromArgb(255, 20, 20, 20);

            Windows.UI.Color inactiveFgColor = effectiveDark
                ? Windows.UI.Color.FromArgb(255, 160, 160, 160)
                : Windows.UI.Color.FromArgb(255, 110, 110, 110);

            Windows.UI.Color hoverBgColor = effectiveDark
                ? Windows.UI.Color.FromArgb(255, 52, 52, 52)
                : Windows.UI.Color.FromArgb(255, 224, 224, 224);

            Windows.UI.Color pressedBgColor = effectiveDark
                ? Windows.UI.Color.FromArgb(255, 68, 68, 68)
                : Windows.UI.Color.FromArgb(255, 204, 204, 204);

            titleBar.BackgroundColor = bgColor;
            titleBar.InactiveBackgroundColor = bgColor;
            titleBar.ForegroundColor = fgColor;
            titleBar.InactiveForegroundColor = inactiveFgColor;
            titleBar.ButtonBackgroundColor = bgColor;
            titleBar.ButtonInactiveBackgroundColor = bgColor;
            titleBar.ButtonForegroundColor = fgColor;
            titleBar.ButtonInactiveForegroundColor = inactiveFgColor;
            titleBar.ButtonHoverBackgroundColor = hoverBgColor;
            titleBar.ButtonHoverForegroundColor = fgColor;
            titleBar.ButtonPressedBackgroundColor = pressedBgColor;
            titleBar.ButtonPressedForegroundColor = fgColor;
        }
    }
}