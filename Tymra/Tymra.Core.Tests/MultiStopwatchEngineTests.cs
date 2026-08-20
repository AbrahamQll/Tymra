using System;
using System.Collections.Generic;
using System.Threading;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class MultiStopwatchEngineTests
{
    [Fact]
    public void RestoreStopwatchSession_RestoresElapsedDurationAndContinues()
    {
        var manager = new MultiStopwatchEngine();
        Guid id = Guid.NewGuid();

        var laps = new List<LapEntry>
        {
            new LapEntry(1, 600000000, 600000000, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1), false, false)
        };

        manager.RestoreStopwatchSession(id, "Restored Runner", TimeSpan.FromMinutes(5), isRunning: true, laps);

        var sw = manager.GetStopwatch(id);
        Assert.NotNull(sw);
        Assert.True(sw.IsRunning);
        Assert.True(sw.TotalElapsed.TotalMinutes >= 5.0);
        Assert.Single(sw.Laps);
    }
}