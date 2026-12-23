using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using Windows.Media.Core;
using Windows.Media.Playback;

namespace Tymra.UI;

public static class StickyAlarmService
{
    private static MediaPlayer? _player;
    private static string? _currentPlayingSound;
    private static readonly object AudioLock = new();
    private static bool _isInitialized;

    private static readonly Dictionary<Guid, (string Type, string SoundName)> _activeRingingItems = new();

    public static event Action? OnAlarmDismissed;
    public static event Action<string, Guid>? OnItemDismissed;

    public static void Initialize()
    {
        if (_isInitialized) return;

        try
        {
            AppLogger.Log("SERVICE_INIT", "Registering AppNotificationManager...");
            AppNotificationManager.Default.NotificationInvoked += Default_NotificationInvoked;
            AppNotificationManager.Default.Register();
            _isInitialized = true;
            AppLogger.Log("SERVICE_INIT", "AppNotificationManager registered successfully.");
        }
        catch (Exception ex)
        {
            AppLogger.Log("SERVICE_ERROR", $"Registration error: {ex.Message}");
        }
    }

    public static void Unregister()
    {
        if (!_isInitialized) return;
        try
        {
            AppNotificationManager.Default.NotificationInvoked -= Default_NotificationInvoked;
            AppNotificationManager.Default.Unregister();
            _isInitialized = false;
        }
        catch { }
    }

    public static void ShowStickyAlarmToast(string title, string message, string soundName = "Alert_01")
    {
        ShowPipelineNotification(Guid.NewGuid(), title, soundName, message);
    }

    public static void ShowPipelineNotification(Guid nodeId, string title, string soundName = "Alert_01", string message = "Workflow step completed successfully!")
    {
        AppLogger.Log("TOAST_SHOW", $"Showing Pipeline Toast: '{title}' (Id: {nodeId}, Sound: {soundName})");

        lock (AudioLock)
        {
            _activeRingingItems[nodeId] = ("pipeline", soundName);
            EnsureAudioPlaying();
        }

        try
        {
            var notification = new AppNotificationBuilder()
                .SetScenario(AppNotificationScenario.Alarm)
                .MuteAudio()
                .AddText($"⏰ {title}")
                .AddText(message)
                .AddButton(new AppNotificationButton("Dismiss").AddArgument("action", "dismiss").AddArgument("type", "pipeline").AddArgument("id", nodeId.ToString()))
                .AddButton(new AppNotificationButton("View in App").AddArgument("action", "view").AddArgument("type", "pipeline").AddArgument("id", nodeId.ToString()))
                .BuildNotification();
            FlashAppWindow(true);
            AppNotificationManager.Default.Show(notification);
            AppLogger.Log("TOAST_SHOW", "Pipeline notification shown successfully.");
        }
        catch (Exception ex)
        {
            AppLogger.Log("TOAST_ERROR", $"Pipeline show error: {ex.Message}");
        }
    }

    public static void ShowAlarmNotification(Guid alarmId, string title, TimeOnly timeOfDay, string soundName = "Alert_01")
    {
        AppLogger.Log("TOAST_SHOW", $"Showing Alarm Toast: '{title}' (Id: {alarmId}, Sound: {soundName})");

        lock (AudioLock)
        {
            _activeRingingItems[alarmId] = ("alarm", soundName);
            EnsureAudioPlaying();
        }

        try
        {
            var notification = new AppNotificationBuilder()
                .SetScenario(AppNotificationScenario.Alarm)
                .MuteAudio()
                .AddText($"⏰ Alarm: {title}")
                .AddText($"Ringing for {timeOfDay:h:mm:ss tt}")
                .AddButton(new AppNotificationButton("Dismiss").AddArgument("action", "dismiss").AddArgument("type", "alarm").AddArgument("id", alarmId.ToString()))
                .AddButton(new AppNotificationButton("View in App").AddArgument("action", "view").AddArgument("type", "alarm").AddArgument("id", alarmId.ToString()))
                .BuildNotification();
            FlashAppWindow(true);
            AppNotificationManager.Default.Show(notification);
            AppLogger.Log("TOAST_SHOW", "AppNotificationManager.Default.Show() completed.");
        }
        catch (Exception ex)
        {
            AppLogger.Log("TOAST_ERROR", $"Show error: {ex.Message}");
        }
    }

