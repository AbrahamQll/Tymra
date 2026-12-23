using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using Microsoft.Data.Sqlite;

namespace Tymra.UI;

public enum LogLevel
{
    Off = 0,
    Error = 1,
    Warning = 2,
    Info = 3,
    Debug = 4,
    Trace = 5
}

public static class AppLogger
{
    private static readonly object FileLock = new();
    private static readonly string LogFilePath;
    private static LogLevel _currentLevel = LogLevel.Debug;
    private static bool _isLevelLoaded;

    static AppLogger()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string appFolder = Path.Combine(localAppData, "Tymra");
        Directory.CreateDirectory(appFolder);
        LogFilePath = Path.Combine(appFolder, "tymra_diagnostics.log");
    }

    public static string FilePath => LogFilePath;

    public static LogLevel CurrentLevel
    {
        get
        {
            if (!_isLevelLoaded)
            {
                LoadLevelFromDatabase();
            }
            return _currentLevel;
        }
        set
        {
            _currentLevel = value;
            _isLevelLoaded = true;
        }
    }

    public static void LoadLevelFromDatabase()
    {
        try
        {
            string dbPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Tymra",
                "tymra.db"
            );

            if (File.Exists(dbPath))
            {
                using var conn = new SqliteConnection($"Data Source={dbPath};Mode=ReadOnly");
                conn.Open();
                using (var pragmaCmd = conn.CreateCommand())
                {
                    pragmaCmd.CommandText = "PRAGMA busy_timeout = 3000;";
                    pragmaCmd.ExecuteNonQuery();
                }
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "SELECT Value FROM AppSettings WHERE Key = 'DiagnosticLogLevel';";
                var result = cmd.ExecuteScalar()?.ToString();
                if (int.TryParse(result, out int lvl))
                {
                    _currentLevel = (LogLevel)Math.Clamp(lvl, 0, 5);
                }
            }
        }
        catch
        {
            _currentLevel = LogLevel.Debug;
        }
        finally
        {
            _isLevelLoaded = true;
        }
    }

    public static void ClearLog()
    {
        lock (FileLock)
        {
            try
            {
                if (File.Exists(LogFilePath))
                {
                    File.WriteAllText(LogFilePath, string.Empty, Encoding.UTF8);
                }
            }
            catch { }
        }
    }

    public static void Log(LogLevel level, string tag, string message)
    {
        if (CurrentLevel == LogLevel.Off || level > CurrentLevel) return;

        int pid = Environment.ProcessId;
        int tid = Environment.CurrentManagedThreadId;
        string timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff");
        string levelStr = level switch
        {
            LogLevel.Error => "ERR",
            LogLevel.Warning => "WRN",
            LogLevel.Info => "INF",
            LogLevel.Debug => "DBG",
            LogLevel.Trace => "TRC",
            _ => "LOG"
        };

        string logLine = $"[{timestamp}] [{levelStr}] [PID:{pid:D5}] [TID:{tid:D2}] [{tag}] {message}";

        Debug.WriteLine(logLine);

        lock (FileLock)
        {
            try
            {
                const long maxLogBytes = 5 * 1024 * 1024;
                if (File.Exists(LogFilePath) && new FileInfo(LogFilePath).Length > maxLogBytes)
                {
                    try
                    {
                        string backupPath = LogFilePath + ".old";
                        if (File.Exists(backupPath)) File.Delete(backupPath);
                        File.Move(LogFilePath, backupPath);
                    }
                    catch (IOException)
                    {
                        // Another process currently holds the log file; continue appending cleanly.
                    }
                }

                using var stream = new FileStream(LogFilePath, FileMode.Append, FileAccess.Write, FileShare.ReadWrite);
                using var writer = new StreamWriter(stream, Encoding.UTF8);
                writer.WriteLine(logLine);
                writer.Flush();
            }
            catch { }
        }
    }

    // Convenience Methods
    public static void LogError(string tag, string message) => Log(LogLevel.Error, tag, message);
    public static void LogWarning(string tag, string message) => Log(LogLevel.Warning, tag, message);
    public static void LogInfo(string tag, string message) => Log(LogLevel.Info, tag, message);
    public static void LogDebug(string tag, string message) => Log(LogLevel.Debug, tag, message);
    public static void LogTrace(string tag, string message) => Log(LogLevel.Trace, tag, message);

    // Compatibility overload
    public static void Log(string tag, string message) => Log(LogLevel.Info, tag, message);
}