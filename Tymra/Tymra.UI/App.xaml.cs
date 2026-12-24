using Microsoft.UI.Xaml;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Windows.AppLifecycle;
using Microsoft.Windows.AppNotifications;

namespace Tymra.UI
{
    public partial class App : Application
    {
        public static string DatabasePath => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Tymra",
            "tymra.db"
        );

        public App()
        {
            this.InitializeComponent();
            this.UnhandledException += App_UnhandledException;
        }

        private void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
        {
            AppLogger.LogError("UNHANDLED_EXCEPTION", $"Unhandled UI exception: {e.Message}\n{e.Exception}");
        }

        protected override async void OnLaunched(LaunchActivatedEventArgs args)
        {
            try
            {
                AppLogger.Log("APP_LAUNCH", "=================================================");
                AppLogger.Log("APP_LAUNCH", $"Process started. PID: {Environment.ProcessId}");

                var appArgs = AppInstance.GetCurrent().GetActivatedEventArgs();
                AppLogger.Log("APP_LAUNCH", $"Activation Kind: {appArgs.Kind}");

                // Extract arguments regardless of whether Windows sent AppNotification or ToastNotification
                var argsDict = ExtractNotificationArguments(appArgs);

                // 1. Single-Instance Management BEFORE initializing AppNotificationManager or handling toast actions,
                // so a secondary process never registers notifications or mutates the DB without notifying the main instance.
                var mainInstance = AppInstance.FindOrRegisterForKey("TymraMainInstance");
                AppLogger.Log("INSTANCE_CHECK", $"MainInstance.IsCurrent = {mainInstance.IsCurrent}");

                if (!mainInstance.IsCurrent)
                {
                    AppLogger.Log("REDIRECT", "Secondary process. Redirecting activation arguments to main instance...");
                    try
                    {
                        await mainInstance.RedirectActivationToAsync(appArgs);
                        AppLogger.Log("REDIRECT", "RedirectActivationToAsync completed successfully.");
                    }
                    catch (Exception ex)
                    {
                        AppLogger.LogError("REDIRECT_ERROR", $"Redirect failed: {ex.Message}");
                    }

                    Environment.Exit(0);
                    return;
                }

                // 2. If we ARE the main instance and were cold-booted by a toast action while CLOSED
                string? initialNavigationTag = null;
                if (argsDict.Count > 0)
                {
                    AppLogger.Log("COLD_TOAST", $"Cold-boot toast action detected! Arg count: {argsDict.Count}");
                    foreach (var kvp in argsDict)
                    {
                        AppLogger.Log("COLD_TOAST", $"  '{kvp.Key}' = '{kvp.Value}'");
                    }

                    string action = argsDict.TryGetValue("action", out var act) ? act : "view";
                    string type = argsDict.TryGetValue("type", out var t) ? t : "";
                    string idStr = argsDict.TryGetValue("id", out var i) ? i : "";
                    Guid.TryParse(idStr, out Guid id);

                    if (string.Equals(action, "dismiss", StringComparison.OrdinalIgnoreCase))
                    {
                        AppLogger.Log("COLD_DISMISS", $"Executing cold dismiss for type='{type}', id='{id}'");
                        DismissInDatabaseDirectly(type, id);
                        StickyAlarmService.StopAudio();
                        Environment.Exit(0);
                        return;
                    }
                    else if (string.Equals(action, "restart", StringComparison.OrdinalIgnoreCase) &&
                             string.Equals(type, "timer", StringComparison.OrdinalIgnoreCase) &&
                             id != Guid.Empty)
                    {
                        AppLogger.Log("COLD_RESTART", $"Executing cold restart for timer id='{id}'");
                        RestartTimerInDatabaseDirectly(id);
                        StickyAlarmService.StopAudio();
                        Environment.Exit(0);
                        return;
                    }

                    if (!string.Equals(action, "info", StringComparison.OrdinalIgnoreCase))
                    {
                        initialNavigationTag = type.ToLowerInvariant() switch
                        {
                            "timer" => "Timer",
                            "alarm" => "Alarm",
                            "pipeline" => "Pipelines",
                            _ => null
                        };
                        if (initialNavigationTag != null)
                        {
                            AppLogger.Log("COLD_VIEW", $"Setting initial navigation tag: {initialNavigationTag}");
                        }
                    }
                }

                // 3. Main instance setup — register notifications only for the surviving live main instance
                StickyAlarmService.Initialize();
                mainInstance.Activated += MainInstance_Activated;

                m_window = new MainWindow(initialNavigationTag);
                m_window.Activate();
                AppLogger.Log("MAIN_INSTANCE", "MainWindow activated.");
            }
            catch (Exception ex)
            {
                AppLogger.LogError("APP_LAUNCH_ERROR", $"Fatal error during OnLaunched: {ex}");
            }
        }

