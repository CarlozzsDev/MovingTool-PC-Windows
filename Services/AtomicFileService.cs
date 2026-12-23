using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace ConfigStudio.Services;

public class AtomicFileService
{
    private readonly BackupService _backup;
    private readonly LogService _log;

    public AtomicFileService(BackupService backup, LogService log)
    {
        _backup = backup;
        _log = log;
    }

    public void WriteTextAtomically(string targetPath, string content, string moduleId)
    {
        WriteBytesAtomically(targetPath, Encoding.UTF8.GetBytes(content), moduleId);
    }

    public void WriteBytesAtomically(string targetPath, byte[] data, string moduleId)
    {
        var dir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        var expectedHash = Convert.ToHexString(SHA256.HashData(data));

        try
        {
            using (var fs = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(data, 0, data.Length);
                fs.Flush(true);
            }

            var actualHash = ComputeFileHash(tempPath);
            if (!string.Equals(expectedHash, actualHash, StringComparison.Ordinal))
                throw new InvalidDataException("Suma SHA-256 pliku tymczasowego nie zgadza się.");

            _backup.CreateBackup(targetPath, moduleId);
            File.Move(tempPath, targetPath, overwrite: true);

            _log.Info($"Zapisano atomowo: {targetPath} (SHA-256: {actualHash[..12]}...)");
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd zapisu atomowego: {targetPath}", ex);
            if (File.Exists(tempPath))
                File.Delete(tempPath);
            throw;
        }
    }

    private static string ComputeFileHash(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }
}