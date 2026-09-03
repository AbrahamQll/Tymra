using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text;
using Tymra.Core;
using Windows.ApplicationModel.DataTransfer;

namespace Tymra.UI
{
    public record MatrixSlotDisplayItem(
        int HourOffset,
        string HourLabel,
        string TooltipText,
        Brush StatusBrush
    );

    public sealed partial class ChronosView : UserControl
    {
        private DateTime _scrubbedUtcTime = DateTime.UtcNow;
        private readonly ObservableCollection<MatrixSlotDisplayItem> _matrixSlots = new();

        public event Action<DateTime>? OnScrubbedUtcChanged;

        public DateTime CurrentScrubbedUtc => _scrubbedUtcTime;

        public ChronosView()
        {
            this.InitializeComponent();

            MatrixHeatmapControl.ItemsSource = _matrixSlots;
            UpdateDisplay();
            RefreshMatrix();
        }

        public void RefreshMatrix()
        {
            var engine = MainWindow.Current?.WorldClockEngine;
            if (engine == null) return;

            DateTime baseUtc = _scrubbedUtcTime.Date.AddHours(_scrubbedUtcTime.Hour - 12);
            var slots = engine.CalculateGlobalOverlapMatrix(baseUtc, 24);

            _matrixSlots.Clear();
            int offsetCounter = -12;

            foreach (var slot in slots)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"{slot.FormattedUtcTime} · {slot.StatusDescription}");
                foreach (var city in slot.CitySnapshots)
                {
                    sb.AppendLine($"• {city.CityName}: {city.CityTime:h:mm tt} ({city.Zone})");
                }

