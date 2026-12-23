using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace Tymra.UI;

public static class SingleInstanceLock
{
    private const string MutexName = "Global\\Tymra_SingleInstance_Mutex";
    private static Mutex? _mutex;

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    private const int SW_RESTORE = 9;

    public static bool TryAcquire()
    {
        _mutex = new Mutex(true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            BringExistingInstanceToForeground();
            return false;
        }
        return true;
    }

    public static void BringExistingInstanceToForeground()
    {
        try
        {
            // If called from inside the running main instance, directly restore its own window
            if (MainWindow.Current != null)
            {
                IntPtr mainHwnd = WinRT.Interop.WindowNative.GetWindowHandle(MainWindow.Current);
                if (mainHwnd != IntPtr.Zero)
                {
                    if (IsIconic(mainHwnd))
                    {
                        ShowWindow(mainHwnd, SW_RESTORE);
                    }
                    SetForegroundWindow(mainHwnd);
                    return;
                }
            }

            var current = Process.GetCurrentProcess();
            foreach (var process in Process.GetProcessesByName(current.ProcessName))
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
        catch
        {
            // Fallback
        }
    }

    public static void Release()
    {
        _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        _mutex = null;
    }
}