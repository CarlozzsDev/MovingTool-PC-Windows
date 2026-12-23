using System;
using System.IO;

namespace ConfigStudio.Services;

public class LogService
{
    private readonly object _lock = new();
    private readonly string _logDir;

    public LogService()
    {
        _logDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ConfigStudio",
            "logs");
        Directory.CreateDirectory(_logDir);
    }

    public void Info(string message) => Write("INFO", message);
    public void Warn(string message) => Write("WARN", message);
    public void Error(string message, Exception? ex = null)
        => Write("ERROR", ex is null ? message : $"{message} | {ex.GetType().Name}: {ex.Message}");

    private void Write(string level, string message)
    {
        var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}";
        var filePath = Path.Combine(_logDir, $"app-{DateTime.Now:yyyy-MM-dd}.log");

        lock (_lock)
        {
            File.AppendAllText(filePath, line + Environment.NewLine);
        }
    }
}