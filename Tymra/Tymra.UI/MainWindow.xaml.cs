using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.IO;
using System.Linq;
using Tymra.Core;

namespace Tymra.UI
{
    public sealed partial class MainWindow : Window
    {
        public static new MainWindow? Current { get; private set; }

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

        public MainWindow()
        {
            this.InitializeComponent();
            Current = this;

            // Remove legacy Win32 frame and extend modern Mica into titlebar
            this.AppWindow.TitleBar.ButtonBackgroundColor = Windows.UI.Color.FromArgb(0, 0, 0, 0);
            this.AppWindow.TitleBar.ButtonInactiveBackgroundColor = Windows.UI.Color.FromArgb(0, 0, 0, 0);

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
                            NotificationService.SendTimerToast("⚠️ Missed Alarm", $"Alarm '{alarm.Title}' was scheduled for {alarm.NextOccurrence.Value:h:mm:ss tt} ({overdueSec / 60}m ago).");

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
                            AppLogger.LogInfo("STARTUP_ALARMS", $"Alarm '{alarm.Title}' overdue by >30m ({overdueSec / 60}m). Silent reset.");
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
                            CountdownEngine.RestoreTimer(p.Id, p.Title, p.InitialDuration, TimeSpan.Zero, isRunning: false, p.SoundName);
                        }
                        else if (overdueSec <= missedGraceSec && notifyMissed)
                        {
                            AppLogger.LogInfo("STARTUP_TIMERS", $"Timer '{p.Title}' missed by {overdueSec / 60}m. Sending Missed Alert.");
                            NotificationService.SendTimerToast("⚠️ Missed Timer", $"Timer '{p.Title}' finished {overdueSec / 60}m ago while app was closed.");
                            CountdownEngine.RestoreTimer(p.Id, p.Title, p.InitialDuration, p.InitialDuration, isRunning: false, p.SoundName);
                            TimerRepository.SaveTimer(CountdownEngine.GetTimer(p.Id)!, nowUnix);
                        }
                        else
                        {
                            AppLogger.LogInfo("STARTUP_TIMERS", $"Timer '{p.Title}' overdue by >30m. Silent reset.");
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
                    // Previously expired while running: avoid re-ringing indefinitely across subsequent launches
                    long overdueSec = Math.Max(0, nowUnix - p.StartTimestampUnix);
                    if (overdueSec <= activeGraceSec)
                    {
                        CountdownEngine.RestoreTimer(p.Id, p.Title, p.InitialDuration, TimeSpan.Zero, isRunning: false, p.SoundName);
                    }
                    else
                    {
                        if (overdueSec <= missedGraceSec && notifyMissed)
                        {
                            NotificationService.SendTimerToast("⚠️ Missed Timer", $"Timer '{p.Title}' finished {overdueSec / 60}m ago while app was closed.");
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

            // 3b. Pre-load pipeline graph so background monitoring & automation run on every tab
            var (persistedNodes, persistedConns, maxPipelineUpdated) = PipelineRepository.LoadGraph();
            if (persistedNodes.Count > 0)
            {
                var previouslyCompletedIds = new HashSet<Guid>(
                    persistedNodes.Where(n => n.Status == PipelineNodeStatus.Completed).Select(n => n.Id));

                long bgDelta = maxPipelineUpdated > 0 ? Math.Max(0, nowUnix - maxPipelineUpdated) : 0;
                PipelineEngine.RestoreGraph(persistedNodes, persistedConns, bgDelta);

                foreach (var node in PipelineEngine.GetAllNodes())
                {
                    if (node.Status == PipelineNodeStatus.Completed)
                    {
                        NotifiedCompletedPipelineNodes.Add(node.Id);
                        if (!previouslyCompletedIds.Contains(node.Id))
                        {
                            if (notifyMissed)
                            {
                                NotificationService.SendTimerToast("⚠️ Missed Pipeline Step", $"Step '{node.Title}' completed while Tymra was closed.");
                            }
                            PipelineRepository.SaveNode(node, nowUnix);
                        }
                    }
                    else if (bgDelta > 0 && node.Status == PipelineNodeStatus.Running)
                    {
                        PipelineRepository.SaveNode(node, nowUnix);
                    }
                }
            }

            // 4. Master Supervisor Ticker
            _masterSupervisorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            var notifiedTimers = new HashSet<Guid>();

            _masterSupervisorTimer.Tick += (s, e) =>
            {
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
                        if (!notifiedTimers.Contains(timer.Id))
                        {
                            notifiedTimers.Add(timer.Id);
                            AppLogger.LogInfo("SUPERVISOR_TIMER", $"Timer '{timer.Title}' expired!");
                            StickyAlarmService.ShowTimerNotification(timer.Id, timer.Title, timer.SoundName);
                            TimerRepository.SaveTimer(timer, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                        }
                    }
                    else
                    {
                        notifiedTimers.Remove(timer.Id);
                    }
                }

                // Pipelines Check (runs even when user is not on PipelinesPage)
                foreach (var node in PipelineEngine.GetAllNodes())
                {
                    if (node.Status == PipelineNodeStatus.Completed)
                    {
                        if (NotifiedCompletedPipelineNodes.Add(node.Id))
                        {
                            AppLogger.LogInfo("SUPERVISOR_PIPELINE", $"Pipeline node '{node.Title}' completed!");
                            StickyAlarmService.ShowPipelineNotification(node.Id, $"Workflow: {node.Title}", node.SoundName);
                            PipelineRepository.SaveNode(node, DateTimeOffset.UtcNow.ToUnixTimeSeconds());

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
                    }
                }
            };
            _masterSupervisorTimer.Start();
            AppLogger.LogInfo("SUPERVISOR", "Master supervisor ticker started (Interval: 1s).");

            this.Closed += MainWindow_Closed;

            // Restore saved backdrop and color mode
            int savedTheme = SettingsRepository.GetIntSetting("SelectedThemeIndex", 0);
            int savedColorMode = SettingsRepository.GetIntSetting("SelectedColorMode", 0);
            ApplyTheme(savedTheme, savedColorMode);
        }

        private void MainWindow_Closed(object sender, WindowEventArgs args)
        {
            try
            {
                _masterSupervisorTimer.Stop();
                _stopwatchPageRef?.Cleanup();
                StickyAlarmService.StopAudio();
                StickyAlarmService.Unregister();
                SoundManager.Dispose();
            }
            catch { }
        }

        private void NavView_Loaded(object sender, RoutedEventArgs e)
        {
            // Restore last active tab from SQLite
            string savedTab = SettingsRepository.GetSetting("LastActiveTab", "Dashboard");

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

            // Sync modern titlebar button colors with theme
            var titleBar = this.AppWindow.TitleBar;
            bool isDark = elementTheme == ElementTheme.Dark || (elementTheme == ElementTheme.Default && Application.Current.RequestedTheme == ApplicationTheme.Dark);

            titleBar.ButtonForegroundColor = isDark
                ? Windows.UI.Color.FromArgb(255, 255, 255, 255)
                : Windows.UI.Color.FromArgb(255, 20, 20, 20);

            titleBar.ButtonHoverBackgroundColor = isDark
                ? Windows.UI.Color.FromArgb(30, 255, 255, 255)
                : Windows.UI.Color.FromArgb(20, 0, 0, 0);

            titleBar.ButtonHoverForegroundColor = isDark
                ? Windows.UI.Color.FromArgb(255, 255, 255, 255)
                : Windows.UI.Color.FromArgb(255, 0, 0, 0);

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

            // Re-sync titlebar foreground and hover colors for forced dark/light themes
            bool effectiveDark = themeIndex is 4 or 5 || (themeIndex != 6 && isDark);
            titleBar.ButtonForegroundColor = effectiveDark
                ? Windows.UI.Color.FromArgb(255, 255, 255, 255)
                : Windows.UI.Color.FromArgb(255, 20, 20, 20);
            titleBar.ButtonHoverBackgroundColor = effectiveDark
                ? Windows.UI.Color.FromArgb(30, 255, 255, 255)
                : Windows.UI.Color.FromArgb(20, 0, 0, 0);
            titleBar.ButtonHoverForegroundColor = effectiveDark
                ? Windows.UI.Color.FromArgb(255, 255, 255, 255)
                : Windows.UI.Color.FromArgb(255, 0, 0, 0);
        }
    }
}