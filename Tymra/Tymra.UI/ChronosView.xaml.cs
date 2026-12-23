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
        private bool _isLiveMode = true;
        private bool _suppressSliderEvent;
        private readonly ObservableCollection<MatrixSlotDisplayItem> _matrixSlots = new();

        private static readonly SolidColorBrush GoldenBrush = new(Windows.UI.Color.FromArgb(255, 16, 124, 65));
        private static readonly SolidColorBrush ShoulderBrush = new(Windows.UI.Color.FromArgb(255, 255, 185, 0));
        private static readonly SolidColorBrush HolidayBrush = new(Windows.UI.Color.FromArgb(255, 230, 120, 0));
        private static readonly SolidColorBrush ConflictBrush = new(Windows.UI.Color.FromArgb(255, 209, 52, 56));

        public event Action<DateTime>? OnScrubbedUtcChanged;

        public DateTime CurrentScrubbedUtc => _isLiveMode ? DateTime.UtcNow : _scrubbedUtcTime;

        public bool IsLiveMode => _isLiveMode;

        public void TickLive()
        {
            if (!_isLiveMode) return;
            _scrubbedUtcTime = DateTime.UtcNow;
            UpdateDisplay();
        }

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
                    MatrixOverlapStatus.GoldenOverlap => GoldenBrush,
                    MatrixOverlapStatus.ShoulderAllowed => ShoulderBrush,
                    MatrixOverlapStatus.HolidayRestricted => HolidayBrush,
                    _ => ConflictBrush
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
                    MatrixOverlapStatus.GoldenOverlap => GoldenBrush,
                    MatrixOverlapStatus.ShoulderAllowed => ShoulderBrush,
                    MatrixOverlapStatus.HolidayRestricted => HolidayBrush,
                    _ => ConflictBrush
                };
            }
        }

        private void TimeScrubberSlider_ValueChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e)
        {
            if (_suppressSliderEvent) return;
            double minutes = e.NewValue;
            _isLiveMode = Math.Abs(minutes) < 0.5;
            _scrubbedUtcTime = _isLiveMode ? DateTime.UtcNow : DateTime.UtcNow.AddMinutes(minutes);

            UpdateDisplay();
            RefreshMatrix();
            OnScrubbedUtcChanged?.Invoke(_scrubbedUtcTime);
        }

        private void SyncNowButton_Click(object sender, RoutedEventArgs e)
        {
            _isLiveMode = true;
            _suppressSliderEvent = true;
            try
            {
                TimeScrubberSlider.Value = 0;
            }
            finally
            {
                _suppressSliderEvent = false;
            }
            _scrubbedUtcTime = DateTime.UtcNow;

            UpdateDisplay();
            RefreshMatrix();
            OnScrubbedUtcChanged?.Invoke(_scrubbedUtcTime);
        }

        private void MatrixSlot_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is int hourOffset)
            {
                // Snap cleanly to the clicked slot's exact UTC hour (avoids minute drift).
                DateTime targetSlotUtc = _scrubbedUtcTime.Date.AddHours(_scrubbedUtcTime.Hour + hourOffset);
                double minutesFromNow = Math.Clamp((targetSlotUtc - DateTime.UtcNow).TotalMinutes, -1440, 1440);
                TimeScrubberSlider.Value = Math.Round(minutesFromNow / 15.0) * 15.0;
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

        private async void ExportAlarmButton_Click(object sender, RoutedEventArgs e)
        {
            DateTime local = CurrentScrubbedUtc.ToLocalTime();
            if (local <= DateTime.Now)
            {
                ExportCountdownPreviewText.Text = "Cannot export a past time — scrub forward into the future first.";
                return;
            }

            var timeOfDay = new TimeOnly(local.Hour, local.Minute, local.Second);

            var engine = MainWindow.Current?.AlarmEngine;
            var repo = MainWindow.Current?.AlarmRepository;
            if (engine == null || repo == null) return;

            Guid id = engine.CreateAlarm(
                $"Meeting: {local:MMM d, h:mm tt}",
                timeOfDay,
                AlarmDays.None,
                "Alert_01",
                10,
                DateTime.Now,
                explicitNextOccurrence: local);
            var item = engine.GetAlarm(id);
            if (item != null)
            {
                repo.SaveAlarm(item);
                string countdown = AlarmEngine.FormatTimeUntil(item.NextOccurrence, DateTime.Now);
                NotificationService.SendTimerToast("Meeting Alarm Scheduled", $"Alarm created for {local:dddd h:mm:ss tt} ({countdown}).");
                ExportCountdownPreviewText.Text = $"✓ Alarm saved for {local:dddd h:mm:ss tt} ({countdown}).";
                await System.Threading.Tasks.Task.Delay(3000);
                UpdateDisplay();
            }
        }

        private void CopyEpochButton_Click(object sender, RoutedEventArgs e)
        {
            long epoch = new DateTimeOffset(CurrentScrubbedUtc, TimeSpan.Zero).ToUnixTimeSeconds();
            CopyToClipboardWithFeedback(epoch.ToString(), sender as Button);
        }

        private void CopyEpochMsButton_Click(object sender, RoutedEventArgs e)
        {
            long epochMs = new DateTimeOffset(CurrentScrubbedUtc, TimeSpan.Zero).ToUnixTimeMilliseconds();
            CopyToClipboardWithFeedback(epochMs.ToString(), sender as Button);
        }

        private void CopyIsoButton_Click(object sender, RoutedEventArgs e)
        {
            CopyToClipboardWithFeedback(CurrentScrubbedUtc.ToString("yyyy-MM-ddTHH:mm:ssZ"), sender as Button);
        }

        private void CopyDiscordButton_Click(object sender, RoutedEventArgs e)
        {
            long epoch = new DateTimeOffset(CurrentScrubbedUtc, TimeSpan.Zero).ToUnixTimeSeconds();
            CopyToClipboardWithFeedback($"<t:{epoch}:F>", sender as Button);
        }

        private void CopyMeetingSummaryButton_Click(object sender, RoutedEventArgs e)
        {
            var engine = MainWindow.Current?.WorldClockEngine;
            if (engine == null) return;

            var utc = CurrentScrubbedUtc;
            var cities = engine.GetScrubbedCities(utc);
            var sb = new StringBuilder();

            sb.AppendLine("📅 International Meeting Schedule Alignment:");
            sb.AppendLine($"• UTC Time: {utc:yyyy-MM-dd HH:mm} UTC");

            foreach (var c in cities)
            {
                sb.AppendLine($"• {c.CityName} ({c.CountryName}): {c.CurrentLocalTime:h:mm tt, ddd MMM d} ({c.OffsetLabel})");
            }

            CopyToClipboardWithFeedback(sb.ToString(), sender as Button);
        }

        private async void CopyToClipboardWithFeedback(string text, Button? sourceButton)
        {
            var package = new DataPackage();
            package.SetText(text);
            Clipboard.SetContent(package);

            if (sourceButton != null && sourceButton.Content is string original && !original.StartsWith("✓"))
            {
                sourceButton.Content = "✓ Copied";
                await System.Threading.Tasks.Task.Delay(1500);
                sourceButton.Content = original;
            }
        }
    }
}