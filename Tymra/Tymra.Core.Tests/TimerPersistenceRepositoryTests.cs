using System;
using System.Linq;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class TimerPersistenceRepositoryTests
{
    [Fact]
    public void SaveLoadUpsertAndDelete_RoundTripsTimersCorrectly()
    {
        using var db = TestDatabase.Create("timer_persist");
        var repo = new TimerPersistenceRepository(db.DbPath);

        Guid id1 = Guid.NewGuid();
        Guid id2 = Guid.NewGuid();
        long startUnix = 1_700_000_000;

        var t1 = new CountdownTimerItem(id1, "Pomodoro", TimeSpan.FromMinutes(25), TimeSpan.FromMinutes(10), 60.0, true, false, null, 0, "Bell", false, "", "");
        var t2 = new CountdownTimerItem(id2, "   ", TimeSpan.FromDays(1500), TimeSpan.FromSeconds(-10), 0.0, false, false, null, 0, "  ", false, "", "");

        repo.SaveTimer(t1, startUnix);
        repo.SaveTimer(t2, startUnix);

        var loaded = repo.LoadAllTimers();
        Assert.Equal(2, loaded.Count);

        var item1 = loaded.Single(t => t.Id == id1);
        Assert.Equal("Pomodoro", item1.Title);
        Assert.Equal(TimeSpan.FromMinutes(25), item1.InitialDuration);
        Assert.Equal(TimeSpan.FromMinutes(10), item1.RemainingDuration);
        Assert.Equal(startUnix, item1.StartTimestampUnix);
        Assert.True(item1.IsRunning);
        Assert.Equal("Bell", item1.SoundName);

        // Blank title/sound fall back to defaults; durations clamped to [0, 999d]
        var item2 = loaded.Single(t => t.Id == id2);
        Assert.Equal("Timer", item2.Title);
        Assert.Equal("Alert_01", item2.SoundName);
        Assert.Equal(TimeSpan.FromDays(999), item2.InitialDuration);
        Assert.Equal(TimeSpan.Zero, item2.RemainingDuration);

        // Upsert updates existing record
        repo.SaveTimer(t1 with { Title = "Deep Work", RemainingDuration = TimeSpan.FromMinutes(5), IsRunning = false }, startUnix + 300);
        var updated = repo.LoadAllTimers().Single(t => t.Id == id1);
        Assert.Equal("Deep Work", updated.Title);
        Assert.Equal(TimeSpan.FromMinutes(5), updated.RemainingDuration);
        Assert.False(updated.IsRunning);

        // Delete removes timer
        repo.DeleteTimer(id1);
        Assert.Single(repo.LoadAllTimers());
        Assert.DoesNotContain(repo.LoadAllTimers(), t => t.Id == id1);
    }

    [Fact]
    public void LoadAllTimers_SkipsCorruptGuidRowsAndLoadsValidOnes()
    {
        using var db = TestDatabase.Create("timer_corrupt");
        var repo = new TimerPersistenceRepository(db.DbPath);

        Guid validId = Guid.NewGuid();
        var validTimer = new CountdownTimerItem(validId, "Valid", TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(5), 0, false, false, null, 0, "Alert_01", false, "", "");
        repo.SaveTimer(validTimer, 1_700_000_000);

        using (var conn = DatabaseInitializer.OpenConnection(db.ConnectionString))
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO CountdownTimers (Id, Title, InitialDurationSeconds, RemainingDurationSeconds, StartTimestampUnix, IsRunning, SoundName)
                VALUES ('corrupt-id', 'Bad', 60, 60, 0, 0, 'Alert_01');
                """;
            cmd.ExecuteNonQuery();
        }

        var loaded = repo.LoadAllTimers();
        Assert.Single(loaded);
        Assert.Equal(validId, loaded[0].Id);
    }

    [Fact]
    public void SaveTimer_Null_ThrowsArgumentNullException()
    {
        using var db = TestDatabase.Create("timer_null");
        var repo = new TimerPersistenceRepository(db.DbPath);

        Assert.Throws<ArgumentNullException>(() => repo.SaveTimer(null!, 0));
    }
}

