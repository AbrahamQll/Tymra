using System;
using System.Linq;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class WorkTrackingRepositoryTests
{
    [Fact]
    public void StartTimeEntry_StopsPreviousActiveAndCreatesNew()
    {
        using var db = TestDatabase.Create("work_start");
        var repo = new WorkTrackingRepository(db.DbPath);

        long firstId = repo.StartTimeEntry(null, "General", "Task 1", 100m, true);
        long secondId = repo.StartTimeEntry(null, "General", "Task 2", 120m, true);

        Assert.NotEqual(firstId, secondId);

        var active = repo.GetActiveEntry();
        Assert.NotNull(active);
        Assert.Equal(secondId, active.Id);
        Assert.Equal("Task 2", active.TaskDescription);

        // Verify the FIRST entry actually received a non-null EndTimestampUnix >= StartTimestampUnix
        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var entries = repo.GetEntriesByRange(now - 60, now + 60);
        var first = entries.Single(e => e.Id == firstId);
        Assert.NotNull(first.EndTimestampUnix);
        Assert.True(first.EndTimestampUnix.Value >= first.StartTimestampUnix);
    }

    [Fact]
    public void StopActiveEntry_SetsClampedEndTimestampAndClearsActive()
    {
        using var db = TestDatabase.Create("work_stop");
        var repo = new WorkTrackingRepository(db.DbPath);

        long id = repo.StartTimeEntry(null, "General", "Focus", 90m, true);
        var active = repo.GetActiveEntry()!;

        // Passing an end timestamp earlier than start must clamp to StartTimestampUnix
        repo.StopActiveEntry(active.StartTimestampUnix - 500);
        Assert.Null(repo.GetActiveEntry());

        var fetched = repo.GetEntriesByRange(active.StartTimestampUnix - 10, active.StartTimestampUnix + 10).Single(e => e.Id == id);
        Assert.Equal(active.StartTimestampUnix, fetched.EndTimestampUnix);
    }

    [Fact]
    public void CreateManualEntry_UpdateEntry_AndDeleteEntry_PersistAllFieldsIncludingSourceApp()
    {
        using var db = TestDatabase.Create("work_crud");
        var repo = new WorkTrackingRepository(db.DbPath);

        long start = 1_700_000_000;
        long end = start + 3600;
        repo.CreateManualEntry(new WorkTimeEntry(0, null, "Client A", "#0078D4", "", "Initial Task", start, end, 100m, true, "tag1", "Code"));

        var loaded = repo.GetEntriesByRange(start - 10, end + 10);
        Assert.Single(loaded);
        var item = loaded[0];
        Assert.Equal("Code", item.SourceApp);
        Assert.Equal("tag1", item.Tags);

        // Update all fields including SourceApp and test end < start clamping
        repo.UpdateEntry(item with
        {
            TaskDescription = "Updated Task",
            HourlyRate = 135m,
            Tags = "tag1, tag2",
            SourceApp = "Rider64",
            EndTimestampUnix = start - 100 // Should clamp to start
        });

        var updated = repo.GetEntriesByRange(start - 10, end + 10).Single();
        Assert.Equal("Updated Task", updated.TaskDescription);
        Assert.Equal(135m, updated.HourlyRate);
        Assert.Equal("tag1, tag2", updated.Tags);
        Assert.Equal("Rider64", updated.SourceApp);
        Assert.Equal(start, updated.EndTimestampUnix);

        repo.DeleteEntry(updated.Id);
        Assert.Empty(repo.GetEntriesByRange(start - 10, end + 10));
    }

    [Fact]
    public void GetEntriesByRange_IncludesOverlappingAndActiveEntries()
    {
        using var db = TestDatabase.Create("work_range");
        var repo = new WorkTrackingRepository(db.DbPath);

        long rangeStart = 1_700_010_000;
        long rangeEnd = 1_700_020_000;

        // 1. Completely before range -> excluded
        repo.CreateManualEntry(new WorkTimeEntry(0, null, "P", "#0078D4", "", "Before", rangeStart - 5000, rangeStart - 100, 0m, false, "", ""));
        // 2. Started before range, ended inside range (overnight / overlap) -> INCLUDED
        repo.CreateManualEntry(new WorkTimeEntry(0, null, "P", "#0078D4", "", "Overlapping", rangeStart - 1800, rangeStart + 1800, 0m, false, "", ""));
        // 3. Started before range, still active (End == null) -> INCLUDED
        repo.CreateManualEntry(new WorkTimeEntry(0, null, "P", "#0078D4", "", "ActiveOverlap", rangeStart - 600, null, 0m, false, "", ""));
        // 4. Completely after range -> excluded
        repo.CreateManualEntry(new WorkTimeEntry(0, null, "P", "#0078D4", "", "After", rangeEnd + 100, rangeEnd + 500, 0m, false, "", ""));

        var results = repo.GetEntriesByRange(rangeStart, rangeEnd);
        Assert.Equal(2, results.Count);
        Assert.Contains(results, e => e.TaskDescription == "Overlapping");
        Assert.Contains(results, e => e.TaskDescription == "ActiveOverlap");
    }

    [Fact]
    public void UpdateProject_SyncsProjectNameInTimeEntries()
    {
        using var db = TestDatabase.Create("work_upd");
        var repo = new WorkTrackingRepository(db.DbPath);

        Guid projId = repo.CreateProject("Old Name", null, "#0078D4", 90m, true);
        repo.StartTimeEntry(projId, "Old Name", "Coding", 90m, true);

        var project = repo.GetAllProjects().Find(p => p.Id == projId)!;
        repo.UpdateProject(project with { Name = "New Name", HourlyRate = 110m });

        var active = repo.GetActiveEntry();
        Assert.NotNull(active);
        Assert.Equal("New Name", active.ProjectName);
    }

    [Fact]
    public void DeleteProject_ClearsProjectIdOnLinkedTimeEntries()
    {
        using var db = TestDatabase.Create("work_del_proj");
        var repo = new WorkTrackingRepository(db.DbPath);

        Guid projId = repo.CreateProject("Ephemeral", null, "#107C41", 100m, true);
        long entryId = repo.StartTimeEntry(projId, "Ephemeral", "Sprint", 100m, true);
        repo.StopActiveEntry(DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 60);

        repo.DeleteProject(projId);

        Assert.DoesNotContain(repo.GetAllProjects(), p => p.Id == projId);
        var entry = repo.GetRecentEntries(10).Single(e => e.Id == entryId);
        Assert.Null(entry.ProjectId);
        Assert.Equal("Ephemeral", entry.ProjectName);
    }

    [Fact]
    public void DeleteClient_ClearsClientReferenceOnProjects()
    {
        using var db = TestDatabase.Create("work_del_cli");
        var repo = new WorkTrackingRepository(db.DbPath);

        Guid clientId = repo.CreateClient("Temp Client", "€", 80m);
        Guid projId = repo.CreateProject("Linked Project", clientId, "#107C41", 80m, true);

        repo.DeleteClient(clientId);

        var project = repo.GetAllProjects().Find(p => p.Id == projId)!;
        Assert.Null(project.ClientId);
        Assert.Equal("", project.ClientName);
    }

    [Fact]
    public void UpdateClient_SyncsClientNameInProjects()
    {
        using var db = TestDatabase.Create("work_upd_cli");
        var repo = new WorkTrackingRepository(db.DbPath);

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
