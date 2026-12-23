#nullable enable
using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace ConfigStudio.Modules.Notebook;

public sealed class NotesIndex
{
    [JsonPropertyName("notes")]
    public List<NoteMetadata> Notes { get; set; } = new();
}

public sealed class NoteMetadata
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; set; } = "Nowa notatka";

    [JsonPropertyName("fileName")]
    public string FileName { get; set; } = string.Empty;

    [JsonPropertyName("color")]
    public string Color { get; set; } = "#3B82F6";

    [JsonPropertyName("pinned")]
    public bool Pinned { get; set; }

    [JsonPropertyName("createdAt")]
    public DateTime CreatedAt { get; set; } = DateTime.Now;

    [JsonPropertyName("updatedAt")]
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    [JsonPropertyName("preview")]
    public string Preview { get; set; } = string.Empty;

    [JsonPropertyName("totalTasks")]
    public int TotalTasks { get; set; }

    [JsonPropertyName("doneTasks")]
    public int DoneTasks { get; set; }
}

public sealed record ColorOption(string Name, string Hex);

public sealed record HeadingOption(string Id, string Label)
{
    public override string ToString() => Label;
}

public sealed record FilterTabOption(string Id, string Label)
{
    public override string ToString() => Label;
}

public static class NotebookDefaults
{
    public const string NotesFolderName = "notes";
    public const string IndexFileName = "notes_index.json";
    public const string TaskCheckboxTag = "TaskCheckbox";
    public const string OriginalForegroundTagPrefix = "origfg:";

    public const string BgApp = "#070B14";
    public const string BgSurface = "#0F172A";
    public const string BgCard = "#131D31";
    public const string BgCardHeader = "#17223B";
    public const string BgEditor = "#0C1425";
    public const string BorderSubtle = "#23304A";
    public const string TextPrimary = "#F1F5F9";
    public const string TextSecondary = "#94A3B8";
    public const string TextMuted = "#64748B";
    public const string TextDone = "#6EE7B7";
    public const string AccentBlue = "#3B82F6";
    public const string AccentGreen = "#10B981";
    public const string AccentGold = "#F59E0B";
    public const string AccentRed = "#EF4444";

    public const string DefaultFontFamily = "Segoe UI";
    public const double DefaultFontSize = 14.0;

    public static IReadOnlyList<string> FontFamilies { get; } = new[]
    {
        "Segoe UI",
        "Calibri",
        "Arial",
        "Verdana",
        "Georgia",
        "Times New Roman",
        "Consolas",
        "Cascadia Code"
    };

    public static IReadOnlyList<double> FontSizes { get; } = new[]
    {
        9.0, 10.0, 11.0, 12.0, 13.0, 14.0, 16.0, 18.0, 20.0, 24.0, 28.0, 36.0
    };

    public static IReadOnlyList<HeadingOption> HeadingStyles { get; } = new[]
    {
        new HeadingOption("normal", "Normalny"),
        new HeadingOption("h1", "Nagłówek 1"),
        new HeadingOption("h2", "Nagłówek 2"),
        new HeadingOption("h3", "Nagłówek 3")
    };

    public static IReadOnlyList<ColorOption> NoteColorPresets { get; } = new[]
    {
        new ColorOption("Niebieski", "#3B82F6"),
        new ColorOption("Zielony", "#10B981"),
        new ColorOption("Złoty", "#F59E0B"),
        new ColorOption("Fioletowy", "#A855F7"),
        new ColorOption("Czerwony", "#EF4444"),
        new ColorOption("Szary", "#64748B")
    };

    public static IReadOnlyList<ColorOption> TextColorPresets { get; } = new[]
    {
        new ColorOption("Jasny (domyślny)", "#F1F5F9"),
        new ColorOption("Szary", "#94A3B8"),
        new ColorOption("Czerwony", "#EF4444"),
        new ColorOption("Pomarańczowy", "#F59E0B"),
        new ColorOption("Żółty", "#FACC15"),
        new ColorOption("Zielony", "#10B981"),
        new ColorOption("Miętowy", "#6EE7B7"),
        new ColorOption("Błękitny", "#38BDF8"),
        new ColorOption("Niebieski", "#60A5FA"),
        new ColorOption("Fioletowy", "#C084FC"),
        new ColorOption("Różowy", "#F472B6"),
        new ColorOption("Ciemny (do jasnego tła)", "#0F172A")
    };

    public static IReadOnlyList<ColorOption> HighlightColorPresets { get; } = new[]
    {
        new ColorOption("Brak wyróżnienia", ""),
        new ColorOption("Żółte (ciemne)", "#854D0E"),
        new ColorOption("Zielone", "#065F46"),
        new ColorOption("Niebieskie", "#1E3A8A"),
        new ColorOption("Fioletowe", "#581C87"),
        new ColorOption("Czerwone", "#7F1D1D"),
        new ColorOption("Szare", "#334155")
    };
}
