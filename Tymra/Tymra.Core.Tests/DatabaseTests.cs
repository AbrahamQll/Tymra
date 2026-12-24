using System;
using System.Collections.Generic;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class DatabaseTests
{
    [Fact]
    public void Initialize_CreatesAll12TablesIndexesWalAndForeignKeys()
    {
        using var db = TestDatabase.Create("schema", initialize: false);

        DatabaseInitializer.Initialize(db.DbPath);

        using var connection = DatabaseInitializer.OpenConnection(db.ConnectionString);

        // 1. Verify all 12 expected tables exist
        var tables = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var cmd = connection.CreateCommand())
        {
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%';";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                tables.Add(reader.GetString(0));
            }
        }

        string[] expectedTables =
        {
            "Clients",
            "Projects",
            "Tags",
            "TimeEntries",
            "StopwatchSessions",
            "StopwatchLaps",
            "PipelineNodes",
            "PipelineConnections",
            "CountdownTimers",
            "AppSettings",
            "Alarms",
            "PinnedWorldCities"
        };

        Assert.Equal(12, expectedTables.Length);
        foreach (string expected in expectedTables)
        {
            Assert.Contains(expected, tables);
        }

        // 2. Verify WAL journal mode
        using (var walCmd = connection.CreateCommand())
        {
            walCmd.CommandText = "PRAGMA journal_mode;";
            string? mode = walCmd.ExecuteScalar()?.ToString();
            Assert.Equal("wal", mode, ignoreCase: true);
        }

        // 3. Verify foreign keys enabled via OpenConnection
        using (var fkCmd = connection.CreateCommand())
        {
            fkCmd.CommandText = "PRAGMA foreign_keys;";
            long fkEnabled = (long)fkCmd.ExecuteScalar()!;
            Assert.Equal(1, fkEnabled);
        }

        // 4. Verify indexes
        var indexes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var idxCmd = connection.CreateCommand())
        {
            idxCmd.CommandText = "SELECT name FROM sqlite_master WHERE type='index' AND name NOT LIKE 'sqlite_%';";
            using var reader = idxCmd.ExecuteReader();
            while (reader.Read())
            {
                indexes.Add(reader.GetString(0));
            }
        }

        Assert.Contains("IX_TimeEntries_StartTimestampUnix", indexes);
        Assert.Contains("IX_TimeEntries_EndTimestampUnix", indexes);
        Assert.Contains("IX_TimeEntries_ProjectId", indexes);
        Assert.Contains("IX_StopwatchLaps_SessionId", indexes);
    }

    [Fact]
    public void Initialize_CalledTwice_IsIdempotentAndPreservesExistingData()
    {
        using var db = TestDatabase.Create("idempotent");
        var settings = new AppSettingsRepository(db.DbPath);
        settings.SetSetting("Theme", "OledDark");

        // Re-running Initialize must not throw or clear existing rows
        DatabaseInitializer.Initialize(db.DbPath);

        Assert.Equal("OledDark", settings.GetSetting("Theme"));
    }
}