using System;
using System.IO;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace Tymra.UI;

public static class StickyAlarmService
{
    private static readonly MediaPlayer Player = new();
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
            // 1. Play our continuous looping audio through MediaPlayer
            PlayLoopingAudio(soundName);

            // 2. Build Toast notification with .MuteAudio() to suppress the default Windows chime
            var notification = new AppNotificationBuilder()
                .SetScenario(AppNotificationScenario.Alarm)
                .MuteAudio() // <--- Fixes CS1061: Mutes the Windows built-in OS chime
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
                Player.Pause();
                Player.Source = null;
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
                Player.Pause();
                string soundsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds");

                string targetFile = Path.Combine(soundsDir, $"{soundName}.mp3");
                if (!File.Exists(targetFile))
                {
                    var files = Directory.Exists(soundsDir) ? Directory.GetFiles(soundsDir, "*.mp3") : Array.Empty<string>();
                    targetFile = files.Length > 0 ? files[0] : "";
                }

                if (!string.IsNullOrEmpty(targetFile) && File.Exists(targetFile))
                {
                    Player.Source = MediaSource.CreateFromUri(new Uri(targetFile));
                    Player.IsLoopingEnabled = true;
                    Player.Play();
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