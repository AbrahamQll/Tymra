using Microsoft.UI.Xaml;
using System.Diagnostics;

namespace Tymra.UI
{
    public partial class App : Application
    {
        public App()
        {
            this.InitializeComponent();
        }

        protected override void OnLaunched(LaunchActivatedEventArgs args)
        {
            if (!SingleInstanceLock.TryAcquire())
            {
                Process.GetCurrentProcess().Kill();
                return;
            }

            StickyAlarmService.Initialize();

            m_window = new MainWindow();
            m_window.Activate();
        }

        private Window? m_window;
    }
}