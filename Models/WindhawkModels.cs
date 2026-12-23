using System;
using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Win32;

namespace ConfigStudio.Models;

public class WindhawkRegistryValueDto
{
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = nameof(RegistryValueKind.String);
    public string Value { get; set; } = string.Empty;
    public List<string>? MultiValues { get; set; }
    public string? BinaryBase64 { get; set; }
}

public class WindhawkModBackupDto
{
    public string Id { get; set; } = string.Empty;
    public List<WindhawkRegistryValueDto> Metadata { get; set; } = new();
    public List<WindhawkRegistryValueDto> Settings { get; set; } = new();
    public string SourceFileName { get; set; } = string.Empty;
}

public class WindhawkBackupBundle
{
    public int SchemaVersion { get; set; } = 1;
    public DateTimeOffset ExportedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public string MachineName { get; set; } = Environment.MachineName;
    public string InstallDirectory { get; set; } = string.Empty;
    public string AppDataPath { get; set; } = string.Empty;
    public string RegistryKey { get; set; } = string.Empty;
    public string EnginePath { get; set; } = string.Empty;
    public bool IncludesUserProfileJson { get; set; }
    public bool IncludesModSources { get; set; }
    public List<WindhawkRegistryValueDto> GlobalSettings { get; set; } = new();
    public List<WindhawkRegistryValueDto> EngineSettings { get; set; } = new();
    public List<WindhawkModBackupDto> Mods { get; set; } = new();
}

public class WindhawkEnvironmentInfo
{
    public bool IsDetected { get; init; }
    public bool IsPortable { get; init; }
    public bool IsAdministrator { get; init; }
    public string InstallDirectory { get; init; } = string.Empty;
    public string ExePath { get; init; } = string.Empty;
    public string IniPath { get; init; } = string.Empty;
    public string AppDataDirectory { get; init; } = string.Empty;
    public string ModsSourceDirectory { get; init; } = string.Empty;
    public string UserProfileJsonPath { get; init; } = string.Empty;
    public string RegistryKeyFull { get; init; } = @"HKLM\SOFTWARE\Windhawk";
    public RegistryHive RegistryHive { get; init; } = RegistryHive.LocalMachine;
    public string RegistrySubKeyPath { get; init; } = @"SOFTWARE\Windhawk";
    public string EnginePath { get; init; } = string.Empty;
    public string DetectionSource { get; init; } = string.Empty;
    public bool HasRegistryRoot { get; init; }
    public bool HasModsSourceDir { get; init; }
    public bool HasUserProfileJson { get; init; }
}

public partial class WindhawkSettingItem : ObservableObject
{
    public string Name { get; init; } = string.Empty;
    public string Kind { get; init; } = nameof(RegistryValueKind.String);
    public string OriginalValue { get; private set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusColorHex))]
    private string _editableValue = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusColorHex))]
    private bool _isModified;

    public bool IsMultiString => Kind.Equals(nameof(RegistryValueKind.MultiString), StringComparison.OrdinalIgnoreCase);
    public bool IsBinary => Kind.Equals(nameof(RegistryValueKind.Binary), StringComparison.OrdinalIgnoreCase);
    public string KindBadge => Kind;
    public string StatusColorHex => IsModified ? "#FFB86C" : "#60CDFF";

    public string ValueHint => Kind switch
    {
        nameof(RegistryValueKind.DWord) => "Liczba całkowita 32-bit (np. -20, 0, 1 lub 0xFFFFFFEC).",
        nameof(RegistryValueKind.QWord) => "Liczba całkowita 64-bit.",
        nameof(RegistryValueKind.MultiString) => "Jedna pozycja na linię.",
        nameof(RegistryValueKind.Binary) => "Dane zakodowane jako Base64.",
        nameof(RegistryValueKind.ExpandString) => "Tekst z obsługą zmiennych %VAR%.",
        _ => "Tekst (REG_SZ)."
    };

    public static WindhawkSettingItem FromDto(WindhawkRegistryValueDto dto)
    {
        var initial = dto.Kind.Equals(nameof(RegistryValueKind.MultiString), StringComparison.OrdinalIgnoreCase)
            ? string.Join(Environment.NewLine, dto.MultiValues ?? new List<string>())
            : dto.Kind.Equals(nameof(RegistryValueKind.Binary), StringComparison.OrdinalIgnoreCase)
                ? dto.BinaryBase64 ?? string.Empty
                : dto.Value ?? string.Empty;

        return new WindhawkSettingItem
        {
            Name = dto.Name,
            Kind = dto.Kind,
            OriginalValue = initial,
            EditableValue = initial,
            IsModified = false
        };
    }

    partial void OnEditableValueChanged(string value)
    {
        IsModified = !string.Equals(value, OriginalValue, StringComparison.Ordinal);
    }

    public void Revert() => EditableValue = OriginalValue;

    public void MarkSaved()
    {
        OriginalValue = EditableValue;
        IsModified = false;
    }

    public WindhawkRegistryValueDto ToDto()
    {
        if (IsMultiString)
        {
            var normalized = (EditableValue ?? string.Empty).Replace("\r\n", "\n").Replace('\r', '\n');
            var lines = string.IsNullOrEmpty(normalized)
                ? new List<string>()
                : normalized.Split('\n').ToList();

            return new WindhawkRegistryValueDto
            {
                Name = Name,
                Kind = Kind,
                MultiValues = lines
            };
        }

        if (IsBinary)
        {
            return new WindhawkRegistryValueDto
            {
                Name = Name,
                Kind = Kind,
                BinaryBase64 = (EditableValue ?? string.Empty).Trim()
            };
        }

        return new WindhawkRegistryValueDto
        {
            Name = Name,
            Kind = Kind,
            Value = EditableValue ?? string.Empty
        };
    }
}

