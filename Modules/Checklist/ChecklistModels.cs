#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using System.Windows.Input;

namespace ConfigStudio.Modules.Checklist;

public sealed class ChecklistData
{
    [JsonPropertyName("priorities")]
    public List<PriorityItem> Priorities { get; set; } = new();

    [JsonPropertyName("programs")]
    public List<ProgramEntry> Programs { get; set; } = new();
}

public sealed record CategoryDefinition(string Id, string Label, string Color);

public sealed record ColorPreset(string Name, string Hex)
{
    public override string ToString() => $"{Name} ({Hex})";
}

public sealed record FilterOption(string Id, string Label)
{
    public override string ToString() => Label;
}

public sealed class PriorityItem
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = string.Empty;

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("color")]
    public string Color { get; set; } = "#64748B";
}

public sealed class ProgramEntry
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("category")]
    public string Category { get; set; } = "Other";

    [JsonPropertyName("priority")]
    public string Priority { get; set; } = "p1";

    [JsonPropertyName("installed")]
    public bool Installed { get; set; }

    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("note")]
    public string Note { get; set; } = string.Empty;

    [JsonPropertyName("highlight")]
    public bool Highlight { get; set; }
}

public static class ChecklistDefaults
{
    public const string DataFileName = "checklista_data.json";

    public const string BgApp = "#070B14";
    public const string BgSurface = "#0F172A";
    public const string BgCard = "#131D31";
    public const string BgCardHeader = "#17223B";
    public const string BgRow = "#0C1425";
    public const string BgRowDone = "#063228";
    public const string BorderSubtle = "#23304A";
    public const string BorderGold = "#F59E0B";
    public const string BorderDone = "#0F766E";
    public const string TextPrimary = "#F1F5F9";
    public const string TextSecondary = "#94A3B8";
    public const string TextMuted = "#64748B";
    public const string TextDone = "#6EE7B7";
    public const string AccentBlue = "#3B82F6";
    public const string AccentBlueHover = "#2563EB";
    public const string AccentGreen = "#10B981";
    public const string AccentGreenHover = "#059669";
    public const string AccentRed = "#EF4444";
    public const string AccentRedBg = "#451A1A";
    public const string AccentRedHover = "#7F1D1D";

    public static IReadOnlyList<CategoryDefinition> Categories { get; } = new[]
    {
        new CategoryDefinition("Tool", "Narzędzia (Tools)", "#60A5FA"),
        new CategoryDefinition("Cosmetic", "Kosmetyczne (Cosmetic)", "#C084FC"),
        new CategoryDefinition("General", "Ogólne (General)", "#34D399"),
        new CategoryDefinition("Games", "Gry (Games)", "#FBBF24"),
        new CategoryDefinition("Other", "Inne (Other)", "#F87171")
    };

    public static IReadOnlyList<ColorPreset> PriorityColorPresets { get; } = new[]
    {
        new ColorPreset("Czerwony", "#EF4444"),
        new ColorPreset("Pomarańczowy", "#F59E0B"),
        new ColorPreset("Niebieski", "#3B82F6"),
        new ColorPreset("Zielony", "#10B981"),
        new ColorPreset("Fioletowy", "#A855F7"),
        new ColorPreset("Różowy", "#EC4899"),
        new ColorPreset("Szary", "#64748B")
    };

    public static List<PriorityItem> CreateDefaultPriorities() => new()
    {
        new() { Id = "p1", Name = "Prio 1", Color = "#EF4444" },
        new() { Id = "p2", Name = "Prio 2", Color = "#F59E0B" },
        new() { Id = "p3", Name = "Prio 3", Color = "#3B82F6" }
    };

