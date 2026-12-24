using System;
using System.IO;
using System.Threading;
using Microsoft.Data.Sqlite;
using Tymra.Core;

namespace Tymra.Core.Tests;

internal sealed class TestDatabase : IDisposable
{
    private static readonly string RootTempDir = Path.Combine(Path.GetTempPath(), "TymraTests");

    public string DbPath { get; }
    public string ConnectionString { get; }

    private TestDatabase(string prefix, bool initialize)
    {
        Directory.CreateDirectory(RootTempDir);
        DbPath = Path.Combine(RootTempDir, $"{prefix}_{Guid.NewGuid():N}.db");
        ConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DbPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ConnectionString;

        if (initialize)
        {
            DatabaseInitializer.Initialize(DbPath);
        }
    }

    public static TestDatabase Create(string prefix = "test", bool initialize = true)
    {
        return new TestDatabase(prefix, initialize);
    }

    public void Dispose()
    {
        try
        {
            using var pooledConn = new SqliteConnection(ConnectionString);
            SqliteConnection.ClearPool(pooledConn);
        }
        catch { }

        try
        {
            using var simpleConn = new SqliteConnection($"Data Source={DbPath}");
            SqliteConnection.ClearPool(simpleConn);
        }
        catch { }

        TryDeleteFile(DbPath);
        TryDeleteFile(DbPath + "-wal");
        TryDeleteFile(DbPath + "-shm");
    }

    private static void TryDeleteFile(string path)
    {
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
                return;
            }
            catch (IOException) when (attempt < 4)
            {
                Thread.Sleep(15);
            }
            catch (UnauthorizedAccessException) when (attempt < 4)
            {
                Thread.Sleep(15);
            }
            catch
            {
                return;
            }
        }
    }
}

