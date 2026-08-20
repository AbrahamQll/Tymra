using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System;
using Windows.ApplicationModel.DataTransfer;

namespace Tymra.UI
{
    public sealed partial class ChronosView : UserControl
    {
        private DateTimeOffset _selectedTime;

        public ChronosView()
        {
            this.InitializeComponent();
            _selectedTime = DateTimeOffset.Now;
            TimeScrubber.Value = _selectedTime.TimeOfDay.TotalMinutes;
            UpdateDisplay();
        }

        private void TimeScrubber_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            double minutes = e.NewValue;
            var today = DateTimeOffset.Now.Date;
            _selectedTime = new DateTimeOffset(today, DateTimeOffset.Now.Offset).AddMinutes(minutes);
            UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            if (LocalTimeText != null && UtcTimeText != null)
            {
                LocalTimeText.Text = _selectedTime.ToString("yyyy-MM-dd HH:mm:ss");
                UtcTimeText.Text = _selectedTime.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
            }
        }

        private void CopyEpochButton_Click(object sender, RoutedEventArgs e)
        {
            CopyToClipboard(_selectedTime.ToUnixTimeSeconds().ToString());
        }

        private void CopyIsoButton_Click(object sender, RoutedEventArgs e)
        {
            CopyToClipboard(_selectedTime.UtcDateTime.ToString("o"));
        }

        private void CopyDiscordButton_Click(object sender, RoutedEventArgs e)
        {
            CopyToClipboard($"<t:{_selectedTime.ToUnixTimeSeconds()}:F>");
        }

        private static void CopyToClipboard(string text)
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
    }
}