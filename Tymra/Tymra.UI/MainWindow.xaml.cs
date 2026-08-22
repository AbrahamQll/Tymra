using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System.IO;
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
        public TaskTimerManager TaskTimerManager { get; }
        public TaskTimerManager TimerManager => TaskTimerManager;

        public MainWindow()
        {
            this.InitializeComponent();
            Current = this;

            this.SystemBackdrop = new MicaBackdrop();

            MultiStopwatchEngine = new MultiStopwatchEngine();
            StopwatchEngine = new StopwatchEngine();
            CountdownEngine = new CountdownTimerEngine();
            PipelineEngine = new PipelineEngine();
            AlarmEngine = new AlarmEngine();
            WorldClockEngine = new WorldClockEngine();

            string dbPath = Path.Combine(System.AppContext.BaseDirectory, "tymra.db");
            DatabaseInitializer.Initialize(dbPath);
            Repository = new TimeEntryRepository(dbPath);
            StopwatchRepository = new StopwatchPersistenceRepository(dbPath);
            PipelineRepository = new PipelinePersistenceRepository(dbPath);
            TimerRepository = new TimerPersistenceRepository(dbPath);
            TaskTimerManager = new TaskTimerManager(Repository);
        }

        private void NavView_Loaded(object sender, RoutedEventArgs e)
        {
            NavView.SelectedItem = NavView.MenuItems[1]; // Select Timers by default
            ContentFrame.Navigate(typeof(TimerPage));
        }

        private void NavView_ItemInvoked(NavigationView sender, NavigationViewItemInvokedEventArgs args)
        {
            if (args.IsSettingsInvoked)
            {
                ContentFrame.Navigate(typeof(SettingsPage));
                return;
            }

            if (args.InvokedItemContainer is NavigationViewItem item)
            {
                switch (item.Tag?.ToString())
                {
                    case "Focus":
                        ContentFrame.Navigate(typeof(FocusPage));
                        break;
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
                }
            }
        }

        public void SetBackdropTheme(SystemBackdrop backdrop)
        {
            this.SystemBackdrop = backdrop;
        }
    }
}