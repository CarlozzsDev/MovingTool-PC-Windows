using System;
using System.IO;
using System.Text;

namespace ConfigStudio.Services;

public class BackupService
{
    private readonly LogService _log;
    private readonly string _backupRoot;

    public BackupService(LogService log)
    {
        _log = log;
        _backupRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ConfigStudio",
            "backups");
        Directory.CreateDirectory(_backupRoot);
    }

    public string GetModuleBackupDirectory(string moduleId)
    {
        var moduleDir = Path.Combine(_backupRoot, moduleId);
        Directory.CreateDirectory(moduleDir);
        return moduleDir;
    }

    public string? CreateBackup(string sourceFilePath, string moduleId)
    {
        if (!File.Exists(sourceFilePath))
        {
            _log.Info($"Brak pliku do backupu (zostanie utworzony): {sourceFilePath}");
            return null;
        }

        var moduleDir = GetModuleBackupDirectory(moduleId);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var fileName = Path.GetFileName(sourceFilePath);
        var backupPath = Path.Combine(moduleDir, $"{stamp}_{fileName}.bak");

        File.Copy(sourceFilePath, backupPath, overwrite: true);
        _log.Info($"Utworzono backup: {backupPath}");
        return backupPath;
    }

    public string SaveTextBackup(string fileName, string content, string moduleId)
    {
        var moduleDir = GetModuleBackupDirectory(moduleId);
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var backupPath = Path.Combine(moduleDir, $"{stamp}_{fileName}.bak");

        File.WriteAllText(backupPath, content, Encoding.UTF8);
        _log.Info($"Utworzono backup: {backupPath}");
        return backupPath;
    }
}