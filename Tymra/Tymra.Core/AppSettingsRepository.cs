using System;
using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Tymra.Core;

public class AppSettingsRepository
{
    private readonly string _connectionString;

    public AppSettingsRepository(string dbPath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        };
        _connectionString = builder.ConnectionString;
    }

    public void SetSetting(string key, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO AppSettings (Key, Value)
            VALUES (@key, @value)
            ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value;
            """;

        cmd.Parameters.AddWithValue("@key", key);
        cmd.Parameters.AddWithValue("@value", value ?? "");

        cmd.ExecuteNonQuery();
    }

    public string GetSetting(string key, string defaultValue = "")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Value FROM AppSettings WHERE Key = @key;";
        cmd.Parameters.AddWithValue("@key", key);

        var result = cmd.ExecuteScalar();
        return (result != null && result != DBNull.Value) ? result.ToString() ?? defaultValue : defaultValue;
    }

    public int GetIntSetting(string key, int defaultValue = 0)
    {
        string val = GetSetting(key, defaultValue.ToString(CultureInfo.InvariantCulture));
        return int.TryParse(val, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) ? parsed : defaultValue;
    }

    public void SetIntSetting(string key, int value)
    {
        SetSetting(key, value.ToString(CultureInfo.InvariantCulture));
    }
}
