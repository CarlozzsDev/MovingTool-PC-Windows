using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ConfigStudio.Core;
using ConfigStudio.Services;

namespace ConfigStudio.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly SettingsService _settingsService;

    public ObservableCollection<IConfigModule> DashboardModules { get; }

    [ObservableProperty]
    private object? _currentViewModel;

    [ObservableProperty]
    private bool _isDashboardVisible = true;

    [ObservableProperty]
    private bool _isModuleViewVisible;

    [ObservableProperty]
    private bool _isPlaceholderVisible;

    [ObservableProperty]
    private string _currentTitle = "Dashboard";

    [ObservableProperty]
    private string _currentDescription = "Wybierz moduł z paska po lewej lub kliknij jedną z kart poniżej.";

    [ObservableProperty]
    private string _statusMessage = "Gotowy.";

    public MainViewModel(
        IEnumerable<IConfigModule> modules,
        SettingsService settingsService)
    {
        _settingsService = settingsService;

        DashboardModules = new ObservableCollection<IConfigModule>(
            modules
                .Where(m => m.ShowOnDashboard)
                .OrderBy(m => m.SortOrder));

        StatusMessage = "Ustawienia wczytane.";
    }

    [RelayCommand]
    private void OpenModule(IConfigModule module)
    {
        var status = module.GetStatus();
        CurrentTitle = module.DisplayName;
        CurrentDescription = $"{module.ShortDescription} (Status: {status.Label}" +
                             (string.IsNullOrWhiteSpace(status.Details) ? ")" : $" — {status.Details})");

        var vm = module.CreateViewModel();
        if (vm is ObservableObject)
        {
            CurrentViewModel = vm;
            IsDashboardVisible = false;
            IsModuleViewVisible = true;
            IsPlaceholderVisible = false;
        }
        else
        {
            CurrentViewModel = null;
            IsDashboardVisible = false;
            IsModuleViewVisible = false;
            IsPlaceholderVisible = true;
        }

        StatusMessage = module.RequiresAdminForWrite
            ? "Zapis tego modułu wymaga uruchomienia jako Administrator."
            : "Ten moduł działa bez uprawnień administratora.";
    }

    [RelayCommand]
    private void GoHome()
    {
        CurrentViewModel = null;
        IsDashboardVisible = true;
        IsModuleViewVisible = false;
        IsPlaceholderVisible = false;
        CurrentTitle = "Dashboard";
        CurrentDescription = "Wybierz moduł z paska po lewej lub kliknij jedną z kart poniżej.";
        StatusMessage = $"Załadowano modułów: {DashboardModules.Count}";
    }

    [RelayCommand]
    private void TestSaveSettings()
    {
        try
        {
            _settingsService.Save();
            StatusMessage = $"Zapisano atomowo settings.json ({DateTime.Now:HH:mm:ss})";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Błąd zapisu settings.json: {ex.Message}";
        }
    }
}