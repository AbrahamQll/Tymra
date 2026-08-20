using Microsoft.UI.Xaml.Controls;

namespace Tymra.UI
{
    public sealed partial class ReportsPage : Page
    {
        public ReportsPage()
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