using System;
using Microsoft.Data.Sqlite;

namespace Tymra.Core;

public static class DatabaseInitializer
{
    public static void Initialize(string dbPath)
    {
        var connectionStringBuilder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        };

        using var connection = new SqliteConnection(connectionStringBuilder.ConnectionString);
        connection.Open();

        using (var pragmaCmd = connection.CreateCommand())
        {
            pragmaCmd.CommandText = "PRAGMA busy_timeout = 5000; PRAGMA journal_mode = WAL; PRAGMA foreign_keys = ON;";
            pragmaCmd.ExecuteNonQuery();
        }

        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = """
                CREATE TABLE IF NOT EXISTS Clients (
                    Id TEXT PRIMARY KEY,
                    Name TEXT NOT NULL,
                    CurrencySymbol TEXT NOT NULL DEFAULT '$',
                    DefaultHourlyRate REAL NOT NULL DEFAULT 0.0,
                    CreatedAtUnix INTEGER NOT NULL
                );

                CREATE TABLE IF NOT EXISTS Projects (
                    Id TEXT PRIMARY KEY,
                    Name TEXT NOT NULL,
                    ClientId TEXT NULL,
                    ClientName TEXT NOT NULL DEFAULT '',
                    ColorHex TEXT NOT NULL DEFAULT '#0078D4',
                    HourlyRate REAL NOT NULL DEFAULT 0.0,
                    IsBillable INTEGER NOT NULL DEFAULT 1,
                    CreatedAtUnix INTEGER NOT NULL,
                    FOREIGN KEY(ClientId) REFERENCES Clients(Id) ON DELETE SET NULL
                );

                CREATE TABLE IF NOT EXISTS Tags (
                    Id TEXT PRIMARY KEY,
                    Name TEXT NOT NULL UNIQUE,
                    ColorHex TEXT NOT NULL DEFAULT '#888888'
                );

                CREATE TABLE IF NOT EXISTS TimeEntries (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    ProjectId TEXT NULL,
                    ProjectName TEXT NOT NULL,
                    TaskName TEXT NOT NULL,
                    StartTimestampUnix INTEGER NOT NULL,
                    EndTimestampUnix INTEGER NULL,
                    HourlyRate REAL NOT NULL DEFAULT 0.0,
                    IsBillable INTEGER NOT NULL DEFAULT 0,
                    Tags TEXT NOT NULL DEFAULT '',
                    SourceApp TEXT NOT NULL DEFAULT '',
                    FOREIGN KEY(ProjectId) REFERENCES Projects(Id) ON DELETE SET NULL
                );

                CREATE TABLE IF NOT EXISTS StopwatchSessions (
                    Id TEXT PRIMARY KEY,
                    Name TEXT NOT NULL,
                    StartTimestampUnix INTEGER NOT NULL,
                    AccumulatedSeconds REAL NOT NULL DEFAULT 0.0,
                    IsRunning INTEGER NOT NULL DEFAULT 0,
                    MetadataJson TEXT NOT NULL DEFAULT '{}',
                    AlertRulesJson TEXT NOT NULL DEFAULT '[]'
                );

                CREATE TABLE IF NOT EXISTS StopwatchLaps (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    SessionId TEXT NOT NULL,
                    LapNumber INTEGER NOT NULL,
                    LapDurationSeconds REAL NOT NULL,
                    TotalDurationSeconds REAL NOT NULL,
                    IsFastest INTEGER NOT NULL DEFAULT 0,
                    IsSlowest INTEGER NOT NULL DEFAULT 0,
                    FOREIGN KEY(SessionId) REFERENCES StopwatchSessions(Id) ON DELETE CASCADE
                );

                CREATE TABLE IF NOT EXISTS PipelineNodes (
                    Id TEXT PRIMARY KEY,
                    Title TEXT NOT NULL,
                    TargetDurationSeconds REAL NOT NULL,
                    RemainingDurationSeconds REAL NOT NULL,
                    Status INTEGER NOT NULL DEFAULT 0,
                    PositionX REAL NOT NULL DEFAULT 100,
                    PositionY REAL NOT NULL DEFAULT 100,
                    ExecutablePath TEXT NOT NULL DEFAULT '',
                    ExecutableArgs TEXT NOT NULL DEFAULT '',
                    LastUpdatedUnix INTEGER NOT NULL DEFAULT 0,
                    SoundName TEXT NOT NULL DEFAULT 'Alert_01',
                    TriggerMode INTEGER NOT NULL DEFAULT 0
                );

                CREATE TABLE IF NOT EXISTS PipelineConnections (
                    SourceNodeId TEXT NOT NULL,
                    TargetNodeId TEXT NOT NULL,
                    PRIMARY KEY(SourceNodeId, TargetNodeId),
                    FOREIGN KEY(SourceNodeId) REFERENCES PipelineNodes(Id) ON DELETE CASCADE,
                    FOREIGN KEY(TargetNodeId) REFERENCES PipelineNodes(Id) ON DELETE CASCADE
                );

                CREATE TABLE IF NOT EXISTS CountdownTimers (
                    Id TEXT PRIMARY KEY,
                    Title TEXT NOT NULL,
                    InitialDurationSeconds REAL NOT NULL,
                    RemainingDurationSeconds REAL NOT NULL,
                    StartTimestampUnix INTEGER NOT NULL,
                    IsRunning INTEGER NOT NULL DEFAULT 0,
                    SoundName TEXT NOT NULL DEFAULT 'Alert_01'
                );

                CREATE TABLE IF NOT EXISTS AppSettings (
                    Key TEXT PRIMARY KEY,
                    Value TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS Alarms (
                    Id TEXT PRIMARY KEY,
                    Title TEXT NOT NULL,
                    TimeOfDayTicks INTEGER NOT NULL,
                    Days INTEGER NOT NULL DEFAULT 0,
                    SoundName TEXT NOT NULL DEFAULT 'Alert_01',
                    IsEnabled INTEGER NOT NULL DEFAULT 1,
                    SnoozeMinutes INTEGER NOT NULL DEFAULT 10,
                    TimeZoneId TEXT NOT NULL DEFAULT '',
                    TimeZoneLabel TEXT NOT NULL DEFAULT ''
                );

                CREATE TABLE IF NOT EXISTS PinnedWorldCities (
                    Id TEXT PRIMARY KEY,
                    CityName TEXT NOT NULL,
                    CountryName TEXT NOT NULL,
                    CountryCode TEXT NOT NULL,
                    TimeZoneId TEXT NOT NULL,
                    Latitude REAL NOT NULL,
                    Longitude REAL NOT NULL,
                    SortOrder INTEGER NOT NULL DEFAULT 0
                );
                """;
            cmd.ExecuteNonQuery();
        }

        // Schema migrations for existing databases
        TryAddColumn(connection, "Alarms", "TargetOccurrenceUnix", "INTEGER NULL");
        TryAddColumn(connection, "Alarms", "TimeZoneId", "TEXT NOT NULL DEFAULT ''");
        TryAddColumn(connection, "Alarms", "TimeZoneLabel", "TEXT NOT NULL DEFAULT ''");
        TryAddColumn(connection, "TimeEntries", "ProjectId", "TEXT NULL");
        TryAddColumn(connection, "TimeEntries", "Tags", "TEXT NOT NULL DEFAULT ''");
        TryAddColumn(connection, "TimeEntries", "SourceApp", "TEXT NOT NULL DEFAULT ''");
        TryAddColumn(connection, "PipelineNodes", "LastUpdatedUnix", "INTEGER NOT NULL DEFAULT 0");
        TryAddColumn(connection, "PipelineNodes", "SoundName", "TEXT NOT NULL DEFAULT 'Alert_01'");
        TryAddColumn(connection, "PipelineNodes", "TriggerMode", "INTEGER NOT NULL DEFAULT 0");
        TryAddColumn(connection, "StopwatchSessions", "MetadataJson", "TEXT NOT NULL DEFAULT '{}'");
        TryAddColumn(connection, "StopwatchSessions", "AlertRulesJson", "TEXT NOT NULL DEFAULT '[]'");

        // Backfill NULLs on previously migrated columns, clean up orphaned ProjectIds, and ensure query indexes
        using (var postCmd = connection.CreateCommand())
        {
            postCmd.CommandText = """
                UPDATE Alarms SET TimeZoneId = '' WHERE TimeZoneId IS NULL;
                UPDATE Alarms SET TimeZoneLabel = '' WHERE TimeZoneLabel IS NULL;
                UPDATE PipelineNodes SET LastUpdatedUnix = 0 WHERE LastUpdatedUnix IS NULL;
                UPDATE PipelineNodes SET SoundName = 'Alert_01' WHERE SoundName IS NULL;
                UPDATE PipelineNodes SET TriggerMode = 0 WHERE TriggerMode IS NULL;
                UPDATE StopwatchSessions SET MetadataJson = '{}' WHERE MetadataJson IS NULL;
                UPDATE StopwatchSessions SET AlertRulesJson = '[]' WHERE AlertRulesJson IS NULL;
                UPDATE TimeEntries SET ProjectId = NULL WHERE ProjectId IS NOT NULL AND ProjectId NOT IN (SELECT Id FROM Projects);

                CREATE INDEX IF NOT EXISTS IX_TimeEntries_StartTimestampUnix ON TimeEntries(StartTimestampUnix);
                CREATE INDEX IF NOT EXISTS IX_TimeEntries_EndTimestampUnix ON TimeEntries(EndTimestampUnix);
                CREATE INDEX IF NOT EXISTS IX_TimeEntries_ProjectId ON TimeEntries(ProjectId);
                CREATE INDEX IF NOT EXISTS IX_StopwatchLaps_SessionId ON StopwatchLaps(SessionId);
                """;
            postCmd.ExecuteNonQuery();
        }
    }

    public static SqliteConnection OpenConnection(string connectionString)
    {
        var connection = new SqliteConnection(connectionString);
        try
        {
            connection.Open();
            using var pragmaCmd = connection.CreateCommand();
            pragmaCmd.CommandText = "PRAGMA busy_timeout = 5000; PRAGMA foreign_keys = ON;";
            pragmaCmd.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private static void TryAddColumn(SqliteConnection connection, string table, string column, string definition)
    {
        using (var checkCmd = connection.CreateCommand())
        {
            checkCmd.CommandText = $"PRAGMA table_info({table});";
            using var reader = checkCmd.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }
        }

        try
        {
            using var cmd = connection.CreateCommand();
            cmd.CommandText = $"ALTER TABLE {table} ADD COLUMN {column} {definition};";
            cmd.ExecuteNonQuery();
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == 1 &&
            ex.Message.Contains("duplicate column name", StringComparison.OrdinalIgnoreCase))
        {
            // Another concurrent process added the column between PRAGMA table_info and ALTER TABLE.
        }
    }
}
