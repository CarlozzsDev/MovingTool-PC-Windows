using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ConfigStudio.Models;
using ConfigStudio.Services;
using Microsoft.Win32;

namespace ConfigStudio.ViewModels;

public partial class WindhawkViewModel : ObservableObject
{
    private readonly WindhawkService _windhawkService;
    private readonly SettingsService _settingsService;
    private readonly ProcessService _processService;
    private readonly LogService _log;

    private WindhawkEnvironmentInfo _environment = new();
    private List<WindhawkModItem> _allMods = new();
    private bool _isLoading;

    // --- Środowisko i uprawnienia ---
    [ObservableProperty]
    private string _installDirectory = "(nie wykryto)";

    [ObservableProperty]
    private string _appDataDirectory = string.Empty;

    [ObservableProperty]
    private string _registryKeyPath = string.Empty;

    [ObservableProperty]
    private string _detectionSource = string.Empty;

    [ObservableProperty]
    private string _adminStatusText = string.Empty;

    [ObservableProperty]
    private string _adminStatusColorHex = "#FFB86C";

    [ObservableProperty]
    private bool _showRestartAsAdminButton;

    [ObservableProperty]
    private string _windhawkProcessStatus = "Windhawk: sprawdzam...";

    [ObservableProperty]
    private bool _autoRestartWindhawkAfterWrite;

    [ObservableProperty]
    private bool _hasWarning;

    [ObservableProperty]
    private string _warningMessage = string.Empty;

    [ObservableProperty]
    private string _statusMessage = "Gotowy.";

    // --- Zakładka 1: Mody i ustawienia ---
    [ObservableProperty]
    private string _searchQuery = string.Empty;

    [ObservableProperty]
    private bool _onlyEnabledMods;

    public ObservableCollection<WindhawkModItem> FilteredMods { get; } = new();

    [ObservableProperty]
    private string _modsCountText = string.Empty;

    [ObservableProperty]
    private WindhawkModItem? _selectedMod;

    [ObservableProperty]
    private bool _hasSelectedMod;

    [ObservableProperty]
    private string _selectedModHeader = "Wybierz mod z listy po lewej.";

    [ObservableProperty]
    private string _selectedModMetaSummary = string.Empty;

    [ObservableProperty]
    private string _settingsSearchQuery = string.Empty;

    public ObservableCollection<WindhawkSettingItem> FilteredSettings { get; } = new();

    [ObservableProperty]
    private bool _hasUnsavedModSettings;

    // --- Zakładka 2: Globalne i silnik ---
    public ObservableCollection<WindhawkSettingItem> GlobalSettings { get; } = new();
    public ObservableCollection<WindhawkSettingItem> EngineSettings { get; } = new();

    [ObservableProperty]
    private bool _hasUnsavedGlobalSettings;

    [ObservableProperty]
    private bool _hasUnsavedEngineSettings;

    // --- Zakładka 3: Eksport / Import / Backup ---
    [ObservableProperty]
    private string _exportDirectory = string.Empty;

    [ObservableProperty]
    private bool _exportIncludeUserProfile = true;

    [ObservableProperty]
    private bool _exportIncludeModSources = true;

    [ObservableProperty]
    private string _backupDirectoryPath = string.Empty;

    [ObservableProperty]
    private string _selectedImportManifestPath = string.Empty;

    [ObservableProperty]
    private bool _hasImportPreview;

    [ObservableProperty]
    private string _importPreviewSummary = "Nie wybrano pliku windhawk-config.json.";

    [ObservableProperty]
    private bool _importIncludeGlobalSettings = true;

    [ObservableProperty]
    private bool _importIncludeEngineSettings = true;

    [ObservableProperty]
    private bool _importIncludeMods = true;

    [ObservableProperty]
    private bool _importIncludeUserProfile = true;

    [ObservableProperty]
    private bool _importIncludeModSources = true;

    [ObservableProperty]
    private bool _importReplaceExistingSettings;

