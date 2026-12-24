using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Tymra.UI;

public static class SingleInstanceLock
{
    private const string MutexName = "Local\\Tymra_SingleInstance_Mutex";
    private static Mutex? _mutex;
    private static bool _ownsMutex;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    private const int SW_RESTORE = 9;

    public static bool TryAcquire()
    {
        var mutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            mutex.Dispose();
            BringExistingInstanceToForeground();
            return false;
        }
        _mutex = mutex;
        _ownsMutex = true;
        return true;
    }

    public static void BringExistingInstanceToForeground()
    {
        try
        {
            // If called from inside the running main instance, marshal onto its UI thread
            var mainWin = MainWindow.Current;
            if (mainWin != null)
            {
                var dq = mainWin.DispatcherQueue;
                if (dq != null && !dq.HasThreadAccess)
                {
                    dq.TryEnqueue(BringCurrentMainWindowToForeground);
                    return;
                }

                BringCurrentMainWindowToForeground();
                return;
            }

            using var current = Process.GetCurrentProcess();
            var processes = Process.GetProcessesByName(current.ProcessName);
            try
            {
                foreach (var process in processes)
                {
                    if (process.Id != current.Id && process.MainWindowHandle != IntPtr.Zero)
                    {
                        IntPtr handle = process.MainWindowHandle;
                        if (IsIconic(handle))
                        {
                            ShowWindow(handle, SW_RESTORE);
                        }
                        SetForegroundWindow(handle);
                        break;
                    }
                }
            }
            finally
            {
                foreach (var process in processes)
                {
                    try { process.Dispose(); } catch { }
                }
            }
        }
        catch (Exception ex)
        {
            AppLogger.LogWarning("FOREGROUND", $"BringExistingInstanceToForeground failed: {ex.Message}");
        }
    }

    private static void BringCurrentMainWindowToForeground()
    {
        try
        {
            var mainWin = MainWindow.Current;
            if (mainWin == null) return;

            IntPtr mainHwnd = WinRT.Interop.WindowNative.GetWindowHandle(mainWin);
            if (mainHwnd != IntPtr.Zero)
            {
                if (IsIconic(mainHwnd))
                {
                    ShowWindow(mainHwnd, SW_RESTORE);
                }
                SetForegroundWindow(mainHwnd);
            }
        }
        catch (Exception ex)
        {
            AppLogger.LogWarning("FOREGROUND", $"BringCurrentMainWindowToForeground failed: {ex.Message}");
        }
    }

    public static void Release()
    {
        var mutex = _mutex;
        bool owns = _ownsMutex;
        _mutex = null;
        _ownsMutex = false;
        if (mutex != null)
        {
            if (owns)
            {
                try { mutex.ReleaseMutex(); } catch { }
            }
            mutex.Dispose();
        }
    }
}