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
    private static bool _isInitialized;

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

    public static void ShowStickyAlarmToast(string title, string message, string soundName = "Default Chime")
    {
        try
        {
            StopAudio();
            PlayLoopingAudio(soundName);

            var notification = new AppNotificationBuilder()
                .SetScenario(AppNotificationScenario.Alarm)
                .AddText($"⏰ {title}")
                .AddText(message)
                .AddButton(new AppNotificationButton("Dismiss").AddArgument("action", "dismiss"))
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
        try
        {
            Player.Pause();
            Player.Source = null;
        }
        catch
        {
            // Fallback
        }
    }

    private static void PlayLoopingAudio(string soundName)
    {
        try
        {
            string soundsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds");
            string path = Path.Combine(soundsDir, $"{soundName}.mp3");

            if (File.Exists(path))
            {
                Player.Source = MediaSource.CreateFromUri(new Uri(path));
                Player.IsLoopingEnabled = true;
                Player.Play();
            }
        }
        catch
        {
            // Fallback
        }
    }

    private static void Default_NotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        StopAudio();
        SingleInstanceLock.BringExistingInstanceToForeground();
    }
}