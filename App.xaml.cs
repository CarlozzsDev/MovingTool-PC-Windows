using System.Windows;
using ConfigStudio.Core;
using ConfigStudio.Modules.Checklist;
using ConfigStudio.Services;
using ConfigStudio.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using ConfigStudio.Modules.Notebook;

namespace ConfigStudio;

public partial class App : Application
{
    private ServiceProvider? _serviceProvider;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var services = new ServiceCollection();

        // Serwisy bazowe
        services.AddSingleton<LogService>();
        services.AddSingleton<PathResolverService>();
        services.AddSingleton<BackupService>();
        services.AddSingleton<AtomicFileService>();
        services.AddSingleton<ProcessService>();
        services.AddSingleton<SettingsService>();
        services.AddSingleton<FirefoxProfileService>();
        services.AddSingleton<BetterfoxPresetService>();
        services.AddSingleton<WindhawkService>();

        // Serwis danych checklisty (obok pliku .exe; dla %LOCALAPPDATA%\ConfigStudio odkomentuj wariant niżej)
        services.AddSingleton(_ => new ChecklistDataService());
        services.AddSingleton(_ => new NotebookDataService());
        services.AddSingleton<IConfigModule, NotebookModule>();
        services.AddTransient<NotebookViewModel>();
        // services.AddSingleton(sp => new ChecklistDataService(
        //     sp.GetRequiredService<PathResolverService>().Resolve(@"%LOCALAPPDATA%\ConfigStudio")));

        // Moduły
        services.AddSingleton<IConfigModule, FirefoxBetterfoxModule>();
        services.AddSingleton<IConfigModule, WindhawkModule>();
        services.AddSingleton<IConfigModule, ChecklistModule>();

        // ViewModele i główne okno
        services.AddTransient<FirefoxBetterfoxViewModel>();
        services.AddTransient<ChecklistViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddSingleton<MainWindow>();
        services.AddTransient<WindhawkViewModel>();

        _serviceProvider = services.BuildServiceProvider();

        var settingsService = _serviceProvider.GetRequiredService<SettingsService>();
        settingsService.Load();

        var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
        mainWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _serviceProvider?.Dispose();
        base.OnExit(e);
    }
}