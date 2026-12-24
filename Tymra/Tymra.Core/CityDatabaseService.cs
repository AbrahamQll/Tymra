using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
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
    private volatile bool _isLoaded;
    private string? _lastLoadError;
    private static readonly ConcurrentDictionary<string, string> _countryNameCache = new(StringComparer.OrdinalIgnoreCase);

    private static string GetCountryName(string code)
    {
        return _countryNameCache.GetOrAdd(code, static c =>
        {
            try { return new RegionInfo(c).EnglishName; } catch { return c; }
        });
    }

    public bool IsLoaded => _isLoaded;

    public int LoadedCount
    {
        get
        {
            lock (_lock)
            {
                return _cities.Count;
            }
        }
    }

    public string? LastLoadError
    {
        get
        {
            lock (_lock)
            {
                return _lastLoadError;
            }
        }
    }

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

                var loaded = new List<CityRecord>();
                string? loadError = null;

                if (File.Exists(geoNamesPath))
                {
                    if (!TryLoadFromGeoNames(geoNamesPath, loaded, out string? geoErr))
                    {
                        loaded.Clear();
                        loadError = geoErr;
                    }
                }

                if (loaded.Count == 0 && File.Exists(simpleMapsPath))
                {
                    if (!TryLoadFromSimpleMaps(simpleMapsPath, loaded, out string? smErr))
                    {
                        loaded.Clear();
                        loadError = loadError == null ? smErr : $"{loadError}; {smErr}";
                    }
                    else
                    {
                        // Successfully fell back to SimpleMaps
                        loadError = null;
                    }
                }

                // Fallback to top world capitals if data files are missing, empty, or corrupt
                if (loaded.Count == 0)
                {
                    AddFallbackCities(loaded);
                }

                loaded.Sort((a, b) => b.Population.CompareTo(a.Population));

                _cities.Clear();
                _cities.AddRange(loaded);
                _lastLoadError = loadError;
                _isLoaded = true;
            }
        });
    }

    public IReadOnlyList<CityRecord> SearchCities(string query, int maxResults = 12)
    {
        if (string.IsNullOrWhiteSpace(query) || maxResults <= 0) return Array.Empty<CityRecord>();

        string cleanQuery = query.Trim();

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

    private static bool TryLoadFromGeoNames(string filePath, List<CityRecord> target, out string? error)
    {
        error = null;
        try
        {
            using var reader = new StreamReader(filePath, Encoding.UTF8);
            string? line;

            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                string[] parts = line.Split('\t');

                // GeoNames Schema: 1=Name, 4=Lat, 5=Lon, 8=CountryCode, 14=Population, 17=Timezone
                if (parts.Length >= 18)
                {
                    string name = parts[1].Trim();
                    if (string.IsNullOrEmpty(name)) continue;

                    if (TryParseCoordinate(parts[4], -90.0, 90.0, out double lat) &&
                        TryParseCoordinate(parts[5], -180.0, 180.0, out double lon))
                    {
                        string countryCode = parts[8].Trim().ToUpperInvariant();
                        long pop = ParsePopulation(parts[14]);
                        string tz = parts[17].Trim();

                        if (!string.IsNullOrEmpty(tz))
                        {
                            target.Add(new CityRecord(name, GetCountryName(countryCode), countryCode, tz, lat, lon, pop));
                        }
                    }
                }
            }

            return target.Count > 0;
        }
        catch (Exception ex)
        {
            error = $"GeoNames load error: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[GeoNames Load Error] {ex.Message}");
            return false;
        }
    }

    private static bool TryLoadFromSimpleMaps(string filePath, List<CityRecord> target, out string? error)
    {
        error = null;
        try
        {
            using var reader = new StreamReader(filePath, Encoding.UTF8);
            string? line = reader.ReadLine(); // Skip header

            while ((line = reader.ReadLine()) != null)
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                var parts = ParseCsvLine(line);

                // SimpleMaps Schema: 0=city, 2=lat, 3=lng, 4=country, 5=iso2, 9=population
                if (parts.Count >= 6)
                {
                    string name = parts[0];
                    if (string.IsNullOrEmpty(name)) continue;

                    if (TryParseCoordinate(parts[2], -90.0, 90.0, out double lat) &&
                        TryParseCoordinate(parts[3], -180.0, 180.0, out double lon))
                    {
                        string countryName = parts[4];
                        string countryCode = parts[5].ToUpperInvariant();
                        long pop = parts.Count > 9 ? ParsePopulation(parts[9]) : 0;

                        string tz = GuessTimeZoneFromCoords(countryCode, lat, lon);

                        target.Add(new CityRecord(name, countryName, countryCode, tz, lat, lon, pop));
                    }
                }
            }

            return target.Count > 0;
        }
        catch (Exception ex)
        {
            error = $"SimpleMaps load error: {ex.Message}";
            System.Diagnostics.Debug.WriteLine($"[SimpleMaps Load Error] {ex.Message}");
            return false;
        }
    }

    private static bool TryParseCoordinate(string raw, double min, double max, out double value)
    {
        if (double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
            double.IsFinite(value) &&
            value >= min &&
            value <= max)
        {
            return true;
        }

        value = 0;
        return false;
    }

    private static long ParsePopulation(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return 0;

        string trimmed = raw.Trim();
        if (long.TryParse(trimmed, NumberStyles.Integer, CultureInfo.InvariantCulture, out long pop))
        {
            return Math.Max(0, pop);
        }

        if (double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out double dPop) &&
            double.IsFinite(dPop) &&
            dPop >= 0.0 &&
            dPop <= long.MaxValue)
        {
            return (long)Math.Round(dPop);
        }

        return 0;
    }

    private static List<string> ParseCsvLine(string line)
    {
        var result = new List<string>();
        bool inQuotes = false;
        var cur = new StringBuilder();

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

    internal static string GuessTimeZoneFromCoords(string countryCode, double lat, double lon)
    {
        return countryCode switch
        {
            "US" => lon < -150 ? "Pacific/Honolulu"
                  : (lat > 50 && lon < -130) ? "America/Anchorage"
                  : lon < -114 ? "America/Los_Angeles"
                  : lon < -102 ? "America/Denver"
                  : lon < -85 ? "America/Chicago"
                  : "America/New_York",
            "CA" => lon < -115 ? "America/Vancouver"
                  : lon < -102 ? "America/Edmonton"
                  : lon < -88 ? "America/Winnipeg"
                  : lon < -67 ? "America/Toronto"
                  : lon < -59 ? "America/Halifax"
                  : "America/St_Johns",
            "MX" => lon < -110 ? "America/Tijuana"
                  : lon < -104 ? "America/Mazatlan"
                  : lon < -88 ? "America/Mexico_City"
                  : "America/Cancun",
            "AU" => lon >= 141 ? "Australia/Sydney"
                  : lon >= 129 ? "Australia/Adelaide"
                  : "Australia/Perth",
            "ES" => (lon < -12 && lat < 30) ? "Atlantic/Canary" : "Europe/Madrid",
            "PT" => lon < -20 ? "Atlantic/Azores" : "Europe/Lisbon",
            "RU" => lon < 45 ? "Europe/Moscow"
                  : lon < 68 ? "Asia/Yekaterinburg"
                  : lon < 88 ? "Asia/Novosibirsk"
                  : lon < 115 ? "Asia/Irkutsk"
                  : lon < 140 ? "Asia/Vladivostok"
                  : "Asia/Kamchatka",
            "ID" => lon < 115 ? "Asia/Jakarta" : lon < 126 ? "Asia/Makassar" : "Asia/Jayapura",
            "BR" => lon < -60 ? "America/Manaus" : "America/Sao_Paulo",
            "GB" => "Europe/London",
            "IE" => "Europe/Dublin",
            "IS" => "Atlantic/Reykjavik",
            "FR" => "Europe/Paris",
            "DE" => "Europe/Berlin",
            "IT" => "Europe/Rome",
            "NL" => "Europe/Amsterdam",
            "BE" => "Europe/Brussels",
            "CH" => "Europe/Zurich",
            "AT" => "Europe/Vienna",
            "PL" => "Europe/Warsaw",
            "CZ" => "Europe/Prague",
            "SE" => "Europe/Stockholm",
            "NO" => "Europe/Oslo",
            "DK" => "Europe/Copenhagen",
            "HU" => "Europe/Budapest",
            "FI" => "Europe/Helsinki",
            "GR" => "Europe/Athens",
            "RO" => "Europe/Bucharest",
            "UA" => "Europe/Kyiv",
            "TR" => "Europe/Istanbul",
            "JP" => "Asia/Tokyo",
            "KR" => "Asia/Seoul",
            "CN" => "Asia/Shanghai",
            "HK" => "Asia/Hong_Kong",
            "TW" => "Asia/Taipei",
            "SG" => "Asia/Singapore",
            "MY" => "Asia/Kuala_Lumpur",
            "PH" => "Asia/Manila",
            "TH" => "Asia/Bangkok",
            "VN" => "Asia/Ho_Chi_Minh",
            "IN" => "Asia/Kolkata",
            "PK" => "Asia/Karachi",
            "BD" => "Asia/Dhaka",
            "LK" => "Asia/Colombo",
            "NP" => "Asia/Kathmandu",
            "IR" => "Asia/Tehran",
            "AE" => "Asia/Dubai",
            "SA" => "Asia/Riyadh",
            "QA" => "Asia/Qatar",
            "KW" => "Asia/Kuwait",
            "IQ" => "Asia/Baghdad",
            "IL" => "Asia/Jerusalem",
            "EG" => "Africa/Cairo",
            "ZA" => "Africa/Johannesburg",
            "NG" => "Africa/Lagos",
            "KE" => "Africa/Nairobi",
            "MA" => "Africa/Casablanca",
            "AR" => "America/Argentina/Buenos_Aires",
            "CL" => "America/Santiago",
            "CO" => "America/Bogota",
            "PE" => "America/Lima",
            "VE" => "America/Caracas",
            "NZ" => "Pacific/Auckland",
            _ => GuessTimeZoneFromLongitude(lon)
        };
    }

    private static string GuessTimeZoneFromLongitude(double lon)
    {
        int offsetHours = Math.Clamp((int)Math.Round(lon / 15.0), -11, 12);
        return offsetHours switch
        {
            -11 => "Pacific/Pago_Pago",
            -10 => "Pacific/Honolulu",
            -9 => "America/Anchorage",
            -8 => "America/Los_Angeles",
            -7 => "America/Denver",
            -6 => "America/Chicago",
            -5 => "America/New_York",
            -4 => "America/Halifax",
            -3 => "America/Sao_Paulo",
            -2 => "Atlantic/South_Georgia",
            -1 => "Atlantic/Azores",
            0 => "UTC",
            1 => "Europe/Berlin",
            2 => "Africa/Cairo",
            3 => "Asia/Riyadh",
            4 => "Asia/Dubai",
            5 => "Asia/Karachi",
            6 => "Asia/Dhaka",
            7 => "Asia/Bangkok",
            8 => "Asia/Singapore",
            9 => "Asia/Tokyo",
            10 => "Australia/Sydney",
            11 => "Pacific/Noumea",
            12 => "Pacific/Auckland",
            _ => "UTC"
        };
    }

    private static void AddFallbackCities(List<CityRecord> target)
    {
        target.AddRange(new[]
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
