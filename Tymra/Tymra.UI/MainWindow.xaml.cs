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
        public TimeEntryRepository Repository { get; }
        public StopwatchPersistenceRepository StopwatchRepository { get; }
        public PipelinePersistenceRepository PipelineRepository { get; }
        public TimerPersistenceRepository TimerRepository { get; }
        public AppSettingsRepository SettingsRepository { get; }
        public TaskTimerManager TaskTimerManager { get; }
        public TaskTimerManager TimerManager => TaskTimerManager;

        public MainWindow()
        {
            this.InitializeComponent();
            Current = this;

            string dbPath = Path.Combine(AppContext.BaseDirectory, "tymra.db");
            DatabaseInitializer.Initialize(dbPath);

            SettingsRepository = new AppSettingsRepository(dbPath);
            Repository = new TimeEntryRepository(dbPath);
            StopwatchRepository = new StopwatchPersistenceRepository(dbPath);
            PipelineRepository = new PipelinePersistenceRepository(dbPath);
            TimerRepository = new TimerPersistenceRepository(dbPath);
            TaskTimerManager = new TaskTimerManager(Repository);

            MultiStopwatchEngine = new MultiStopwatchEngine();
            StopwatchEngine = new StopwatchEngine();
            CountdownEngine = new CountdownTimerEngine();
            PipelineEngine = new PipelineEngine();
            AlarmEngine = new AlarmEngine();
            WorldClockEngine = new WorldClockEngine();

            // Restore saved theme on startup
            int savedTheme = SettingsRepository.GetIntSetting("SelectedThemeIndex", 0);
            int savedColorMode = SettingsRepository.GetIntSetting("SelectedColorMode", 0);
            ApplyTheme(savedTheme, savedColorMode);
        }

        private void NavView_Loaded(object sender, RoutedEventArgs e)
        {
            // Restore last active tab from SQLite
            string savedTab = SettingsRepository.GetSetting("LastActiveTab", "Timer");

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
                NavigateToTag(targetItem.Tag?.ToString() ?? "Timer");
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
                string tag = item.Tag.ToString() ?? "Timer";
                SettingsRepository.SetSetting("LastActiveTab", tag);
                NavigateToTag(tag);
            }
        }

        private void NavigateToTag(string tag)
        {
            switch (tag)
            {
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
                case "WorkLogs":
                    ContentFrame.Navigate(typeof(WorkLogsPage));
                    break;
                default:
                    ContentFrame.Navigate(typeof(TimerPage));
                    break;
            }
        }

        public void ApplyTheme(int themeIndex, int colorModeIndex)
        {
            // 1. Apply Color Mode (System Default, Dark, Light)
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

            // 2. Apply Window Backdrop Material
            switch (themeIndex)
            {
                case 0: // Mica (Default Windows 11 Glass)
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
                    break;
                case 1: // Mica Alt (Deep Tinted Tabbed Glass)
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
                    break;
                case 2: // Desktop Acrylic (Translucent Frost)
                    this.SystemBackdrop = new DesktopAcrylicBackdrop();
                    break;
                case 3: // Thin Acrylic Frost
                    this.SystemBackdrop = new DesktopAcrylicBackdrop();
                    break;
                case 4: // OLED Pitch Black (Zero Glare)
                    this.SystemBackdrop = null;
                    break;
                case 5: // Cyberpunk Obsidian (Deep Night Tone)
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.BaseAlt };
                    break;
                case 6: // Studio Minimal Light
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
                    break;
                default:
                    this.SystemBackdrop = new MicaBackdrop { Kind = MicaKind.Base };
                    break;
            }
        }
    }
}