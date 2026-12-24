using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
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
        private DateTime _lastMatrixHourUtc = DateTime.MinValue;
        private DateTime _validationHintUntilUtc = DateTime.MinValue;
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
            if (_isLiveMode)
            {
                _scrubbedUtcTime = DateTime.UtcNow;
                DateTime currentHourUtc = new DateTime(_scrubbedUtcTime.Year, _scrubbedUtcTime.Month, _scrubbedUtcTime.Day, _scrubbedUtcTime.Hour, 0, 0, DateTimeKind.Utc);
                if (currentHourUtc != _lastMatrixHourUtc)
                {
                    RefreshMatrix();
                }
            }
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

            DateTime baseUtc = DateTime.SpecifyKind(_scrubbedUtcTime.Date.AddHours(_scrubbedUtcTime.Hour - 12), DateTimeKind.Utc);
            var slots = engine.CalculateGlobalOverlapMatrix(baseUtc, 24);
            _lastMatrixHourUtc = new DateTime(_scrubbedUtcTime.Year, _scrubbedUtcTime.Month, _scrubbedUtcTime.Day, _scrubbedUtcTime.Hour, 0, 0, DateTimeKind.Utc);

            _matrixSlots.Clear();
            int offsetCounter = -12;

            foreach (var slot in slots)
            {
                var sb = new StringBuilder();
                sb.AppendLine($"{slot.FormattedUtcTime} · {slot.StatusDescription}");
                foreach (var city in slot.CitySnapshots)
                {
                    sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"• {city.CityName}: {city.CityTime:h:mm tt} ({city.Zone})"));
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
                MatrixDescriptionText.Text = string.Create(CultureInfo.InvariantCulture, $"At {_scrubbedUtcTime:HH:mm} UTC: {currentActiveSlot.StatusDescription}");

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
                // Snap cleanly to the clicked slot's exact :00 UTC hour without ValueChanged drift.
                DateTime targetSlotUtc = DateTime.SpecifyKind(_scrubbedUtcTime.Date.AddHours(_scrubbedUtcTime.Hour + hourOffset), DateTimeKind.Utc);
                double minutesFromNow = Math.Clamp((targetSlotUtc - DateTime.UtcNow).TotalMinutes, -1440, 1440);

                _isLiveMode = false;
                _scrubbedUtcTime = targetSlotUtc;
                _suppressSliderEvent = true;
                try
                {
                    TimeScrubberSlider.Value = Math.Round(minutesFromNow / 15.0) * 15.0;
                }
                finally
                {
                    _suppressSliderEvent = false;
                }

                UpdateDisplay();
                RefreshMatrix();
                OnScrubbedUtcChanged?.Invoke(_scrubbedUtcTime);
            }
        }

        private void UpdateDisplay()
        {
            DateTime local = _scrubbedUtcTime.ToLocalTime();

            if (LocalTimeText != null) LocalTimeText.Text = local.ToString("yyyy-MM-dd h:mm:ss tt", CultureInfo.InvariantCulture);
            if (UtcTimeText != null) UtcTimeText.Text = _scrubbedUtcTime.ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);

            if (ScrubOffsetLabel != null && ScrubOffsetLiveLabel != null)
            {
                if (_isLiveMode)
                {
                    ScrubOffsetLiveLabel.Visibility = Visibility.Visible;
                    ScrubOffsetLabel.Visibility = Visibility.Collapsed;
                }
                else
                {
                    ScrubOffsetLiveLabel.Visibility = Visibility.Collapsed;
                    ScrubOffsetLabel.Visibility = Visibility.Visible;

                    int roundedMinutes = (int)Math.Round((_scrubbedUtcTime - DateTime.UtcNow).TotalMinutes);
                    if (roundedMinutes == 0)
                    {
                        ScrubOffsetLabel.Text = "0m from live";
                    }
                    else
                    {
                        string sign = roundedMinutes > 0 ? "+" : "-";
                        int absMin = Math.Abs(roundedMinutes);
                        int hrs = absMin / 60;
                        int mins = absMin % 60;

                        ScrubOffsetLabel.Text = hrs == 0
                            ? $"{sign}{mins}m from live"
                            : (mins == 0 ? $"{sign}{hrs}h from live" : $"{sign}{hrs}h {mins}m from live");
                    }
                }
            }

            if (SelectedSlotSummaryText != null)
            {
                SelectedSlotSummaryText.Text = string.Create(CultureInfo.InvariantCulture, $"Target Selection: {local:dddd, MMM d} at {local:h:mm tt} (Local)");
            }

            if (ExportCountdownPreviewText != null && DateTime.UtcNow >= _validationHintUntilUtc)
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
            try
            {
                DateTime local = CurrentScrubbedUtc.ToLocalTime();
                if (local <= DateTime.Now)
                {
                    _validationHintUntilUtc = DateTime.UtcNow.AddSeconds(3);
                    if (ExportCountdownPreviewText != null)
                    {
                        ExportCountdownPreviewText.Text = "Cannot export a past time — scrub forward into the future first.";
                    }
                    return;
                }

                var timeOfDay = new TimeOnly(local.Hour, local.Minute, local.Second);

                var engine = MainWindow.Current?.AlarmEngine;
                var repo = MainWindow.Current?.AlarmRepository;
                if (engine == null || repo == null) return;

                Guid id = engine.CreateAlarm(
                    string.Create(CultureInfo.InvariantCulture, $"Meeting: {local:MMM d, h:mm tt}"),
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
                    string localFormatted = local.ToString("dddd h:mm:ss tt", CultureInfo.InvariantCulture);
                    NotificationService.SendTimerToast("Meeting Alarm Scheduled", $"Alarm created for {localFormatted} ({countdown}).");
                    _validationHintUntilUtc = DateTime.UtcNow.AddSeconds(3);
                    if (ExportCountdownPreviewText != null)
                    {
                        ExportCountdownPreviewText.Text = $"✓ Alarm saved for {localFormatted} ({countdown}).";
                    }
                    await System.Threading.Tasks.Task.Delay(3000);
                    if (DateTime.UtcNow >= _validationHintUntilUtc)
                    {
                        UpdateDisplay();
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("CHRONOS_EXPORT", $"Failed to export Chronos alarm: {ex.Message}");
                _validationHintUntilUtc = DateTime.UtcNow.AddSeconds(3);
                if (ExportCountdownPreviewText != null)
                {
                    ExportCountdownPreviewText.Text = "Could not save alarm — please try again.";
                }
            }
        }

        private void CopyEpochButton_Click(object sender, RoutedEventArgs e)
        {
            long epoch = new DateTimeOffset(CurrentScrubbedUtc, TimeSpan.Zero).ToUnixTimeSeconds();
            CopyToClipboardWithFeedback(epoch.ToString(CultureInfo.InvariantCulture), sender as Button);
        }

        private void CopyEpochMsButton_Click(object sender, RoutedEventArgs e)
        {
            long epochMs = new DateTimeOffset(CurrentScrubbedUtc, TimeSpan.Zero).ToUnixTimeMilliseconds();
            CopyToClipboardWithFeedback(epochMs.ToString(CultureInfo.InvariantCulture), sender as Button);
        }

        private void CopyIsoButton_Click(object sender, RoutedEventArgs e)
        {
            CopyToClipboardWithFeedback(CurrentScrubbedUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture), sender as Button);
        }

        private void CopyDiscordButton_Click(object sender, RoutedEventArgs e)
        {
            long epoch = new DateTimeOffset(CurrentScrubbedUtc, TimeSpan.Zero).ToUnixTimeSeconds();
            CopyToClipboardWithFeedback($"<t:{epoch.ToString(CultureInfo.InvariantCulture)}:F>", sender as Button);
        }

        private void CopyMeetingSummaryButton_Click(object sender, RoutedEventArgs e)
        {
            var engine = MainWindow.Current?.WorldClockEngine;
            if (engine == null) return;

            var utc = CurrentScrubbedUtc;
            var cities = engine.GetScrubbedCities(utc);
            var sb = new StringBuilder();

            sb.AppendLine("📅 International Meeting Schedule Alignment:");
            sb.AppendLine($"• UTC Time: {utc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} UTC");

            foreach (var c in cities)
            {
                sb.AppendLine(string.Create(CultureInfo.InvariantCulture, $"• {c.CityName} ({c.CountryName}): {c.CurrentLocalTime:h:mm tt, ddd MMM d} ({c.OffsetLabel})"));
            }

            CopyToClipboardWithFeedback(sb.ToString(), sender as Button);
        }

        private async void CopyToClipboardWithFeedback(string text, Button? sourceButton)
        {
            string? original = sourceButton?.Content is string s && !s.StartsWith("✓") && !s.StartsWith("⚠") ? s : null;
            try
            {
                var package = new DataPackage();
                package.SetText(text);
                Clipboard.SetContent(package);

                if (sourceButton != null && original != null)
                {
                    sourceButton.Content = "✓ Copied";
                    await System.Threading.Tasks.Task.Delay(1500);
                    sourceButton.Content = original;
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("CHRONOS_CLIPBOARD", $"Failed to copy to clipboard: {ex.Message}");
                if (sourceButton != null && original != null)
                {
                    try
                    {
                        sourceButton.Content = "⚠ Clipboard busy";
                        await System.Threading.Tasks.Task.Delay(1500);
                        sourceButton.Content = original;
                    }
                    catch { }
                }
            }
        }
    }
}