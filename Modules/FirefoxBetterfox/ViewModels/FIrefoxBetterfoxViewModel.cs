using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ConfigStudio.Models;
using ConfigStudio.Services;
using Microsoft.Win32;

namespace ConfigStudio.ViewModels;

public partial class FirefoxBetterfoxViewModel : ObservableObject
{
    private const string ModuleId = "firefox-betterfox";
    private const string AllFilesLabel = "Wszystkie pliki";
    private const string KeepOpenOnLastTabPrefKey = "browser.tabs.closeWindowWithLastTab";

    private readonly FirefoxProfileService _profileService;
    private readonly BetterfoxPresetService _presetService;
    private readonly AtomicFileService _atomicFile;
    private readonly ProcessService _processService;
    private readonly SettingsService _settingsService;
    private readonly LogService _log;

    private BetterfoxFileInfo? _combinedUserJs;
    private List<BetterfoxPrefBlock> _allPrefBlocks = new();
    private bool _isLoading;
    private bool _isUpdatingFilters;
    private bool _isUpdatingEditor;
    private bool _isSyncingQuickOptions;

    // --- Profile Firefoxa ---
    public ObservableCollection<FirefoxProfileInfo> Profiles { get; } = new();

    [ObservableProperty]
    private FirefoxProfileInfo? _selectedProfile;

    [ObservableProperty]
    private string _profileDetailsText = "Nie wybrano profilu.";

    [ObservableProperty]
    private string _userJsContent = string.Empty;

    [ObservableProperty]
    private bool _autoCloseFirefoxBeforeWrite;

    [ObservableProperty]
    private bool _keepWindowOpenOnLastTab;

    [ObservableProperty]
    private string _firefoxProcessStatus = "Firefox: sprawdzam...";

    [ObservableProperty]
    private string _statusMessage = "Gotowy.";

    // --- Źródła Betterfox ---
    [ObservableProperty]
    private string _betterfoxSourceDirectory = string.Empty;

    [ObservableProperty]
    private string _betterfoxSourceStatus = "Sprawdzam pliki Betterfox...";

    [ObservableProperty]
    private string _betterfoxWarningNote = string.Empty;

    [ObservableProperty]
    private bool _hasBetterfoxWarning;

    [ObservableProperty]
    private bool _hasCombinedUserJs;

    [ObservableProperty]
    private string _editorSummaryText = string.Empty;

    // --- Zakładka MY OVERRIDES ---
    public ObservableCollection<string> FileFilters { get; } = new();

    [ObservableProperty]
    private string _selectedFileFilter = AllFilesLabel;

    public ObservableCollection<BetterfoxSectionFilterItem> SectionFilters { get; } = new();

    [ObservableProperty]
    private BetterfoxSectionFilterItem? _selectedSectionFilter;

    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private bool _onlyOptionalPrefs = true;

    public ObservableCollection<BetterfoxPrefBlock> FilteredPrefBlocks { get; } = new();

    [ObservableProperty]
    private string _filteredCountText = string.Empty;

    // --- Zakładka SMOOTHFOX ---
    public ObservableCollection<SmoothfoxOption> SmoothfoxOptions { get; } = new();

    [ObservableProperty]
    private SmoothfoxOption? _selectedSmoothfoxOption;

    public ObservableCollection<SmoothfoxPrefItem> SelectedSmoothfoxPrefs { get; } = new();

    [ObservableProperty]
    private bool _hasSelectedSmoothfoxPrefs;

    [ObservableProperty]
    private string _selectedSmoothfoxHeader = string.Empty;

    [ObservableProperty]
    private string _smoothfoxActiveCountText = string.Empty;

    public FirefoxBetterfoxViewModel(
        FirefoxProfileService profileService,
        BetterfoxPresetService presetService,
        AtomicFileService atomicFile,
        ProcessService processService,
        SettingsService settingsService,
        LogService log)
    {
        _profileService = profileService;
        _presetService = presetService;
        _atomicFile = atomicFile;
        _processService = processService;
        _settingsService = settingsService;
        _log = log;

        _isLoading = true;
        AutoCloseFirefoxBeforeWrite = _settingsService.Current.AutoCloseFirefoxBeforeWrite;
        _isLoading = false;

        LoadBetterfoxPresets();
        Refresh();
    }

