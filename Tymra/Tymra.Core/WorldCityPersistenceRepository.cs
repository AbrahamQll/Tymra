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
            Mode = SqliteOpenMode.ReadWriteCreate
        };
        _connectionString = builder.ConnectionString;
    }

    public void SaveCity(Guid id, string cityName, string countryName, string countryCode, string timeZoneId, double latitude, double longitude, int sortOrder = 0)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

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
        cmd.Parameters.AddWithValue("@cityName", cityName ?? "");
        cmd.Parameters.AddWithValue("@countryName", countryName ?? "");
        cmd.Parameters.AddWithValue("@countryCode", countryCode ?? "");
        cmd.Parameters.AddWithValue("@timeZoneId", string.IsNullOrWhiteSpace(timeZoneId) ? "UTC" : timeZoneId);
        cmd.Parameters.AddWithValue("@latitude", double.IsFinite(latitude) ? latitude : 0.0);
        cmd.Parameters.AddWithValue("@longitude", double.IsFinite(longitude) ? longitude : 0.0);
        cmd.Parameters.AddWithValue("@sortOrder", sortOrder);

        cmd.ExecuteNonQuery();
    }

    public void DeleteCity(Guid id)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM PinnedWorldCities WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", id.ToString());

        cmd.ExecuteNonQuery();
    }

    public List<PersistedCityItem> LoadAllCities()
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        var list = new List<PersistedCityItem>();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, CityName, CountryName, CountryCode, TimeZoneId, Latitude, Longitude, SortOrder FROM PinnedWorldCities ORDER BY SortOrder ASC, CityName ASC, Id ASC;";
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            if (reader.IsDBNull(0) || !Guid.TryParse(reader.GetString(0), out Guid id))
            {
                continue;
            }

            string cityName = reader.IsDBNull(1) ? "" : reader.GetString(1);
            string countryName = reader.IsDBNull(2) ? "" : reader.GetString(2);
            string countryCode = reader.IsDBNull(3) ? "" : reader.GetString(3);
            string timeZoneId = reader.IsDBNull(4) ? "UTC" : reader.GetString(4);
            double lat = reader.GetDouble(5);
            double lon = reader.GetDouble(6);
            int sortOrder = reader.GetInt32(7);

            list.Add(new PersistedCityItem(
                Id: id,
                CityName: cityName,
                CountryName: countryName,
                CountryCode: countryCode,
                TimeZoneId: timeZoneId,
                Latitude: double.IsFinite(lat) ? lat : 0.0,
                Longitude: double.IsFinite(lon) ? lon : 0.0,
                SortOrder: sortOrder
            ));
        }

        return list;
    }
}
