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
    private const int MaxWindowTitleLength = 4096;

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowTextLength(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetWindowText(IntPtr hWnd, StringBuilder lpString, int nMaxCount);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumChildWindows(IntPtr hWndParent, EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    private ActiveWindowInfo? _lastExternalWindow;
    private readonly object _lock = new();

    public void SampleForegroundWindow(uint? ignoreProcessId = null)
    {
        var current = GetActiveWindow();
        if (current == null) return;

        // Clear stale tracked window when the Windows lock screen takes foreground
        if (current.ProcessName.Equals("LockApp", StringComparison.OrdinalIgnoreCase))
        {
            lock (_lock)
            {
                _lastExternalWindow = null;
            }
            return;
        }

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

        int titleLength = GetWindowTextLength(handle);
        if (titleLength <= 0)
        {
            return null;
        }

        int capacity = Math.Min(titleLength, MaxWindowTitleLength) + 1;
        var sb = new StringBuilder(capacity);
        if (GetWindowText(handle, sb, sb.Capacity) <= 0)
        {
            return null;
        }

        GetWindowThreadProcessId(handle, out uint processId);
        if (processId == 0)
        {
            return null;
        }

        string? processName = TryGetProcessName(processId);
        if (string.IsNullOrWhiteSpace(processName))
        {
            return null;
        }

        // Resolve hosted UWP / Microsoft Store app child CoreWindow process
        if (processName.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
        {
            var resolved = ResolveUwpChildProcess(handle, processId);
            if (resolved.HasValue)
            {
                processId = resolved.Value.ProcessId;
                processName = resolved.Value.ProcessName;
            }
        }

        return new ActiveWindowInfo(
            WindowTitle: sb.ToString(),
            ProcessName: processName,
            ProcessId: processId
        );
    }

    private static string? TryGetProcessName(uint processId)
    {
        try
        {
            using var proc = Process.GetProcessById((int)processId);
            return proc.ProcessName;
        }
        catch
        {
            // Process may have exited or access may be denied between Win32 calls.
            return null;
        }
    }

    private static (uint ProcessId, string ProcessName)? ResolveUwpChildProcess(IntPtr parentHandle, uint hostPid)
    {
        uint coreWindowPid = 0;
        uint fallbackChildPid = 0;

        EnumWindowsProc callback = (childHwnd, _) =>
        {
            GetWindowThreadProcessId(childHwnd, out uint childPid);
            if (childPid == 0 || childPid == hostPid)
            {
                return true;
            }

            var classSb = new StringBuilder(64);
            if (GetClassName(childHwnd, classSb, classSb.Capacity) > 0 &&
                classSb.ToString().Equals("Windows.UI.Core.CoreWindow", StringComparison.Ordinal))
            {
                coreWindowPid = childPid;
                return false; // Found exact CoreWindow; stop enumerating
            }

            if (fallbackChildPid == 0)
            {
                fallbackChildPid = childPid;
            }

            return true;
        };

        EnumChildWindows(parentHandle, callback, IntPtr.Zero);
        GC.KeepAlive(callback);

        uint resolvedPid = coreWindowPid != 0 ? coreWindowPid : fallbackChildPid;
        if (resolvedPid == 0)
        {
            return null;
        }

        string? childName = TryGetProcessName(resolvedPid);
        return string.IsNullOrWhiteSpace(childName) ? null : (resolvedPid, childName);
    }
}
