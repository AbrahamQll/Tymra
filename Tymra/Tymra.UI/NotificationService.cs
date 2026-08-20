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
                .AddText($"⏰ {timerTitle}")
                .AddText(message)
                .BuildNotification();

            AppNotificationManager.Default.Show(notification);
        }
        catch
        {
            // Fallback for non-packaged dev environment
        }
    }
}