#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ConfigStudio.Modules.Checklist;

public sealed class ChecklistDataService
{
    private static readonly Regex HexColorRegex = new(@"^#[0-9A-Fa-f]{6}$", RegexOptions.Compiled);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public string DataFilePath { get; }

    public ChecklistDataService(string? dataDirectory = null)
    {
        var baseDir = string.IsNullOrWhiteSpace(dataDirectory)
            ? AppContext.BaseDirectory
            : dataDirectory;

        Directory.CreateDirectory(baseDir);
        DataFilePath = Path.Combine(baseDir, ChecklistDefaults.DataFileName);
    }

    public ChecklistData Load(out string? warning)
    {
        warning = null;

        if (!File.Exists(DataFilePath))
        {
            var initial = ChecklistDefaults.CreateDefaultData();
            Save(initial, out _);
            return initial;
        }

        try
        {
            var json = File.ReadAllText(DataFilePath, Encoding.UTF8);
            var raw = JsonSerializer.Deserialize<ChecklistData>(json, JsonOptions);
            if (raw is null)
                throw new InvalidDataException("Pusty plik danych JSON.");

            return Sanitize(raw);
        }
        catch (Exception ex)
        {
            try
            {
                var backupPath = $"{DataFilePath}.{DateTime.Now:yyyyMMdd_HHmmss}.bak";
                File.Copy(DataFilePath, backupPath, overwrite: true);
                warning = $"Nie udało się odczytać danych ({ex.Message}). Kopia zapisana w: {Path.GetFileName(backupPath)}";
            }
            catch
            {
                warning = $"Nie udało się odczytać danych ({ex.Message}). Załadowano listę domyślną.";
            }

            return ChecklistDefaults.CreateDefaultData();
        }
    }

    public bool Save(ChecklistData data, out string? error)
    {
        error = null;
        try
        {
            var dir = Path.GetDirectoryName(DataFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            var tmpPath = DataFilePath + ".tmp";
            var json = JsonSerializer.Serialize(data, JsonOptions);
            File.WriteAllText(tmpPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tmpPath, DataFilePath, overwrite: true);
            return true;
        }
        catch (Exception ex)
        {
            error = $"Błąd zapisu: {ex.Message}";
            return false;
        }
    }

    private static ChecklistData Sanitize(ChecklistData raw)
    {
        var validCatIds = new HashSet<string>(
            ChecklistDefaults.Categories.Select(c => c.Id),
            StringComparer.Ordinal);

        var priorities = new List<PriorityItem>();
        var seenPrioIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenPrioNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (raw.Priorities is not null)
        {
            var idx = 1;
            foreach (var p in raw.Priorities)
            {
                var name = (p.Name ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(name) || seenPrioNames.Contains(name))
                    continue;

                var id = (p.Id ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(id) || seenPrioIds.Contains(id))
                {
                    do { id = $"p{idx++}"; }
                    while (seenPrioIds.Contains(id));
                }

                var color = HexColorRegex.IsMatch(p.Color ?? string.Empty)
                    ? p.Color!.ToUpperInvariant()
                    : "#64748B";

                priorities.Add(new PriorityItem { Id = id, Name = name, Color = color });
                seenPrioIds.Add(id);
                seenPrioNames.Add(name);
            }
        }

        if (priorities.Count == 0)
            priorities = ChecklistDefaults.CreateDefaultPriorities();

        var defaultPrioId = priorities[0].Id;
        var validPrioIds = new HashSet<string>(priorities.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);

        var programs = new List<ProgramEntry>();
        var usedIds = new HashSet<int>();
        var nextId = 1;

        if (raw.Programs is not null)
        {
            foreach (var p in raw.Programs)
            {
                var name = (p.Name ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(name))
                    continue;

                var id = p.Id;
                if (id <= 0 || usedIds.Contains(id))
                {
                    while (usedIds.Contains(nextId))
                        nextId++;
                    id = nextId++;
                }
                usedIds.Add(id);

                var cat = validCatIds.Contains(p.Category ?? string.Empty) ? p.Category! : "Other";
                var prio = validPrioIds.Contains(p.Priority ?? string.Empty)
                    ? priorities.First(x => x.Id.Equals(p.Priority, StringComparison.OrdinalIgnoreCase)).Id
                    : defaultPrioId;

                programs.Add(new ProgramEntry
                {
                    Id = id,
                    Name = name,
                    Category = cat,
                    Priority = prio,
                    Installed = p.Installed,
                    Url = (p.Url ?? string.Empty).Trim(),
                    Note = (p.Note ?? string.Empty).Trim(),
                    Highlight = p.Highlight
                });
            }
        }

        return new ChecklistData
        {
            Priorities = priorities,
            Programs = programs
        };
    }

    public static bool OpenUrlSafely(string? rawUrl, out string? error)
    {
        error = null;
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            error = "Brak adresu URL.";
            return false;
        }

        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            error = "Dozwolone są wyłącznie adresy http:// i https://.";
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            error = $"Nie udało się otworzyć przeglądarki: {ex.Message}";
            return false;
        }
    }
}
