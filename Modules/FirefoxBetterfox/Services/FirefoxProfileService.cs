using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ConfigStudio.Models;

namespace ConfigStudio.Services;

public class FirefoxProfileService
{
    private readonly PathResolverService _pathResolver;
    private readonly SettingsService _settingsService;
    private readonly LogService _log;

    public string FirefoxRoot { get; }
    public string ProfilesRoot { get; }
    public string ProfilesIniPath { get; }

    public FirefoxProfileService(
        PathResolverService pathResolver,
        SettingsService settingsService,
        LogService log)
    {
        _pathResolver = pathResolver;
        _settingsService = settingsService;
        _log = log;

        FirefoxRoot = _pathResolver.Resolve(@"%APPDATA%\Mozilla\Firefox");
        ProfilesRoot = Path.Combine(FirefoxRoot, "Profiles");
        ProfilesIniPath = Path.Combine(FirefoxRoot, "profiles.ini");
    }

    public IReadOnlyList<FirefoxProfileInfo> DiscoverProfiles()
    {
        var entries = new Dictionary<string, ProfileEntry>(StringComparer.OrdinalIgnoreCase);

        // 1. Odczyt profiles.ini (oficjalna lista profili Firefoxa)
        ParseProfilesIni(entries);

        // 2. Skan folderu %APPDATA%\Mozilla\Firefox\Profiles (awaryjnie, gdyby profiles.ini był niepełny)
        ScanProfilesDirectory(entries);

        // 3. Sprawdzenie profilu zapisanego ręcznie w settings.json (np. folder testowy / portable)
        var configuredFullPath = TryResolveConfiguredPath();
        if (!string.IsNullOrEmpty(configuredFullPath))
        {
            if (Directory.Exists(configuredFullPath))
            {
                var entry = GetOrAddEntry(entries, configuredFullPath);
                entry.IsConfigured = true;
            }
            else
            {
                _log.Warn($"Zapisany profil Firefoxa nie istnieje na tym komputerze (pomijam): {configuredFullPath}");
            }
        }

        // Zwracamy tylko istniejące katalogi, posortowane sensownie
        var result = entries.Values
            .Where(e => Directory.Exists(e.FullPath))
            .Select(e => BuildProfileInfo(e.FullPath, e.Name, e.IsDefault, e.IsConfigured))
            .OrderByDescending(p => p.IsConfiguredInSettings)
            .ThenByDescending(p => p.IsDefault)
            .ThenByDescending(p => p.HasUserJs)
            .ThenByDescending(p => p.HasPrefsJs)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return result;
    }

    public FirefoxProfileInfo? GetActiveProfile()
    {
        var profiles = DiscoverProfiles();
        return profiles.FirstOrDefault(p => p.IsConfiguredInSettings)
               ?? profiles.FirstOrDefault(p => p.IsDefault)
               ?? profiles.FirstOrDefault();
    }

