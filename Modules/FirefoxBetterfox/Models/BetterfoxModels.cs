using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ConfigStudio.Models;

public class BetterfoxFileInfo
{
    public string FileName { get; init; } = string.Empty;
    public string FullPath { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public int ActivePrefCount { get; init; }
    public int OptionalPrefCount { get; init; }
    public int SortOrder { get; init; }
    public bool IsCombinedUserJs { get; init; }
    public bool IsSmoothfox { get; init; }

    public string VersionLabel => string.IsNullOrWhiteSpace(Version) ? "brak wersji" : $"v{Version}";
}

public class BetterfoxSectionFilterItem
{
    public string Value { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;

    public override string ToString() => Label;
}

public partial class BetterfoxPrefLine : ObservableObject
{
    public string FileName { get; init; } = string.Empty;
    public string SectionName { get; init; } = string.Empty;
    public string BlockTitle { get; init; } = string.Empty;
    public string Key { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public string RawCall { get; init; } = string.Empty;
    public string Comment { get; init; } = string.Empty;
    public bool OriginallyActive { get; init; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusBadge), nameof(StatusColorHex), nameof(ActionButtonLabel), nameof(TooltipText))]
    private bool _isInOverrides;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusBadge), nameof(StatusColorHex), nameof(ActionButtonLabel), nameof(TooltipText))]
    private bool _hasDifferentValueInOverrides;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TooltipText))]
    private string _activeOverrideValue = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusBadge), nameof(StatusColorHex), nameof(ActionButtonLabel), nameof(TooltipText))]
    private bool _isInBaseUserJs;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusBadge), nameof(StatusColorHex), nameof(TooltipText))]
    private bool _hasDifferentValueInBase;

    public bool HasComment => !string.IsNullOrWhiteSpace(Comment);

    public string StatusBadge
    {
        get
        {
            if (IsInOverrides)
                return "w MY OVERRIDES";
            if (HasDifferentValueInOverrides)
                return $"inna wartość w OVERRIDES ({Shorten(ActiveOverrideValue, 18)})";
            if (IsInBaseUserJs)
                return "w bazie user.js";
            if (HasDifferentValueInBase)
                return "inna wartość w bazie";
            return OriginallyActive ? "domyślna w module" : "opcjonalna";
        }
    }

    public string StatusColorHex
    {
        get
        {
            if (IsInOverrides)
                return "#4EC9B0";
            if (HasDifferentValueInOverrides || HasDifferentValueInBase)
                return "#FFB86C";
            if (IsInBaseUserJs)
                return "#60CDFF";
            return OriginallyActive ? "#9CDCFE" : "#9E9E9E";
        }
    }

    public string ActionButtonLabel
    {
        get
        {
            if (IsInOverrides)
                return "Usuń";
            if (HasDifferentValueInOverrides)
                return "Zamień";
            return "+ Wstaw";
        }
    }

    public string TooltipText
    {
        get
        {
            if (IsInOverrides)
                return "Usuń tę linię z sekcji START: MY OVERRIDES w edytorze user.js.";
            if (HasDifferentValueInOverrides)
                return $"Obecna wartość w MY OVERRIDES: {ActiveOverrideValue}. Kliknij, aby zastąpić ją wartością: {Value}.";
            if (IsInBaseUserJs)
                return "To ustawienie jest już aktywne w bazie user.js. Kliknij, jeśli chcesz je jawnie dodać do MY OVERRIDES.";
            return "Odkomentuj i wstaw tę linię pod '// Enter your personal overrides below this line:'.";
        }
    }

    private static string Shorten(string text, int maxLen)
        => text.Length <= maxLen ? text : string.Concat(text.AsSpan(0, maxLen - 1), "…");
}

public partial class BetterfoxPrefBlock : ObservableObject
{
    public string Id { get; init; } = string.Empty;
    public string FileName { get; init; } = string.Empty;
    public string SectionName { get; init; } = string.Empty;
    public string SectionDisplayTitle { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string WarningText { get; init; } = string.Empty;
    public string SearchIndex { get; init; } = string.Empty;
    public List<BetterfoxPrefLine> Prefs { get; init; } = new();

    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);
    public bool HasWarning => !string.IsNullOrWhiteSpace(WarningText);
    public bool HasOptionalPrefs => Prefs.Any(p => !p.OriginallyActive);
    public bool ShowBlockButton => Prefs.Count > 1;
    public string LocationLabel => $"{FileName}  ·  {SectionDisplayTitle}";

