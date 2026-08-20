using Microsoft.UI.Xaml.Controls;

namespace Tymra.UI
{
    public sealed partial class WorkLogsPage : Page
    {
        public WorkLogsPage()
        {
            this.InitializeComponent();
            if (MainWindow.Current != null)
            {
                ReportsControl.ParentWindow = MainWindow.Current;
                ReportsControl.InitializeRepository(MainWindow.Current.Repository);
            }
        }
    }
}