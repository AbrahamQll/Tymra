using System;
using System.IO;
using Microsoft.Data.Sqlite;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class WorkTrackingRepositoryTests
{
    [Fact]
    public void StartTimeEntry_StopsPreviousActiveAndCreatesNew()
    {
        string dbName = $"test_work_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);
            var repo = new WorkTrackingRepository(dbName);

            long firstId = repo.StartTimeEntry(null, "General", "Task 1", 100m, true);
            long secondId = repo.StartTimeEntry(null, "General", "Task 2", 120m, true);

            Assert.NotEqual(firstId, secondId);
            var active = repo.GetActiveEntry();
            Assert.NotNull(active);
            Assert.Equal(secondId, active.Id);
            Assert.Equal("Task 2", active.TaskDescription);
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

    [Fact]
    public void UpdateProject_SyncsProjectNameInTimeEntries()
    {
        string dbName = $"test_work_upd_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);
            var repo = new WorkTrackingRepository(dbName);

            Guid projId = repo.CreateProject("Old Name", null, "#0078D4", 90m, true);
            repo.StartTimeEntry(projId, "Old Name", "Coding", 90m, true);

            var project = repo.GetAllProjects().Find(p => p.Id == projId)!;
            repo.UpdateProject(project with { Name = "New Name", HourlyRate = 110m });

            var active = repo.GetActiveEntry();
            Assert.NotNull(active);
            Assert.Equal("New Name", active.ProjectName);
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

    [Fact]
    public void DeleteClient_ClearsClientReferenceOnProjects()
    {
        string dbName = $"test_work_del_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);
            var repo = new WorkTrackingRepository(dbName);

            Guid clientId = repo.CreateClient("Temp Client", "€", 80m);
            Guid projId = repo.CreateProject("Linked Project", clientId, "#107C41", 80m, true);

            repo.DeleteClient(clientId);

            var project = repo.GetAllProjects().Find(p => p.Id == projId)!;
            Assert.Null(project.ClientId);
            Assert.Equal("", project.ClientName);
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

    [Fact]
    public void UpdateClient_SyncsClientNameInProjects()
    {
        string dbName = $"test_work_cli_{Guid.NewGuid():N}.db";
        try
        {
            DatabaseInitializer.Initialize(dbName);
            var repo = new WorkTrackingRepository(dbName);

            Guid clientId = repo.CreateClient("Old Client", "$", 100m);
            Guid projId = repo.CreateProject("Site", clientId, "#0078D4", 100m, true);
            var client = repo.GetAllClients().Find(c => c.Id == clientId)!;

            repo.UpdateClient(client with { Name = "New Client", CurrencySymbol = "€", DefaultHourlyRate = 125m });

            var project = repo.GetAllProjects().Find(p => p.Id == projId)!;
            Assert.Equal("New Client", project.ClientName);
            var updatedClient = repo.GetAllClients().Find(c => c.Id == clientId)!;
            Assert.Equal("€", updatedClient.CurrencySymbol);
            Assert.Equal(125m, updatedClient.DefaultHourlyRate);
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

    [Fact]
    public void WorkTimeEntry_FormattedTimeRange_ShowsDayOffsetForOvernightEntry()
    {
        var startLocal = new DateTime(2026, 8, 17, 23, 0, 0, DateTimeKind.Local);
        var endLocal = startLocal.AddHours(2);
        var start = new DateTimeOffset(startLocal).ToUnixTimeSeconds();
        var end = new DateTimeOffset(endLocal).ToUnixTimeSeconds();
        var entry = new WorkTimeEntry(1, null, "Gen", "#0078D4", "", "Night work", start, end, 0m, false, "", "");

        Assert.Contains("(+1d)", entry.FormattedTimeRange);
    }
}

