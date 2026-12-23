using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using ConfigStudio.Models;

namespace ConfigStudio.Services;

public class BetterfoxPresetService
{
    private const string SmoothfoxMarkerText = "Enter your scrolling overrides below this line:";
    private const string SmoothfoxSectionText = "SECTION: SMOOTHFOX";
    private const string OverridesHeaderText = "START: MY OVERRIDES";
    private const string OverridesMarkerText = "Enter your personal overrides below this line:";
    private const string EndMarkerText = "END: BETTERFOX";

    private static readonly Regex PrefLineRegex = new(
        @"^\s*(?<slashes>//+\s*)?(?<call>user_pref\(\s*""(?<key>[^""]+)""\s*,\s*(?<value>""(?:\\.|[^""\\])*""|'(?:\\.|[^'\\])*'|[^);]+)\s*\)\s*;)\s*(?<tail>.*)$",
        RegexOptions.Compiled);

    private static readonly Regex SectionHeaderRegex = new(
        @"^\s*\*?\s*SECTION:\s*(.+?)\s*\*?\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex OptionHeaderRegex = new(
        @"^\s*\*?\s*OPTION:\s*(.+?)\s*\*?\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex PrefHeaderRegex = new(
        @"^//+\s*PREF:\s*(.+?)\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex VersionRegex = new(
        @"version\s*:\s*([A-Za-z0-9._-]+)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex ConfigStudioGroupCommentRegex = new(
        @"^//\s*\[[^\]]+\.js\]\s*",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Regex SmoothfoxTagCommentRegex = new(
        @"^//\s*Smoothfox:\s*(.+?)\s*$",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly Dictionary<string, string> PolishSectionNames = new(StringComparer.OrdinalIgnoreCase)
    {
        // Fastfox (nagłówki z user.js)
        ["GENERAL"] = "Ogólne",
        ["GFX"] = "Grafika (GFX)",
        ["MEDIA CACHE"] = "Cache multimediów",
        ["IMAGE CACHE"] = "Cache obrazów",
        ["NETWORKING"] = "Sieć",

        // Securefox
        ["TRACKING PROTECTION"] = "Ochrona przed śledzeniem",
        ["OSCP & CERTS / HPKP (HTTP Public Key Pinning)"] = "OCSP, certyfikaty i HPKP",
        ["SSL (Secure Sockets Layer) / TLS (Transport Layer Security)"] = "SSL / TLS",
        ["FINGERPRINT PROTECTION (FPP)"] = "Ochrona odcisku przeglądarki (FPP)",
        ["RESIST FINGERPRINTING (RFP)"] = "Blokowanie fingerprintingu (RFP)",
        ["DISK AVOIDANCE"] = "Unikanie zapisu na dysk",
        ["SANITIZE HISTORY"] = "Czyszczenie historii",
        ["SHUTDOWN & SANITIZING"] = "Czyszczenie przy zamykaniu",
        ["SPECULATIVE LOADING"] = "Wstępne połączenia i prefetch",
        ["SEARCH / URL BAR"] = "Wyszukiwanie i pasek adresu",
        ["HTTPS-FIRST POLICY"] = "Polityka HTTPS-First",
        ["HTTPS-ONLY MODE"] = "Tryb tylko HTTPS",
        ["DNS-over-HTTPS"] = "DNS over HTTPS (DoH)",
        ["PROXY / SOCKS / IPv6"] = "Proxy, SOCKS i IPv6",
        ["PASSWORDS"] = "Hasła i logowanie",
        ["ADDRESS + CREDIT CARD MANAGER"] = "Adresy i karty płatnicze",
        ["EXTENSIONS"] = "Rozszerzenia",
        ["HEADERS / REFERERS"] = "Nagłówki i referer",
        ["CONTAINERS"] = "Kontenery kart",
        ["WEBRTC"] = "WebRTC",
        ["PLUGINS"] = "Wtyczki i DRM",
        ["JIT & WASM"] = "JIT i WebAssembly",
        ["VARIOUS"] = "Różne (PDF, konsola, BITS)",
        ["SAFE BROWSING (SB)"] = "Safe Browsing",
        ["MOZILLA"] = "Ustawienia Mozilli i uprawnienia",
        ["TELEMETRY"] = "Telemetria",
        ["EXPERIMENTS"] = "Eksperymenty i badania",
        ["CRASH REPORTS"] = "Raporty awarii",
        ["DETECTION"] = "Wykrywanie sieci i agent",

        // Peskyfox
        ["MOZILLA UI"] = "Interfejs Mozilli",
        ["THEME ADJUSTMENTS"] = "Motyw i wygląd",
        ["AI"] = "Funkcje AI",
        ["TRANSLATIONS"] = "Tłumaczenia stron",
        ["FULLSCREEN NOTICE"] = "Powiadomienie pełnego ekranu",
        ["FONT APPEARANCE"] = "Wygląd czcionek",
        ["URL BAR"] = "Pasek adresu",
        ["AUTOPLAY"] = "Autoodtwarzanie",
        ["NEW TAB PAGE"] = "Nowa karta",
        ["POCKET"] = "Pocket",
        ["DOWNLOADS"] = "Pobieranie plików",
        ["PDF"] = "Czytnik PDF",
        ["DOM (DOCUMENT OBJECT MODEL)"] = "Zachowanie okien (DOM)",
        ["TAB BEHAVIOR"] = "Karty i zakładki",
        ["KEYBOARD AND SHORTCUTS"] = "Klawiatura i skróty",
        ["ACCESSIBILITY AND USABILITY"] = "Dostępność i wygoda",
        ["BOOKMARK MANAGEMENT"] = "Zakładki",
        ["ZOOM AND DISPLAY SETTINGS"] = "Powiększenie i wyświetlanie",
        ["DEVELOPER TOOLS"] = "Narzędzia deweloperskie",
        ["IMAGE AND MEDIA HANDLING"] = "Obrazy i multimedia"
    };

    private readonly PathResolverService _pathResolver;
    private readonly SettingsService _settingsService;
    private readonly FirefoxProfileService _profileService;
    private readonly LogService _log;

    public string DefaultSourceDirectory { get; }

    public BetterfoxPresetService(
        PathResolverService pathResolver,
        SettingsService settingsService,
        FirefoxProfileService profileService,
        LogService log)
    {
        _pathResolver = pathResolver;
        _settingsService = settingsService;
        _profileService = profileService;
        _log = log;

        DefaultSourceDirectory = _pathResolver.Resolve(@"%LOCALAPPDATA%\ConfigStudio\betterfox");
    }

    public string GetActiveSourceDirectory()
    {
        var configured = _settingsService.Current.BetterfoxSourceDirectory;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            try
            {
                var resolved = _pathResolver.Resolve(configured);
                if (Directory.Exists(resolved))
                    return resolved;

                _log.Warn($"Zapisany folder Betterfox nie istnieje (używam domyślnego): {resolved}");
            }
            catch (Exception ex)
            {
                _log.Error($"Nieprawidłowa ścieżka BetterfoxSourceDirectory: {configured}", ex);
            }
        }

        var localPack = Path.Combine(AppContext.BaseDirectory, "Betterfox");
        if (Directory.Exists(localPack) && Directory.EnumerateFiles(localPack, "*.js").Any())
            return localPack;

        Directory.CreateDirectory(DefaultSourceDirectory);
        return DefaultSourceDirectory;
    }

    public void SaveSourceDirectory(string fullDirectoryPath)
    {
        var portable = _profileService.ToPortablePath(fullDirectoryPath);
        _settingsService.Current.BetterfoxSourceDirectory = portable;
        _settingsService.Save();
    }

    public string ReadFileContent(string fullPath) => File.ReadAllText(fullPath, Encoding.UTF8);

    public BetterfoxPresetBundle LoadBundle(string? overrideDirectory = null)
    {
        var directory = string.IsNullOrWhiteSpace(overrideDirectory)
            ? GetActiveSourceDirectory()
            : Path.GetFullPath(overrideDirectory);

        var noneOption = CreateNoneSmoothfoxOption();

        if (!Directory.Exists(directory))
        {
            return new BetterfoxPresetBundle
            {
                SourceDirectory = directory,
                DirectoryExists = false,
                SmoothfoxOptions = new List<SmoothfoxOption> { noneOption }
            };
        }

        BetterfoxFileInfo? combinedUserJs = null;
        BetterfoxFileInfo? smoothfoxFile = null;
        var moduleFiles = new List<BetterfoxFileInfo>();
        var prefBlocks = new List<BetterfoxPrefBlock>();
        var smoothfoxOptions = new List<SmoothfoxOption> { noneOption };

        foreach (var filePath in Directory.EnumerateFiles(directory, "*.js"))
        {
            var fileName = Path.GetFileName(filePath);

            if (fileName.Equals("user.js", StringComparison.OrdinalIgnoreCase))
            {
                combinedUserJs = InspectFileInfo(filePath, isCombined: true, isSmoothfox: false);
                continue;
            }

            if (fileName.Equals("Smoothfox.js", StringComparison.OrdinalIgnoreCase))
            {
                smoothfoxFile = InspectFileInfo(filePath, isCombined: false, isSmoothfox: true);
                smoothfoxOptions.AddRange(ParseSmoothfoxFile(filePath));
                continue;
            }

            var info = InspectFileInfo(filePath, isCombined: false, isSmoothfox: false);
            moduleFiles.Add(info);
            prefBlocks.AddRange(ParseConfigFileBlocks(filePath));
        }

        moduleFiles = moduleFiles
            .OrderBy(m => m.SortOrder)
            .ThenBy(m => m.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var fileOrder = moduleFiles
            .Select((m, idx) => (m.FileName, idx))
            .ToDictionary(x => x.FileName, x => x.idx, StringComparer.OrdinalIgnoreCase);

        prefBlocks = prefBlocks
            .OrderBy(b => fileOrder.GetValueOrDefault(b.FileName, 999))
            .ToList();

        var warnings = new List<string>();
        var hasFastfox = moduleFiles.Any(m => m.FileName.Equals("Fastfox.js", StringComparison.OrdinalIgnoreCase));
        if (!hasFastfox && (combinedUserJs is not null || moduleFiles.Count > 0))
            warnings.Add("Brak Fastfox.js w folderze (gdy go dodasz, jego opcje pojawią się automatycznie).");

        var versions = new List<BetterfoxFileInfo?> { combinedUserJs, smoothfoxFile }
            .Concat(moduleFiles)
            .Where(f => f is not null && !string.IsNullOrWhiteSpace(f.Version))
            .Select(f => f!.Version)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (versions.Count > 1)
            warnings.Add($"Pliki pochodzą z różnych wersji Betterfoxa ({string.Join(", ", versions.Select(v => "v" + v))}).");

        return new BetterfoxPresetBundle
        {
            SourceDirectory = directory,
            DirectoryExists = true,
            CombinedUserJs = combinedUserJs,
            SmoothfoxFile = smoothfoxFile,
            ModuleFiles = moduleFiles,
            PrefBlocks = prefBlocks,
            SmoothfoxOptions = smoothfoxOptions,
            WarningNote = string.Join(" ", warnings)
        };
    }

    public BetterfoxEditorState AnalyzeEditorContent(string? content)
    {
        var lines = SplitLines(content ?? string.Empty);
        var (smoothIdx, smoothEnd, overridesIdx, overridesEnd) = LocateMarkers(lines);

        var basePrefs = new Dictionary<string, string>(StringComparer.Ordinal);
        var smoothPrefs = new Dictionary<string, string>(StringComparer.Ordinal);
        var overridePrefs = new Dictionary<string, string>(StringComparer.Ordinal);
        var detectedSmoothfoxLabel = string.Empty;

        var baseEnd = lines.Count;
        if (smoothIdx >= 0)
            baseEnd = FindBannerStartBefore(lines, smoothIdx);
        else if (overridesIdx >= 0)
            baseEnd = FindBannerStartBefore(lines, overridesIdx);

        CollectActivePrefs(lines, 0, Math.Clamp(baseEnd, 0, lines.Count), basePrefs);

        if (smoothIdx >= 0)
        {
            CollectActivePrefs(lines, smoothIdx + 1, smoothEnd, smoothPrefs);
            for (var i = smoothIdx + 1; i < smoothEnd; i++)
            {
                var tagMatch = SmoothfoxTagCommentRegex.Match(lines[i].Trim());
                if (tagMatch.Success)
                {
                    detectedSmoothfoxLabel = tagMatch.Groups[1].Value.Trim();
                    break;
                }
            }
        }

        if (overridesIdx >= 0)
            CollectActivePrefs(lines, overridesIdx + 1, overridesEnd, overridePrefs);

        return new BetterfoxEditorState
        {
            HasSmoothfoxMarker = smoothIdx >= 0,
            HasOverridesMarker = overridesIdx >= 0,
            BasePrefs = basePrefs,
            SmoothfoxPrefs = smoothPrefs,
            OverridePrefs = overridePrefs,
            DetectedSmoothfoxLabel = detectedSmoothfoxLabel
        };
    }

    public string EnsureBetterfoxMarkers(string content)
    {
        var newline = DetectNewline(content);
        var lines = SplitLines(content);
        var (smoothIdx, _, overridesIdx, _) = LocateMarkers(lines);

        if (smoothIdx >= 0 && overridesIdx >= 0)
            return content;

        var updated = new List<string>(lines);

        if (smoothIdx < 0 && overridesIdx >= 0)
        {
            var insertAt = FindBannerStartBefore(updated, overridesIdx);
            if (insertAt > 0 && !string.IsNullOrWhiteSpace(updated[insertAt - 1]))
                updated.Insert(insertAt++, string.Empty);

            var smoothBlock = BuildSmoothfoxSectionTemplate();
            updated.InsertRange(insertAt, smoothBlock);
            return string.Join(newline, updated);
        }

        if (updated.Count > 0 && !string.IsNullOrWhiteSpace(updated[^1]))
            updated.Add(string.Empty);

        if (smoothIdx < 0)
            updated.AddRange(BuildSmoothfoxSectionTemplate());

        if (overridesIdx < 0)
        {
            updated.AddRange(BuildOverridesSectionTemplate());
            updated.AddRange(BuildEndTemplate());
        }

        return string.Join(newline, updated);
    }

    public string UpsertPrefsInMyOverrides(
        string currentUserJs,
        IReadOnlyList<BetterfoxPrefLine> prefsToAdd,
        string? groupLabel = null)
    {
        var withMarkers = EnsureBetterfoxMarkers(currentUserJs);
        var newline = DetectNewline(withMarkers);
        var lines = SplitLines(withMarkers);
        var (_, _, overridesIdx, overridesEnd) = LocateMarkers(lines);

        if (overridesIdx < 0)
            return withMarkers;

        var sectionLines = lines.Skip(overridesIdx + 1).Take(Math.Max(0, overridesEnd - overridesIdx - 1)).ToList();
        TrimTrailingEmptyLines(sectionLines);

        // Deduplikacja po kluczu w ramach jednego wstawienia (gdy w bloku byłby ten sam klucz)
        var deduped = new List<BetterfoxPrefLine>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var pref in prefsToAdd)
        {
            if (seen.Add(pref.Key))
                deduped.Add(pref);
        }

        var linesToAppend = new List<string>();

        foreach (var pref in deduped)
        {
            var targetLine = FormatPrefLine(pref);
            var existingIdx = FindActivePrefLineIndex(sectionLines, pref.Key);

            if (existingIdx >= 0)
            {
                sectionLines[existingIdx] = targetLine;
            }
            else
            {
                linesToAppend.Add(targetLine);
            }
        }

        if (linesToAppend.Count > 0)
        {
            if (sectionLines.Count > 0 && !string.IsNullOrWhiteSpace(sectionLines[^1]))
                sectionLines.Add(string.Empty);

            if (!string.IsNullOrWhiteSpace(groupLabel))
                sectionLines.Add($"// {groupLabel.Trim()}");

            sectionLines.AddRange(linesToAppend);
        }

        return ReplaceLineRange(lines, overridesIdx + 1, overridesEnd, sectionLines, newline);
    }

    public string RemoveKeysFromMyOverrides(string currentUserJs, IEnumerable<string> keysToRemove)
    {
        var keys = new HashSet<string>(keysToRemove, StringComparer.Ordinal);
        if (keys.Count == 0)
            return currentUserJs;

        var newline = DetectNewline(currentUserJs);
        var lines = SplitLines(currentUserJs);
        var (_, _, overridesIdx, overridesEnd) = LocateMarkers(lines);

        if (overridesIdx < 0)
            return currentUserJs;

        var sectionLines = new List<string>();
        for (var i = overridesIdx + 1; i < overridesEnd; i++)
        {
            var line = lines[i];
            var match = PrefLineRegex.Match(line);
            if (match.Success && !match.Groups["slashes"].Success && keys.Contains(match.Groups["key"].Value))
                continue;

            sectionLines.Add(line);
        }

        CleanupOrphanConfigStudioHeaders(sectionLines);
        TrimTrailingEmptyLines(sectionLines);

        return ReplaceLineRange(lines, overridesIdx + 1, overridesEnd, sectionLines, newline);
    }

    public string ClearMyOverrides(string currentUserJs)
    {
        var newline = DetectNewline(currentUserJs);
        var lines = SplitLines(currentUserJs);
        var (_, _, overridesIdx, overridesEnd) = LocateMarkers(lines);

        if (overridesIdx < 0)
            return currentUserJs;

        return ReplaceLineRange(lines, overridesIdx + 1, overridesEnd, Array.Empty<string>(), newline);
    }

    public string ApplySmoothfoxSection(string currentUserJs, SmoothfoxOption? option)
    {
        var withMarkers = EnsureBetterfoxMarkers(currentUserJs);
        var newline = DetectNewline(withMarkers);
        var lines = SplitLines(withMarkers);
        var (smoothIdx, smoothEnd, _, _) = LocateMarkers(lines);

        if (smoothIdx < 0)
            return withMarkers;

        if (option is null || option.IsNoneOption)
            return ReplaceLineRange(lines, smoothIdx + 1, smoothEnd, Array.Empty<string>(), newline);

        var enabledPrefs = option.Preferences.Where(p => p.IsEnabled).ToList();
        var sectionLines = new List<string>();

        if (enabledPrefs.Count > 0)
        {
            sectionLines.Add($"// Smoothfox: {option.Title}");
            foreach (var pref in enabledPrefs)
            {
                var call = pref.BuildEffectiveCall();
                sectionLines.Add(string.IsNullOrWhiteSpace(pref.Comment)
                    ? call
                    : $"{call} // {pref.Comment}");
            }
        }

        return ReplaceLineRange(lines, smoothIdx + 1, smoothEnd, sectionLines, newline);
    }

    private BetterfoxFileInfo InspectFileInfo(string filePath, bool isCombined, bool isSmoothfox)
    {
        var fileName = Path.GetFileName(filePath);
        var version = string.Empty;
        var active = 0;
        var optional = 0;

        try
        {
            var inHeaderBlock = false;
            var lineNo = 0;

            foreach (var rawLine in File.ReadLines(filePath, Encoding.UTF8))
            {
                lineNo++;
                var trimmed = rawLine.Trim();

                if (lineNo <= 20 && string.IsNullOrEmpty(version))
                {
                    var vMatch = VersionRegex.Match(trimmed);
                    if (vMatch.Success)
                        version = vMatch.Groups[1].Value;
                }

                if (trimmed.StartsWith("/*"))
                    inHeaderBlock = true;

                if (inHeaderBlock)
                {
                    if (trimmed.Contains("*/", StringComparison.Ordinal))
                        inHeaderBlock = false;
                    continue;
                }

                var match = PrefLineRegex.Match(rawLine);
                if (!match.Success)
                    continue;

                if (match.Groups["slashes"].Success)
                    optional++;
                else
                    active++;
            }
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd odczytu metadanych pliku Betterfox: {filePath}", ex);
        }

        return new BetterfoxFileInfo
        {
            FileName = fileName,
            FullPath = filePath,
            Version = version,
            ActivePrefCount = active,
            OptionalPrefCount = optional,
            SortOrder = GetFileSortOrder(fileName),
            IsCombinedUserJs = isCombined,
            IsSmoothfox = isSmoothfox
        };
    }

    private List<BetterfoxPrefBlock> ParseConfigFileBlocks(string filePath)
    {
        var fileName = Path.GetFileName(filePath);
        var blocks = new List<BetterfoxPrefBlock>();

        try
        {
            var currentSection = "GENERAL";
            var currentSectionDisplay = GetPolishSectionTitle(currentSection);

            string? currentTitle = null;
            var descLines = new List<string>();
            var warningLines = new List<string>();
            var prefs = new List<BetterfoxPrefLine>();
            var inBlockComment = false;
            var counter = 0;

            void FlushBlock()
            {
                if (currentTitle is null || prefs.Count == 0)
                {
                    currentTitle = null;
                    descLines.Clear();
                    warningLines.Clear();
                    prefs = new List<BetterfoxPrefLine>();
                    return;
                }

                counter++;
                var description = string.Join(" ", descLines).Trim();
                var warning = string.Join(" ", warningLines).Trim();
                var searchParts = new StringBuilder();
                searchParts.Append(fileName).Append(' ')
                    .Append(currentSection).Append(' ')
                    .Append(currentSectionDisplay).Append(' ')
                    .Append(currentTitle).Append(' ')
                    .Append(description).Append(' ')
                    .Append(warning);

                foreach (var p in prefs)
                    searchParts.Append(' ').Append(p.Key).Append(' ').Append(p.Value).Append(' ').Append(p.Comment);

                blocks.Add(new BetterfoxPrefBlock
                {
                    Id = $"{fileName}:{counter}",
                    FileName = fileName,
                    SectionName = currentSection,
                    SectionDisplayTitle = currentSectionDisplay,
                    Title = currentTitle,
                    Description = description,
                    WarningText = warning,
                    SearchIndex = searchParts.ToString(),
                    Prefs = prefs
                });

                currentTitle = null;
                descLines.Clear();
                warningLines.Clear();
                prefs = new List<BetterfoxPrefLine>();
            }

            foreach (var rawLine in File.ReadLines(filePath, Encoding.UTF8))
            {
                var trimmed = rawLine.Trim();
                if (trimmed.Length == 0)
                    continue;

                var isLineComment = trimmed.StartsWith("//");
                var startsBlock = !isLineComment && trimmed.StartsWith("/*");
                var endsBlock = !isLineComment && (inBlockComment || startsBlock) && trimmed.Contains("*/", StringComparison.Ordinal);

                if (inBlockComment || startsBlock)
                {
                    var secMatch = SectionHeaderRegex.Match(trimmed.Trim('*', '/', ' '));
                    if (secMatch.Success)
                    {
                        FlushBlock();
                        currentSection = secMatch.Groups[1].Value.Trim();
                        currentSectionDisplay = GetPolishSectionTitle(currentSection);
                    }

                    if (startsBlock && !endsBlock)
                        inBlockComment = true;
                    else if (inBlockComment && endsBlock)
                        inBlockComment = false;
                    continue;
                }

                var prefHeaderMatch = PrefHeaderRegex.Match(trimmed);
                if (prefHeaderMatch.Success)
                {
                    FlushBlock();
                    currentTitle = prefHeaderMatch.Groups[1].Value
                        .TrimEnd('*', '/', ' ')
                        .Trim();
                    continue;
                }

                var prefMatch = PrefLineRegex.Match(rawLine);
                if (prefMatch.Success)
                {
                    if (currentTitle is null)
                        currentTitle = prefMatch.Groups["key"].Value;

                    var isCommented = prefMatch.Groups["slashes"].Success;
                    var call = prefMatch.Groups["call"].Value.Trim();
                    var key = prefMatch.Groups["key"].Value.Trim();
                    var value = prefMatch.Groups["value"].Value.Trim();
                    var comment = CleanInlineTail(prefMatch.Groups["tail"].Value);

                    prefs.Add(new BetterfoxPrefLine
                    {
                        FileName = fileName,
                        SectionName = currentSection,
                        BlockTitle = currentTitle,
                        Key = key,
                        Value = value,
                        RawCall = call,
                        Comment = comment,
                        OriginallyActive = !isCommented
                    });
                    continue;
                }

                if (isLineComment && currentTitle is not null && prefs.Count == 0)
                {
                    var text = trimmed.TrimStart('/', ' ', '\t');
                    if (string.IsNullOrWhiteSpace(text))
                        continue;

                    if (text.StartsWith("[WARNING]", StringComparison.OrdinalIgnoreCase) ||
                        text.StartsWith("[!]", StringComparison.OrdinalIgnoreCase) ||
                        text.StartsWith("[SETUP-HARDEN]", StringComparison.OrdinalIgnoreCase))
                    {
                        if (warningLines.Count < 2)
                            warningLines.Add(text);
                    }
                    else if (!ShouldSkipDescriptionLine(text) && descLines.Count < 3)
                    {
                        descLines.Add(text);
                    }
                }
            }

            FlushBlock();
            _log.Info($"Sparsowano {fileName}: {blocks.Count} bloków PREF.");
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd parsowania pliku Betterfox: {filePath}", ex);
        }

        return blocks;
    }

    private List<SmoothfoxOption> ParseSmoothfoxFile(string smoothfoxPath)
    {
        var options = new List<SmoothfoxOption>();

        try
        {
            SmoothfoxOption? current = null;
            var inBlockComment = false;
            var notes = new List<string>();
            var index = 0;

            void Flush()
            {
                if (current is not null && current.Preferences.Count > 0)
                    options.Add(current);
                current = null;
                notes.Clear();
            }

            foreach (var rawLine in File.ReadLines(smoothfoxPath, Encoding.UTF8))
            {
                var trimmed = rawLine.Trim();
                if (trimmed.Length == 0)
                    continue;

                var isLineComment = trimmed.StartsWith("//");
                var startsBlock = !isLineComment && trimmed.StartsWith("/*");
                var endsBlock = !isLineComment && (inBlockComment || startsBlock) && trimmed.Contains("*/", StringComparison.Ordinal);

                if (inBlockComment || startsBlock)
                {
                    var optMatch = OptionHeaderRegex.Match(trimmed.Trim('*', '/', ' '));
                    if (optMatch.Success)
                    {
                        Flush();
                        index++;
                        var rawTitle = optMatch.Groups[1].Value.Trim();
                        var (refreshHint, polishDesc) = DescribeKnownSmoothfoxOption(rawTitle);

                        current = new SmoothfoxOption
                        {
                            Id = $"smoothfox-{index}",
                            Title = rawTitle,
                            RefreshHint = refreshHint,
                            Description = polishDesc
                        };
                    }

                    if (startsBlock && !endsBlock)
                        inBlockComment = true;
                    else if (inBlockComment && endsBlock)
                        inBlockComment = false;
                    continue;
                }

                var prefMatch = PrefLineRegex.Match(rawLine);
                if (prefMatch.Success && current is not null)
                {
                    var key = prefMatch.Groups["key"].Value.Trim();
                    var value = prefMatch.Groups["value"].Value.Trim();
                    var comment = CleanInlineTail(prefMatch.Groups["tail"].Value);

                    current.Preferences.Add(new SmoothfoxPrefItem
                    {
                        Key = key,
                        Value = value,
                        EditableValue = value,
                        Comment = comment,
                        IsEnabled = true
                    });
                    continue;
                }

                if (isLineComment && current is not null && string.IsNullOrWhiteSpace(current.Description))
                {
                    var cleaned = trimmed.TrimStart('/', ' ', '\t');
                    if (!string.IsNullOrWhiteSpace(cleaned) &&
                        !cleaned.StartsWith("credit:", StringComparison.OrdinalIgnoreCase) &&
                        !cleaned.StartsWith("[", StringComparison.Ordinal) &&
                        notes.Count < 2)
                    {
                        notes.Add(cleaned);
                    }
                }
            }

            Flush();
            _log.Info($"Sparsowano Smoothfox.js: {options.Count} opcji.");
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd parsowania Smoothfox.js: {smoothfoxPath}", ex);
        }

        return options;
    }

    private static (int SmoothIdx, int SmoothEnd, int OverridesIdx, int OverridesEnd) LocateMarkers(IReadOnlyList<string> lines)
    {
        var smoothIdx = -1;
        var overridesHeaderIdx = -1;
        var overridesIdx = -1;
        var endHeaderIdx = -1;

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            if (smoothIdx < 0 && line.Contains(SmoothfoxMarkerText, StringComparison.OrdinalIgnoreCase))
                smoothIdx = i;
            if (overridesHeaderIdx < 0 && line.Contains(OverridesHeaderText, StringComparison.OrdinalIgnoreCase))
                overridesHeaderIdx = i;
            if (overridesIdx < 0 && line.Contains(OverridesMarkerText, StringComparison.OrdinalIgnoreCase))
                overridesIdx = i;
            if (endHeaderIdx < 0 && line.Contains(EndMarkerText, StringComparison.OrdinalIgnoreCase))
                endHeaderIdx = i;
        }

        var smoothEnd = smoothIdx >= 0
            ? overridesHeaderIdx > smoothIdx
                ? FindBannerStartBefore(lines, overridesHeaderIdx)
                : overridesIdx > smoothIdx
                    ? FindBannerStartBefore(lines, overridesIdx)
                    : endHeaderIdx > smoothIdx
                        ? FindBannerStartBefore(lines, endHeaderIdx)
                        : lines.Count
            : -1;

        var overridesEnd = overridesIdx >= 0
            ? endHeaderIdx > overridesIdx
                ? FindBannerStartBefore(lines, endHeaderIdx)
                : lines.Count
            : -1;

        return (smoothIdx, smoothEnd, overridesIdx, overridesEnd);
    }

