using System;
using System.Collections.Generic;
using Microsoft.Data.Sqlite;

namespace Tymra.Core;

public record PersistedCityItem(
    Guid Id,
    string CityName,
    string CountryName,
    string CountryCode,
    string TimeZoneId,
    double Latitude,
    double Longitude,
    int SortOrder
);

public class WorldCityPersistenceRepository
{
    private readonly string _connectionString;

    public WorldCityPersistenceRepository(string dbPath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWrite
        };
        _connectionString = builder.ConnectionString;
    }

    public void SaveCity(Guid id, string cityName, string countryName, string countryCode, string timeZoneId, double latitude, double longitude, int sortOrder = 0)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO PinnedWorldCities (Id, CityName, CountryName, CountryCode, TimeZoneId, Latitude, Longitude, SortOrder)
            VALUES (@id, @cityName, @countryName, @countryCode, @timeZoneId, @latitude, @longitude, @sortOrder)
            ON CONFLICT(Id) DO UPDATE SET
                CityName = excluded.CityName,
                CountryName = excluded.CountryName,
                CountryCode = excluded.CountryCode,
                TimeZoneId = excluded.TimeZoneId,
                Latitude = excluded.Latitude,
                Longitude = excluded.Longitude,
                SortOrder = excluded.SortOrder;
            """;

        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.Parameters.AddWithValue("@cityName", cityName);
        cmd.Parameters.AddWithValue("@countryName", countryName);
        cmd.Parameters.AddWithValue("@countryCode", countryCode);
        cmd.Parameters.AddWithValue("@timeZoneId", timeZoneId);
        cmd.Parameters.AddWithValue("@latitude", latitude);
        cmd.Parameters.AddWithValue("@longitude", longitude);
        cmd.Parameters.AddWithValue("@sortOrder", sortOrder);

        cmd.ExecuteNonQuery();
    }

    public void DeleteCity(Guid id)
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM PinnedWorldCities WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", id.ToString());

        cmd.ExecuteNonQuery();
    }

    public List<PersistedCityItem> LoadAllCities()
    {
        using var connection = new SqliteConnection(_connectionString);
        connection.Open();

        var list = new List<PersistedCityItem>();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, CityName, CountryName, CountryCode, TimeZoneId, Latitude, Longitude, SortOrder FROM PinnedWorldCities ORDER BY SortOrder ASC;";
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            Guid id = Guid.Parse(reader.GetString(0));
            string cityName = reader.GetString(1);
            string countryName = reader.GetString(2);
            string countryCode = reader.GetString(3);
            string timeZoneId = reader.GetString(4);
            double lat = reader.GetDouble(5);
            double lon = reader.GetDouble(6);
            int sortOrder = reader.GetInt32(7);

            list.Add(new PersistedCityItem(
                Id: id,
                CityName: cityName,
                CountryName: countryName,
                CountryCode: countryCode,
                TimeZoneId: timeZoneId,
                Latitude: lat,
                Longitude: lon,
                SortOrder: sortOrder
            ));
        }

        return list;
    }
}