    public FirefoxProfileInfo BuildProfileInfo(
        string fullPath,
        string? nameHint = null,
        bool isDefault = false,
        bool isConfigured = false)
    {
        var normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fullPath));
        var dirName = Path.GetFileName(normalized);
        var displayName = string.IsNullOrWhiteSpace(nameHint) ? dirName : $"{nameHint} ({dirName})";

        return new FirefoxProfileInfo
        {
            Name = displayName,
            FullPath = normalized,
            PortablePath = ToPortablePath(normalized),
            IsDefault = isDefault,
            IsConfiguredInSettings = isConfigured,
            HasPrefsJs = File.Exists(Path.Combine(normalized, "prefs.js")),
            HasUserJs = File.Exists(Path.Combine(normalized, "user.js")),
            HasChromeFolder = Directory.Exists(Path.Combine(normalized, "chrome"))
        };
    }

    public string ReadUserJs(FirefoxProfileInfo profile)
    {
        if (!File.Exists(profile.UserJsPath))
            return string.Empty;

        return File.ReadAllText(profile.UserJsPath, Encoding.UTF8);
    }

    public string ToPortablePath(string fullPath)
    {
        var normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(fullPath));

        var appData = Path.TrimEndingDirectorySeparator(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData));
        if (!string.IsNullOrEmpty(appData) &&
            normalized.StartsWith(appData + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return $@"%APPDATA%\{normalized[(appData.Length + 1)..]}";
        }

        var userProfile = Path.TrimEndingDirectorySeparator(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        if (!string.IsNullOrEmpty(userProfile) &&
            normalized.StartsWith(userProfile + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return $@"%USERPROFILE%\{normalized[(userProfile.Length + 1)..]}";
        }

        return normalized;
    }

    private string? TryResolveConfiguredPath()
    {
        var raw = _settingsService.Current.FirefoxProfilePath;
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        try
        {
            return Path.TrimEndingDirectorySeparator(_pathResolver.Resolve(raw));
        }
        catch (Exception ex)
        {
            _log.Error($"Nieprawidłowa ścieżka FirefoxProfilePath w settings.json: {raw}", ex);
            return null;
        }
    }

    private void ParseProfilesIni(Dictionary<string, ProfileEntry> entries)
    {
        if (!File.Exists(ProfilesIniPath))
        {
            _log.Info($"Brak pliku profiles.ini: {ProfilesIniPath}");
            return;
        }

        try
        {
            string? currentSection = null;
            var sectionData = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            void FlushSection()
            {
                if (currentSection is null || sectionData.Count == 0)
                    return;

                if (currentSection.StartsWith("Install", StringComparison.OrdinalIgnoreCase))
                {
                    if (sectionData.TryGetValue("Default", out var defaultRel) &&
                        !string.IsNullOrWhiteSpace(defaultRel))
                    {
                        var full = NormalizeIniPath(defaultRel, !Path.IsPathRooted(defaultRel));
                        var entry = GetOrAddEntry(entries, full);
                        entry.IsDefault = true;
                    }
                }
                else if (currentSection.StartsWith("Profile", StringComparison.OrdinalIgnoreCase))
                {
                    if (sectionData.TryGetValue("Path", out var rawPath) &&
                        !string.IsNullOrWhiteSpace(rawPath))
                    {
                        var isRelative = sectionData.TryGetValue("IsRelative", out var relFlag)
                            ? relFlag.Trim() == "1"
                            : !Path.IsPathRooted(rawPath);

                        var full = NormalizeIniPath(rawPath, isRelative);
                        var entry = GetOrAddEntry(entries, full);

                        if (sectionData.TryGetValue("Name", out var name) && !string.IsNullOrWhiteSpace(name))
                            entry.Name = name.Trim();

                        if (sectionData.TryGetValue("Default", out var defFlag) && defFlag.Trim() == "1")
                            entry.IsDefault = true;
                    }
                }
            }

            foreach (var rawLine in File.ReadAllLines(ProfilesIniPath, Encoding.UTF8))
            {
                var line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#'))
                    continue;

                if (line.StartsWith('[') && line.EndsWith(']'))
                {
                    FlushSection();
                    currentSection = line[1..^1].Trim();
                    sectionData.Clear();
                    continue;
                }

                var eqIndex = line.IndexOf('=');
                if (eqIndex > 0)
                {
                    var key = line[..eqIndex].Trim();
                    var value = line[(eqIndex + 1)..].Trim();
                    sectionData[key] = value;
                }
            }

            FlushSection();
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd odczytu profiles.ini: {ProfilesIniPath}", ex);
        }
    }

    private void ScanProfilesDirectory(Dictionary<string, ProfileEntry> entries)
    {
        if (!Directory.Exists(ProfilesRoot))
            return;

        try
        {
            foreach (var dir in Directory.EnumerateDirectories(ProfilesRoot))
            {
                var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir));
                var folderName = Path.GetFileName(full);

                var looksLikeProfile =
                    File.Exists(Path.Combine(full, "prefs.js")) ||
                    File.Exists(Path.Combine(full, "user.js")) ||
                    folderName.Contains(".default", StringComparison.OrdinalIgnoreCase);

                if (looksLikeProfile)
                    GetOrAddEntry(entries, full);
            }
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd skanowania folderu profili: {ProfilesRoot}", ex);
        }
    }

    private string NormalizeIniPath(string rawPath, bool isRelative)
    {
        var cleaned = rawPath.Trim().Replace('/', Path.DirectorySeparatorChar);
        cleaned = Environment.ExpandEnvironmentVariables(cleaned);
        var combined = isRelative ? Path.Combine(FirefoxRoot, cleaned) : cleaned;
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(combined));
    }

    private static ProfileEntry GetOrAddEntry(Dictionary<string, ProfileEntry> map, string fullPath)
    {
        if (!map.TryGetValue(fullPath, out var entry))
        {
            entry = new ProfileEntry(fullPath);
            map[fullPath] = entry;
        }
        return entry;
    }

    private sealed class ProfileEntry(string fullPath)
    {
        public string FullPath { get; } = fullPath;
        public string? Name { get; set; }
        public bool IsDefault { get; set; }
        public bool IsConfigured { get; set; }
    }
}