    private static void CollectActivePrefs(
        IReadOnlyList<string> lines,
        int start,
        int end,
        Dictionary<string, string> target)
    {
        for (var i = start; i < end; i++)
        {
            var match = PrefLineRegex.Match(lines[i]);
            if (!match.Success || match.Groups["slashes"].Success)
                continue;

            var key = match.Groups["key"].Value.Trim();
            var value = match.Groups["value"].Value.Trim();
            target[key] = value;
        }
    }

    private static int FindActivePrefLineIndex(IReadOnlyList<string> lines, string key)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            var match = PrefLineRegex.Match(lines[i]);
            if (match.Success && !match.Groups["slashes"].Success &&
                string.Equals(match.Groups["key"].Value.Trim(), key, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    private static void CleanupOrphanConfigStudioHeaders(List<string> lines)
    {
        for (var i = lines.Count - 1; i >= 0; i--)
        {
            if (!ConfigStudioGroupCommentRegex.IsMatch(lines[i].Trim()))
                continue;

            var hasPrefBelow = false;
            for (var j = i + 1; j < lines.Count; j++)
            {
                var nextTrim = lines[j].Trim();
                if (nextTrim.Length == 0)
                    continue;
                if (ConfigStudioGroupCommentRegex.IsMatch(nextTrim))
                    break;

                hasPrefBelow = true;
                break;
            }

            if (!hasPrefBelow)
                lines.RemoveAt(i);
        }

        // Usuń powtarzające się puste linie
        for (var i = lines.Count - 1; i > 0; i--)
        {
            if (string.IsNullOrWhiteSpace(lines[i]) && string.IsNullOrWhiteSpace(lines[i - 1]))
                lines.RemoveAt(i);
        }
    }

    private static void TrimTrailingEmptyLines(List<string> lines)
    {
        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1]))
            lines.RemoveAt(lines.Count - 1);

        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[0]))
            lines.RemoveAt(0);
    }

    private static string ReplaceLineRange(
        IReadOnlyList<string> lines,
        int contentStart,
        int contentEnd,
        IReadOnlyList<string> newContentLines,
        string newline)
    {
        var result = new List<string>(lines.Count + newContentLines.Count + 2);
        for (var i = 0; i < contentStart; i++)
            result.Add(lines[i]);

        result.AddRange(newContentLines);

        if (contentEnd < lines.Count && (newContentLines.Count == 0 || !string.IsNullOrWhiteSpace(newContentLines[^1])))
            result.Add(string.Empty);

        for (var i = contentEnd; i < lines.Count; i++)
            result.Add(lines[i]);

        return string.Join(newline, result);
    }

    private static int FindBannerStartBefore(IReadOnlyList<string> lines, int headerLineIndex)
    {
        if (headerLineIndex > 0 && lines[headerLineIndex - 1].TrimStart().StartsWith("/*"))
            return headerLineIndex - 1;
        return headerLineIndex;
    }

    private static List<string> BuildSmoothfoxSectionTemplate() => new()
    {
        "/****************************************************************************",
        $" * {SmoothfoxSectionText}                                                       *",
        "****************************************************************************/",
        "// visit https://github.com/yokoffing/Betterfox/blob/main/Smoothfox.js",
        $"// {SmoothfoxMarkerText}",
        string.Empty
    };

    private static List<string> BuildOverridesSectionTemplate() => new()
    {
        "/****************************************************************************",
        $" * {OverridesHeaderText}                                                      *",
        "****************************************************************************/",
        "// visit https://github.com/yokoffing/Betterfox/wiki/Common-Overrides",
        "// visit https://github.com/yokoffing/Betterfox/wiki/Optional-Hardening",
        $"// {OverridesMarkerText}",
        string.Empty
    };

    private static List<string> BuildEndTemplate() => new()
    {
        "/****************************************************************************",
        $" * {EndMarkerText}                                                           *",
        "****************************************************************************/"
    };

    private static string FormatPrefLine(BetterfoxPrefLine pref)
        => string.IsNullOrWhiteSpace(pref.Comment)
            ? pref.RawCall
            : $"{pref.RawCall} // {pref.Comment}";

    private static string CleanInlineTail(string tail)
    {
        var comment = tail.Trim();
        if (comment.StartsWith("//"))
            comment = comment[2..].Trim();
        else if (comment.StartsWith("/*"))
            comment = comment.Trim('/', '*', ' ');

        return comment;
    }

    private static bool ShouldSkipDescriptionLine(string text)
    {
        return Regex.IsMatch(text, @"^\[\d+\]") ||
               text.StartsWith("http", StringComparison.OrdinalIgnoreCase) ||
               text.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ||
               text.StartsWith("[TEST]", StringComparison.OrdinalIgnoreCase) ||
               text.StartsWith("[ABOUT]", StringComparison.OrdinalIgnoreCase) ||
               text.StartsWith("[STATS]", StringComparison.OrdinalIgnoreCase) ||
               text.StartsWith("[INFOGRAPHIC]", StringComparison.OrdinalIgnoreCase) ||
               text.StartsWith("[EXAMPLE]", StringComparison.OrdinalIgnoreCase) ||
               text.StartsWith("[ALTERNATIVE]", StringComparison.OrdinalIgnoreCase);
    }

    private static List<string> SplitLines(string content)
        => content.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n').ToList();

    private static string DetectNewline(string content)
        => content.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";

    private static SmoothfoxOption CreateNoneSmoothfoxOption() => new()
    {
        Id = "none",
        Title = "Brak (domyślnie — bez Smoothfox)",
        Description = "Zostawia sekcję SMOOTHFOX pustą (domyślne przewijanie Firefoxa, jak w oryginalnym user.js).",
        IsNoneOption = true
    };

    private static (string RefreshHint, string PolishDescription) DescribeKnownSmoothfoxOption(string title)
    {
        if (title.Contains("SHARPEN", StringComparison.OrdinalIgnoreCase))
            return ("Uniwersalne", "Lekkie wyostrzenie i przyspieszenie reakcji przewijania bez zmiany fizyki (msdPhysics wyłączone).");

        if (title.Contains("INSTANT", StringComparison.OrdinalIgnoreCase))
            return ("60 Hz+", "Szybkie, responsywne przewijanie (większy krok kółka myszy: domyślnie 275, zakres 250–400).");

        if (title.Contains("ZEN", StringComparison.OrdinalIgnoreCase))
            return ("120 Hz+", "Płynne przewijanie w stylu Zen z fizyką sprężyn (msdPhysics włączone, domyślny krok 200).");

        if (title.Contains("NATURAL", StringComparison.OrdinalIgnoreCase))
            return ("120 Hz+", "Naturalne płynne przewijanie zbliżone do Chrome (Windows Scrolling Personality / Smooth Scrolling, krok 300).");

        if (title.Contains("SMOOTH SCROLLING", StringComparison.OrdinalIgnoreCase))
            return ("90 Hz+", "Płynne przewijanie z włączonym msdPhysics i krokiem 300 (zakres 250–400).");

        return (string.Empty, string.Empty);
    }

    private static string GetPolishSectionTitle(string rawSection)
    {
        if (PolishSectionNames.TryGetValue(rawSection.Trim(), out var polish))
            return polish;

        return rawSection;
    }

    private static int GetFileSortOrder(string fileName)
    {
        if (fileName.Equals("Fastfox.js", StringComparison.OrdinalIgnoreCase))
            return 1;
        if (fileName.Equals("Securefox.js", StringComparison.OrdinalIgnoreCase))
            return 2;
        if (fileName.Equals("Peskyfox.js", StringComparison.OrdinalIgnoreCase))
            return 3;
        return 10;
    }
}