    [ObservableProperty]
    private bool _importOverwriteLibraryFileName;

    public WindhawkViewModel(
        WindhawkService windhawkService,
        SettingsService settingsService,
        ProcessService processService,
        LogService log)
    {
        _windhawkService = windhawkService;
        _settingsService = settingsService;
        _processService = processService;
        _log = log;

        _isLoading = true;
        AutoRestartWindhawkAfterWrite = _settingsService.Current.AutoRestartWindhawkAfterWrite;
        ExportDirectory = string.IsNullOrWhiteSpace(_settingsService.Current.WindhawkExportDirectory)
            ? _windhawkService.GetBackupDirectory()
            : _settingsService.Current.WindhawkExportDirectory;
        BackupDirectoryPath = _windhawkService.GetBackupDirectory();
        _isLoading = false;

        Refresh();
    }

    partial void OnAutoRestartWindhawkAfterWriteChanged(bool value)
    {
        if (_isLoading)
            return;

        try
        {
            _settingsService.Current.AutoRestartWindhawkAfterWrite = value;
            _settingsService.Save();
            StatusMessage = value
                ? "Zapisano: Windhawk będzie restartowany automatycznie po zmianach."
                : "Zapisano: program zapyta przed restartem Windhawka.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Błąd zapisu ustawień: {ex.Message}";
        }
    }

    partial void OnSearchQueryChanged(string value) => ApplyModFilters();
    partial void OnOnlyEnabledModsChanged(bool value) => ApplyModFilters();
    partial void OnSettingsSearchQueryChanged(string value) => ApplySettingsFilter();

    partial void OnSelectedModChanged(WindhawkModItem? oldValue, WindhawkModItem? newValue)
    {
        if (oldValue is not null)
        {
            foreach (var s in oldValue.Settings)
                s.PropertyChanged -= OnModSettingPropertyChanged;
        }

        if (newValue is null)
        {
            HasSelectedMod = false;
            SelectedModHeader = "Wybierz mod z listy po lewej.";
            SelectedModMetaSummary = string.Empty;
            FilteredSettings.Clear();
            HasUnsavedModSettings = false;
            return;
        }

        foreach (var s in newValue.Settings)
            s.PropertyChanged += OnModSettingPropertyChanged;

        HasSelectedMod = true;
        SelectedModHeader = $"{newValue.Id} ({newValue.VersionLabel})";
        SelectedModMetaSummary = newValue.MetaSummary;
        ApplySettingsFilter();
        UpdateUnsavedModFlag();
    }

