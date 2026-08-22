using System;
using System.IO;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace Tymra.UI;

public static class StickyAlarmService
{
    private static MediaPlayer? _player;
    private static readonly object AudioLock = new();
    private static bool _isInitialized;

    public static event Action? OnAlarmDismissed;

    public static void Initialize()
    {
        if (_isInitialized) return;

        try
        {
            AppNotificationManager.Default.NotificationInvoked += Default_NotificationInvoked;
            AppNotificationManager.Default.Register();
            _isInitialized = true;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StickyAlarm] Registration error: {ex.Message}");
        }
    }

    public static void ShowStickyAlarmToast(string title, string message, string soundName = "Alert_01")
    {
        try
        {
            PlayLoopingAudio(soundName);

            var notification = new AppNotificationBuilder()
                .SetScenario(AppNotificationScenario.Alarm)
                .MuteAudio()
                .AddText($"⏰ {title}")
                .AddText(message)
                .AddButton(new AppNotificationButton("Dismiss Alarm").AddArgument("action", "dismiss"))
                .AddButton(new AppNotificationButton("View in App").AddArgument("action", "view"))
                .BuildNotification();

            AppNotificationManager.Default.Show(notification);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"[StickyAlarm] Show error: {ex.Message}");
        }
    }

    public static void StopAudio()
    {
        lock (AudioLock)
        {
            try
            {
                if (_player != null)
                {
                    _player.Pause();
                    _player.Source = null;
                    _player.Dispose();
                    _player = null;
                }
            }
            catch { }
        }
        OnAlarmDismissed?.Invoke();
    }

    public static void PlayLoopingAudio(string soundName)
    {
        lock (AudioLock)
        {
            try
            {
                if (_player != null)
                {
                    _player.Pause();
                    _player.Source = null;
                    _player.Dispose();
                    _player = null;
                }

                string soundsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds");
                string targetFile = Path.Combine(soundsDir, $"{soundName}.mp3");
                if (!File.Exists(targetFile))
                {
                    var files = Directory.Exists(soundsDir) ? Directory.GetFiles(soundsDir, "*.mp3") : Array.Empty<string>();
                    targetFile = files.Length > 0 ? files[0] : "";
                }

                if (!string.IsNullOrEmpty(targetFile) && File.Exists(targetFile))
                {
                    _player = new MediaPlayer();
                    _player.Source = MediaSource.CreateFromUri(new Uri(targetFile));
                    _player.IsLoopingEnabled = true;
                    _player.Play();
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[StickyAlarm] Audio playback error: {ex.Message}");
            }
        }
    }

    private static void Default_NotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        StopAudio();
        SingleInstanceLock.BringExistingInstanceToForeground();
    }
}