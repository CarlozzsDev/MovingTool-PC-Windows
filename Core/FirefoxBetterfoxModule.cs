using System;
using ConfigStudio.Models;
using ConfigStudio.Services;
using ConfigStudio.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace ConfigStudio.Core;

public class FirefoxBetterfoxModule : IConfigModule
{
    private readonly FirefoxProfileService _profileService;
    private readonly IServiceProvider _serviceProvider;

    public FirefoxBetterfoxModule(
        FirefoxProfileService profileService,
        IServiceProvider serviceProvider)
    {
        _profileService = profileService;
        _serviceProvider = serviceProvider;
    }

    public string Id => "firefox-betterfox";
    public string DisplayName => "Firefox + Betterfox";
    public string ShortDescription => "Uniwersalne wykrywanie profili Firefoxa i bezpieczny zapis user.js.";
    public string IconGlyph => "\uE774";
    public bool RequiresAdminForWrite => false;
    public int SortOrder => 1;
    public bool ShowOnDashboard => true;

    public ModuleStatus GetStatus()
    {
        var active = _profileService.GetActiveProfile();
        if (active is null)
            return new ModuleStatus(ModuleHealth.Warning, "Nie wykryto profilu", "Wskaż folder profilu ręcznie.");

        return active.HasUserJs
            ? new ModuleStatus(ModuleHealth.Ok, "user.js wykryty", active.Name)
            : new ModuleStatus(ModuleHealth.Warning, "Brak user.js", $"Profil: {active.Name}");
    }

    public object CreateViewModel()
        => _serviceProvider.GetRequiredService<FirefoxBetterfoxViewModel>();
}