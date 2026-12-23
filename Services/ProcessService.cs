using System;
using System.Diagnostics;

namespace ConfigStudio.Services;

public class ProcessService
{
    private readonly LogService _log;

    public ProcessService(LogService log)
    {
        _log = log;
    }

    public bool IsRunning(string processName)
    {
        var procs = Process.GetProcessesByName(processName);
        try
        {
            return procs.Length > 0;
        }
        finally
        {
            foreach (var p in procs) p.Dispose();
        }
    }

    public bool TryCloseGracefully(string processName, int timeoutMs = 5000)
    {
        var procs = Process.GetProcessesByName(processName);
        if (procs.Length == 0) return true;

        try
        {
            foreach (var p in procs)
            {
                if (p.MainWindowHandle != IntPtr.Zero)
                    p.CloseMainWindow();
            }

            var deadline = Environment.TickCount64 + timeoutMs;
            var allClosed = true;

            foreach (var p in procs)
            {
                var remaining = (int)Math.Max(0, deadline - Environment.TickCount64);
                if (!p.WaitForExit(remaining))
                    allClosed = false;
            }

            _log.Info($"Zamykanie procesu '{processName}': sukces={allClosed}");
            return allClosed;
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd zamykania procesu '{processName}'", ex);
            return false;
        }
        finally
        {
            foreach (var p in procs) p.Dispose();
        }
    }
}