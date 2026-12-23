using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace Tymra.Core;

public record CityRecord(
    string CityName,
    string CountryName,
    string CountryCode,
    string TimeZoneId,
    double Latitude,
    double Longitude,
    long Population
);

public class CityDatabaseService
{
    private readonly List<CityRecord> _cities = new();
    private readonly object _lock = new();
    private bool _isLoaded;
    private static readonly ConcurrentDictionary<string, string> _countryNameCache = new(StringComparer.OrdinalIgnoreCase);

    private static string GetCountryName(string code)
    {
        return _countryNameCache.GetOrAdd(code, static c =>
        {
            try { return new RegionInfo(c).EnglishName; } catch { return c; }
        });
    }

    public bool IsLoaded => _isLoaded;
    public int LoadedCount => _cities.Count;
    public string? LastLoadError { get; private set; }

    public async Task InitializeAsync()
    {
        if (_isLoaded) return;

        await Task.Run(() =>
        {
            lock (_lock)
            {
                if (_isLoaded) return;

                string baseDir = AppContext.BaseDirectory;
                string geoNamesPath = Path.Combine(baseDir, "Assets", "Data", "cities1000.txt");
                string simpleMapsPath = Path.Combine(baseDir, "Assets", "Data", "worldcities.csv");

                if (File.Exists(geoNamesPath))
                {
                    LoadFromGeoNames(geoNamesPath);
                }
                else if (File.Exists(simpleMapsPath))
                {
                    LoadFromSimpleMaps(simpleMapsPath);
                }

                // Fallback to top world capitals if data files are missing or incomplete
                if (_cities.Count == 0)
                {
                    LoadFallbackCities();
                }

                _cities.Sort((a, b) => b.Population.CompareTo(a.Population));

                _isLoaded = true;
            }
        });
    }

    public IReadOnlyList<CityRecord> SearchCities(string query, int maxResults = 12)
    {
        if (string.IsNullOrWhiteSpace(query)) return Array.Empty<CityRecord>();

        string cleanQuery = query.Trim().ToLowerInvariant();

        lock (_lock)
        {
            // Prioritize cities starting with the query, ordered by population
            var startsWithMatches = _cities
                .Where(c => c.CityName.StartsWith(cleanQuery, StringComparison.OrdinalIgnoreCase))
                .Take(maxResults)
                .ToList();

            if (startsWithMatches.Count >= maxResults)
            {
                return startsWithMatches;
            }

            // Secondary substring matches
            var containsMatches = _cities
                .Where(c => !c.CityName.StartsWith(cleanQuery, StringComparison.OrdinalIgnoreCase) &&
                           (c.CityName.Contains(cleanQuery, StringComparison.OrdinalIgnoreCase) ||
                            c.CountryName.Contains(cleanQuery, StringComparison.OrdinalIgnoreCase)))
                .Take(maxResults - startsWithMatches.Count);

            return startsWithMatches.Concat(containsMatches).ToList();
        }
    }

    private void LoadFromGeoNames(string filePath)
    {
        try
        {
            using var reader = new StreamReader(filePath, System.Text.Encoding.UTF8);
            string? line;

            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] parts = line.Split('\t');

                // GeoNames Schema: 1=Name, 4=Lat, 5=Lon, 8=CountryCode, 14=Population, 17=Timezone
                if (parts.Length >= 18)
                {
                    string name = parts[1].Trim();
                    if (double.TryParse(parts[4], NumberStyles.Any, CultureInfo.InvariantCulture, out double lat) &&
                        double.TryParse(parts[5], NumberStyles.Any, CultureInfo.InvariantCulture, out double lon))
                    {
                        string countryCode = parts[8].Trim().ToUpperInvariant();
                        long.TryParse(parts[14], out long pop);
                        string tz = parts[17].Trim();

                        if (!string.IsNullOrEmpty(tz))
                        {
                            _cities.Add(new CityRecord(name, GetCountryName(countryCode), countryCode, tz, lat, lon, pop));
                        }
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LastLoadError = $"GeoNames load error: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[GeoNames Load Error] {ex.Message}");
        }
    }

