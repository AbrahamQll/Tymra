using System;
using Tymra.Core;
using Xunit;

namespace Tymra.Core.Tests;

public class Win32WindowTrackerTests
{
    [Fact]
    public void GetActiveWindow_ExecutesWithoutException()
    {
        var tracker = new Win32WindowTracker();
        var info = tracker.GetActiveWindow();

        if (OperatingSystem.IsWindows())
        {
            Assert.NotNull(info);
            Assert.False(string.IsNullOrWhiteSpace(info.ProcessName));
            Assert.True(info.ProcessId > 0);
        }
        else
        {
            Assert.Null(info);
        }
    }
}