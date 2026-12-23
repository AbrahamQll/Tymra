using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Tymra.Core;

public record ActiveWindowInfo(
    string WindowTitle,
    string ProcessName,
    uint ProcessId
);

public class Win32WindowTracker
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    private ActiveWindowInfo? _lastExternalWindow;
    private readonly object _lock = new();

    public void SampleForegroundWindow(uint? ignoreProcessId = null)
    {
        var current = GetActiveWindow();
        if (current == null) return;
        uint selfPid = ignoreProcessId ?? (uint)Environment.ProcessId;
        if (current.ProcessId != selfPid)
        {
            lock (_lock)
            {
                _lastExternalWindow = current;
            }
        }
    }

    public ActiveWindowInfo? GetLastExternalWindow()
    {
        lock (_lock)
        {
            return _lastExternalWindow;
        }
    }

    public ActiveWindowInfo? GetActiveWindow()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        IntPtr handle = GetForegroundWindow();
        if (handle == IntPtr.Zero)
        {
            return null;
        }

        var sb = new StringBuilder(512);
        if (GetWindowText(handle, sb, sb.Capacity) <= 0)
        {
            return null;
        }

        GetWindowThreadProcessId(handle, out uint processId);
        if (processId == 0)
        {
            return null;
        }

        string processName = "Unknown";
        try
        {
            using var proc = Process.GetProcessById((int)processId);
            processName = proc.ProcessName;
        }
        catch
        {
            // Process may have exited between API calls
        }

        return new ActiveWindowInfo(
            WindowTitle: sb.ToString(),
            ProcessName: processName,
            ProcessId: processId
        );
    }
}