    private void LoadFromSimpleMaps(string filePath)
    {
        try
        {
            using var reader = new StreamReader(filePath, System.Text.Encoding.UTF8);
            string? line = reader.ReadLine(); // Skip header

            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var parts = ParseCsvLine(line);

                // SimpleMaps Schema: 0=city, 2=lat, 3=lng, 4=country, 5=iso2, 9=population
                if (parts.Count >= 6)
                {
                    string name = parts[0];
                    if (double.TryParse(parts[2], NumberStyles.Any, CultureInfo.InvariantCulture, out double lat) &&
                        double.TryParse(parts[3], NumberStyles.Any, CultureInfo.InvariantCulture, out double lon))
                    {
                        string countryName = parts[4];
                        string countryCode = parts[5].ToUpperInvariant();
                        long pop = 0;
                        if (parts.Count > 9) long.TryParse(parts[9], out pop);

                        string tz = GuessTimeZoneFromCoords(countryCode, lon);

                        _cities.Add(new CityRecord(name, countryName, countryCode, tz, lat, lon, pop));
                    }
                }
            }
        }
        catch (Exception ex)
        {
            LastLoadError = $"SimpleMaps load error: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[SimpleMaps Load Error] {ex.Message}");
        }
    }

    private static List<string> ParseCsvLine(string line)
    {
        var result = new List<string>();
        bool inQuotes = false;
        var cur = new System.Text.StringBuilder();

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '"')
            {
                if (inQuotes && i + 1 < line.Length && line[i + 1] == '"')
                {
                    cur.Append('"');
                    i++;
                }
                else
                {
                    inQuotes = !inQuotes;
                }
            }
            else if (c == ',' && !inQuotes)
            {
                result.Add(cur.ToString().Trim());
                cur.Clear();
            }
            else
            {
                cur.Append(c);
            }
        }
        result.Add(cur.ToString().Trim());
        return result;
    }

    private static string GuessTimeZoneFromCoords(string countryCode, double lon)
    {
        return countryCode switch
        {
            "US" => lon < -114 ? "America/Los_Angeles" : lon < -102 ? "America/Denver" : lon < -85 ? "America/Chicago" : "America/New_York",
            "GB" => "Europe/London",
            "JP" => "Asia/Tokyo",
            "AE" => "Asia/Dubai",
            "DE" or "FR" or "IT" or "ES" or "NL" => "Europe/Berlin",
            "AU" => lon > 140 ? "Australia/Sydney" : "Australia/Perth",
            "IN" => "Asia/Kolkata",
            "CN" => "Asia/Shanghai",
            "BR" => "America/Sao_Paulo",
            _ => "UTC"
        };
    }

    private void LoadFallbackCities()
    {
        _cities.AddRange(new[]
        {
            new CityRecord("Tokyo", "Japan", "JP", "Asia/Tokyo", 35.6895, 139.6917, 37400000),
            new CityRecord("London", "United Kingdom", "GB", "Europe/London", 51.5074, -0.1278, 9000000),
            new CityRecord("New York", "United States", "US", "America/New_York", 40.7128, -74.0060, 8800000),
            new CityRecord("Dubai", "United Arab Emirates", "AE", "Asia/Dubai", 25.2048, 55.2708, 3300000),
            new CityRecord("Paris", "France", "FR", "Europe/Paris", 48.8566, 2.3522, 2160000),
            new CityRecord("Sydney", "Australia", "AU", "Australia/Sydney", -33.8688, 151.2093, 5300000),
            new CityRecord("Singapore", "Singapore", "SG", "Asia/Singapore", 1.3521, 103.8198, 5680000),
            new CityRecord("Berlin", "Germany", "DE", "Europe/Berlin", 52.5200, 13.4050, 3645000),
            new CityRecord("San Francisco", "United States", "US", "America/Los_Angeles", 37.7749, -122.4194, 873000),
            new CityRecord("Reykjavik", "Iceland", "IS", "Atlantic/Reykjavik", 64.1466, -21.9426, 131000),
            new CityRecord("Tromsø", "Norway", "NO", "Europe/Oslo", 69.6492, 18.9553, 77000),
            new CityRecord("Cairo", "Egypt", "EG", "Africa/Cairo", 30.0444, 31.2357, 10000000)
        });
    }
}