    public static void ShowTimerNotification(Guid timerId, string title, string soundName = "Alert_01")
    {
        AppLogger.Log("TOAST_SHOW", $"Showing Timer Toast: '{title}' (Id: {timerId}, Sound: {soundName})");

        lock (AudioLock)
        {
            _activeRingingItems[timerId] = ("timer", soundName);
            EnsureAudioPlaying();
        }

        try
        {
            var notification = new AppNotificationBuilder()
                .SetScenario(AppNotificationScenario.Alarm)
                .MuteAudio()
                .AddText($"⌛ Timer Finished: {title}")
                .AddText("Time's up!")
                .AddButton(new AppNotificationButton("Dismiss").AddArgument("action", "dismiss").AddArgument("type", "timer").AddArgument("id", timerId.ToString()))
                .AddButton(new AppNotificationButton("Restart").AddArgument("action", "restart").AddArgument("type", "timer").AddArgument("id", timerId.ToString()))
                .AddButton(new AppNotificationButton("View in App").AddArgument("action", "view").AddArgument("type", "timer").AddArgument("id", timerId.ToString()))
                .BuildNotification();
            FlashAppWindow(true);
            AppNotificationManager.Default.Show(notification);
            AppLogger.Log("TOAST_SHOW", "Timer notification shown successfully.");
        }
        catch (Exception ex)
        {
            AppLogger.Log("TOAST_ERROR", $"Timer show error: {ex.Message}");
        }
    }

