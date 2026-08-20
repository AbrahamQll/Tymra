using System;
using System.IO;
using Microsoft.Data.Sqlite;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class DatabaseTests
{
    [Fact]
    public void Initialize_CreatesDatabaseAndSchemaSuccessfully()
    {
        string dbName = $"test_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);

            using var connection = new SqliteConnection($"Data Source={dbName}");
            connection.Open();

            using var cmd = connection.CreateCommand();
            cmd.CommandText = "SELECT name FROM sqlite_master WHERE type='table' AND name='TimeEntries';";
            var result = cmd.ExecuteScalar() as string;

            Assert.Equal("TimeEntries", result);
        }
        finally
        {
            if (File.Exists(dbName))
            {
                SqliteConnection.ClearAllPools();
                File.Delete(dbName);
            }
        }
    }
}