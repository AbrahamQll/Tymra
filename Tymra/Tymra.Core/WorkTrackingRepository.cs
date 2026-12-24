using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Microsoft.Data.Sqlite;

namespace Tymra.Core;

public class WorkTrackingRepository
{
    private static readonly object _seedLock = new();
    private readonly string _connectionString;

    public WorkTrackingRepository(string dbPath)
    {
        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = dbPath,
            Mode = SqliteOpenMode.ReadWriteCreate
        };
        _connectionString = builder.ConnectionString;
        EnsureSeededOnce();
    }

    // ---------------------------------------------------------
    // Project CRUD
    // ---------------------------------------------------------
    public Guid CreateProject(string name, Guid? clientId, string colorHex = "#0078D4", decimal hourlyRate = 0.0m, bool isBillable = true)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);
        using var transaction = connection.BeginTransaction();

        var id = Guid.NewGuid();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string safeName = string.IsNullOrWhiteSpace(name) ? "Untitled Project" : name.Trim();
        string safeColor = string.IsNullOrWhiteSpace(colorHex) ? "#0078D4" : colorHex.Trim();
        decimal safeRate = hourlyRate < 0m ? 0.0m : hourlyRate;
        string clientName = "";

        if (clientId.HasValue)
        {
            using var clientCmd = connection.CreateCommand();
            clientCmd.Transaction = transaction;
            clientCmd.CommandText = "SELECT Name FROM Clients WHERE Id = @clientId;";
            clientCmd.Parameters.AddWithValue("@clientId", clientId.Value.ToString());
            clientName = clientCmd.ExecuteScalar()?.ToString() ?? "";
        }

        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                INSERT INTO Projects (Id, Name, ClientId, ClientName, ColorHex, HourlyRate, IsBillable, CreatedAtUnix)
                VALUES (@id, @name, @clientId, @clientName, @color, @rate, @billable, @created);
                """;

            cmd.Parameters.AddWithValue("@id", id.ToString());
            cmd.Parameters.AddWithValue("@name", safeName);
            cmd.Parameters.AddWithValue("@clientId", (object?)clientId?.ToString() ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@clientName", clientName);
            cmd.Parameters.AddWithValue("@color", safeColor);
            cmd.Parameters.AddWithValue("@rate", (double)safeRate);
            cmd.Parameters.AddWithValue("@billable", isBillable ? 1 : 0);
            cmd.Parameters.AddWithValue("@created", now);

            cmd.ExecuteNonQuery();
        }

        transaction.Commit();
        return id;
    }

    public void UpdateProject(ProjectItem project)
    {
        ArgumentNullException.ThrowIfNull(project);

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);
        using var transaction = connection.BeginTransaction();

        string clientName = "";
        if (project.ClientId.HasValue)
        {
            using var clientCmd = connection.CreateCommand();
            clientCmd.Transaction = transaction;
            clientCmd.CommandText = "SELECT Name FROM Clients WHERE Id = @clientId;";
            clientCmd.Parameters.AddWithValue("@clientId", project.ClientId.Value.ToString());
            clientName = clientCmd.ExecuteScalar()?.ToString() ?? "";
        }

        string trimmedName = string.IsNullOrWhiteSpace(project.Name) ? "Untitled Project" : project.Name.Trim();
        string safeColor = string.IsNullOrWhiteSpace(project.ColorHex) ? "#0078D4" : project.ColorHex.Trim();
        decimal safeRate = project.HourlyRate < 0m ? 0.0m : project.HourlyRate;

        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                UPDATE Projects
                SET Name = @name, ClientId = @clientId, ClientName = @clientName, ColorHex = @color, HourlyRate = @rate, IsBillable = @billable
                WHERE Id = @id;
                """;

            cmd.Parameters.AddWithValue("@id", project.Id.ToString());
            cmd.Parameters.AddWithValue("@name", trimmedName);
            cmd.Parameters.AddWithValue("@clientId", (object?)project.ClientId?.ToString() ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@clientName", clientName);
            cmd.Parameters.AddWithValue("@color", safeColor);
            cmd.Parameters.AddWithValue("@rate", (double)safeRate);
            cmd.Parameters.AddWithValue("@billable", project.IsBillable ? 1 : 0);

            cmd.ExecuteNonQuery();
        }

        using (var syncEntriesCmd = connection.CreateCommand())
        {
            syncEntriesCmd.Transaction = transaction;
            syncEntriesCmd.CommandText = "UPDATE TimeEntries SET ProjectName = @name WHERE ProjectId = @id;";
            syncEntriesCmd.Parameters.AddWithValue("@id", project.Id.ToString());
            syncEntriesCmd.Parameters.AddWithValue("@name", trimmedName);
            syncEntriesCmd.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void DeleteProject(Guid id)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);
        using var transaction = connection.BeginTransaction();

        // Explicitly clear references so migrated databases without FK constraints never retain orphaned ProjectIds.
        using (var clearCmd = connection.CreateCommand())
        {
            clearCmd.Transaction = transaction;
            clearCmd.CommandText = "UPDATE TimeEntries SET ProjectId = NULL WHERE ProjectId = @id;";
            clearCmd.Parameters.AddWithValue("@id", id.ToString());
            clearCmd.ExecuteNonQuery();
        }

        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = "DELETE FROM Projects WHERE Id = @id;";
            cmd.Parameters.AddWithValue("@id", id.ToString());
            cmd.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public List<ProjectItem> GetAllProjects()
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        var list = new List<ProjectItem>();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, ClientId, ClientName, ColorHex, HourlyRate, IsBillable, CreatedAtUnix FROM Projects ORDER BY Name ASC;";
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            if (reader.IsDBNull(0) || !Guid.TryParse(reader.GetString(0), out Guid id))
            {
                continue;
            }

            string name = reader.IsDBNull(1) ? "" : reader.GetString(1);
            Guid? clientId = !reader.IsDBNull(2) && Guid.TryParse(reader.GetString(2), out Guid parsedClientId)
                ? parsedClientId
                : null;
            string clientName = reader.IsDBNull(3) ? "" : reader.GetString(3);
            string color = reader.IsDBNull(4) ? "#0078D4" : reader.GetString(4);
            double rawRate = reader.GetDouble(5);
            decimal rate = double.IsFinite(rawRate) ? (decimal)rawRate : 0.0m;
            bool billable = reader.GetInt32(6) == 1;
            long created = reader.GetInt64(7);

            list.Add(new ProjectItem(id, name, clientId, clientName, color, rate, billable, created));
        }

        return list;
    }

    // ---------------------------------------------------------
    // Client CRUD
    // ---------------------------------------------------------
    public Guid CreateClient(string name, string currencySymbol = "$", decimal defaultRate = 0.0m)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        var id = Guid.NewGuid();
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string safeName = string.IsNullOrWhiteSpace(name) ? "Unnamed Client" : name.Trim();
        string safeCurrency = string.IsNullOrWhiteSpace(currencySymbol) ? "$" : currencySymbol.Trim();
        decimal safeRate = defaultRate < 0m ? 0.0m : defaultRate;

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Clients (Id, Name, CurrencySymbol, DefaultHourlyRate, CreatedAtUnix)
            VALUES (@id, @name, @currency, @rate, @created);
            """;

        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.Parameters.AddWithValue("@name", safeName);
        cmd.Parameters.AddWithValue("@currency", safeCurrency);
        cmd.Parameters.AddWithValue("@rate", (double)safeRate);
        cmd.Parameters.AddWithValue("@created", now);

        cmd.ExecuteNonQuery();
        return id;
    }

    public void UpdateClient(ClientItem client)
    {
        ArgumentNullException.ThrowIfNull(client);

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);
        using var transaction = connection.BeginTransaction();

        string trimmedName = string.IsNullOrWhiteSpace(client.Name) ? "Unnamed Client" : client.Name.Trim();
        string currency = string.IsNullOrWhiteSpace(client.CurrencySymbol) ? "$" : client.CurrencySymbol.Trim();
        decimal safeRate = client.DefaultHourlyRate < 0m ? 0.0m : client.DefaultHourlyRate;

        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                UPDATE Clients
                SET Name = @name, CurrencySymbol = @currency, DefaultHourlyRate = @rate
                WHERE Id = @id;
                """;
            cmd.Parameters.AddWithValue("@id", client.Id.ToString());
            cmd.Parameters.AddWithValue("@name", trimmedName);
            cmd.Parameters.AddWithValue("@currency", currency);
            cmd.Parameters.AddWithValue("@rate", (double)safeRate);
            cmd.ExecuteNonQuery();
        }

        using (var syncProjCmd = connection.CreateCommand())
        {
            syncProjCmd.Transaction = transaction;
            syncProjCmd.CommandText = "UPDATE Projects SET ClientName = @name WHERE ClientId = @id;";
            syncProjCmd.Parameters.AddWithValue("@id", client.Id.ToString());
            syncProjCmd.Parameters.AddWithValue("@name", trimmedName);
            syncProjCmd.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void DeleteClient(Guid id)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);
        using var transaction = connection.BeginTransaction();

        using (var clearCmd = connection.CreateCommand())
        {
            clearCmd.Transaction = transaction;
            clearCmd.CommandText = "UPDATE Projects SET ClientId = NULL, ClientName = '' WHERE ClientId = @id;";
            clearCmd.Parameters.AddWithValue("@id", id.ToString());
            clearCmd.ExecuteNonQuery();
        }

        using (var deleteCmd = connection.CreateCommand())
        {
            deleteCmd.Transaction = transaction;
            deleteCmd.CommandText = "DELETE FROM Clients WHERE Id = @id;";
            deleteCmd.Parameters.AddWithValue("@id", id.ToString());
            deleteCmd.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public List<ClientItem> GetAllClients()
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        var list = new List<ClientItem>();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, CurrencySymbol, DefaultHourlyRate, CreatedAtUnix FROM Clients ORDER BY Name ASC;";
        using var reader = cmd.ExecuteReader();

        while (reader.Read())
        {
            if (reader.IsDBNull(0) || !Guid.TryParse(reader.GetString(0), out Guid id))
            {
                continue;
            }

            string name = reader.IsDBNull(1) ? "" : reader.GetString(1);
            string currency = reader.IsDBNull(2) ? "$" : reader.GetString(2);
            double rawRate = reader.GetDouble(3);
            decimal rate = double.IsFinite(rawRate) ? (decimal)rawRate : 0.0m;
            long created = reader.GetInt64(4);

            list.Add(new ClientItem(id, name, currency, rate, created));
        }

        return list;
    }

    // ---------------------------------------------------------
    // Time Entries CRUD & Grouping
    // ---------------------------------------------------------
    public long StartTimeEntry(Guid? projectId, string projectName, string taskName, decimal hourlyRate, bool isBillable, string tags = "", string sourceApp = "")
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);
        using var transaction = connection.BeginTransaction();

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        using (var stopCmd = connection.CreateCommand())
        {
            stopCmd.Transaction = transaction;
            stopCmd.CommandText = "UPDATE TimeEntries SET EndTimestampUnix = MAX(StartTimestampUnix, @now) WHERE EndTimestampUnix IS NULL;";
            stopCmd.Parameters.AddWithValue("@now", now);
            stopCmd.ExecuteNonQuery();
        }

        long newId;
        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                INSERT INTO TimeEntries (ProjectId, ProjectName, TaskName, StartTimestampUnix, EndTimestampUnix, HourlyRate, IsBillable, Tags, SourceApp)
                VALUES (@projectId, @projectName, @taskName, @startUnix, NULL, @rate, @billable, @tags, @source);
                SELECT last_insert_rowid();
                """;

            cmd.Parameters.AddWithValue("@projectId", (object?)projectId?.ToString() ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@projectName", string.IsNullOrWhiteSpace(projectName) ? "General Work" : projectName.Trim());
            cmd.Parameters.AddWithValue("@taskName", string.IsNullOrWhiteSpace(taskName) ? "Task" : taskName.Trim());
            cmd.Parameters.AddWithValue("@startUnix", now);
            cmd.Parameters.AddWithValue("@rate", (double)Math.Max(0.0m, hourlyRate));
            cmd.Parameters.AddWithValue("@billable", isBillable ? 1 : 0);
            cmd.Parameters.AddWithValue("@tags", tags ?? "");
            cmd.Parameters.AddWithValue("@source", sourceApp ?? "");

            newId = (long)cmd.ExecuteScalar()!;
        }

        transaction.Commit();
        return newId;
    }

    public void StopActiveEntry(long endUnix)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "UPDATE TimeEntries SET EndTimestampUnix = MAX(StartTimestampUnix, @endUnix) WHERE EndTimestampUnix IS NULL;";
        cmd.Parameters.AddWithValue("@endUnix", endUnix);
        cmd.ExecuteNonQuery();
    }

    public WorkTimeEntry? GetActiveEntry()
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT t.Id, t.ProjectId, t.ProjectName, COALESCE(p.ColorHex, '#0078D4'), COALESCE(p.ClientName, ''), t.TaskName, t.StartTimestampUnix, t.EndTimestampUnix, t.HourlyRate, t.IsBillable, t.Tags, t.SourceApp
            FROM TimeEntries t
            LEFT JOIN Projects p ON t.ProjectId = p.Id
            WHERE t.EndTimestampUnix IS NULL
            ORDER BY t.Id DESC LIMIT 1;
            """;

        using var reader = cmd.ExecuteReader();
        if (reader.Read())
        {
            return ReadEntryFromReader(reader);
        }

        return null;
    }

    public void CreateManualEntry(WorkTimeEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);
        using var transaction = connection.BeginTransaction();

        long? endUnix = entry.EndTimestampUnix.HasValue
            ? Math.Max(entry.StartTimestampUnix, entry.EndTimestampUnix.Value)
            : null;

        if (!endUnix.HasValue)
        {
            long closeNow = Math.Max(entry.StartTimestampUnix, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            using var stopCmd = connection.CreateCommand();
            stopCmd.Transaction = transaction;
            stopCmd.CommandText = "UPDATE TimeEntries SET EndTimestampUnix = MAX(StartTimestampUnix, @now) WHERE EndTimestampUnix IS NULL;";
            stopCmd.Parameters.AddWithValue("@now", closeNow);
            stopCmd.ExecuteNonQuery();
        }

        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                INSERT INTO TimeEntries (ProjectId, ProjectName, TaskName, StartTimestampUnix, EndTimestampUnix, HourlyRate, IsBillable, Tags, SourceApp)
                VALUES (@projectId, @projectName, @taskName, @startUnix, @endUnix, @rate, @billable, @tags, @source);
                """;

            cmd.Parameters.AddWithValue("@projectId", (object?)entry.ProjectId?.ToString() ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@projectName", entry.ProjectName ?? "");
            cmd.Parameters.AddWithValue("@taskName", entry.TaskDescription ?? "");
            cmd.Parameters.AddWithValue("@startUnix", entry.StartTimestampUnix);
            cmd.Parameters.AddWithValue("@endUnix", (object?)endUnix ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@rate", (double)Math.Max(0.0m, entry.HourlyRate));
            cmd.Parameters.AddWithValue("@billable", entry.IsBillable ? 1 : 0);
            cmd.Parameters.AddWithValue("@tags", entry.Tags ?? "");
            cmd.Parameters.AddWithValue("@source", entry.SourceApp ?? "");

            cmd.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void UpdateEntry(WorkTimeEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);
        using var transaction = connection.BeginTransaction();

        long? endUnix = entry.EndTimestampUnix.HasValue
            ? Math.Max(entry.StartTimestampUnix, entry.EndTimestampUnix.Value)
            : null;

        if (!endUnix.HasValue)
        {
            long closeNow = Math.Max(entry.StartTimestampUnix, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            using var stopCmd = connection.CreateCommand();
            stopCmd.Transaction = transaction;
            stopCmd.CommandText = "UPDATE TimeEntries SET EndTimestampUnix = MAX(StartTimestampUnix, @now) WHERE EndTimestampUnix IS NULL AND Id != @id;";
            stopCmd.Parameters.AddWithValue("@now", closeNow);
            stopCmd.Parameters.AddWithValue("@id", entry.Id);
            stopCmd.ExecuteNonQuery();
        }

        using (var cmd = connection.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                UPDATE TimeEntries
                SET ProjectId = @projectId, ProjectName = @projectName, TaskName = @taskName,
                    StartTimestampUnix = @startUnix, EndTimestampUnix = @endUnix, HourlyRate = @rate,
                    IsBillable = @billable, Tags = @tags, SourceApp = @source
                WHERE Id = @id;
                """;

            cmd.Parameters.AddWithValue("@id", entry.Id);
            cmd.Parameters.AddWithValue("@projectId", (object?)entry.ProjectId?.ToString() ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@projectName", entry.ProjectName ?? "");
            cmd.Parameters.AddWithValue("@taskName", entry.TaskDescription ?? "");
            cmd.Parameters.AddWithValue("@startUnix", entry.StartTimestampUnix);
            cmd.Parameters.AddWithValue("@endUnix", (object?)endUnix ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@rate", (double)Math.Max(0.0m, entry.HourlyRate));
            cmd.Parameters.AddWithValue("@billable", entry.IsBillable ? 1 : 0);
            cmd.Parameters.AddWithValue("@tags", entry.Tags ?? "");
            cmd.Parameters.AddWithValue("@source", entry.SourceApp ?? "");

            cmd.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void DeleteEntry(long id)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM TimeEntries WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", id);
        cmd.ExecuteNonQuery();
    }

    public List<WorkTimeEntry> GetEntriesByRange(long startUnix, long endUnix)
    {
        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        var list = new List<WorkTimeEntry>();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT t.Id, t.ProjectId, t.ProjectName, COALESCE(p.ColorHex, '#0078D4'), COALESCE(p.ClientName, ''), t.TaskName, t.StartTimestampUnix, t.EndTimestampUnix, t.HourlyRate, t.IsBillable, t.Tags, t.SourceApp
            FROM TimeEntries t
            LEFT JOIN Projects p ON t.ProjectId = p.Id
            WHERE t.StartTimestampUnix <= @endUnix AND (t.EndTimestampUnix IS NULL OR t.EndTimestampUnix >= @startUnix)
            ORDER BY t.StartTimestampUnix DESC;
            """;

        cmd.Parameters.AddWithValue("@startUnix", startUnix);
        cmd.Parameters.AddWithValue("@endUnix", endUnix);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadEntryFromReader(reader));
        }

        return list;
    }

    public List<DailyGroupedTimeEntries> GetDailyGroupedEntries(long startUnix, long endUnix)
    {
        long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var entries = GetEntriesByRange(startUnix, endUnix);
        var groups = new List<DailyGroupedTimeEntries>();

        var groupedByDate = entries
            .GroupBy(e => DateTimeOffset.FromUnixTimeSeconds(e.StartTimestampUnix).ToLocalTime().Date)
            .OrderByDescending(g => g.Key);

        foreach (var group in groupedByDate)
        {
            DateTime date = group.Key;
            var dayEntries = group.ToList();

            long totalSeconds = dayEntries.Sum(e => Math.Max(0L, (e.EndTimestampUnix ?? nowUnix) - e.StartTimestampUnix));
            TimeSpan dayTotal = TimeSpan.FromSeconds(totalSeconds);
            string formattedHeader = date.ToString("dddd dd/MM/yyyy", CultureInfo.InvariantCulture);
            string formattedTotal = string.Create(CultureInfo.InvariantCulture, $"{(int)dayTotal.TotalHours:D1}:{dayTotal.Minutes:D2}:{dayTotal.Seconds:D2}");

            groups.Add(new DailyGroupedTimeEntries(date, formattedHeader, dayTotal, formattedTotal, dayEntries));
        }

        return groups;
    }

    public List<WorkTimeEntry> GetRecentEntries(int count = 10)
    {
        if (count <= 0) return new List<WorkTimeEntry>();

        using var connection = DatabaseInitializer.OpenConnection(_connectionString);

        var list = new List<WorkTimeEntry>();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT t.Id, t.ProjectId, t.ProjectName, COALESCE(p.ColorHex, '#0078D4'), COALESCE(p.ClientName, ''), t.TaskName, t.StartTimestampUnix, t.EndTimestampUnix, t.HourlyRate, t.IsBillable, t.Tags, t.SourceApp
            FROM TimeEntries t
            LEFT JOIN Projects p ON t.ProjectId = p.Id
            WHERE t.EndTimestampUnix IS NOT NULL
            ORDER BY t.StartTimestampUnix DESC LIMIT @count;
            """;
        cmd.Parameters.AddWithValue("@count", count);

        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            list.Add(ReadEntryFromReader(reader));
        }

        return list;
    }

    private static WorkTimeEntry ReadEntryFromReader(SqliteDataReader reader)
    {
        long id = reader.GetInt64(0);
        Guid? projId = !reader.IsDBNull(1) && Guid.TryParse(reader.GetString(1), out Guid parsedProjId)
            ? parsedProjId
            : null;
        string projName = reader.IsDBNull(2) ? "" : reader.GetString(2);
        string color = reader.IsDBNull(3) ? "#0078D4" : reader.GetString(3);
        string clientName = reader.IsDBNull(4) ? "" : reader.GetString(4);
        string task = reader.IsDBNull(5) ? "" : reader.GetString(5);
        long start = reader.GetInt64(6);
        long? end = reader.IsDBNull(7) ? null : reader.GetInt64(7);
        double rawRate = reader.GetDouble(8);
        decimal rate = double.IsFinite(rawRate) ? (decimal)rawRate : 0.0m;
        bool billable = reader.GetInt32(9) == 1;
        string tags = reader.IsDBNull(10) ? "" : reader.GetString(10);
        string source = reader.IsDBNull(11) ? "" : reader.GetString(11);

        return new WorkTimeEntry(id, projId, projName, color, clientName, task, start, end, rate, billable, tags, source);
    }

    private void EnsureSeededOnce()
    {
        lock (_seedLock)
        {
            try
            {
                using var connection = DatabaseInitializer.OpenConnection(_connectionString);
                using var transaction = connection.BeginTransaction(deferred: false);

                using (var checkCmd = connection.CreateCommand())
                {
                    checkCmd.Transaction = transaction;
                    checkCmd.CommandText = "SELECT Value FROM AppSettings WHERE Key = 'WorkTracking_Seeded';";
                    var seededVal = checkCmd.ExecuteScalar()?.ToString();

                    if (seededVal == "true")
                    {
                        transaction.Rollback();
                        return; // Already initialized once. Never overwrite user changes or deletions!
                    }
                }

                long count;
                using (var countCmd = connection.CreateCommand())
                {
                    countCmd.Transaction = transaction;
                    countCmd.CommandText = "SELECT COUNT(*) FROM Projects;";
                    count = (long)countCmd.ExecuteScalar()!;
                }

                if (count == 0)
                {
                    long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                    Guid client1 = Guid.NewGuid();
                    Guid client2 = Guid.NewGuid();

                    InsertSeedClient(connection, transaction, client1, "Acme Corp", "$", 120.0m, now);
                    InsertSeedClient(connection, transaction, client2, "Starlight Media", "$", 95.0m, now);

                    InsertSeedProject(connection, transaction, "Software Development", client1, "Acme Corp", "#0078D4", 120.0m, true, now);
                    InsertSeedProject(connection, transaction, "Design & Prototyping", client2, "Starlight Media", "#FFB900", 95.0m, true, now);
                    InsertSeedProject(connection, transaction, "Internal R&D", null, "", "#107C41", 0.0m, false, now);
                }

                using (var setCmd = connection.CreateCommand())
                {
                    setCmd.Transaction = transaction;
                    setCmd.CommandText = """
                        INSERT INTO AppSettings (Key, Value) VALUES ('WorkTracking_Seeded', 'true')
                        ON CONFLICT(Key) DO UPDATE SET Value = 'true';
                        """;
                    setCmd.ExecuteNonQuery();
                }

                transaction.Commit();
            }
            catch (SqliteException ex) when (ex.SqliteErrorCode == 1 &&
                ex.Message.Contains("no such table", StringComparison.OrdinalIgnoreCase))
            {
                // Constructed before DatabaseInitializer.Initialize; ignore cleanly.
            }
        }
    }

    private static void InsertSeedClient(SqliteConnection connection, SqliteTransaction transaction, Guid id, string name, string currency, decimal defaultRate, long createdAt)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            INSERT INTO Clients (Id, Name, CurrencySymbol, DefaultHourlyRate, CreatedAtUnix)
            VALUES (@id, @name, @currency, @rate, @created);
            """;
        cmd.Parameters.AddWithValue("@id", id.ToString());
        cmd.Parameters.AddWithValue("@name", name);
        cmd.Parameters.AddWithValue("@currency", currency);
        cmd.Parameters.AddWithValue("@rate", (double)defaultRate);
        cmd.Parameters.AddWithValue("@created", createdAt);
        cmd.ExecuteNonQuery();
    }

    private static void InsertSeedProject(SqliteConnection connection, SqliteTransaction transaction, string name, Guid? clientId, string clientName, string colorHex, decimal hourlyRate, bool isBillable, long createdAt)
    {
        using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            INSERT INTO Projects (Id, Name, ClientId, ClientName, ColorHex, HourlyRate, IsBillable, CreatedAtUnix)
            VALUES (@id, @name, @clientId, @clientName, @color, @rate, @billable, @created);
            """;
        cmd.Parameters.AddWithValue("@id", Guid.NewGuid().ToString());
        cmd.Parameters.AddWithValue("@name", name);
        cmd.Parameters.AddWithValue("@clientId", (object?)clientId?.ToString() ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@clientName", clientName);
        cmd.Parameters.AddWithValue("@color", colorHex);
        cmd.Parameters.AddWithValue("@rate", (double)hourlyRate);
        cmd.Parameters.AddWithValue("@billable", isBillable ? 1 : 0);
        cmd.Parameters.AddWithValue("@created", createdAt);
        cmd.ExecuteNonQuery();
    }
}
