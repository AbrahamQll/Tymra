using System;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;

namespace Tymra.UI;

public static class NotificationService
{
    public static void SendTimerToast(string timerTitle, string message)
    {
        try
        {
            var notification = new AppNotificationBuilder()
                .AddArgument("action", "info")
                .AddText($"⏰ {timerTitle}")
                .AddText(message)
                .BuildNotification();

            AppNotificationManager.Default.Show(notification);
        }
        catch (Exception ex)
        {
            AppLogger.LogError("NOTIFICATION", $"Failed to show informational toast '{timerTitle}': {ex.Message}");
        }
    }
}