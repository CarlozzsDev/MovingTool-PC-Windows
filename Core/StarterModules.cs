using System;
using ConfigStudio.Models;
using ConfigStudio.Services;
using ConfigStudio.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace ConfigStudio.Core;

public class WindhawkModule : IConfigModule
{
    private readonly WindhawkService _windhawkService;
    private readonly IServiceProvider _serviceProvider;

    public WindhawkModule(
        WindhawkService windhawkService,
        IServiceProvider serviceProvider)
    {
        _windhawkService = windhawkService;
        _serviceProvider = serviceProvider;
    }

    public string Id => "windhawk";
    public string DisplayName => "Windhawk";
    public string ShortDescription => "Zarządzanie modami, ustawieniami oraz eksport/import konfiguracji Windhawka.";
    public string IconGlyph => "\uE713";
    public bool RequiresAdminForWrite => true;
    public int SortOrder => 2;
    public bool ShowOnDashboard => true;

    public ModuleStatus GetStatus()
    {
        var env = _windhawkService.DetectEnvironment();
        if (!env.IsDetected && !env.HasRegistryRoot)
            return new ModuleStatus(ModuleHealth.Warning, "Nie wykryto instalacji", "Wskaż folder Windhawka ręcznie.");

        var modCount = _windhawkService.GetModCount(env);
        if (!env.IsAdministrator)
            return new ModuleStatus(ModuleHealth.RequiresAdmin, "Tylko odczyt (brak Admina)", $"Wykryto modów: {modCount}");

        return new ModuleStatus(ModuleHealth.Ok, "Gotowy (Administrator)", $"Wykryto modów: {modCount}");
    }

    public object CreateViewModel()
        => _serviceProvider.GetRequiredService<WindhawkViewModel>();
}