    [RelayCommand]
    private void Refresh()
    {
        var previousModId = SelectedMod?.Id;

        try
        {
            UnsubscribeAll();
            _environment = _windhawkService.DetectEnvironment();

            InstallDirectory = _environment.IsDetected ? _environment.InstallDirectory : "(nie wykryto — wskaż folder)";
            AppDataDirectory = _environment.AppDataDirectory;
            RegistryKeyPath = _environment.RegistryKeyFull;
            DetectionSource = _environment.DetectionSource;

            var isAdmin = _environment.IsAdministrator;
            ShowRestartAsAdminButton = !isAdmin;
            AdminStatusText = isAdmin
                ? "Uprawnienia: Administrator (pełny zapis)"
                : "Uprawnienia: standardowe (tylko odczyt i eksport)";
            AdminStatusColorHex = isAdmin ? "#4EC9B0" : "#FFB86C";

            UpdateWindhawkProcessStatus();

            var warnings = new List<string>();
            if (!_environment.IsDetected)
                warnings.Add("Nie znaleziono windhawk.exe ani windhawk.ini — wskaż folder instalacji ręcznie.");
            if (!_environment.HasRegistryRoot)
                warnings.Add($"Nie znaleziono klucza rejestru {_environment.RegistryKeyFull}.");
            if (!_environment.HasModsSourceDir)
                warnings.Add($"Brak folderu źródeł: {_environment.ModsSourceDirectory}");

            WarningMessage = string.Join(" ", warnings);
            HasWarning = warnings.Count > 0;

            _allMods = _windhawkService.ReadMods(_environment);

            GlobalSettings.Clear();
            foreach (var dto in _windhawkService.ReadGlobalSettings(_environment))
            {
                var item = WindhawkSettingItem.FromDto(dto);
                item.PropertyChanged += OnGlobalSettingPropertyChanged;
                GlobalSettings.Add(item);
            }

            EngineSettings.Clear();
            foreach (var dto in _windhawkService.ReadEngineSettings(_environment))
            {
                var item = WindhawkSettingItem.FromDto(dto);
                item.PropertyChanged += OnEngineSettingPropertyChanged;
                EngineSettings.Add(item);
            }

            HasUnsavedGlobalSettings = false;
            HasUnsavedEngineSettings = false;

            ApplyModFilters();

            SelectedMod = !string.IsNullOrEmpty(previousModId)
                ? FilteredMods.FirstOrDefault(m => m.Id.Equals(previousModId, StringComparison.OrdinalIgnoreCase))
                  ?? FilteredMods.FirstOrDefault()
                : FilteredMods.FirstOrDefault();

            StatusMessage = $"Wczytano stan Windhawka: {_allMods.Count} modów ({DateTime.Now:HH:mm:ss}).";
        }
        catch (Exception ex)
        {
            _log.Error("Błąd odczytu konfiguracji Windhawka.", ex);
            StatusMessage = $"Błąd odczytu Windhawka: {ex.Message}";
        }
    }

    [RelayCommand]
    private void BrowseInstallFolder()
    {
        var initialDir = Directory.Exists(_environment.InstallDirectory)
            ? _environment.InstallDirectory
            : Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        var dialog = new OpenFolderDialog
        {
            Title = "Wybierz folder instalacji Windhawka (z plikiem windhawk.exe)",
            InitialDirectory = initialDir
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FolderName))
            return;