                Brush brush = slot.Status switch
                {
                    MatrixOverlapStatus.GoldenOverlap => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 124, 65)),  // Green
                    MatrixOverlapStatus.ShoulderAllowed => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 185, 0)), // Amber
                    MatrixOverlapStatus.HolidayRestricted => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 230, 120, 0)),
                    _ => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56))                                   // Red
                };

                _matrixSlots.Add(new MatrixSlotDisplayItem(
                    HourOffset: offsetCounter,
                    HourLabel: $"{slot.SlotUtc:HH}",
                    TooltipText: sb.ToString().TrimEnd(),
                    StatusBrush: brush
                ));

                offsetCounter++;
            }

            // Fix: Evaluates the currently scrubbed hour slot instead of hardcoding slot 0
            var currentActiveSlot = slots.FirstOrDefault(s => Math.Abs((s.SlotUtc - _scrubbedUtcTime).TotalMinutes) < 60) ?? slots.FirstOrDefault();

            if (currentActiveSlot != null && MatrixStatusText != null && MatrixStatusPill != null && MatrixDescriptionText != null)
            {
                MatrixStatusText.Text = currentActiveSlot.StatusDescription;
                MatrixDescriptionText.Text = $"At {_scrubbedUtcTime:HH:mm} UTC: {currentActiveSlot.StatusDescription}";

                MatrixStatusPill.Background = currentActiveSlot.Status switch
                {
                    MatrixOverlapStatus.GoldenOverlap => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 16, 124, 65)),
                    MatrixOverlapStatus.ShoulderAllowed => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 255, 185, 0)),
                    MatrixOverlapStatus.HolidayRestricted => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 230, 120, 0)),
                    _ => new SolidColorBrush(Windows.UI.Color.FromArgb(255, 209, 52, 56))
                };
            }
        }

        private void TimeScrubberSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            double minutes = e.NewValue;
            _scrubbedUtcTime = DateTime.UtcNow.AddMinutes(minutes);

            UpdateDisplay();
            RefreshMatrix();
            OnScrubbedUtcChanged?.Invoke(_scrubbedUtcTime);
        }

        private void SyncNowButton_Click(object sender, RoutedEventArgs e)
        {
            TimeScrubberSlider.Value = 0;
            _scrubbedUtcTime = DateTime.UtcNow;

            UpdateDisplay();
            RefreshMatrix();
            OnScrubbedUtcChanged?.Invoke(_scrubbedUtcTime);
        }

        private void MatrixSlot_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is int hourOffset)
            {
                double currentSliderMinutes = TimeScrubberSlider.Value;
                TimeScrubberSlider.Value = currentSliderMinutes + (hourOffset * 60);
            }
        }

        private void UpdateDisplay()
        {
            DateTime local = _scrubbedUtcTime.ToLocalTime();

            if (LocalTimeText != null) LocalTimeText.Text = local.ToString("yyyy-MM-dd h:mm:ss tt");
            if (UtcTimeText != null) UtcTimeText.Text = _scrubbedUtcTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");

            double totalMinutes = TimeScrubberSlider?.Value ?? 0;
            if (ScrubOffsetLabel != null)
            {
                if (Math.Abs(totalMinutes) < 1.0)
                {
                    ScrubOffsetLabel.Text = "LIVE (Now)";
                    ScrubOffsetLabel.Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"];
                }
                else
                {
                    string sign = totalMinutes > 0 ? "+" : "-";
                    double absMin = Math.Abs(totalMinutes);
                    int hrs = (int)(absMin / 60);
                    int mins = (int)(absMin % 60);

                    ScrubOffsetLabel.Text = mins == 0 ? $"{sign}{hrs}h from live" : $"{sign}{hrs}h {mins}m from live";
                    ScrubOffsetLabel.Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"];
                }
            }

            if (SelectedSlotSummaryText != null)
            {
                SelectedSlotSummaryText.Text = $"Target Selection: {local:dddd, MMM d} at {local:h:mm tt} (Local)";
            }

            if (ExportCountdownPreviewText != null)
            {
                TimeSpan diff = local - DateTime.Now;
                string countdownStr = diff > TimeSpan.Zero
                    ? $"Rings in {(int)diff.TotalDays}d {diff.Hours}h {diff.Minutes}m"
                    : "Target time is in the past";

                ExportCountdownPreviewText.Text = $"Export this slot as a local alarm ({countdownStr}).";
            }
        }

        private void ExportAlarmButton_Click(object sender, RoutedEventArgs e)
        {
            DateTime local = _scrubbedUtcTime.ToLocalTime();
            var timeOfDay = new TimeOnly(local.Hour, local.Minute);

            var engine = MainWindow.Current?.AlarmEngine;
            if (engine == null) return;

            string dbPath = Path.Combine(AppContext.BaseDirectory, "tymra.db");
            var repo = new AlarmPersistenceRepository(dbPath);

            Guid id = engine.CreateAlarm($"Meeting: {local:MMM d, h:mm tt}", timeOfDay, AlarmDays.None, "Alert_01", 10, DateTime.Now);
            var item = engine.GetAlarm(id);
            if (item != null)
            {
                repo.SaveAlarm(item);
                NotificationService.SendTimerToast("Meeting Alarm Scheduled", $"Alarm created for {local:dddd h:mm tt} ({AlarmEngine.FormatTimeUntil(item.NextOccurrence, DateTime.Now)}).");
            }
        }

        private void CopyEpochButton_Click(object sender, RoutedEventArgs e)
        {
            long epoch = new DateTimeOffset(_scrubbedUtcTime, TimeSpan.Zero).ToUnixTimeSeconds();
            CopyToClipboard(epoch.ToString());
        }

        private void CopyEpochMsButton_Click(object sender, RoutedEventArgs e)
        {
            long epochMs = new DateTimeOffset(_scrubbedUtcTime, TimeSpan.Zero).ToUnixTimeMilliseconds();
            CopyToClipboard(epochMs.ToString());
        }

        private void CopyIsoButton_Click(object sender, RoutedEventArgs e)
        {
            CopyToClipboard(_scrubbedUtcTime.ToString("yyyy-MM-ddTHH:mm:ssZ"));
        }

        private void CopyDiscordButton_Click(object sender, RoutedEventArgs e)
        {
            long epoch = new DateTimeOffset(_scrubbedUtcTime, TimeSpan.Zero).ToUnixTimeSeconds();
            CopyToClipboard($"<t:{epoch}:F>");
        }

        private void CopyMeetingSummaryButton_Click(object sender, RoutedEventArgs e)
        {
            var engine = MainWindow.Current?.WorldClockEngine;
            if (engine == null) return;

            var cities = engine.GetScrubbedCities(_scrubbedUtcTime);
            var sb = new StringBuilder();

            sb.AppendLine("📅 International Meeting Schedule Alignment:");
            sb.AppendLine($"• UTC Time: {_scrubbedUtcTime:yyyy-MM-dd HH:mm} UTC");

            foreach (var c in cities)
            {
                sb.AppendLine($"• {c.CityName} ({c.CountryName}): {c.CurrentLocalTime:h:mm tt, ddd MMM d} ({c.OffsetLabel})");
            }

            CopyToClipboard(sb.ToString());
        }

        private static void CopyToClipboard(string text)
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);
        }
    }
}