public partial class WindhawkModItem : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string LibraryFileName { get; init; } = string.Empty;
    public string Include { get; init; } = string.Empty;
    public string Exclude { get; init; } = string.Empty;
    public string Architecture { get; init; } = string.Empty;
    public int SettingsChangeTime { get; set; }
    public bool HasSourceFile { get; init; }
    public string SourceFileName { get; init; } = string.Empty;
    public string SourceFullPath { get; init; } = string.Empty;
    public List<WindhawkRegistryValueDto> Metadata { get; init; } = new();
    public List<WindhawkSettingItem> Settings { get; init; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusLabel), nameof(StatusColorHex), nameof(ToggleButtonLabel))]
    private bool _isDisabled;

    public string StatusLabel => IsDisabled ? "Wyłączony" : "Aktywny";
    public string StatusColorHex => IsDisabled ? "#9E9E9E" : "#4EC9B0";
    public string ToggleButtonLabel => IsDisabled ? "Włącz" : "Wyłącz";
    public string VersionLabel => string.IsNullOrWhiteSpace(Version) ? "brak wersji" : $"v{Version}";
    public string SubtitleLabel => $"{VersionLabel}  ·  {Settings.Count} ustawień  ·  {(HasSourceFile ? ".wh.cpp ✓" : "brak .wh.cpp")}";

    public string MetaSummary
    {
        get
        {
            var inc = string.IsNullOrWhiteSpace(Include) ? "(domyślne)" : Include;
            var exc = string.IsNullOrWhiteSpace(Exclude) ? "brak" : Exclude;
            var lib = string.IsNullOrWhiteSpace(LibraryFileName) ? "brak" : LibraryFileName;
            return $"DLL: {lib}  |  Include: {inc}  |  Exclude: {exc}";
        }
    }

    public string SearchIndex =>
        $"{Id} {Version} {Include} {Exclude} {string.Join(' ', Settings.Select(s => s.Name + " " + s.EditableValue))}";
}

public class WindhawkImportOptions
{
    public bool IncludeGlobalSettings { get; init; } = true;
    public bool IncludeEngineSettings { get; init; } = true;
    public bool IncludeMods { get; init; } = true;
    public bool IncludeUserProfileJson { get; init; } = true;
    public bool IncludeModSources { get; init; } = true;
    public bool ReplaceExistingModSettings { get; init; } = false;
    public bool OverwriteLibraryFileName { get; init; } = false;
}

public class WindhawkExportResult
{
    public string ExportDirectory { get; init; } = string.Empty;
    public string ManifestPath { get; init; } = string.Empty;
    public int ModsExported { get; init; }
    public int SourcesCopied { get; init; }
    public bool UserProfileCopied { get; init; }
}

public class WindhawkImportResult
{
    public int ModsImported { get; init; }
    public int SourcesCopied { get; init; }
    public bool UserProfileCopied { get; init; }
    public int GlobalValuesWritten { get; init; }
    public int EngineValuesWritten { get; init; }
    public string SnapshotPath { get; init; } = string.Empty;
    public List<string> Warnings { get; init; } = new();
}