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

        if (!OperatingSystem.IsWindows())
        {
            Assert.Null(info);
            return;
        }

        // In headless, locked, or sandboxed sessions GetForegroundWindow() may legitimately return IntPtr.Zero.
        if (info != null)
        {
            Assert.False(string.IsNullOrWhiteSpace(info.WindowTitle));
            Assert.False(string.IsNullOrWhiteSpace(info.ProcessName));
            Assert.True(info.ProcessId > 0);
        }
    }

    [Fact]
    public void SampleForegroundWindow_AndGetLastExternalWindow_AreSafeAndIgnoreSelfProcess()
    {
        var tracker = new Win32WindowTracker();
        Assert.Null(tracker.GetLastExternalWindow());

        uint selfPid = (uint)Environment.ProcessId;
        tracker.SampleForegroundWindow(ignoreProcessId: selfPid);

        var last = tracker.GetLastExternalWindow();
        if (last != null)
        {
            Assert.NotEqual(selfPid, last.ProcessId);
            Assert.False(last.ProcessName.Equals("LockApp", StringComparison.OrdinalIgnoreCase));
            Assert.False(string.IsNullOrWhiteSpace(last.WindowTitle));
        }
    }
}