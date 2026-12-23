namespace ConfigStudio.Models;

public class AppSettings
{
    public string FirefoxProfilePath { get; set; } = string.Empty;
    public string BetterfoxSourceDirectory { get; set; } = string.Empty;
    public bool AutoCloseFirefoxBeforeWrite { get; set; } = false;

    public string WindhawkInstallDirectory { get; set; } = string.Empty;
    public string WindhawkExportDirectory { get; set; } = string.Empty;
    public bool AutoRestartWindhawkAfterWrite { get; set; } = false;
}