using System;
using System.Linq;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class WorldCityPersistenceRepositoryTests
{
    [Fact]
    public void SaveLoadUpsertAndDelete_RoundTripsCitiesAndDeterministicSortOrder()
    {
        using var db = TestDatabase.Create("world_city");
        var repo = new WorldCityPersistenceRepository(db.DbPath);

        Guid tokyoId = Guid.NewGuid();
        Guid londonId = Guid.NewGuid();
        Guid berlinId = Guid.NewGuid();

        // Save out of order with a SortOrder tie between London and Berlin -> tie breaks alphabetically by CityName
        repo.SaveCity(tokyoId, "Tokyo", "Japan", "JP", "Asia/Tokyo", 35.6895, 139.6917, sortOrder: 2);
        repo.SaveCity(londonId, "London", "United Kingdom", "GB", "Europe/London", 51.5074, -0.1278, sortOrder: 1);
        repo.SaveCity(berlinId, "Berlin", "Germany", "DE", "Europe/Berlin", 52.5200, 13.4050, sortOrder: 1);

        var loaded = repo.LoadAllCities();
        Assert.Equal(3, loaded.Count);
        Assert.Equal("Berlin", loaded[0].CityName);
        Assert.Equal("London", loaded[1].CityName);
        Assert.Equal("Tokyo", loaded[2].CityName);

        Assert.Equal(35.6895, loaded[2].Latitude, precision: 4);
        Assert.Equal(139.6917, loaded[2].Longitude, precision: 4);
        Assert.Equal("Asia/Tokyo", loaded[2].TimeZoneId);

        // Upsert updates sort order & moves Tokyo first
        repo.SaveCity(tokyoId, "Tokyo", "Japan", "JP", "Asia/Tokyo", 35.6895, 139.6917, sortOrder: 0);
        loaded = repo.LoadAllCities();
        Assert.Equal("Tokyo", loaded[0].CityName);

        // Delete removes city
        repo.DeleteCity(londonId);
        loaded = repo.LoadAllCities();
        Assert.Equal(2, loaded.Count);
        Assert.DoesNotContain(loaded, c => c.Id == londonId);
    }

    [Fact]
    public void SaveCity_SanitizesNullsNonFiniteCoordinatesAndSkipsCorruptGuidRows()
    {
        using var db = TestDatabase.Create("world_city_guard");
        var repo = new WorldCityPersistenceRepository(db.DbPath);

        Guid id = Guid.NewGuid();
        repo.SaveCity(id, null!, null!, null!, "  ", double.NaN, double.PositiveInfinity, sortOrder: 0);

        // Insert a corrupt GUID row directly
        using (var conn = DatabaseInitializer.OpenConnection(db.ConnectionString))
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO PinnedWorldCities (Id, CityName, CountryName, CountryCode, TimeZoneId, Latitude, Longitude, SortOrder)
                VALUES ('bad-guid', 'Nowhere', '', '', 'UTC', 0, 0, 0);
                """;
            cmd.ExecuteNonQuery();
        }

        var loaded = repo.LoadAllCities();
        Assert.Single(loaded);
        var city = loaded[0];
        Assert.Equal(id, city.Id);
        Assert.Equal("", city.CityName);
        Assert.Equal("UTC", city.TimeZoneId);
        Assert.Equal(0.0, city.Latitude);
        Assert.Equal(0.0, city.Longitude);
    }
}

