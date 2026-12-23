namespace ConfigStudio.Models;

public enum ModuleHealth
{
    Unknown,
    Ok,
    Warning,
    Error,
    RequiresAdmin
}

public record ModuleStatus(
    ModuleHealth Health,
    string Label,
    string Details = ""
);