    public static void DismissItem(Guid id, string type)
    {
        AppLogger.Log("DISMISS_ITEM", $"DismissItem called: Type='{type}', Id='{id}'");

        bool noMoreRinging;
        lock (AudioLock)
        {
            _activeRingingItems.Remove(id);
            noMoreRinging = _activeRingingItems.Count == 0;
            AppLogger.Log("DISMISS_ITEM", $"Remaining ringing items: {_activeRingingItems.Count}");
            if (noMoreRinging)
            {
                StopAudioInternal();
            }
            else
            {
                EnsureAudioPlaying();
            }
        }
        if (noMoreRinging) FlashAppWindow(false);

        if (MainWindow.Current != null)
        {
            if (type == "alarm")
            {
                MainWindow.Current.AlarmEngine.DismissAlarm(id);
                var alarm = MainWindow.Current.AlarmEngine.GetAlarm(id);
                if (alarm != null) MainWindow.Current.AlarmRepository.SaveAlarm(alarm);
                AppLogger.Log("DISMISS_ITEM", $"AlarmEngine & AlarmRepository dismissed Id: {id}");
            }
            else if (type == "timer")
            {
                MainWindow.Current.CountdownEngine.DismissExpired(id);
                var timer = MainWindow.Current.CountdownEngine.GetTimer(id);
                if (timer != null) MainWindow.Current.TimerRepository.SaveTimer(timer, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                AppLogger.Log("DISMISS_ITEM", $"CountdownEngine & TimerRepository dismissed Id: {id}");
            }
            else if (type == "pipeline")
            {
                MainWindow.Current.PipelineEngine.ResetNode(id);
                var node = MainWindow.Current.PipelineEngine.GetNode(id);
                if (node != null) MainWindow.Current.PipelineRepository.SaveNode(node, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                AppLogger.Log("DISMISS_ITEM", $"PipelineEngine & PipelineRepository reset Id: {id}");
            }
        }
        else
        {
            AppLogger.Log("DISMISS_WARNING", "MainWindow.Current is null! Cannot dismiss in engine.");
        }

        OnItemDismissed?.Invoke(type, id);
        if (type == "alarm")
        {
            OnAlarmDismissed?.Invoke();
        }
    }

    public static void ClearRingingItem(Guid id)
    {
        bool noMoreRinging;
        lock (AudioLock)
        {
            _activeRingingItems.Remove(id);
            noMoreRinging = _activeRingingItems.Count == 0;
            if (noMoreRinging)
            {
                StopAudioInternal();
            }
            else
            {
                EnsureAudioPlaying();
            }
        }
        if (noMoreRinging) FlashAppWindow(false);
    }

    public static void RestartTimer(Guid timerId)
    {
        AppLogger.Log("RESTART_TIMER", $"RestartTimer called for Id: {timerId}");

        lock (AudioLock)
        {
            _activeRingingItems.Remove(timerId);
            if (_activeRingingItems.Count == 0)
            {
                StopAudioInternal();
            }
            else
            {
                EnsureAudioPlaying();
            }
        }

        if (MainWindow.Current != null)
        {
            MainWindow.Current.CountdownEngine.ResetTimer(timerId);
            MainWindow.Current.CountdownEngine.StartTimer(timerId);
            var timer = MainWindow.Current.CountdownEngine.GetTimer(timerId);
            if (timer != null) MainWindow.Current.TimerRepository.SaveTimer(timer, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            AppLogger.Log("RESTART_TIMER", $"CountdownEngine reset and started Id: {timerId}");
        }
        else
        {
            AppLogger.Log("RESTART_WARNING", "MainWindow.Current is null! Cannot restart in engine.");
        }

        OnItemDismissed?.Invoke("timer", timerId);
    }

    public static void StopAudio()
    {
        AppLogger.Log("AUDIO", "StopAudio called. Clearing all ringing items.");
        lock (AudioLock)
        {
            _activeRingingItems.Clear();
            StopAudioInternal();
        }
        FlashAppWindow(false);
        OnAlarmDismissed?.Invoke();
    }

    private static void StopAudioInternal()
    {
        try
        {
            if (_player != null)
            {
                _player.Pause();
                _player.Source = null;
                _player.Dispose();
                _player = null;
                _currentPlayingSound = null;
                AppLogger.Log("AUDIO", "MediaPlayer stopped and disposed.");
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("AUDIO_ERROR", $"StopAudioInternal: {ex.Message}");
        }
    }

    private static void EnsureAudioPlaying()
    {
        if (_activeRingingItems.Count == 0)
        {
            StopAudioInternal();
            return;
        }

        // Prefer the latest non-silent active item; avoid restarting if already playing that sound
        string? soundName = _activeRingingItems.Values
            .Select(v => v.SoundName)
            .LastOrDefault(s => !string.IsNullOrWhiteSpace(s) && !s.StartsWith("None", StringComparison.OrdinalIgnoreCase));

        if (soundName == null)
        {
            StopAudioInternal();
            return;
        }

        if (_player != null && string.Equals(_currentPlayingSound, soundName, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        PlayLoopingAudio(soundName);
    }

    public static void PlayLoopingAudio(string soundName)
    {
        if (string.IsNullOrWhiteSpace(soundName) || soundName.StartsWith("None", StringComparison.OrdinalIgnoreCase))
        {
            AppLogger.Log("AUDIO", "Alert tone set to None (Silent). Audio bypassed.");
            return;
        }
        try
        {
            StopAudioInternal();

            string safeName = Path.GetFileName(soundName);
            string soundsDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Sounds");
            string targetFile = Path.Combine(soundsDir, $"{safeName}.mp3");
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
                _currentPlayingSound = soundName;
                AppLogger.Log("AUDIO", $"MediaPlayer looping: {targetFile}");
            }
            else
            {
                AppLogger.Log("AUDIO_WARNING", $"Sound file not found: {targetFile}");
            }
        }
        catch (Exception ex)
        {
            AppLogger.Log("AUDIO_ERROR", $"PlayLoopingAudio: {ex.Message}");
        }
    }

    private static void Default_NotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args)
    {
        AppLogger.Log("TOAST_IN_PROCESS", $"NotificationInvoked fired in-process! Arg count: {args.Arguments.Count}");
        foreach (var kvp in args.Arguments)
        {
            AppLogger.Log("TOAST_IN_PROCESS", $"  Arg: '{kvp.Key}' = '{kvp.Value}'");
        }
        HandleNotificationPayload(args.Arguments);
    }

    public static void HandleNotificationPayload(IDictionary<string, string> arguments)
    {
        string action = arguments.TryGetValue("action", out var act) ? act : "view";
        string type = arguments.TryGetValue("type", out var t) ? t : "";
        string idStr = arguments.TryGetValue("id", out var i) ? i : "";
        Guid.TryParse(idStr, out Guid id);

        AppLogger.Log("PAYLOAD_HANDLER", $"Processing action='{action}', type='{type}', id='{id}'");

        if (action == "dismiss")
        {
            if (id != Guid.Empty)
            {
                DismissItem(id, type);
            }
            else
            {
                StopAudio();
            }
        }
        else if (action == "restart" && type == "timer" && id != Guid.Empty)
        {
            RestartTimer(id);
        }
        else // "view" or clicked toast body
        {
            // Only silence the specific alert clicked so other concurrently ringing items keep alerting.
            if (id != Guid.Empty)
            {
                ClearRingingItem(id);
            }
            else
            {
                StopAudio();
            }
            SingleInstanceLock.BringExistingInstanceToForeground();

            if (MainWindow.Current != null)
            {
                MainWindow.Current.DispatcherQueue.TryEnqueue(() =>
                {
                    AppLogger.Log("NAVIGATE", $"Navigating MainWindow to: {type}");
                    if (type == "timer")
                    {
                        MainWindow.Current.NavigateToTag("Timer");
                    }
                    else if (type == "alarm")
                    {
                        MainWindow.Current.NavigateToTag("Alarm");
                    }
                    else if (type == "pipeline")
                    {
                        MainWindow.Current.NavigateToTag("Pipelines");
                    }
                });
            }
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct FLASHWINFO
    {
        public uint cbSize;
        public IntPtr hwnd;
        public uint dwFlags;
        public uint uCount;
        public uint dwTimeout;
    }

    private const uint FLASHW_STOP = 0;
    private const uint FLASHW_ALL = 3;
    private const uint FLASHW_TIMERNOFG = 12;

    [DllImport("user32.dll")]
    private static extern bool FlashWindowEx(ref FLASHWINFO pwfi);

    public static void FlashAppWindow(bool flash)
    {
        try
        {
            var mainWin = MainWindow.Current;
            if (mainWin == null) return;

            var dq = mainWin.DispatcherQueue;
            if (dq != null && !dq.HasThreadAccess)
            {
                dq.TryEnqueue(() => FlashAppWindow(flash));
                return;
            }

            bool isEnabled = mainWin.SettingsRepository.GetIntSetting("FlashScreenOnAlert", 1) == 1;
            if (!isEnabled && flash) return;

            IntPtr hwnd = WinRT.Interop.WindowNative.GetWindowHandle(mainWin);
            if (hwnd == IntPtr.Zero) return;

            var fInfo = new FLASHWINFO
            {
                cbSize = (uint)Marshal.SizeOf<FLASHWINFO>(),
                hwnd = hwnd,
                dwFlags = flash ? (FLASHW_ALL | FLASHW_TIMERNOFG) : FLASHW_STOP,
                uCount = flash ? uint.MaxValue : 0,
                dwTimeout = 0
            };
            FlashWindowEx(ref fInfo);
        }
        catch { }
    }

}