        _settingsService.Current.WindhawkInstallDirectory = dialog.FolderName;
        _settingsService.Save();
        Refresh();
    }

    [RelayCommand]
    private void RestartAsAdmin()
    {
        try
        {
            if (_windhawkService.RestartAsAdministrator())
                Application.Current.Shutdown();
            else
                StatusMessage = "Anulowano uruchomienie jako Administrator.";
        }
        catch (Exception ex)
        {
            _log.Error("Błąd podniesienia uprawnień UAC.", ex);
            StatusMessage = $"Błąd uruchomienia jako Administrator: {ex.Message}";
        }
    }

    [RelayCommand]
    private void RestartWindhawk()
    {
        if (_windhawkService.IsServiceInstalled() && !EnsureAdminOrPrompt())
            return;

        var (ok, msg) = _windhawkService.TryRestartWindhawk(_environment, forceTerminateIfRunning: true);
        UpdateWindhawkProcessStatus();
        StatusMessage = msg;

        if (!ok)
            MessageBox.Show(msg, "ConfigStudio — Windhawk", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    [RelayCommand]
    private void ToggleModEnabled(WindhawkModItem? mod)
    {
        if (mod is null)
            return;

        if (!EnsureAdminOrPrompt())
            return;

        try
        {
            var newDisabled = !mod.IsDisabled;
            var snapshot = _windhawkService.SetModDisabled(_environment, mod.Id, newDisabled);
            mod.IsDisabled = newDisabled;
            ApplyModFilters();

            var label = $"Mod '{mod.Id}' został {(newDisabled ? "wyłączony" : "włączony")} (backup: {Path.GetFileName(snapshot)}).";
            StatusMessage = label;
            MaybeRestartWindhawkAfterWrite(label);
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd przełączania moda '{mod.Id}'.", ex);
            StatusMessage = $"Błąd przełączania moda: {ex.Message}";
        }
    }

    [RelayCommand]
    private void SaveSelectedModSettings()
    {
        if (SelectedMod is null)
            return;

        var changed = SelectedMod.Settings.Where(s => s.IsModified).ToList();
        if (changed.Count == 0)
        {
            StatusMessage = "Brak zmienionych ustawień do zapisu.";
            return;
        }

        if (!EnsureAdminOrPrompt())
            return;

        try
        {
            var dtos = changed.Select(c => c.ToDto()).ToList();
            var snapshot = _windhawkService.SaveModSettings(_environment, SelectedMod.Id, dtos);
            foreach (var item in changed)
                item.MarkSaved();

            UpdateUnsavedModFlag();
            var label = $"Zapisano {changed.Count} ustawień moda '{SelectedMod.Id}' (backup: {Path.GetFileName(snapshot)}).";
            StatusMessage = label;
            MaybeRestartWindhawkAfterWrite(label);
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd zapisu ustawień moda '{SelectedMod.Id}'.", ex);
            StatusMessage = $"Błąd zapisu ustawień: {ex.Message}";
        }
    }

    [RelayCommand]
    private void RevertSelectedModSettings()
    {
        if (SelectedMod is null)
            return;

        foreach (var item in SelectedMod.Settings.Where(s => s.IsModified))
            item.Revert();

        UpdateUnsavedModFlag();
        StatusMessage = $"Cofnięto niezapisane zmiany dla '{SelectedMod.Id}'.";
    }

    [RelayCommand]
    private void OpenModsSourceFolder() => OpenInExplorer(_environment.ModsSourceDirectory);

    [RelayCommand]
    private void OpenSelectedModSource()
    {
        if (SelectedMod is null || !SelectedMod.HasSourceFile)
        {
            StatusMessage = "Wybrany mod nie ma lokalnego pliku .wh.cpp.";
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{SelectedMod.SourceFullPath}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusMessage = $"Nie udało się wskazać pliku: {ex.Message}";
        }
    }

    [RelayCommand]
    private void SaveGlobalSettings()
    {
        var changed = GlobalSettings.Where(s => s.IsModified).ToList();
        if (changed.Count == 0)
        {
            StatusMessage = "Brak zmian w ustawieniach globalnych Windhawka.";
            return;
        }

        if (!EnsureAdminOrPrompt())
            return;

        try
        {
            var snapshot = _windhawkService.SaveSubKeySettings(
                _environment,
                "Settings",
                changed.Select(c => c.ToDto()).ToList(),
                "before_global");

            foreach (var item in changed)
                item.MarkSaved();

            HasUnsavedGlobalSettings = false;
            var label = $"Zapisano {changed.Count} ustawień globalnych (backup: {Path.GetFileName(snapshot)}).";
            StatusMessage = label;
            MaybeRestartWindhawkAfterWrite(label);
        }
        catch (Exception ex)
        {
            _log.Error("Błąd zapisu globalnych ustawień Windhawka.", ex);
            StatusMessage = $"Błąd zapisu ustawień globalnych: {ex.Message}";
        }
    }

    [RelayCommand]
    private void RevertGlobalSettings()
    {
        foreach (var item in GlobalSettings.Where(s => s.IsModified))
            item.Revert();

        HasUnsavedGlobalSettings = false;
        StatusMessage = "Cofnięto zmiany w ustawieniach globalnych.";
    }

    [RelayCommand]
    private void SaveEngineSettings()
    {
        var changed = EngineSettings.Where(s => s.IsModified).ToList();
        if (changed.Count == 0)
        {
            StatusMessage = "Brak zmian w ustawieniach silnika Windhawka.";
            return;
        }

        if (!EnsureAdminOrPrompt())
            return;

        try
        {
            var snapshot = _windhawkService.SaveSubKeySettings(
                _environment,
                @"Engine\Settings",
                changed.Select(c => c.ToDto()).ToList(),
                "before_engine");

            foreach (var item in changed)
                item.MarkSaved();

            HasUnsavedEngineSettings = false;
            var label = $"Zapisano {changed.Count} ustawień silnika (backup: {Path.GetFileName(snapshot)}).";
            StatusMessage = label;
            MaybeRestartWindhawkAfterWrite(label);
        }
        catch (Exception ex)
        {
            _log.Error("Błąd zapisu ustawień silnika Windhawka.", ex);
            StatusMessage = $"Błąd zapisu ustawień silnika: {ex.Message}";
        }
    }

    [RelayCommand]
    private void RevertEngineSettings()
    {
        foreach (var item in EngineSettings.Where(s => s.IsModified))
            item.Revert();

        HasUnsavedEngineSettings = false;
        StatusMessage = "Cofnięto zmiany w ustawieniach silnika.";
    }

    [RelayCommand]
    private void BrowseExportFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Wybierz folder docelowy dla paczek eksportu Windhawka",
            InitialDirectory = Directory.Exists(ExportDirectory)
                ? ExportDirectory
                : Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.FolderName))
            return;

        ExportDirectory = dialog.FolderName;
        _settingsService.Current.WindhawkExportDirectory = dialog.FolderName;
        _settingsService.Save();
        StatusMessage = $"Ustawiono folder eksportu: {ExportDirectory}";
    }

    [RelayCommand]
    private void OpenExportFolder() => OpenInExplorer(ExportDirectory);

    [RelayCommand]
    private void OpenBackupFolder() => OpenInExplorer(BackupDirectoryPath);

    [RelayCommand]
    private void CreateQuickSnapshot()
    {
        try
        {
            var path = _windhawkService.CreateRegistrySnapshot(_environment, "manual");
            StatusMessage = $"Utworzono snapshot rejestru: {Path.GetFileName(path)}";
        }
        catch (Exception ex)
        {
            _log.Error("Błąd tworzenia snapshotu Windhawka.", ex);
            StatusMessage = $"Błąd tworzenia snapshotu: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ExportBundle()
    {
        if (string.IsNullOrWhiteSpace(ExportDirectory))
        {
            StatusMessage = "Najpierw wskaż folder docelowy eksportu.";
            return;
        }

        try
        {
            var result = _windhawkService.ExportBundle(
                _environment,
                ExportDirectory,
                ExportIncludeUserProfile,
                ExportIncludeModSources);

            StatusMessage =
                $"Wyeksportowano paczkę: {result.ModsExported} modów, {result.SourcesCopied} plików .wh.cpp" +
                (result.UserProfileCopied ? ", userprofile.json" : string.Empty) +
                $" -> {result.ExportDirectory}";
        }
        catch (Exception ex)
        {
            _log.Error("Błąd eksportu paczki Windhawka.", ex);
            StatusMessage = $"Błąd eksportu: {ex.Message}";
        }
    }

    [RelayCommand]
    private void BrowseImportManifest()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Wybierz plik windhawk-config.json do importu",
            Filter = "Paczka Windhawk (windhawk-config.json)|windhawk-config.json|Pliki JSON (*.json)|*.json",
            InitialDirectory = Directory.Exists(ExportDirectory)
                ? ExportDirectory
                : BackupDirectoryPath
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            var bundle = _windhawkService.LoadBundleFromFile(dialog.FileName);
            SelectedImportManifestPath = dialog.FileName;
            HasImportPreview = true;
            ImportPreviewSummary =
                $"Eksport: {bundle.ExportedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss}  |  Maszyna: {bundle.MachineName}\n" +
                $"Zawartość: {bundle.Mods.Count} modów | Globalne: {bundle.GlobalSettings.Count} | Silnik: {bundle.EngineSettings.Count} | " +
                $"userprofile.json: {(bundle.IncludesUserProfileJson ? "tak" : "nie")} | .wh.cpp: {(bundle.IncludesModSources ? "tak" : "nie")}";
            StatusMessage = "Wczytano podgląd paczki — sprawdź opcje i kliknij \"Importuj paczkę\".";
        }
        catch (Exception ex)
        {
            SelectedImportManifestPath = string.Empty;
            HasImportPreview = false;
            ImportPreviewSummary = "Nie udało się odczytać wybranego pliku JSON.";
            StatusMessage = $"Błąd odczytu paczki: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ImportBundle()
    {
        if (string.IsNullOrWhiteSpace(SelectedImportManifestPath) || !File.Exists(SelectedImportManifestPath))
        {
            StatusMessage = "Najpierw wybierz plik windhawk-config.json.";
            return;
        }

        if (!EnsureAdminOrPrompt())
            return;

        var confirm = MessageBox.Show(
            "Import nadpisze wybrane ustawienia Windhawka w rejestrze (i opcjonalnie pliki w C:\\ProgramData\\Windhawk).\n" +
            "Przed zapisem zostanie utworzony automatyczny snapshot obecnego stanu.\n\nKontynuować?",
            "ConfigStudio — import konfiguracji Windhawka",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (confirm != MessageBoxResult.Yes)
            return;

        try
        {
            var options = new WindhawkImportOptions
            {
                IncludeGlobalSettings = ImportIncludeGlobalSettings,
                IncludeEngineSettings = ImportIncludeEngineSettings,
                IncludeMods = ImportIncludeMods,
                IncludeUserProfileJson = ImportIncludeUserProfile,
                IncludeModSources = ImportIncludeModSources,
                ReplaceExistingModSettings = ImportReplaceExistingSettings,
                OverwriteLibraryFileName = ImportOverwriteLibraryFileName
            };

            var result = _windhawkService.ImportBundle(_environment, SelectedImportManifestPath, options);
            Refresh();

            var label =
                $"Import zakończony: modów={result.ModsImported}, źródeł={result.SourcesCopied}, " +
                $"global={result.GlobalValuesWritten}, engine={result.EngineValuesWritten}" +
                (result.UserProfileCopied ? ", userprofile.json" : string.Empty) +
                $" (snapshot: {Path.GetFileName(result.SnapshotPath)}).";

            StatusMessage = label;

            if (result.Warnings.Count > 0)
            {
                MessageBox.Show(
                    string.Join("\n\n", result.Warnings),
                    "ConfigStudio — uwagi po imporcie",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }

            MaybeRestartWindhawkAfterWrite(label);
        }
        catch (Exception ex)
        {
            _log.Error("Błąd importu paczki Windhawka.", ex);
            StatusMessage = $"Błąd importu: {ex.Message}";
        }
    }

    private void ApplyModFilters()
    {
        var previousSelectedId = SelectedMod?.Id;
        FilteredMods.Clear();

        IEnumerable<WindhawkModItem> query = _allMods;

        if (OnlyEnabledMods)
            query = query.Where(m => !m.IsDisabled);

        var search = SearchQuery?.Trim();
        if (!string.IsNullOrEmpty(search))
            query = query.Where(m => m.SearchIndex.Contains(search, StringComparison.OrdinalIgnoreCase));

        var list = query.ToList();
        foreach (var mod in list)
            FilteredMods.Add(mod);

        ModsCountText = $"Pokazuję {list.Count} z {_allMods.Count} modów";

        if (!string.IsNullOrEmpty(previousSelectedId))
        {
            SelectedMod = FilteredMods.FirstOrDefault(m =>
                m.Id.Equals(previousSelectedId, StringComparison.OrdinalIgnoreCase));
        }
    }

    private void ApplySettingsFilter()
    {
        FilteredSettings.Clear();
        if (SelectedMod is null)
            return;

        var search = SettingsSearchQuery?.Trim();
        var items = string.IsNullOrEmpty(search)
            ? SelectedMod.Settings
            : SelectedMod.Settings.Where(s =>
                s.Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                s.EditableValue.Contains(search, StringComparison.OrdinalIgnoreCase));

        foreach (var item in items)
            FilteredSettings.Add(item);
    }

    private void OnModSettingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WindhawkSettingItem.IsModified))
            UpdateUnsavedModFlag();
    }

    private void OnGlobalSettingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WindhawkSettingItem.IsModified))
            HasUnsavedGlobalSettings = GlobalSettings.Any(s => s.IsModified);
    }

    private void OnEngineSettingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WindhawkSettingItem.IsModified))
            HasUnsavedEngineSettings = EngineSettings.Any(s => s.IsModified);
    }

    private void UpdateUnsavedModFlag()
    {
        HasUnsavedModSettings = SelectedMod?.Settings.Any(s => s.IsModified) ?? false;
    }

    private void UnsubscribeAll()
    {
        if (SelectedMod is not null)
        {
            foreach (var s in SelectedMod.Settings)
                s.PropertyChanged -= OnModSettingPropertyChanged;
        }

        foreach (var s in GlobalSettings)
            s.PropertyChanged -= OnGlobalSettingPropertyChanged;

        foreach (var s in EngineSettings)
            s.PropertyChanged -= OnEngineSettingPropertyChanged;
    }

    private bool EnsureAdminOrPrompt()
    {
        if (_windhawkService.IsAdministrator())
            return true;

        var answer = MessageBox.Show(
            "Ta operacja wymaga zapisu do HKLM\\SOFTWARE\\Windhawk lub C:\\ProgramData\\Windhawk.\n" +
            "Czy uruchomić ConfigStudio ponownie jako Administrator?",
            "ConfigStudio — wymagane uprawnienia Administratora",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning);

        if (answer == MessageBoxResult.Yes)
            RestartAsAdmin();

        return false;
    }

    private void MaybeRestartWindhawkAfterWrite(string actionLabel)
    {
        var isService = _windhawkService.IsServiceInstalled();
        var isActive = isService
            ? string.Equals(_windhawkService.GetServiceState(), "Running", StringComparison.OrdinalIgnoreCase)
            : _processService.IsRunning("windhawk");

        if (!isActive)
            return;

        var shouldRestart = AutoRestartWindhawkAfterWrite;
        if (!shouldRestart)
        {
            var promptText = isService
                ? $"{actionLabel}\n\nUsługa {WindhawkService.ServiceName} jest uruchomiona. Czy zrestartować ją teraz?"
                : $"{actionLabel}\n\nWindhawk jest uruchomiony. Czy zrestartować go teraz?";

            var answer = MessageBox.Show(
                promptText,
                "ConfigStudio — restart Windhawka",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            shouldRestart = answer == MessageBoxResult.Yes;
        }

        if (!shouldRestart)
            return;

        var (ok, msg) = _windhawkService.TryRestartWindhawk(_environment, forceTerminateIfRunning: true);
        UpdateWindhawkProcessStatus();
        StatusMessage = ok ? $"{actionLabel} {msg}" : $"{actionLabel} Uwaga: {msg}";
    }

    private void UpdateWindhawkProcessStatus()
    {
        if (_windhawkService.IsServiceInstalled())
        {
            var state = _windhawkService.GetServiceState();
            var stateLabel = state switch
            {
                "Running" => "działa",
                "Stopped" => "zatrzymana",
                "StartPending" => "uruchamianie...",
                "StopPending" => "zatrzymywanie...",
                "Paused" => "wstrzymana",
                _ => "nieznany"
            };

            WindhawkProcessStatus = $"Status usługi Windhawk: {stateLabel}";
            return;
        }

        WindhawkProcessStatus = _processService.IsRunning("windhawk")
            ? "Status procesu: Windhawk działa"
            : "Status procesu: Windhawk zatrzymany";
    }

    private void OpenInExplorer(string directoryPath)
    {
        if (string.IsNullOrWhiteSpace(directoryPath) || !Directory.Exists(directoryPath))
        {
            StatusMessage = $"Folder nie istnieje: {directoryPath}";
            return;
        }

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