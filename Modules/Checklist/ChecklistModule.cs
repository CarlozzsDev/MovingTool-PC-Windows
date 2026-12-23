using System;
using System.Linq;
using ConfigStudio.Core;
using ConfigStudio.Models;
using Microsoft.Extensions.DependencyInjection;

namespace ConfigStudio.Modules.Checklist;

public sealed class ChecklistModule : IConfigModule
{
    private readonly ChecklistDataService _dataService;
    private readonly IServiceProvider _serviceProvider;

    public ChecklistModule(
        ChecklistDataService dataService,
        IServiceProvider serviceProvider)
    {
        _dataService = dataService;
        _serviceProvider = serviceProvider;
    }

    public string Id => "pc-checklist";
    public string DisplayName => "Checklista PC";
    public string ShortDescription => "Lista programów do instalacji z priorytetami, filtrami i linkami pobierania.";
    public string IconGlyph => "\uE73A";
    public bool RequiresAdminForWrite => false;
    public int SortOrder => 3;
    public bool ShowOnDashboard => true;

    public ModuleStatus GetStatus()
    {
        var data = _dataService.Load(out var warning);
        if (!string.IsNullOrWhiteSpace(warning))
            return new ModuleStatus(ModuleHealth.Warning, "Błąd pliku danych", warning);

        var done = data.Programs.Count(p => p.Installed);
        var total = data.Programs.Count;
        return new ModuleStatus(ModuleHealth.Ok, $"{done}/{total} gotowe", "checklista_data.json");
    }

    public object CreateViewModel()
        => _serviceProvider.GetRequiredService<ChecklistViewModel>();
}