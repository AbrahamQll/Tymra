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

            string dbPath = Path.Combine(AppContext.BaseDirectory, "tymra.db");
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

            // Restore saved backdrop and color mode
            int savedTheme = SettingsRepository.GetIntSetting("SelectedThemeIndex", 0);
            int savedColorMode = SettingsRepository.GetIntSetting("SelectedColorMode", 0);
            ApplyTheme(savedTheme, savedColorMode);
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

            // 2. Backdrop Materials
            switch (themeIndex)
            {
                case 0: // Mica Base
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
                    break;
                case 1: // Mica Alt
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
                    break;
                case 2: // Desktop Acrylic
                case 3: // Thin Acrylic
                    this.SystemBackdrop = new DesktopAcrylicBackdrop();
                    break;
                case 4: // OLED Pitch Black
                    this.SystemBackdrop = null;
                    break;
                default:
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
                    break;
            }
        }
    }
}