    partial void OnAutoCloseFirefoxBeforeWriteChanged(bool value)
    {
        if (_isLoading)
            return;

        try
        {
            _settingsService.Current.AutoCloseFirefoxBeforeWrite = value;
            _settingsService.Save();
            StatusMessage = value
                ? "Zapisano: Firefox będzie zamykany automatycznie przed zapisem user.js."
                : "Zapisano: program zapyta przed zamknięciem Firefoxa.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Błąd zapisu ustawień: {ex.Message}";
        }
    }

    partial void OnKeepWindowOpenOnLastTabChanged(bool value)
    {
        if (_isLoading || _isSyncingQuickOptions || _isUpdatingEditor)
            return;

        try
        {
            if (value)
            {
                EnsureBaseLoadedIfEmpty();

                var pref = new BetterfoxPrefLine
                {
                    FileName = "Peskyfox.js",
                    SectionName = "TAB BEHAVIOR",
                    BlockTitle = "leave the browser window open even after you close the last tab",
                    Key = KeepOpenOnLastTabPrefKey,
                    Value = "false",
                    RawCall = $"user_pref(\"{KeepOpenOnLastTabPrefKey}\", false);",
                    Comment = "nie zamykaj okna po zamknięciu ostatniej karty",
                    OriginallyActive = false
                };

                var updated = _presetService.UpsertPrefsInMyOverrides(
                    UserJsContent,
                    new[] { pref },
                    "[Peskyfox.js] PREF: leave the browser window open even after you close the last tab");

                SetEditorText(updated);
                StatusMessage = $"Włączono w MY OVERRIDES: {KeepOpenOnLastTabPrefKey} = false (zapisz user.js, aby zastosować).";
            }
            else
            {
                var updated = _presetService.RemoveKeysFromMyOverrides(
                    UserJsContent,
                    new[] { KeepOpenOnLastTabPrefKey });

                // Gdyby baza user.js sama miała wartość false, jawnie przywróć domyślne true
                var stateAfter = _presetService.AnalyzeEditorContent(updated);
                if (stateAfter.BasePrefs.TryGetValue(KeepOpenOnLastTabPrefKey, out var baseVal) &&
                    string.Equals(baseVal.Trim(), "false", StringComparison.OrdinalIgnoreCase))
                {
                    var restorePref = new BetterfoxPrefLine
                    {
                        FileName = "Peskyfox.js",
                        SectionName = "TAB BEHAVIOR",
                        BlockTitle = "leave the browser window open even after you close the last tab",
                        Key = KeepOpenOnLastTabPrefKey,
                        Value = "true",
                        RawCall = $"user_pref(\"{KeepOpenOnLastTabPrefKey}\", true);",
                        Comment = "przywróć domyślne zamykanie okna z ostatnią kartą",
                        OriginallyActive = false
                    };

                    updated = _presetService.UpsertPrefsInMyOverrides(
                        updated,
                        new[] { restorePref },
                        "[Peskyfox.js] PREF: leave the browser window open even after you close the last tab");
                }

                SetEditorText(updated);
                StatusMessage = $"Wyłączono: {KeepOpenOnLastTabPrefKey} (przywrócono domyślne zamykanie okna z ostatnią kartą).";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Błąd zmiany opcji ostatniej karty: {ex.Message}";
        }
    }

    partial void OnUserJsContentChanged(string value)
    {
        if (_isUpdatingEditor)
            return;

        SyncBlocksWithEditor();
    }

    partial void OnSelectedFileFilterChanged(string value)
    {
        if (_isUpdatingFilters)
            return;

        RebuildSectionFilters();
        RefreshFilteredBlocks();
    }

    partial void OnSelectedSectionFilterChanged(BetterfoxSectionFilterItem? value)
    {
        if (_isUpdatingFilters)
            return;

        RefreshFilteredBlocks();
    }

    partial void OnSearchQueryChanged(string value)
    {
        if (_isUpdatingFilters)
            return;

        RefreshFilteredBlocks();
    }

    partial void OnOnlyOptionalPrefsChanged(bool value)
    {
        if (_isUpdatingFilters)
            return;

        RefreshFilteredBlocks();
    }

    partial void OnSelectedSmoothfoxOptionChanged(SmoothfoxOption? value)
    {
        UnsubscribeSmoothfoxPrefHandlers();
        SelectedSmoothfoxPrefs.Clear();

        if (value is not null && !value.IsNoneOption)
        {
            SelectedSmoothfoxHeader = $"Ustawienia dla: {value.Title}";
            foreach (var pref in value.Preferences)
            {
                pref.PropertyChanged += OnSmoothfoxPrefPropertyChanged;
                SelectedSmoothfoxPrefs.Add(pref);
            }
        }
        else
        {
            SelectedSmoothfoxHeader = string.Empty;
        }

        HasSelectedSmoothfoxPrefs = SelectedSmoothfoxPrefs.Count > 0;
        UpdateSmoothfoxCountText();
    }

    partial void OnSelectedProfileChanged(FirefoxProfileInfo? value)
    {
        if (value is null)
        {
            ProfileDetailsText = "Nie znaleziono profilu Firefoxa. Użyj przycisku \"Wybierz folder...\".";
            SetEditorText(string.Empty);
            return;
        }

        var prefsInfo = value.HasPrefsJs ? "tak" : "nie";
        var userJsInfo = value.HasUserJs ? "istnieje" : "jeszcze brak (utworzy się przy zapisie)";
        var chromeInfo = value.HasChromeFolder ? "tak" : "nie";

        ProfileDetailsText =
            $"Ścieżka: {value.FullPath}\n" +
            $"Postać przenośna: {value.PortablePath}\n" +
            $"Pliki: user.js ({userJsInfo}) | prefs.js ({prefsInfo}) | folder chrome ({chromeInfo})";

        try
        {
            if (value.HasUserJs)
            {
                SetEditorText(_profileService.ReadUserJs(value));
                StatusMessage = $"Wczytano obecny user.js z profilu: {value.Name}";
            }
            else if (_combinedUserJs is not null && File.Exists(_combinedUserJs.FullPath))
            {
                SetEditorText(_presetService.ReadFileContent(_combinedUserJs.FullPath));
                StatusMessage = "Profil nie miał jeszcze user.js — wczytano domyślny Betterfox user.js (bez Smoothfox) jako bazę.";
            }
            else
            {
                SetEditorText(string.Empty);
                StatusMessage = "Profil nie ma jeszcze user.js — wskaż folder z plikami Betterfox lub kliknij \"Wczytaj z pliku...\".";
            }
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd odczytu user.js: {value.UserJsPath}", ex);
            SetEditorText(string.Empty);
            StatusMessage = $"Nie udało się odczytać user.js: {ex.Message}";
        }
    }

    [RelayCommand]
    private void Refresh() => LoadProfiles(SelectedProfile?.FullPath);

    [RelayCommand]
    private void RefreshBetterfoxPresets() => LoadBetterfoxPresets();

    [RelayCommand]
    private void BrowseBetterfoxFolder()
    {
        var initialDir = Directory.Exists(BetterfoxSourceDirectory)
            ? BetterfoxSourceDirectory
            : Environment.GetFolderPath(Environment.SpecialFolder.Desktop);

        var dialog = new OpenFolderDialog
        {
            Title = "Wybierz folder z plikami Betterfox (user.js, Fastfox.js, Securefox.js, Peskyfox.js, Smoothfox.js)",
            InitialDirectory = initialDir
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FolderName))
            return;

        try
        {
            _presetService.SaveSourceDirectory(dialog.FolderName);
            LoadBetterfoxPresets(dialog.FolderName);
            StatusMessage = $"Zapisano folder Betterfox: {_settingsService.Current.BetterfoxSourceDirectory}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Błąd zapisu folderu Betterfox: {ex.Message}";
        }
    }

