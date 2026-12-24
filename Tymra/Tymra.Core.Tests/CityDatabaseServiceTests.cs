using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class CityDatabaseServiceTests
{
    private static string InvokeGuessTimeZone(string countryCode, double lat, double lon)
    {
        var method = typeof(CityDatabaseService).GetMethod("GuessTimeZoneFromCoords", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        return (string)method!.Invoke(null, new object[] { countryCode, lat, lon })!;
    }

    private static bool InvokeLoader(string methodName, string filePath, List<CityRecord> target, out string? error)
    {
        var method = typeof(CityDatabaseService).GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);
        object?[] args = { filePath, target, null };
        bool ok = (bool)method!.Invoke(null, args)!;
        error = (string?)args[2];
        return ok;
    }

    [Fact]
    public async Task InitializeAsync_LoadsFallbackCitiesAndSupportsSearchAndConcurrentAccess()
    {
        var service = new CityDatabaseService();
        Assert.False(service.IsLoaded);

        // Concurrent InitializeAsync calls must be thread-safe and idempotent
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => service.InitializeAsync()));

        Assert.True(service.IsLoaded);
        Assert.True(service.LoadedCount >= 12);

        // Prefix match prioritized
        var tokyoResults = service.SearchCities("Tok");
        Assert.NotEmpty(tokyoResults);
        Assert.Equal("Tokyo", tokyoResults[0].CityName);

        // Country substring match
        var japanResults = service.SearchCities("Japan");
        Assert.Contains(japanResults, c => c.CityName == "Tokyo");

        // Edge cases
        Assert.Empty(service.SearchCities(""));
        Assert.Empty(service.SearchCities("   "));
        Assert.Empty(service.SearchCities("London", maxResults: 0));

        // Concurrent searches must not throw or corrupt state
        var searchTasks = Enumerable.Range(0, 16)
            .Select(i => Task.Run(() => service.SearchCities(i % 2 == 0 ? "Lon" : "Par", maxResults: 5)));
        var allResults = await Task.WhenAll(searchTasks);
        Assert.All(allResults, r => Assert.NotEmpty(r));
    }

    [Fact]
    public void GeoNamesLoader_ParsesValidRowsAndFiltersInvalidCoordinates()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"geonames_test_{Guid.NewGuid():N}.txt");
        try
        {
            // GeoNames columns: 1=Name, 4=Lat, 5=Lon, 8=CountryCode, 14=Population, 17=Timezone (18+ columns)
            string validRow = "1\tZurich\tZurich\t\t47.3769\t8.5417\tP\tPPLA\tCH\t\t\t\t\t\t421878\t\t\tEurope/Zurich\t2026-01-01";
            string decimalPopRow = "2\tGeneva\tGeneva\t\t46.2044\t6.1432\tP\tPPLA\tCH\t\t\t\t\t\t203856.0\t\t\tEurope/Zurich\t2026-01-01";
            string nanCoordRow = "3\tBadNaN\tBadNaN\t\tNaN\t8.5\tP\tPPLA\tCH\t\t\t\t\t\t1000\t\t\tEurope/Zurich\t2026-01-01";
            string infCoordRow = "4\tBadInf\tBadInf\t\t47.0\tInfinity\tP\tPPLA\tCH\t\t\t\t\t\t1000\t\t\tEurope/Zurich\t2026-01-01";
            string outOfBoundsRow = "5\tBadLat\tBadLat\t\t95.0\t8.5\tP\tPPLA\tCH\t\t\t\t\t\t1000\t\t\tEurope/Zurich\t2026-01-01";

            File.WriteAllLines(tempFile, new[] { validRow, decimalPopRow, nanCoordRow, infCoordRow, outOfBoundsRow });

            var loaded = new List<CityRecord>();
            bool ok = InvokeLoader("TryLoadFromGeoNames", tempFile, loaded, out string? error);

            Assert.True(ok);
            Assert.Null(error);
            Assert.Equal(2, loaded.Count);

            var zurich = loaded.Single(c => c.CityName == "Zurich");
            Assert.Equal(421878, zurich.Population);
            Assert.Equal("Europe/Zurich", zurich.TimeZoneId);

            var geneva = loaded.Single(c => c.CityName == "Geneva");
            Assert.Equal(203856, geneva.Population);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public void SimpleMapsLoader_ParsesDecimalPopulationQuotedFieldsAndFiltersInvalidCoords()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"simplemaps_test_{Guid.NewGuid():N}.csv");
        try
        {
            // SimpleMaps columns: 0=city, 1=city_ascii, 2=lat, 3=lng, 4=country, 5=iso2, 6=iso3, 7=admin, 8=capital, 9=population
            string header = "\"city\",\"city_ascii\",\"lat\",\"lng\",\"country\",\"iso2\",\"iso3\",\"admin_name\",\"capital\",\"population\"";
            string tokyo = "\"Tokyo\",\"Tokyo\",\"35.6897\",\"139.6922\",\"Japan\",\"JP\",\"JPN\",\"Tōkyō\",\"primary\",\"37400000.0\"";
            string quotedCity = "\"Washington, D.C.\",\"Washington, D.C.\",\"38.9047\",\"-77.0163\",\"United States\",\"US\",\"USA\",\"DC\",\"primary\",\"5379184.0\"";
            string invalidLat = "\"Broken\",\"Broken\",\"NaN\",\"-77.0\",\"United States\",\"US\",\"USA\",\"DC\",\"\",\"1000.0\"";
            string invalidLon = "\"Broken2\",\"Broken2\",\"38.9\",\"250.0\",\"United States\",\"US\",\"USA\",\"DC\",\"\",\"1000.0\"";

            File.WriteAllLines(tempFile, new[] { header, tokyo, quotedCity, invalidLat, invalidLon });

            var loaded = new List<CityRecord>();
            bool ok = InvokeLoader("TryLoadFromSimpleMaps", tempFile, loaded, out string? error);

            Assert.True(ok);
            Assert.Null(error);
            Assert.Equal(2, loaded.Count);

            var t = loaded.Single(c => c.CityName == "Tokyo");
            Assert.Equal(37400000L, t.Population);
            Assert.Equal("Asia/Tokyo", t.TimeZoneId);

            var dc = loaded.Single(c => c.CityName == "Washington, D.C.");
            Assert.Equal(5379184L, dc.Population);
            Assert.Equal("America/New_York", dc.TimeZoneId);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Theory]
    [InlineData("US", 21.3069, -157.8583, "Pacific/Honolulu")]
    [InlineData("US", 61.2181, -149.9003, "America/Anchorage")]
    [InlineData("US", 34.0522, -118.2437, "America/Los_Angeles")]
    [InlineData("US", 39.7392, -104.9903, "America/Denver")]
    [InlineData("US", 41.8781, -87.6298, "America/Chicago")]
    [InlineData("US", 40.7128, -74.0060, "America/New_York")]
    [InlineData("AU", -33.8688, 151.2093, "Australia/Sydney")]
    [InlineData("AU", -34.9285, 138.6007, "Australia/Adelaide")]
    [InlineData("AU", -31.9505, 115.8605, "Australia/Perth")]
    [InlineData("ES", 28.1235, -15.4363, "Atlantic/Canary")]
    [InlineData("ES", 40.4168, -3.7038, "Europe/Madrid")]
    [InlineData("GB", 51.5074, -0.1278, "Europe/London")]
    [InlineData("ZZ", 10.0, 135.0, "Asia/Tokyo")] // Unknown country falls back to longitude-based zone (+9h), not hardcoded UTC
    public void GuessTimeZoneFromCoords_ResolvesRegionalAndLongitudeFallbackZones(string countryCode, double lat, double lon, string expectedTz)
    {
        string actual = InvokeGuessTimeZone(countryCode, lat, lon);
        Assert.Equal(expectedTz, actual);
    }
}