    [ObservableProperty]
    private bool _allInOverrides;

    [ObservableProperty]
    private string _blockButtonText = "Dodaj blok";

    [ObservableProperty]
    private string _blockSummaryText = string.Empty;

    [ObservableProperty]
    private string _blockSummaryColorHex = "#9E9E9E";

    public void RefreshSummary()
    {
        var distinctKeys = Prefs
            .Select(p => p.Key)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var inOverridesCount = Prefs
            .Where(p => p.IsInOverrides)
            .Select(p => p.Key)
            .Distinct(StringComparer.Ordinal)
            .Count();

        var inBaseCount = Prefs
            .Where(p => p.IsInBaseUserJs && !p.IsInOverrides && !p.HasDifferentValueInOverrides)
            .Select(p => p.Key)
            .Distinct(StringComparer.Ordinal)
            .Count();

        AllInOverrides = distinctKeys.Count > 0 && inOverridesCount == distinctKeys.Count;
        BlockButtonText = AllInOverrides ? "Usuń blok" : "Dodaj blok";

        if (inOverridesCount > 0)
        {
            BlockSummaryText = $"W MY OVERRIDES: {inOverridesCount}/{distinctKeys.Count}";
            BlockSummaryColorHex = "#4EC9B0";
        }
        else if (inBaseCount > 0)
        {
            BlockSummaryText = $"Aktywne w bazie: {inBaseCount}/{distinctKeys.Count}";
            BlockSummaryColorHex = "#60CDFF";
        }
        else
        {
            BlockSummaryText = $"{distinctKeys.Count} reguł (opcjonalne)";
            BlockSummaryColorHex = "#9E9E9E";
        }
    }
}

public partial class SmoothfoxPrefItem : ObservableObject
{
    public string Key { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
    public string Comment { get; init; } = string.Empty;

    [ObservableProperty]
    private bool _isEnabled = true;

    [ObservableProperty]
    private string _editableValue = string.Empty;

    public bool HasComment => !string.IsNullOrWhiteSpace(Comment);

    public string BuildEffectiveCall()
    {
        var effectiveValue = string.IsNullOrWhiteSpace(EditableValue)
            ? Value
            : EditableValue.Trim();

        return $"user_pref(\"{Key}\", {effectiveValue});";
    }
}

public class SmoothfoxOption
{
    public string Id { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string RefreshHint { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public bool IsNoneOption { get; init; }
    public List<SmoothfoxPrefItem> Preferences { get; init; } = new();

    public bool HasRefreshHint => !string.IsNullOrWhiteSpace(RefreshHint);
    public bool HasDescription => !string.IsNullOrWhiteSpace(Description);

    public string CountLabel => IsNoneOption
        ? "bez zmian"
        : $"{Preferences.Count} reguł";
}

public class BetterfoxEditorState
{
    public bool HasSmoothfoxMarker { get; init; }
    public bool HasOverridesMarker { get; init; }
    public Dictionary<string, string> BasePrefs { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> SmoothfoxPrefs { get; init; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> OverridePrefs { get; init; } = new(StringComparer.Ordinal);
    public string DetectedSmoothfoxLabel { get; init; } = string.Empty;
}

public class BetterfoxPresetBundle
{
    public string SourceDirectory { get; init; } = string.Empty;
    public bool DirectoryExists { get; init; }
    public BetterfoxFileInfo? CombinedUserJs { get; init; }
    public BetterfoxFileInfo? SmoothfoxFile { get; init; }
    public List<BetterfoxFileInfo> ModuleFiles { get; init; } = new();
    public List<BetterfoxPrefBlock> PrefBlocks { get; init; } = new();
    public List<SmoothfoxOption> SmoothfoxOptions { get; init; } = new();
    public string WarningNote { get; init; } = string.Empty;
}