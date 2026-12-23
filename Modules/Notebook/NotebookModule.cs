#nullable enable
using System;
using System.Linq;
using ConfigStudio.Core;
using ConfigStudio.Models;
using Microsoft.Extensions.DependencyInjection;

namespace ConfigStudio.Modules.Notebook;

public sealed class NotebookModule : IConfigModule
{
    private readonly NotebookDataService _dataService;
    private readonly IServiceProvider _serviceProvider;

    public NotebookModule(
        NotebookDataService dataService,
        IServiceProvider serviceProvider)
    {
        _dataService = dataService;
        _serviceProvider = serviceProvider;
    }

    public string Id => "notebook";
    public string DisplayName => "Notatnik";
    public string ShortDescription => "Notatki z formatowaniem jak w Wordzie, interaktywną checklistą i eksportem RTF/HTML/TXT.";
    public string IconGlyph => "\uE70B";
    public bool RequiresAdminForWrite => false;
    public int SortOrder => 4;
    public bool ShowOnDashboard => true;

    public ModuleStatus GetStatus()
    {
        var index = _dataService.LoadIndex(out var warning);
        if (!string.IsNullOrWhiteSpace(warning))
            return new ModuleStatus(ModuleHealth.Warning, "Błąd indeksu", warning);

        var count = index.Notes.Count;
        var tasks = index.Notes.Sum(n => n.TotalTasks);
        var done = index.Notes.Sum(n => n.DoneTasks);
        var detail = tasks > 0 ? $"Zadania: {done}/{tasks}" : @"notes\notes_index.json";
        return new ModuleStatus(ModuleHealth.Ok, $"Notatek: {count}", detail);
    }

    public object CreateViewModel()
        => _serviceProvider.GetRequiredService<NotebookViewModel>();
}