        private static void MainInstance_Activated(object? sender, AppActivationArguments e)
        {
            try
            {
                AppLogger.Log("REDIRECT_RECEIVED", $"Main instance received activation! Kind: {e.Kind}");

                var argsDict = ExtractNotificationArguments(e);
                if (argsDict.Count > 0)
                {
                    AppLogger.Log("REDIRECT_RECEIVED", $"Processing {argsDict.Count} toast arguments:");
                    foreach (var kvp in argsDict)
                    {
                        AppLogger.Log("REDIRECT_RECEIVED", $"  '{kvp.Key}' = '{kvp.Value}'");
                    }
                    StickyAlarmService.HandleNotificationPayload(argsDict);
                }
                else
                {
                    AppLogger.Log("REDIRECT_RECEIVED", "No notification arguments found. Bringing window to front.");
                    var mainWin = MainWindow.Current;
                    var dq = mainWin?.DispatcherQueue;
                    if (dq != null && !dq.HasThreadAccess)
                    {
                        dq.TryEnqueue(SingleInstanceLock.BringExistingInstanceToForeground);
                    }
                    else
                    {
                        SingleInstanceLock.BringExistingInstanceToForeground();
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.LogError("REDIRECT_ERROR", $"MainInstance_Activated failed: {ex}");
            }
        }

        private static IDictionary<string, string> ExtractNotificationArguments(AppActivationArguments appArgs)
        {
            var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                if (appArgs.Kind == ExtendedActivationKind.AppNotification)
                {
                    var notifArgs = (AppNotificationActivatedEventArgs)appArgs.Data;
                    foreach (var kvp in notifArgs.Arguments)
                    {
                        dict[kvp.Key] = kvp.Value;
                    }
                }
                else if (appArgs.Kind == ExtendedActivationKind.ToastNotification)
                {
                    var toastArgs = (Windows.ApplicationModel.Activation.ToastNotificationActivatedEventArgs)appArgs.Data;
                    ParseQueryString(toastArgs.Argument, dict);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Log("EXTRACT_ERROR", $"Failed to extract arguments: {ex.Message}");
            }

            return dict;
        }

        private static void ParseQueryString(string? rawArgs, Dictionary<string, string> dict)
        {
            if (string.IsNullOrWhiteSpace(rawArgs)) return;

            string[] pairs = rawArgs.Split('&', StringSplitOptions.RemoveEmptyEntries);
            foreach (var pair in pairs)
            {
                int idx = pair.IndexOf('=');
                if (idx > 0)
                {
                    string key = Uri.UnescapeDataString(pair.Substring(0, idx).Trim());
                    string val = Uri.UnescapeDataString(pair.Substring(idx + 1).Trim());
                    dict[key] = val;
                }
            }
        }

        private static void DismissInDatabaseDirectly(string type, Guid id)
        {
            if (id == Guid.Empty)
            {
                AppLogger.LogWarning("SQL_DIRECT", $"Ignoring cold dismiss with empty id for type='{type}'.");
                return;
            }

            try
            {
                Tymra.Core.DatabaseInitializer.Initialize(DatabasePath);
                using var conn = Tymra.Core.DatabaseInitializer.OpenConnection($"Data Source={DatabasePath}");
                int rows = 0;

                if (string.Equals(type, "timer", StringComparison.OrdinalIgnoreCase))
                {
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "UPDATE CountdownTimers SET RemainingDurationSeconds = InitialDurationSeconds, IsRunning = 0 WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@id", id.ToString());
                    rows = cmd.ExecuteNonQuery();
                }
                else if (string.Equals(type, "pipeline", StringComparison.OrdinalIgnoreCase))
                {
                    using var cmd = conn.CreateCommand();
                    cmd.CommandText = "UPDATE PipelineNodes SET Status = 0, RemainingDurationSeconds = TargetDurationSeconds, LastUpdatedUnix = @now WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@id", id.ToString());
                    cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    rows = cmd.ExecuteNonQuery();
                }
                else if (string.Equals(type, "alarm", StringComparison.OrdinalIgnoreCase))
                {
                    // Load alarm to properly disable one-time or advance recurring occurrence
                    var alarmRepo = new Tymra.Core.AlarmPersistenceRepository(DatabasePath);
                    var alarms = alarmRepo.LoadAllAlarms();
                    var target = alarms.Find(a => a.Id == id);
                    if (target != null)
                    {
                        var engine = new Tymra.Core.AlarmEngine();
                        engine.RestoreAlarm(target);
                        engine.DismissAlarm(id);
                        var updated = engine.GetAlarm(id);
                        if (updated != null)
                        {
                            alarmRepo.SaveAlarm(updated);
                            rows = 1;
                        }
                    }
                }
                else
                {
                    AppLogger.LogWarning("SQL_DIRECT", $"Ignoring cold dismiss with unrecognized type='{type}', id='{id}'.");
                    return;
                }
                AppLogger.Log("SQL_DIRECT", $"Dismiss executed for type='{type}'. Rows affected: {rows}");
            }
            catch (Exception ex)
            {
                AppLogger.LogError("SQL_ERROR", $"DismissInDatabaseDirectly failed: {ex.Message}");
            }
        }

        private static void RestartTimerInDatabaseDirectly(Guid id)
        {
            try
            {
                Tymra.Core.DatabaseInitializer.Initialize(DatabasePath);
                using var conn = Tymra.Core.DatabaseInitializer.OpenConnection($"Data Source={DatabasePath}");
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "UPDATE CountdownTimers SET RemainingDurationSeconds = InitialDurationSeconds, IsRunning = 1, StartTimestampUnix = @now WHERE Id = @id;";
                cmd.Parameters.AddWithValue("@id", id.ToString());
                cmd.Parameters.AddWithValue("@now", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                int rows = cmd.ExecuteNonQuery();
                AppLogger.Log("SQL_DIRECT", $"Restart executed. Rows affected: {rows}");
            }
            catch (Exception ex)
            {
                AppLogger.Log("SQL_ERROR", $"RestartTimerInDatabaseDirectly failed: {ex.Message}");
            }
        }

        private Window? m_window;
    }
}