    public static List<ProgramEntry> CreateDefaultPrograms() => new()
    {
        // Tools (13)
        new() { Id = 1,  Name = "CrystalDisk Info", Category = "Tool", Priority = "p1", Url = "https://crystalmark.info/en/software/crystaldiskinfo/" },
        new() { Id = 2,  Name = "HWInfo 64", Category = "Tool", Priority = "p1", Url = "https://www.hwinfo.com/download/" },
        new() { Id = 3,  Name = "Ccleaner", Category = "Tool", Priority = "p1", Url = "https://www.ccleaner.com/ccleaner/download" },
        new() { Id = 4,  Name = "MS Office", Category = "Tool", Priority = "p1", Url = "https://www.office.com/" },
        new() { Id = 5,  Name = "7Zip", Category = "Tool", Priority = "p1", Url = "https://www.7-zip.org/download.html" },
        new() { Id = 6,  Name = "Google Drive", Category = "Tool", Priority = "p1", Url = "https://www.google.com/drive/download/" },
        new() { Id = 7,  Name = "Gimp", Category = "Tool", Priority = "p1", Url = "https://www.gimp.org/downloads/" },
        new() { Id = 8,  Name = "Audacity", Category = "Tool", Priority = "p1", Url = "https://www.audacityteam.org/download/" },
        new() { Id = 9,  Name = "VS Code", Category = "Tool", Priority = "p1", Url = "https://code.visualstudio.com/Download" },
        new() { Id = 10, Name = "MS Powertools", Category = "Tool", Priority = "p1", Url = "https://learn.microsoft.com/en-us/windows/powertoys/" },
        new() { Id = 11, Name = "WizTree", Category = "Tool", Priority = "p1", Url = "https://diskanalyzer.com/download" },
        new() { Id = 12, Name = "MSI Afterburner", Category = "Tool", Priority = "p1", Url = "https://www.msi.com/Landing/afterburner/graphics-cards" },
        new() { Id = 13, Name = "MiniTool Partition Wizard", Category = "Tool", Priority = "p1", Url = "https://www.partitionwizard.com/free-partition-manager.html" },

        // Cosmetic (2)
        new() { Id = 14, Name = "Wallpaper Engine", Category = "Cosmetic", Priority = "p1", Url = "https://store.steampowered.com/app/431960/Wallpaper_Engine/" },
        new() { Id = 15, Name = "WindHawk", Category = "Cosmetic", Priority = "p1", Url = "https://windhawk.net/" },

        // General (4)
        new() { Id = 16, Name = "Firefox", Category = "General", Priority = "p1", Url = "https://www.mozilla.org/pl/firefox/new/" },
        new() { Id = 17, Name = "Discord", Category = "General", Priority = "p1", Url = "https://discord.com/download" },
        new() { Id = 18, Name = "Spotify", Category = "General", Priority = "p1", Url = "https://www.spotify.com/pl/download/" },
        new() { Id = 19, Name = "Voicemod", Category = "General", Priority = "p1", Url = "https://www.voicemod.net/downloadVoicemod.php" },

        // Games (9)
        new() { Id = 20, Name = "Steam", Category = "Games", Priority = "p1", Url = "https://store.steampowered.com/about/" },
        new() { Id = 21, Name = "Epic Games", Category = "Games", Priority = "p1", Url = "https://store.epicgames.com/pl/download" },
        new() { Id = 22, Name = "GOG", Category = "Games", Priority = "p1", Url = "https://www.gog.com/galaxy" },
        new() { Id = 23, Name = "Minecraft", Category = "Games", Priority = "p1", Url = "https://www.minecraft.net/pl-pl/download" },
        new() { Id = 24, Name = "Roblox", Category = "Games", Priority = "p1", Url = "https://www.roblox.com/download" },
        new() { Id = 25, Name = "Modrinth", Category = "Games", Priority = "p1", Url = "https://modrinth.com/app" },
        new() { Id = 26, Name = "Riot Games", Category = "Games", Priority = "p1", Url = "https://www.riotgames.com/" },
        new() { Id = 27, Name = "Battle Net", Category = "Games", Priority = "p1", Url = "https://download.battle.net/" },
        new() { Id = 28, Name = "PLAYNITE (!!!)", Category = "Games", Priority = "p1", Url = "https://playnite.link/", Note = "Ważne / priorytet", Highlight = true },

        // Other (2)
        new() { Id = 29, Name = "Asiahorse Software", Category = "Other", Priority = "p1", Url = "https://www.asiahorse.com.cn/" },
        new() { Id = 30, Name = "AMD Software: Adrenaline Edition", Category = "Other", Priority = "p1", Url = "https://www.amd.com/en/support" }
    };

    public static ChecklistData CreateDefaultData() => new()
    {
        Priorities = CreateDefaultPriorities(),
        Programs = CreateDefaultPrograms()
    };
}

public abstract class ObservableBase : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool SetProperty<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public sealed class RelayCommand : ICommand
{
    private readonly Action _execute;
    private readonly Func<bool>? _canExecute;

    public RelayCommand(Action execute, Func<bool>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke() ?? true;
    public void Execute(object? parameter) => _execute();
}

public sealed class RelayCommand<T> : ICommand
{
    private readonly Action<T?> _execute;
    private readonly Predicate<T?>? _canExecute;

    public RelayCommand(Action<T?> execute, Predicate<T?>? canExecute = null)
    {
        _execute = execute ?? throw new ArgumentNullException(nameof(execute));
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }

    public bool CanExecute(object? parameter)
    {
        if (_canExecute == null)
            return true;

        return parameter switch
        {
            T typed => _canExecute(typed),
            null when !typeof(T).IsValueType || Nullable.GetUnderlyingType(typeof(T)) != null => _canExecute(default),
            _ => false
        };
    }

    public void Execute(object? parameter)
    {
        if (parameter is T typed)
            _execute(typed);
        else if (parameter is null)
            _execute(default);
    }
}
