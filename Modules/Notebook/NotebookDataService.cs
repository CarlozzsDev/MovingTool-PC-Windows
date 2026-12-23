#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Windows.Documents;

namespace ConfigStudio.Modules.Notebook;

public sealed class NotebookDataService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public string NotesDirectory { get; }
    public string IndexFilePath { get; }

    public NotebookDataService(string? dataDirectory = null)
    {
        var baseDir = string.IsNullOrWhiteSpace(dataDirectory)
            ? Path.Combine(AppContext.BaseDirectory, NotebookDefaults.NotesFolderName)
            : dataDirectory;

        Directory.CreateDirectory(baseDir);
        NotesDirectory = baseDir;
        IndexFilePath = Path.Combine(NotesDirectory, NotebookDefaults.IndexFileName);
    }

    public string GetNoteFilePath(NoteMetadata meta)
    {
        var safeFileName = Path.GetFileName(string.IsNullOrWhiteSpace(meta.FileName) ? $"{meta.Id}.xaml" : meta.FileName);
        return Path.Combine(NotesDirectory, safeFileName);
    }

    public NotesIndex LoadIndex(out string? warning)
    {
        warning = null;

        if (!File.Exists(IndexFilePath))
        {
            // Return empty index; NotebookViewModel seeds starter note with FlowDocument on UI thread
            return new NotesIndex();
        }

        try
        {
            var json = File.ReadAllText(IndexFilePath, Encoding.UTF8);
            var index = JsonSerializer.Deserialize<NotesIndex>(json, JsonOptions);
            if (index is null)
                throw new InvalidDataException("Plik notes_index.json był pusty.");

            var cleanNotes = new List<NoteMetadata>();
            var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var n in index.Notes ?? new List<NoteMetadata>())
            {
                var id = string.IsNullOrWhiteSpace(n.Id) ? Guid.NewGuid().ToString("N")[..12] : n.Id.Trim();
                if (!usedIds.Add(id))
                    continue;

                var fileName = string.IsNullOrWhiteSpace(n.FileName) ? $"{id}.xaml" : Path.GetFileName(n.FileName);
                cleanNotes.Add(new NoteMetadata
                {
                    Id = id,
                    Title = string.IsNullOrWhiteSpace(n.Title) ? "Bez tytułu" : n.Title.Trim(),
                    FileName = fileName,
                    Color = string.IsNullOrWhiteSpace(n.Color) ? "#3B82F6" : n.Color.Trim(),
                    Pinned = n.Pinned,
                    CreatedAt = n.CreatedAt == default ? DateTime.Now : n.CreatedAt,
                    UpdatedAt = n.UpdatedAt == default ? DateTime.Now : n.UpdatedAt,
                    Preview = n.Preview ?? string.Empty,
                    TotalTasks = Math.Max(0, n.TotalTasks),
                    DoneTasks = Math.Clamp(n.DoneTasks, 0, Math.Max(0, n.TotalTasks))
                });
            }

            return new NotesIndex { Notes = cleanNotes };
        }
        catch (Exception ex)
        {
            try
            {
                var bakPath = $"{IndexFilePath}.{DateTime.Now:yyyyMMdd_HHmmss}.bak";
                File.Copy(IndexFilePath, bakPath, overwrite: true);
                warning = $"Uszkodzony notes_index.json ({ex.Message}). Kopia: {Path.GetFileName(bakPath)}";
            }
            catch
            {
                warning = $"Błąd odczytu notes_index.json: {ex.Message}";
            }
            return new NotesIndex();
        }
    }

    public bool SaveIndex(NotesIndex index, out string? error)
    {
        error = null;
        try
        {
            Directory.CreateDirectory(NotesDirectory);
            var json = JsonSerializer.Serialize(index, JsonOptions);
            WriteTextAtomically(IndexFilePath, json);
            return true;
        }
        catch (Exception ex)
        {
            error = $"Błąd zapisu indeksu notatek: {ex.Message}";
            return false;
        }
    }

    public FlowDocument LoadDocument(NoteMetadata meta, out string? warning)
    {
        warning = null;
        var filePath = GetNoteFilePath(meta);

        if (!File.Exists(filePath))
            return NotebookDocumentHelper.CreateBaseDocument();

        try
        {
            var xaml = File.ReadAllText(filePath, Encoding.UTF8);
            return NotebookDocumentHelper.DeserializeFromXaml(xaml);
        }
        catch (Exception ex)
        {
            try
            {
                var bakPath = $"{filePath}.{DateTime.Now:yyyyMMdd_HHmmss}.bak";
                File.Copy(filePath, bakPath, overwrite: true);
                warning = $"Nie udało się odczytać notatki „{meta.Title}” ({ex.Message}). Kopia: {Path.GetFileName(bakPath)}";
            }
            catch
            {
                warning = $"Nie udało się odczytać notatki „{meta.Title}”: {ex.Message}";
            }
            return NotebookDocumentHelper.CreateBaseDocument();
        }
    }

    public bool SaveDocument(NoteMetadata meta, FlowDocument doc, out string? error)
    {
        error = null;
        try
        {
            Directory.CreateDirectory(NotesDirectory);
            var filePath = GetNoteFilePath(meta);
            var xaml = NotebookDocumentHelper.SerializeToXaml(doc);
            WriteTextAtomically(filePath, xaml);
            return true;
        }
        catch (Exception ex)
        {
            error = $"Błąd zapisu notatki: {ex.Message}";
            return false;
        }
    }

    public void DeleteNoteFile(NoteMetadata meta)
    {
        try
        {
            var filePath = GetNoteFilePath(meta);
            if (File.Exists(filePath))
                File.Delete(filePath);
        }
        catch
        {
            // Ignore cleanup failure for deleted note file
        }
    }

    public static void WriteTextAtomically(string path, string content)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        var tmpPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.WriteAllText(tmpPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tmpPath, path, overwrite: true);
        }
        catch
        {
            if (File.Exists(tmpPath))
                File.Delete(tmpPath);
            throw;
        }
    }
}