    [RelayCommand]
    private void OpenBetterfoxFolder()
    {
        if (string.IsNullOrWhiteSpace(BetterfoxSourceDirectory) || !Directory.Exists(BetterfoxSourceDirectory))
        {
            StatusMessage = "Folder z plikami Betterfox jeszcze nie istnieje.";
            return;
        }

        OpenInExplorer(BetterfoxSourceDirectory);
    }

    [RelayCommand]
    private void LoadBaseUserJs()
    {
        if (_combinedUserJs is null || !File.Exists(_combinedUserJs.FullPath))
        {
            StatusMessage = "Nie znaleziono bazowego pliku user.js w folderze Betterfox.";
            return;
        }

        try
        {
            if (!string.IsNullOrWhiteSpace(UserJsContent))
            {
                var confirm = MessageBox.Show(
                    "Załadowanie czystego user.js zastąpi obecną zawartość edytora (razem z obecnymi wpisami SMOOTHFOX i MY OVERRIDES).\n" +
                    "Twój plik na dysku pozostanie nietknięty, dopóki nie klikniesz \"Zapisz user.js\".\n\nKontynuować?",
                    "ConfigStudio — czysty Betterfox user.js",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);

                if (confirm != MessageBoxResult.Yes)
                    return;
            }

            SetEditorText(_presetService.ReadFileContent(_combinedUserJs.FullPath));
            StatusMessage = $"Załadowano czysty Betterfox user.js ({_combinedUserJs.VersionLabel}, bez Smoothfox).";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Błąd ładowania user.js: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ClearMyOverrides()
    {
        if (string.IsNullOrWhiteSpace(UserJsContent))
            return;

        var updated = _presetService.ClearMyOverrides(UserJsContent);
        SetEditorText(updated);
        StatusMessage = "Wyczyszczono sekcję START: MY OVERRIDES w edytorze (pamiętaj o \"Zapisz user.js\").";
    }

    [RelayCommand]
    private void TogglePref(BetterfoxPrefLine? pref)
    {
        if (pref is null)
            return;

        try
        {
            EnsureBaseLoadedIfEmpty();

            if (pref.IsInOverrides)
            {
                var updated = _presetService.RemoveKeysFromMyOverrides(UserJsContent, new[] { pref.Key });
                SetEditorText(updated);
                StatusMessage = $"Usunięto z MY OVERRIDES: {pref.Key}";
            }
            else
            {
                var groupLabel = $"[{pref.FileName}] PREF: {pref.BlockTitle}";
                var updated = _presetService.UpsertPrefsInMyOverrides(UserJsContent, new[] { pref }, groupLabel);
                SetEditorText(updated);
                StatusMessage = pref.HasDifferentValueInOverrides
                    ? $"Podmieniono wartość w MY OVERRIDES: {pref.Key} = {pref.Value}"
                    : $"Dodano do MY OVERRIDES: {pref.Key} = {pref.Value}";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Błąd modyfikacji MY OVERRIDES: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ToggleBlock(BetterfoxPrefBlock? block)
    {
        if (block is null || block.Prefs.Count == 0)
            return;

        try
        {
            EnsureBaseLoadedIfEmpty();

            if (block.AllInOverrides)
            {
                var keys = block.Prefs.Select(p => p.Key).Distinct(StringComparer.Ordinal);
                var updated = _presetService.RemoveKeysFromMyOverrides(UserJsContent, keys);
                SetEditorText(updated);
                StatusMessage = $"Usunięto blok z MY OVERRIDES: {block.Title}";
            }
            else
            {
                var groupLabel = $"[{block.FileName}] PREF: {block.Title}";
                var updated = _presetService.UpsertPrefsInMyOverrides(UserJsContent, block.Prefs, groupLabel);
                SetEditorText(updated);
                StatusMessage = $"Wstawiono blok do MY OVERRIDES: {block.Title} ({block.Prefs.Count} reguł).";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Błąd wstawiania bloku: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ApplySmoothfoxToEditor()
    {
        try
        {
            EnsureBaseLoadedIfEmpty();

            var updated = _presetService.ApplySmoothfoxSection(UserJsContent, SelectedSmoothfoxOption);
            SetEditorText(updated);

            if (SelectedSmoothfoxOption is null || SelectedSmoothfoxOption.IsNoneOption)
            {
                StatusMessage = "Wyczyszczono sekcję SMOOTHFOX w edytorze.";
            }
            else
            {
                var activeCount = SelectedSmoothfoxOption.Preferences.Count(p => p.IsEnabled);
                StatusMessage =
                    $"Wstawiono Smoothfox ({SelectedSmoothfoxOption.Title}, {activeCount} reguł) do SECTION: SMOOTHFOX. " +
                    "Uwaga: jeśli wcześniej działała inna opcja, zresetuj jej stare wpisy w about:config.";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Błąd aktualizacji sekcji SMOOTHFOX: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ClearSmoothfoxSection()
    {
        if (string.IsNullOrWhiteSpace(UserJsContent))
            return;

        var updated = _presetService.ApplySmoothfoxSection(UserJsContent, null);
        SetEditorText(updated);
        StatusMessage = "Wyczyszczono sekcję SMOOTHFOX w edytorze (zostawiono domyślne przewijanie).";
    }

    [RelayCommand]
    private void SelectAllSmoothfoxPrefs()
    {
        foreach (var pref in SelectedSmoothfoxPrefs)
            pref.IsEnabled = true;
    }

    [RelayCommand]
    private void ResetSmoothfoxValues()
    {
        foreach (var pref in SelectedSmoothfoxPrefs)
        {
            pref.EditableValue = pref.Value;
            pref.IsEnabled = true;
        }
    }

    private void LoadBetterfoxPresets(string? overrideDir = null)
    {
        _isUpdatingFilters = true;

        try
        {
            var previousFile = SelectedFileFilter;
            var previousSmoothfoxId = SelectedSmoothfoxOption?.Id;

            UnsubscribeSmoothfoxPrefHandlers();

            var bundle = _presetService.LoadBundle(overrideDir);
            BetterfoxSourceDirectory = bundle.SourceDirectory;
            _combinedUserJs = bundle.CombinedUserJs;
            HasCombinedUserJs = _combinedUserJs is not null;
            _allPrefBlocks = bundle.PrefBlocks;

            BetterfoxWarningNote = bundle.WarningNote;
            HasBetterfoxWarning = !string.IsNullOrWhiteSpace(bundle.WarningNote);

            // Lista plików do filtra
            FileFilters.Clear();
            FileFilters.Add(AllFilesLabel);
            foreach (var module in bundle.ModuleFiles)
                FileFilters.Add(module.FileName);

            SelectedFileFilter = !string.IsNullOrWhiteSpace(previousFile) && FileFilters.Contains(previousFile)
                ? previousFile
                : bundle.ModuleFiles.FirstOrDefault()?.FileName ?? AllFilesLabel;

            // Smoothfox
            SmoothfoxOptions.Clear();
            foreach (var opt in bundle.SmoothfoxOptions)
                SmoothfoxOptions.Add(opt);

            SelectedSmoothfoxOption = !string.IsNullOrEmpty(previousSmoothfoxId)
                ? SmoothfoxOptions.FirstOrDefault(o => o.Id == previousSmoothfoxId) ?? SmoothfoxOptions.FirstOrDefault()
                : SmoothfoxOptions.FirstOrDefault();

            var detectedParts = new List<string>();
            if (bundle.CombinedUserJs is not null)
                detectedParts.Add($"user.js ({bundle.CombinedUserJs.VersionLabel})");
            foreach (var m in bundle.ModuleFiles)
                detectedParts.Add($"{m.FileName} ({m.VersionLabel})");
            if (bundle.SmoothfoxFile is not null)
                detectedParts.Add($"Smoothfox.js ({bundle.SmoothfoxFile.VersionLabel}, {Math.Max(0, SmoothfoxOptions.Count - 1)} opcji)");

            BetterfoxSourceStatus = detectedParts.Count > 0
                ? $"Wykryto: {string.Join(" | ", detectedParts)}"
                : "Brak plików Betterfox (.js) w tym folderze. Kliknij \"Wybierz folder Betterfox...\".";

            RebuildSectionFilters();
        }
        finally
        {
            _isUpdatingFilters = false;
        }

        SyncBlocksWithEditor();
        RefreshFilteredBlocks();
    }

    private void RebuildSectionFilters()
    {
        var previousVal = SelectedSectionFilter?.Value ?? string.Empty;

        SectionFilters.Clear();
        SectionFilters.Add(new BetterfoxSectionFilterItem
        {
            Value = string.Empty,
            Label = "Wszystkie sekcje"
        });

        var relevantBlocks = string.Equals(SelectedFileFilter, AllFilesLabel, StringComparison.OrdinalIgnoreCase)
            ? _allPrefBlocks
            : _allPrefBlocks.Where(b => b.FileName.Equals(SelectedFileFilter, StringComparison.OrdinalIgnoreCase));

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var block in relevantBlocks)
        {
            if (seen.Add(block.SectionName))
            {
                SectionFilters.Add(new BetterfoxSectionFilterItem
                {
                    Value = block.SectionName,
                    Label = block.SectionDisplayTitle
                });
            }
        }

        SelectedSectionFilter = SectionFilters.FirstOrDefault(s =>
            s.Value.Equals(previousVal, StringComparison.OrdinalIgnoreCase)) ?? SectionFilters.FirstOrDefault();
    }

    private void RefreshFilteredBlocks()
    {
        FilteredPrefBlocks.Clear();

        IEnumerable<BetterfoxPrefBlock> query = _allPrefBlocks;

        if (!string.IsNullOrWhiteSpace(SelectedFileFilter) &&
            !SelectedFileFilter.Equals(AllFilesLabel, StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(b => b.FileName.Equals(SelectedFileFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (SelectedSectionFilter is not null && !string.IsNullOrWhiteSpace(SelectedSectionFilter.Value))
        {
            query = query.Where(b => b.SectionName.Equals(SelectedSectionFilter.Value, StringComparison.OrdinalIgnoreCase));
        }

        if (OnlyOptionalPrefs)
        {
            query = query.Where(b => b.HasOptionalPrefs);
        }

        var search = SearchQuery?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            query = query.Where(b => b.SearchIndex.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        var list = query.ToList();
        foreach (var block in list)
            FilteredPrefBlocks.Add(block);

        FilteredCountText = $"Pokazuję {list.Count} z {_allPrefBlocks.Count} bloków opcji";
    }

    private void SyncBlocksWithEditor()
    {
        var state = _presetService.AnalyzeEditorContent(UserJsContent);

        foreach (var block in _allPrefBlocks)
        {
            foreach (var pref in block.Prefs)
            {
                if (state.OverridePrefs.TryGetValue(pref.Key, out var ovValue))
                {
                    var same = string.Equals(ovValue.Trim(), pref.Value.Trim(), StringComparison.Ordinal);
                    pref.IsInOverrides = same;
                    pref.HasDifferentValueInOverrides = !same;
                    pref.ActiveOverrideValue = same ? string.Empty : ovValue;
                }
                else
                {
                    pref.IsInOverrides = false;
                    pref.HasDifferentValueInOverrides = false;
                    pref.ActiveOverrideValue = string.Empty;
                }

                if (state.BasePrefs.TryGetValue(pref.Key, out var baseValue))
                {
                    var sameBase = string.Equals(baseValue.Trim(), pref.Value.Trim(), StringComparison.Ordinal);
                    pref.IsInBaseUserJs = sameBase;
                    pref.HasDifferentValueInBase = !sameBase;
                }
                else
                {
                    pref.IsInBaseUserJs = false;
                    pref.HasDifferentValueInBase = false;
                }
            }

            block.RefreshSummary();
        }

        var smoothText = state.SmoothfoxPrefs.Count == 0
            ? "Smoothfox: brak"
            : !string.IsNullOrWhiteSpace(state.DetectedSmoothfoxLabel)
                ? $"Smoothfox: {state.DetectedSmoothfoxLabel} ({state.SmoothfoxPrefs.Count} reguł)"
                : $"Smoothfox: {state.SmoothfoxPrefs.Count} reguł";

        var markerNote = (!string.IsNullOrWhiteSpace(UserJsContent) && !state.HasOverridesMarker)
            ? " (brak znaczników Betterfox — zostaną dopisane przy pierwszym wstawieniu)"
            : string.Empty;

        EditorSummaryText =
            $"W edytorze: baza {state.BasePrefs.Count} reguł | {smoothText} | MY OVERRIDES: {state.OverridePrefs.Count} reguł{markerNote}";

        _isSyncingQuickOptions = true;
        try
        {
            KeepWindowOpenOnLastTab = IsKeepWindowOpenActive(state);
        }
        finally
        {
            _isSyncingQuickOptions = false;
        }
    }

    private static bool IsKeepWindowOpenActive(BetterfoxEditorState state)
    {
        string? effectiveValue = null;

        if (state.OverridePrefs.TryGetValue(KeepOpenOnLastTabPrefKey, out var ov))
            effectiveValue = ov;
        else if (state.SmoothfoxPrefs.TryGetValue(KeepOpenOnLastTabPrefKey, out var sm))
            effectiveValue = sm;
        else if (state.BasePrefs.TryGetValue(KeepOpenOnLastTabPrefKey, out var bp))
            effectiveValue = bp;

        return string.Equals(effectiveValue?.Trim(), "false", StringComparison.OrdinalIgnoreCase);
    }

    private void EnsureBaseLoadedIfEmpty()
    {
        if (string.IsNullOrWhiteSpace(UserJsContent) &&
            _combinedUserJs is not null &&
            File.Exists(_combinedUserJs.FullPath))
        {
            SetEditorText(_presetService.ReadFileContent(_combinedUserJs.FullPath));
        }
    }

    private void SetEditorText(string content)
    {
        _isUpdatingEditor = true;
        try
        {
            UserJsContent = content;
        }
        finally
        {
            _isUpdatingEditor = false;
        }

        SyncBlocksWithEditor();
    }

    private void OnSmoothfoxPrefPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SmoothfoxPrefItem.IsEnabled))
            UpdateSmoothfoxCountText();
    }

    private void UnsubscribeSmoothfoxPrefHandlers()
    {
        foreach (var pref in SelectedSmoothfoxPrefs)
            pref.PropertyChanged -= OnSmoothfoxPrefPropertyChanged;
    }

    private void UpdateSmoothfoxCountText()
    {
        if (SelectedSmoothfoxOption is null || SelectedSmoothfoxOption.IsNoneOption)
        {
            SmoothfoxActiveCountText = "Wybór: brak zmian przewijania.";
            return;
        }

        var enabled = SelectedSmoothfoxOption.Preferences.Count(p => p.IsEnabled);
        SmoothfoxActiveCountText = $"Zaznaczone reguły: {enabled}/{SelectedSmoothfoxOption.Preferences.Count}";
    }

    private void LoadProfiles(string? preferredFullPath)
    {
        UpdateFirefoxStatus();

        var found = _profileService.DiscoverProfiles();
        Profiles.Clear();
        foreach (var profile in found)
            Profiles.Add(profile);

        FirefoxProfileInfo? toSelect = null;

        if (!string.IsNullOrEmpty(preferredFullPath))
        {
            toSelect = Profiles.FirstOrDefault(p =>
                p.FullPath.Equals(preferredFullPath, StringComparison.OrdinalIgnoreCase));
        }

        toSelect ??= Profiles.FirstOrDefault(p => p.IsConfiguredInSettings)
                     ?? Profiles.FirstOrDefault(p => p.IsDefault)
                     ?? Profiles.FirstOrDefault();

        SelectedProfile = toSelect;

        if (Profiles.Count == 0)
            StatusMessage = "Nie wykryto żadnego profilu w %APPDATA%\\Mozilla\\Firefox.";
    }

    [RelayCommand]
    private void BrowseCustomFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Wybierz folder profilu Firefoxa (np. kopię testową)",
            InitialDirectory = Directory.Exists(_profileService.ProfilesRoot)
                ? _profileService.ProfilesRoot
                : Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FolderName))
            return;

        var custom = _profileService.BuildProfileInfo(dialog.FolderName);
        var existing = Profiles.FirstOrDefault(p =>
            p.FullPath.Equals(custom.FullPath, StringComparison.OrdinalIgnoreCase));

        if (existing is null)
        {
            Profiles.Add(custom);
            SelectedProfile = custom;
        }
        else
        {
            SelectedProfile = existing;
        }

        StatusMessage = $"Wybrano folder: {custom.FullPath} (kliknij \"Ustaw jako domyślny\", aby zapamiętać go w settings.json).";
    }

    [RelayCommand]
    private void SetAsDefaultProfile()
    {
        if (SelectedProfile is null)
            return;

        try
        {
            var currentPath = SelectedProfile.FullPath;
            _settingsService.Current.FirefoxProfilePath = SelectedProfile.PortablePath;
            _settingsService.Save();

            LoadProfiles(currentPath);
            StatusMessage = $"Zapisano domyślny profil w settings.json: {_settingsService.Current.FirefoxProfilePath}";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Błąd zapisu domyślnego profilu: {ex.Message}";
        }
    }

    [RelayCommand]
    private void LoadFromFile()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Wybierz plik user.js (np. Betterfox)",
            Filter = "Pliki JavaScript (*.js)|*.js|Wszystkie pliki (*.*)|*.*"
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            SetEditorText(File.ReadAllText(dialog.FileName, Encoding.UTF8));
            StatusMessage = $"Załadowano podgląd z: {Path.GetFileName(dialog.FileName)} — sprawdź treść i kliknij \"Zapisz user.js\".";
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd odczytu pliku źródłowego: {dialog.FileName}", ex);
            StatusMessage = $"Błąd odczytu pliku: {ex.Message}";
        }
    }

    [RelayCommand]
    private void SaveUserJs()
    {
        if (SelectedProfile is null)
        {
            StatusMessage = "Najpierw wybierz profil Firefoxa.";
            return;
        }

        if (string.IsNullOrWhiteSpace(UserJsContent))
        {
            var emptyConfirm = MessageBox.Show(
                "Edytor user.js jest pusty. Czy na pewno chcesz zapisać pusty plik user.js?\n(Poprzednia wersja i tak trafi do backupu.)",
                "ConfigStudio — pusty user.js",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);

            if (emptyConfirm != MessageBoxResult.Yes)
                return;
        }

        UpdateFirefoxStatus();

        if (_processService.IsRunning("firefox"))
        {
            var shouldClose = AutoCloseFirefoxBeforeWrite;

            if (!shouldClose)
            {
                var answer = MessageBox.Show(
                    "Firefox jest aktualnie uruchomiony.\nCzy zamknąć go grzecznie przed zapisem user.js?",
                    "ConfigStudio — Firefox działa",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                shouldClose = answer == MessageBoxResult.Yes;
            }

            if (!shouldClose)
            {
                StatusMessage = "Anulowano zapis — zamknij Firefoxa i spróbuj ponownie.";
                return;
            }

            var closed = _processService.TryCloseGracefully("firefox");
            UpdateFirefoxStatus();

            if (!closed || _processService.IsRunning("firefox"))
            {
                StatusMessage = "Nie udało się zamknąć Firefoxa — zapis przerwany dla bezpieczeństwa.";
                return;
            }
        }

        try
        {
            var targetPath = SelectedProfile.FullPath;
            _atomicFile.WriteTextAtomically(SelectedProfile.UserJsPath, UserJsContent, ModuleId);

            LoadProfiles(targetPath);
            StatusMessage = $"Zapisano atomowo user.js ({DateTime.Now:HH:mm:ss}) + backup i SHA-256.";
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd zapisu user.js: {SelectedProfile.UserJsPath}", ex);
            StatusMessage = $"Błąd zapisu user.js: {ex.Message}";
        }
    }

    [RelayCommand]
    private void OpenProfileFolder()
    {
        if (SelectedProfile is null || !Directory.Exists(SelectedProfile.FullPath))
        {
            StatusMessage = "Folder profilu nie istnieje.";
            return;
        }

        OpenInExplorer(SelectedProfile.FullPath);
    }

    private void UpdateFirefoxStatus()
    {
        FirefoxProcessStatus = _processService.IsRunning("firefox")
            ? "Status procesu: Firefox działa"
            : "Status procesu: Firefox zamknięty";
    }

    private void OpenInExplorer(string directoryPath)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{directoryPath}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"Nie udało się otworzyć folderu: {ex.Message}";
        }
    }
}