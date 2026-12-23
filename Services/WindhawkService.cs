using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using ConfigStudio.Models;
using Microsoft.Win32;

namespace ConfigStudio.Services;

public class WindhawkService
{
    public const string ModuleId = "windhawk";
    public const string ServiceName = "Windhawk";
    public const string ManifestFileName = "windhawk-config.json";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private readonly PathResolverService _pathResolver;
    private readonly SettingsService _settingsService;
    private readonly AtomicFileService _atomicFile;
    private readonly BackupService _backup;
    private readonly ProcessService _processService;
    private readonly LogService _log;

    public WindhawkService(
        PathResolverService pathResolver,
        SettingsService settingsService,
        AtomicFileService atomicFile,
        BackupService backup,
        ProcessService processService,
        LogService log)
    {
        _pathResolver = pathResolver;
        _settingsService = settingsService;
        _atomicFile = atomicFile;
        _backup = backup;
        _processService = processService;
        _log = log;
    }

    public string GetBackupDirectory() => _backup.GetModuleBackupDirectory(ModuleId);

    public bool IsAdministrator()
    {
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        return principal.IsInRole(WindowsBuiltInRole.Administrator);
    }

    public bool IsServiceInstalled()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var serviceKey = baseKey.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{ServiceName}", writable: false);
            return serviceKey is not null;
        }
        catch (Exception ex)
        {
            _log.Warn($"Nie udało się sprawdzić usługi {ServiceName} w rejestrze: {ex.Message}");
            return false;
        }
    }

    public string GetServiceState()
    {
        if (!IsServiceInstalled())
            return "NotInstalled";

        try
        {
            var (exitCode, output) = RunSystemTool("sc.exe", $"query \"{ServiceName}\"", timeoutMs: 5000);
            if (exitCode == 1060)
                return "NotInstalled";

            if (output.Contains("STOP_PENDING", StringComparison.OrdinalIgnoreCase))
                return "StopPending";
            if (output.Contains("START_PENDING", StringComparison.OrdinalIgnoreCase))
                return "StartPending";
            if (output.Contains("RUNNING", StringComparison.OrdinalIgnoreCase))
                return "Running";
            if (output.Contains("STOPPED", StringComparison.OrdinalIgnoreCase))
                return "Stopped";
            if (output.Contains("PAUSED", StringComparison.OrdinalIgnoreCase))
                return "Paused";

            return "Unknown";
        }
        catch (Exception ex)
        {
            _log.Warn($"Nie udało się odczytać stanu usługi {ServiceName}: {ex.Message}");
            return "Unknown";
        }
    }

    public WindhawkEnvironmentInfo DetectEnvironment(string? overrideInstallDir = null)
    {
        var (installDir, detectionSource) = FindInstallDirectory(overrideInstallDir);
        var exePath = string.IsNullOrWhiteSpace(installDir) ? string.Empty : Path.Combine(installDir, "windhawk.exe");
        var iniPath = string.IsNullOrWhiteSpace(installDir) ? string.Empty : Path.Combine(installDir, "windhawk.ini");

        var iniValues = ParseIniStorageSection(iniPath);
        var isPortable = iniValues.TryGetValue("Portable", out var portableRaw) && portableRaw.Trim() == "1";

        var rawAppData = iniValues.TryGetValue("AppDataPath", out var ad) && !string.IsNullOrWhiteSpace(ad)
            ? ad.Trim()
            : @"%ProgramData%\Windhawk";

        var appDataDir = ResolveAppDataPath(rawAppData, installDir);
        var rawRegKey = iniValues.TryGetValue("RegistryKey", out var rk) && !string.IsNullOrWhiteSpace(rk)
            ? rk.Trim()
            : @"HKLM\SOFTWARE\Windhawk";

        var (hive, subKeyPath, normalizedFullReg) = ParseRegistryRoot(rawRegKey);
        var enginePath = iniValues.TryGetValue("EnginePath", out var ep) ? ep.Trim() : string.Empty;

        var modsSourceDir = Path.Combine(appDataDir, "ModsSource");
        var userProfilePath = Path.Combine(appDataDir, "userprofile.json");

        var hasRegistryRoot = WithRootKey(hive, subKeyPath, writable: false, key => key is not null);
        var isDetected = !string.IsNullOrWhiteSpace(installDir) && Directory.Exists(installDir);

        return new WindhawkEnvironmentInfo
        {
            IsDetected = isDetected,
            IsPortable = isPortable,
            IsAdministrator = IsAdministrator(),
            InstallDirectory = installDir,
            ExePath = File.Exists(exePath) ? exePath : string.Empty,
            IniPath = File.Exists(iniPath) ? iniPath : string.Empty,
            AppDataDirectory = appDataDir,
            ModsSourceDirectory = modsSourceDir,
            UserProfileJsonPath = userProfilePath,
            RegistryKeyFull = normalizedFullReg,
            RegistryHive = hive,
            RegistrySubKeyPath = subKeyPath,
            EnginePath = enginePath,
            DetectionSource = detectionSource,
            HasRegistryRoot = hasRegistryRoot,
            HasModsSourceDir = Directory.Exists(modsSourceDir),
            HasUserProfileJson = File.Exists(userProfilePath)
        };
    }

    public int GetModCount(WindhawkEnvironmentInfo env)
    {
        return WithRootKey(env.RegistryHive, env.RegistrySubKeyPath, writable: false, root =>
        {
            if (root is null)
                return 0;

            using var modsKey = root.OpenSubKey(@"Engine\Mods", writable: false);
            return modsKey?.GetSubKeyNames().Length ?? 0;
        });
    }

    public List<WindhawkRegistryValueDto> ReadGlobalSettings(WindhawkEnvironmentInfo env)
    {
        return WithRootKey(env.RegistryHive, env.RegistrySubKeyPath, writable: false, root =>
        {
            using var key = root?.OpenSubKey("Settings", writable: false);
            return ReadValuesFromKey(key);
        });
    }

    public List<WindhawkRegistryValueDto> ReadEngineSettings(WindhawkEnvironmentInfo env)
    {
        return WithRootKey(env.RegistryHive, env.RegistrySubKeyPath, writable: false, root =>
        {
            using var key = root?.OpenSubKey(@"Engine\Settings", writable: false);
            return ReadValuesFromKey(key);
        });
    }

    public List<WindhawkModItem> ReadMods(WindhawkEnvironmentInfo env)
    {
        return WithRootKey(env.RegistryHive, env.RegistrySubKeyPath, writable: false, root =>
        {
            var result = new List<WindhawkModItem>();
            if (root is null)
                return result;

            using var modsKey = root.OpenSubKey(@"Engine\Mods", writable: false);
            if (modsKey is null)
                return result;

            foreach (var modId in modsKey.GetSubKeyNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
            {
                using var modKey = modsKey.OpenSubKey(modId, writable: false);
                if (modKey is null)
                    continue;

                var metadata = ReadValuesFromKey(modKey);
                using var settingsKey = modKey.OpenSubKey("Settings", writable: false);
                var settingsDtos = ReadValuesFromKey(settingsKey);

                var disabled = ReadIntFromDtos(metadata, "Disabled", 0) != 0;
                var changeTime = ReadIntFromDtos(metadata, "SettingsChangeTime", 0);
                var version = ReadStringFromDtos(metadata, "Version");
                var libName = ReadStringFromDtos(metadata, "LibraryFileName");
                var include = ReadStringFromDtos(metadata, "Include");
                var exclude = ReadStringFromDtos(metadata, "Exclude");
                var arch = ReadStringFromDtos(metadata, "Architecture");

                var sourceFileName = $"{modId}.wh.cpp";
                var sourceFullPath = Path.Combine(env.ModsSourceDirectory, sourceFileName);

                result.Add(new WindhawkModItem
                {
                    Id = modId,
                    Version = version,
                    LibraryFileName = libName,
                    Include = include,
                    Exclude = exclude,
                    Architecture = arch,
                    SettingsChangeTime = changeTime,
                    IsDisabled = disabled,
                    HasSourceFile = File.Exists(sourceFullPath),
                    SourceFileName = sourceFileName,
                    SourceFullPath = sourceFullPath,
                    Metadata = metadata,
                    Settings = settingsDtos.Select(WindhawkSettingItem.FromDto).ToList()
                });
            }

            return result;
        });
    }

    public string SetModDisabled(WindhawkEnvironmentInfo env, string modId, bool disabled)
    {
        EnsureElevated();
        var snapshotPath = CreateRegistrySnapshot(env, $"before_toggle_{SanitizeFileName(modId)}");

        WithRootKey(env.RegistryHive, env.RegistrySubKeyPath, writable: true, root =>
        {
            if (root is null)
                throw new InvalidOperationException($"Brak klucza rejestru: {env.RegistryKeyFull}");

            using var modKey = root.OpenSubKey($@"Engine\Mods\{modId}", writable: true)
                               ?? throw new InvalidOperationException($"Nie znaleziono klucza moda: {modId}");

            modKey.SetValue("Disabled", disabled ? 1 : 0, RegistryValueKind.DWord);
            TouchSettingsChangeTime(modKey);
            return true;
        });

        _log.Info($"Windhawk: mod '{modId}' ustawiono Disabled={(disabled ? 1 : 0)} (snapshot: {snapshotPath}).");
        return snapshotPath;
    }

    public string SaveModSettings(
        WindhawkEnvironmentInfo env,
        string modId,
        IReadOnlyList<WindhawkRegistryValueDto> changedSettings)
    {
        EnsureElevated();

        var parsedValues = changedSettings
            .Select(dto => (Dto: dto, Kind: ParseValueKind(dto.Kind), Value: ParseRegistryObject(dto)))
            .ToList();

        var snapshotPath = CreateRegistrySnapshot(env, $"before_mod_{SanitizeFileName(modId)}");

        WithRootKey(env.RegistryHive, env.RegistrySubKeyPath, writable: true, root =>
        {
            if (root is null)
                throw new InvalidOperationException($"Brak klucza rejestru: {env.RegistryKeyFull}");

            using var modKey = root.OpenSubKey($@"Engine\Mods\{modId}", writable: true)
                               ?? throw new InvalidOperationException($"Nie znaleziono klucza moda: {modId}");

            using var settingsKey = modKey.CreateSubKey("Settings", writable: true);
            foreach (var entry in parsedValues)
                settingsKey.SetValue(entry.Dto.Name, entry.Value, entry.Kind);

            TouchSettingsChangeTime(modKey);
            return true;
        });

        _log.Info($"Windhawk: zapisano {parsedValues.Count} zmienionych ustawień dla '{modId}' (snapshot: {snapshotPath}).");
        return snapshotPath;
    }

    public string SaveSubKeySettings(
        WindhawkEnvironmentInfo env,
        string relativeSubKeyPath,
        IReadOnlyList<WindhawkRegistryValueDto> changedSettings,
        string backupTag)
    {
        EnsureElevated();

        var parsedValues = changedSettings
            .Select(dto => (Dto: dto, Kind: ParseValueKind(dto.Kind), Value: ParseRegistryObject(dto)))
            .ToList();

        var snapshotPath = CreateRegistrySnapshot(env, backupTag);

        WithRootKey(env.RegistryHive, env.RegistrySubKeyPath, writable: true, root =>
        {
            if (root is null)
                throw new InvalidOperationException($"Brak klucza rejestru: {env.RegistryKeyFull}");

            using var subKey = root.CreateSubKey(relativeSubKeyPath, writable: true);
            foreach (var entry in parsedValues)
                subKey.SetValue(entry.Dto.Name, entry.Value, entry.Kind);

            return true;
        });

        _log.Info($"Windhawk: zapisano {parsedValues.Count} wartości w '{relativeSubKeyPath}' (snapshot: {snapshotPath}).");
        return snapshotPath;
    }

    public string CreateRegistrySnapshot(WindhawkEnvironmentInfo env, string reason)
    {
        var bundle = BuildBundle(env, includeUserProfile: false, includeSources: false);
        var json = JsonSerializer.Serialize(bundle, JsonOptions);
        var safeReason = SanitizeFileName(reason);
        return _backup.SaveTextBackup($"windhawk_{safeReason}.json", json, ModuleId);
    }

    public WindhawkExportResult ExportBundle(
        WindhawkEnvironmentInfo env,
        string targetParentDirectory,
        bool includeUserProfile,
        bool includeSources)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var exportDir = Path.Combine(Path.GetFullPath(targetParentDirectory), $"WindhawkBackup_{stamp}");
        Directory.CreateDirectory(exportDir);

        var userProfileCopied = false;
        if (includeUserProfile && File.Exists(env.UserProfileJsonPath))
        {
            var dest = Path.Combine(exportDir, "userprofile.json");
            File.Copy(env.UserProfileJsonPath, dest, overwrite: true);
            userProfileCopied = true;
        }

        var sourcesCopied = 0;
        if (includeSources && Directory.Exists(env.ModsSourceDirectory))
        {
            var destSourcesDir = Path.Combine(exportDir, "ModsSource");
            Directory.CreateDirectory(destSourcesDir);

            foreach (var srcFile in Directory.EnumerateFiles(env.ModsSourceDirectory, "*.wh.cpp"))
            {
                var destFile = Path.Combine(destSourcesDir, Path.GetFileName(srcFile));
                File.Copy(srcFile, destFile, overwrite: true);
                sourcesCopied++;
            }
        }

        var bundle = BuildBundle(env, userProfileCopied, sourcesCopied > 0);
        var json = JsonSerializer.Serialize(bundle, JsonOptions);
        var manifestPath = Path.Combine(exportDir, ManifestFileName);

        _atomicFile.WriteTextAtomically(manifestPath, json, ModuleId);
        _log.Info($"Wyeksportowano paczkę Windhawk do: {exportDir} (modów: {bundle.Mods.Count}, źródeł: {sourcesCopied}).");

        return new WindhawkExportResult
        {
            ExportDirectory = exportDir,
            ManifestPath = manifestPath,
            ModsExported = bundle.Mods.Count,
            SourcesCopied = sourcesCopied,
            UserProfileCopied = userProfileCopied
        };
    }

    public WindhawkBackupBundle LoadBundleFromFile(string manifestPath)
    {
        var json = File.ReadAllText(manifestPath, Encoding.UTF8);
        var bundle = JsonSerializer.Deserialize<WindhawkBackupBundle>(json, JsonOptions)
                     ?? throw new InvalidDataException("Plik eksportu Windhawka jest pusty lub ma nieprawidłową strukturę JSON.");

        if (bundle.SchemaVersion < 1)
            throw new InvalidDataException($"Nieobsługiwana wersja schematu paczki: {bundle.SchemaVersion}.");

        return bundle;
    }

    public WindhawkImportResult ImportBundle(
        WindhawkEnvironmentInfo env,
        string manifestPath,
        WindhawkImportOptions options)
    {
        EnsureElevated();

        var fullManifestPath = Path.GetFullPath(manifestPath);
        var exportDir = Path.GetDirectoryName(fullManifestPath) ?? string.Empty;
        var bundle = LoadBundleFromFile(fullManifestPath);
        var warnings = new List<string>();

        var snapshotPath = CreateRegistrySnapshot(env, "before_import");

        var globalWritten = 0;
        var engineWritten = 0;
        var modsImported = 0;

        WithRootKey(env.RegistryHive, env.RegistrySubKeyPath, writable: true, root =>
        {
            if (root is null)
                throw new InvalidOperationException($"Nie udało się otworzyć ani utworzyć klucza: {env.RegistryKeyFull}");

            if (options.IncludeGlobalSettings && bundle.GlobalSettings.Count > 0)
            {
                using var globalKey = root.CreateSubKey("Settings", writable: true);
                foreach (var dto in bundle.GlobalSettings)
                {
                    WriteValueToKey(globalKey, dto);
                    globalWritten++;
                }
            }

            if (options.IncludeEngineSettings && bundle.EngineSettings.Count > 0)
            {
                using var engineKey = root.CreateSubKey(@"Engine\Settings", writable: true);
                foreach (var dto in bundle.EngineSettings)
                {
                    WriteValueToKey(engineKey, dto);
                    engineWritten++;
                }
            }

            if (options.IncludeMods && bundle.Mods.Count > 0)
            {
                foreach (var mod in bundle.Mods)
                {
                    if (string.IsNullOrWhiteSpace(mod.Id))
                        continue;

                    using var modKey = root.CreateSubKey($@"Engine\Mods\{mod.Id}", writable: true);
                    var existingLib = modKey.GetValue("LibraryFileName")?.ToString();
                    var hasExistingLib = !string.IsNullOrWhiteSpace(existingLib);

                    foreach (var meta in mod.Metadata)
                    {
                        if (meta.Name.Equals("SettingsChangeTime", StringComparison.OrdinalIgnoreCase))
                            continue;

                        if (meta.Name.Equals("LibraryFileName", StringComparison.OrdinalIgnoreCase) &&
                            hasExistingLib &&
                            !options.OverwriteLibraryFileName)
                        {
                            continue;
                        }

                        WriteValueToKey(modKey, meta);
                    }

                    using var settingsKey = modKey.CreateSubKey("Settings", writable: true);
                    if (options.ReplaceExistingModSettings)
                    {
                        foreach (var oldName in settingsKey.GetValueNames())
                            settingsKey.DeleteValue(oldName, throwOnMissingValue: false);
                    }

                    foreach (var setting in mod.Settings)
                        WriteValueToKey(settingsKey, setting);

                    TouchSettingsChangeTime(modKey);

                    var currentLib = modKey.GetValue("LibraryFileName")?.ToString();
                    if (!string.IsNullOrWhiteSpace(currentLib) && !DoesCompiledDllExist(env, currentLib))
                    {
                        warnings.Add(
                            $"Mod '{mod.Id}': brak pliku DLL '{currentLib}' w Engine\\Mods — po uruchomieniu Windhawka skompiluj mod ze źródła .wh.cpp.");
                    }

                    modsImported++;
                }
            }

            return true;
        });

        var userProfileCopied = false;
        if (options.IncludeUserProfileJson)
        {
            var srcProfile = Path.Combine(exportDir, "userprofile.json");
            if (File.Exists(srcProfile))
            {
                var bytes = File.ReadAllBytes(srcProfile);
                _atomicFile.WriteBytesAtomically(env.UserProfileJsonPath, bytes, ModuleId);
                userProfileCopied = true;
            }
            else if (bundle.IncludesUserProfileJson)
            {
                warnings.Add("Paczka deklaruje userprofile.json, ale nie znaleziono tego pliku obok windhawk-config.json.");
            }
        }

        var sourcesCopied = 0;
        if (options.IncludeModSources)
        {
            var srcSourcesDir = Path.Combine(exportDir, "ModsSource");
            if (Directory.Exists(srcSourcesDir))
            {
                Directory.CreateDirectory(env.ModsSourceDirectory);
                foreach (var srcFile in Directory.EnumerateFiles(srcSourcesDir, "*.wh.cpp"))
                {
                    var destFile = Path.Combine(env.ModsSourceDirectory, Path.GetFileName(srcFile));
                    var bytes = File.ReadAllBytes(srcFile);
                    _atomicFile.WriteBytesAtomically(destFile, bytes, ModuleId);
                    sourcesCopied++;
                }
            }
            else if (bundle.IncludesModSources)
            {
                warnings.Add("Paczka deklaruje źródła .wh.cpp, ale brak folderu ModsSource obok windhawk-config.json.");
            }
        }

        _log.Info($"Zaimportowano paczkę Windhawk z '{fullManifestPath}': modów={modsImported}, źródeł={sourcesCopied}, userprofile={userProfileCopied}.");

        return new WindhawkImportResult
        {
            ModsImported = modsImported,
            SourcesCopied = sourcesCopied,
            UserProfileCopied = userProfileCopied,
            GlobalValuesWritten = globalWritten,
            EngineValuesWritten = engineWritten,
            SnapshotPath = snapshotPath,
            Warnings = warnings
        };
    }

    public bool RestartAsAdministrator()
    {
        var exePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(exePath))
            throw new InvalidOperationException("Nie można ustalić ścieżki bieżącego pliku wykonywalnego.");

        var psi = new ProcessStartInfo
        {
            FileName = exePath,
            UseShellExecute = true,
            Verb = "runas",
            WorkingDirectory = AppContext.BaseDirectory
        };

        if (Path.GetFileName(exePath).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            var entryDll = Assembly.GetEntryAssembly()?.Location;
            if (!string.IsNullOrWhiteSpace(entryDll))
                psi.Arguments = $"\"{entryDll}\"";
        }

        try
        {
            var proc = Process.Start(psi);
            proc?.Dispose();
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            _log.Info("Użytkownik anulował monit UAC.");
            return false;
        }
    }

    public (bool Success, string Message) TryRestartWindhawk(WindhawkEnvironmentInfo env, bool forceTerminateIfRunning)
    {
        if (IsServiceInstalled())
            return RestartWindhawkService();

        if (string.IsNullOrWhiteSpace(env.ExePath) || !File.Exists(env.ExePath))
            return (false, "Nie znaleziono pliku windhawk.exe — uruchom Windhawk ręcznie.");

        if (_processService.IsRunning("windhawk"))
        {
            var closed = _processService.TryCloseGracefully("windhawk", timeoutMs: 4000);

            if (!closed && forceTerminateIfRunning)
            {
                var procs = Process.GetProcessesByName("windhawk");
                try
                {
                    foreach (var p in procs)
                    {
                        try
                        {
                            if (!p.HasExited)
                                p.Kill(entireProcessTree: false);
                        }
                        catch (Exception ex)
                        {
                            _log.Warn($"Nie udało się zakończyć procesu windhawk (PID {p.Id}): {ex.Message}");
                        }
                    }

                    var deadline = Environment.TickCount64 + 3000;
                    foreach (var p in procs)
                    {
                        try
                        {
                            var remaining = (int)Math.Max(0, deadline - Environment.TickCount64);
                            p.WaitForExit(remaining);
                        }
                        catch
                        {
                            // Ignoruj procesy niedostępne z bieżącego kontekstu
                        }
                    }
                }
                finally
                {
                    foreach (var p in procs)
                        p.Dispose();
                }
            }

            if (_processService.IsRunning("windhawk"))
                return (false, "Część procesów windhawk nadal działa — uruchom ponownie ręcznie.");
        }

        try
        {
            var proc = Process.Start(new ProcessStartInfo
            {
                FileName = env.ExePath,
                WorkingDirectory = env.InstallDirectory,
                UseShellExecute = true
            });
            proc?.Dispose();

            _log.Info($"Uruchomiono ponownie Windhawk: {env.ExePath}");
            return (true, "Windhawk został zrestartowany.");
        }
        catch (Exception ex)
        {
            _log.Error($"Nie udało się uruchomić Windhawka: {env.ExePath}", ex);
            return (false, $"Nie udało się uruchomić Windhawka: {ex.Message}");
        }
    }

    private (bool Success, string Message) RestartWindhawkService()
    {
        if (!IsAdministrator())
            return (false, $"Restart usługi {ServiceName} wymaga uprawnień Administratora.");

        try
        {
            var currentState = GetServiceState();
            _log.Info($"Restart usługi {ServiceName}: stan początkowy = {currentState}.");

            if (!string.Equals(currentState, "Stopped", StringComparison.OrdinalIgnoreCase))
            {
                var (stopCode, stopOut) = RunSystemTool("net.exe", $"stop \"{ServiceName}\" /y", timeoutMs: 20000);
                _log.Info($"net stop {ServiceName}: exitCode={stopCode}, out={stopOut}");

                if (stopCode != 0)
                {
                    var stateAfterStop = WaitForServiceState(new[] { "Stopped" }, timeoutMs: 10000);
                    if (!string.Equals(stateAfterStop, "Stopped", StringComparison.OrdinalIgnoreCase))
                        return (false, $"Nie udało się zatrzymać usługi {ServiceName} (stan: {stateAfterStop}, kod: {stopCode}).");
                }
            }

            var (startCode, startOut) = RunSystemTool("net.exe", $"start \"{ServiceName}\"", timeoutMs: 20000);
            _log.Info($"net start {ServiceName}: exitCode={startCode}, out={startOut}");

            if (startCode == 0)
                return (true, $"Usługa {ServiceName} została zrestartowana (stan: Running).");

            var finalState = WaitForServiceState(new[] { "Running" }, timeoutMs: 10000);
            if (string.Equals(finalState, "Running", StringComparison.OrdinalIgnoreCase))
                return (true, $"Usługa {ServiceName} została zrestartowana (stan: Running).");

            return (false, $"Nie udało się uruchomić usługi {ServiceName} (stan: {finalState}, kod: {startCode}).");
        }
        catch (Exception ex)
        {
            _log.Error($"Błąd restartu usługi {ServiceName}.", ex);
            return (false, $"Błąd restartu usługi {ServiceName}: {ex.Message}");
        }
    }

    private string WaitForServiceState(IReadOnlyCollection<string> targetStates, int timeoutMs)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        var state = GetServiceState();

        while (!targetStates.Contains(state, StringComparer.OrdinalIgnoreCase) && Environment.TickCount64 < deadline)
        {
            Thread.Sleep(300);
            state = GetServiceState();
        }

        return state;
    }

    private (int ExitCode, string Output) RunSystemTool(string fileName, string arguments, int timeoutMs = 15000)
    {
        var fullPath = Path.Combine(Environment.SystemDirectory, fileName);
        var psi = new ProcessStartInfo
        {
            FileName = fullPath,
            Arguments = arguments,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        using var proc = Process.Start(psi)
                         ?? throw new InvalidOperationException($"Nie udało się uruchomić narzędzia: {fileName}");

        var outTask = proc.StandardOutput.ReadToEndAsync();
        var errTask = proc.StandardError.ReadToEndAsync();

        if (!proc.WaitForExit(timeoutMs))
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException($"Upłynął limit czasu ({timeoutMs} ms) dla: {fileName} {arguments}");
        }

        outTask.Wait(1000);
        errTask.Wait(1000);

        var combined = ((outTask.IsCompletedSuccessfully ? outTask.Result : string.Empty) + " " +
                        (errTask.IsCompletedSuccessfully ? errTask.Result : string.Empty)).Trim();

        return (proc.ExitCode, combined);
    }

    private WindhawkBackupBundle BuildBundle(
        WindhawkEnvironmentInfo env,
        bool includeUserProfile,
        bool includeSources)
    {
        var mods = ReadMods(env)
            .Select(m => new WindhawkModBackupDto
            {
                Id = m.Id,
                Metadata = m.Metadata,
                Settings = m.Settings.Select(s => s.ToDto()).ToList(),
                SourceFileName = m.HasSourceFile ? m.SourceFileName : string.Empty
            })
            .ToList();

        return new WindhawkBackupBundle
        {
            SchemaVersion = 1,
            ExportedAtUtc = DateTimeOffset.UtcNow,
            MachineName = Environment.MachineName,
            InstallDirectory = env.InstallDirectory,
            AppDataPath = env.AppDataDirectory,
            RegistryKey = env.RegistryKeyFull,
            EnginePath = env.EnginePath,
            IncludesUserProfileJson = includeUserProfile,
            IncludesModSources = includeSources,
            GlobalSettings = ReadGlobalSettings(env),
            EngineSettings = ReadEngineSettings(env),
            Mods = mods
        };
    }

    private (string Directory, string Source) FindInstallDirectory(string? overrideInstallDir)
    {
        if (!string.IsNullOrWhiteSpace(overrideInstallDir) && LooksLikeInstallDir(overrideInstallDir))
            return (Path.GetFullPath(overrideInstallDir), "folder wskazany tymczasowo");

        var configured = _settingsService.Current.WindhawkInstallDirectory;
        if (!string.IsNullOrWhiteSpace(configured))
        {
            try
            {
                var resolved = _pathResolver.Resolve(configured);
                if (LooksLikeInstallDir(resolved))
                    return (resolved, "settings.json");

                _log.Warn($"Zapisana ścieżka WindhawkInstallDirectory jest nieaktualna: {resolved}");
            }
            catch (Exception ex)
            {
                _log.Error($"Nieprawidłowa ścieżka WindhawkInstallDirectory: {configured}", ex);
            }
        }

        // Próba odczytu z działającego procesu windhawk
        var procs = Process.GetProcessesByName("windhawk");
        try
        {
            foreach (var p in procs)
            {
                try
                {
                    var fileName = p.MainModule?.FileName;
                    if (!string.IsNullOrWhiteSpace(fileName))
                    {
                        var dir = Path.GetDirectoryName(fileName);
                        if (!string.IsNullOrWhiteSpace(dir) && LooksLikeInstallDir(dir))
                            return (Path.GetFullPath(dir), "działający proces");
                    }
                }
                catch
                {
                    // Bez admina część procesów Windhawka nie pozwala odczytać MainModule.FileName
                }
            }
        }
        finally
        {
            foreach (var p in procs)
                p.Dispose();
        }

        // Próba odczytu ze ścieżki ImagePath usługi systemowej Windhawk
        var fromService = FindInstallDirFromServiceRegistry();
        if (!string.IsNullOrWhiteSpace(fromService) && LooksLikeInstallDir(fromService))
            return (Path.GetFullPath(fromService), "usługa Windhawk");

        // Próba odczytu z wpisów deinstalacji w rejestrze (InstallLocation / DisplayIcon / UninstallString)
        var fromUninstall = FindInstallDirFromUninstallRegistry();
        if (!string.IsNullOrWhiteSpace(fromUninstall) && LooksLikeInstallDir(fromUninstall))
            return (Path.GetFullPath(fromUninstall), "rejestr Uninstall");

        // Typowe lokalizacje awaryjne
        var fallbacks = new[]
        {
            @"C:\Program Files\Windhawk",
            @"C:\Program Files (x86)\Windhawk"
        };

        foreach (var path in fallbacks)
        {
            if (LooksLikeInstallDir(path))
                return (path, "ścieżka domyślna");
        }

        return (string.Empty, "nie wykryto");
    }

    private static string? FindInstallDirFromServiceRegistry()
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var serviceKey = baseKey.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{ServiceName}", writable: false);
            var rawImagePath = serviceKey?.GetValue("ImagePath", null, RegistryValueOptions.DoNotExpandEnvironmentNames)?.ToString();
            if (string.IsNullOrWhiteSpace(rawImagePath))
                return null;

            var exePath = ExtractExecutablePath(rawImagePath);
            if (string.IsNullOrWhiteSpace(exePath))
                return null;

            var dir = Path.GetDirectoryName(exePath);
            return !string.IsNullOrWhiteSpace(dir) && LooksLikeInstallDir(dir) ? dir : null;
        }
        catch
        {
            return null;
        }
    }

    private static string? FindInstallDirFromUninstallRegistry()
    {
        var searchLocations = new (RegistryHive Hive, RegistryView View, string Path)[]
        {
            (RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
            (RegistryHive.CurrentUser, RegistryView.Default, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")
        };

        foreach (var loc in searchLocations)
        {
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(loc.Hive, loc.View);
                using var uninstallRoot = baseKey.OpenSubKey(loc.Path, writable: false);
                if (uninstallRoot is null)
                    continue;

                foreach (var subName in uninstallRoot.GetSubKeyNames())
                {
                    using var sub = uninstallRoot.OpenSubKey(subName, writable: false);
                    if (sub is null)
                        continue;

                    var displayName = sub.GetValue("DisplayName")?.ToString() ?? string.Empty;
                    if (!subName.Equals("Windhawk", StringComparison.OrdinalIgnoreCase) &&
                        !displayName.StartsWith("Windhawk", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    var rawInstallLocation = sub.GetValue("InstallLocation")?.ToString();
                    if (!string.IsNullOrWhiteSpace(rawInstallLocation))
                    {
                        var installLocation = Environment.ExpandEnvironmentVariables(rawInstallLocation.Trim().Trim('"'));
                        if (LooksLikeInstallDir(installLocation))
                            return installLocation;
                    }

                    var displayIcon = sub.GetValue("DisplayIcon")?.ToString();
                    if (!string.IsNullOrWhiteSpace(displayIcon))
                    {
                        var iconExe = ExtractExecutablePath(displayIcon);
                        var dir = iconExe is null ? null : Path.GetDirectoryName(iconExe);
                        if (!string.IsNullOrWhiteSpace(dir) && LooksLikeInstallDir(dir))
                            return dir;
                    }

                    var uninstallString = sub.GetValue("UninstallString")?.ToString();
                    if (!string.IsNullOrWhiteSpace(uninstallString))
                    {
                        var uninstallExe = ExtractExecutablePath(uninstallString);
                        var dir = uninstallExe is null ? null : Path.GetDirectoryName(uninstallExe);
                        if (!string.IsNullOrWhiteSpace(dir) && LooksLikeInstallDir(dir))
                            return dir;
                    }
                }
            }
            catch
            {
                // Ignoruj niedostępne gałęzie
            }
        }

        return null;
    }

    private static string? ExtractExecutablePath(string rawCommandLine)
    {
        var text = Environment.ExpandEnvironmentVariables(rawCommandLine.Trim());
        if (string.IsNullOrWhiteSpace(text))
            return null;

        if (text.StartsWith('"'))
        {
            var closingQuote = text.IndexOf('"', 1);
            text = closingQuote > 1 ? text[1..closingQuote] : text.Trim('"');
        }
        else
        {
            var exeIdx = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx >= 0)
            {
                text = text[..(exeIdx + 4)];
            }
            else
            {
                var commaIdx = text.IndexOf(',');
                if (commaIdx > 0)
                    text = text[..commaIdx];
            }
        }

        text = text.Trim().Trim('"');
        if (text.StartsWith(@"\??\", StringComparison.Ordinal))
            text = text[4..];

        if (string.IsNullOrWhiteSpace(text) || !Path.IsPathRooted(text))
            return null;

        try
        {
            return Path.GetFullPath(text);
        }
        catch
        {
            return null;
        }
    }

    private static bool LooksLikeInstallDir(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
            return false;

        return File.Exists(Path.Combine(path, "windhawk.exe")) ||
               File.Exists(Path.Combine(path, "windhawk.ini"));
    }

    private static Dictionary<string, string> ParseIniStorageSection(string iniPath)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(iniPath) || !File.Exists(iniPath))
            return result;

        var inStorage = false;
        foreach (var rawLine in File.ReadAllLines(iniPath, Encoding.UTF8))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#'))
                continue;

            if (line.StartsWith('[') && line.EndsWith(']'))
            {
                inStorage = line[1..^1].Trim().Equals("Storage", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inStorage)
                continue;

            var eqIdx = line.IndexOf('=');
            if (eqIdx > 0)
                result[line[..eqIdx].Trim()] = line[(eqIdx + 1)..].Trim();
        }

        return result;
    }

    private static string ResolveAppDataPath(string rawAppData, string installDir)
    {
        var expanded = Environment.ExpandEnvironmentVariables(rawAppData.Trim());
        if (!Path.IsPathRooted(expanded) && !string.IsNullOrWhiteSpace(installDir))
            return Path.GetFullPath(Path.Combine(installDir, expanded));

        return Path.GetFullPath(expanded);
    }

    private static (RegistryHive Hive, string SubKeyPath, string NormalizedFull) ParseRegistryRoot(string raw)
    {
        var cleaned = raw.Trim().Trim('\\');
        var slashIdx = cleaned.IndexOf('\\');
        var rootPart = slashIdx >= 0 ? cleaned[..slashIdx] : cleaned;
        var subPart = slashIdx >= 0 ? cleaned[(slashIdx + 1)..] : @"SOFTWARE\Windhawk";

        if (rootPart.Equals("HKCU", StringComparison.OrdinalIgnoreCase) ||
            rootPart.Equals("HKEY_CURRENT_USER", StringComparison.OrdinalIgnoreCase))
        {
            return (RegistryHive.CurrentUser, subPart, $@"HKCU\{subPart}");
        }

        return (RegistryHive.LocalMachine, subPart, $@"HKLM\{subPart}");
    }

    private static T WithRootKey<T>(RegistryHive hive, string subKeyPath, bool writable, Func<RegistryKey?, T> action)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64);
        using var rootKey = writable
            ? baseKey.CreateSubKey(subKeyPath, writable: true)
            : baseKey.OpenSubKey(subKeyPath, writable: false);

        return action(rootKey);
    }

    private static List<WindhawkRegistryValueDto> ReadValuesFromKey(RegistryKey? key)
    {
        var list = new List<WindhawkRegistryValueDto>();
        if (key is null)
            return list;

        foreach (var name in key.GetValueNames().OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
        {
            var kind = key.GetValueKind(name);
            var raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);

            var dto = kind switch
            {
                RegistryValueKind.DWord => new WindhawkRegistryValueDto
                {
                    Name = name,
                    Kind = nameof(RegistryValueKind.DWord),
                    Value = Convert.ToInt32(raw ?? 0, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)
                },
                RegistryValueKind.QWord => new WindhawkRegistryValueDto
                {
                    Name = name,
                    Kind = nameof(RegistryValueKind.QWord),
                    Value = Convert.ToInt64(raw ?? 0L, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture)
                },
                RegistryValueKind.MultiString => new WindhawkRegistryValueDto
                {
                    Name = name,
                    Kind = nameof(RegistryValueKind.MultiString),
                    MultiValues = (raw as string[] ?? Array.Empty<string>()).ToList()
                },
                RegistryValueKind.Binary => new WindhawkRegistryValueDto
                {
                    Name = name,
                    Kind = nameof(RegistryValueKind.Binary),
                    BinaryBase64 = Convert.ToBase64String(raw as byte[] ?? Array.Empty<byte>())
                },
                RegistryValueKind.ExpandString => new WindhawkRegistryValueDto
                {
                    Name = name,
                    Kind = nameof(RegistryValueKind.ExpandString),
                    Value = raw?.ToString() ?? string.Empty
                },
                _ => new WindhawkRegistryValueDto
                {
                    Name = name,
                    Kind = nameof(RegistryValueKind.String),
                    Value = raw?.ToString() ?? string.Empty
                }
            };

            list.Add(dto);
        }

        return list;
    }

    private static void WriteValueToKey(RegistryKey key, WindhawkRegistryValueDto dto)
    {
        var kind = ParseValueKind(dto.Kind);
        var value = ParseRegistryObject(dto);
        key.SetValue(dto.Name, value, kind);
    }

    private static RegistryValueKind ParseValueKind(string? kindName)
    {
        if (Enum.TryParse<RegistryValueKind>(kindName, ignoreCase: true, out var kind) &&
            kind is RegistryValueKind.String or RegistryValueKind.ExpandString or RegistryValueKind.DWord
                or RegistryValueKind.QWord or RegistryValueKind.MultiString or RegistryValueKind.Binary)
        {
            return kind;
        }

        return RegistryValueKind.String;
    }

    private static object ParseRegistryObject(WindhawkRegistryValueDto dto)
    {
        var kind = ParseValueKind(dto.Kind);
        return kind switch
        {
            RegistryValueKind.DWord => ParseDWord(dto.Name, dto.Value),
            RegistryValueKind.QWord => ParseQWord(dto.Name, dto.Value),
            RegistryValueKind.MultiString => (dto.MultiValues ?? new List<string>()).ToArray(),
            RegistryValueKind.Binary => ParseBinary(dto.Name, dto.BinaryBase64),
            _ => dto.Value ?? string.Empty
        };
    }

    private static int ParseDWord(string name, string? raw)
    {
        var text = (raw ?? "0").Trim();
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var signed))
            return signed;
        if (uint.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var unsigned))
            return unchecked((int)unsigned);
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            uint.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
            return unchecked((int)hex);

        throw new FormatException($"Nieprawidłowa wartość DWord dla '{name}': '{text}'.");
    }

    private static long ParseQWord(string name, string? raw)
    {
        var text = (raw ?? "0").Trim();
        if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var signed))
            return signed;
        if (ulong.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var unsigned))
            return unchecked((long)unsigned);
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            ulong.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var hex))
            return unchecked((long)hex);

        throw new FormatException($"Nieprawidłowa wartość QWord dla '{name}': '{text}'.");
    }

    private static byte[] ParseBinary(string name, string? base64)
    {
        try
        {
            return Convert.FromBase64String((base64 ?? string.Empty).Trim());
        }
        catch (FormatException)
        {
            throw new FormatException($"Nieprawidłowa wartość Base64 (Binary) dla '{name}'.");
        }
    }

    private static int ReadIntFromDtos(IReadOnlyList<WindhawkRegistryValueDto> dtos, string keyName, int fallback)
    {
        var item = dtos.FirstOrDefault(d => d.Name.Equals(keyName, StringComparison.OrdinalIgnoreCase));
        if (item is null)
            return fallback;

        try
        {
            return ParseDWord(keyName, item.Value);
        }
        catch
        {
            return fallback;
        }
    }

    private static string ReadStringFromDtos(IReadOnlyList<WindhawkRegistryValueDto> dtos, string keyName)
    {
        return dtos.FirstOrDefault(d => d.Name.Equals(keyName, StringComparison.OrdinalIgnoreCase))?.Value ?? string.Empty;
    }

    private static void TouchSettingsChangeTime(RegistryKey modKey)
    {
        var unixNow = unchecked((int)DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        modKey.SetValue("SettingsChangeTime", unixNow, RegistryValueKind.DWord);
    }

    private static bool DoesCompiledDllExist(WindhawkEnvironmentInfo env, string libraryFileName)
    {
        var dll32 = Path.Combine(env.AppDataDirectory, "Engine", "Mods", "32", libraryFileName);
        var dll64 = Path.Combine(env.AppDataDirectory, "Engine", "Mods", "64", libraryFileName);
        return File.Exists(dll32) || File.Exists(dll64);
    }

    private void EnsureElevated()
    {
        if (!IsAdministrator())
            throw new UnauthorizedAccessException("Ta operacja wymaga uprawnień administratora.");
    }

    private static string SanitizeFileName(string raw)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw)
            sb.Append(invalid.Contains(ch) ? '_' : ch);
        return sb.ToString();
    }
}