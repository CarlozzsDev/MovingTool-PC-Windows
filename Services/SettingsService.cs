using System;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using ConfigStudio.Models;

namespace ConfigStudio.Services;

public class SettingsService
{
    private const string ModuleId = "settings";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly AtomicFileService _atomicFile;
    private readonly LogService _log;

    public string SettingsFilePath { get; }
    public AppSettings Current { get; private set; } = new();

    public SettingsService(
        AtomicFileService atomicFile,
        PathResolverService pathResolver,
        LogService log)
    {
        _atomicFile = atomicFile;
        _log = log;
        SettingsFilePath = pathResolver.Resolve(@"%LOCALAPPDATA%\ConfigStudio\settings.json");
    }

    public AppSettings Load()
    {
        if (!File.Exists(SettingsFilePath))
        {
            _log.Info($"Brak pliku settings.json — tworzę domyślny: {SettingsFilePath}");
            Current = new AppSettings();
            Save(Current);
            return Current;
        }

        try
        {
            var json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);

            if (loaded is null)
            {
                _log.Warn($"Plik settings.json był pusty (null) — używam domyślnych ustawień w pamięci: {SettingsFilePath}");
                Current = new AppSettings();
                return Current;
            }

            Current = loaded;
            _log.Info($"Wczytano ustawienia z: {SettingsFilePath}");
            return Current;
        }
        catch (JsonException ex)
        {
            _log.Error(
                $"Błędny format JSON w settings.json (używam domyślnych w pamięci i NIE nadpisuję pliku): {SettingsFilePath}",
                ex);
            Current = new AppSettings();
            return Current;
        }
        catch (Exception ex)
        {
            _log.Error($"Nie udało się odczytać settings.json: {SettingsFilePath}", ex);
            Current = new AppSettings();
            return Current;
        }
    }

    public void Save(AppSettings? settings = null)
    {
        if (settings is not null)
            Current = settings;

        var json = JsonSerializer.Serialize(Current, JsonOptions);
        _atomicFile.WriteTextAtomically(SettingsFilePath, json, ModuleId);
    }
}