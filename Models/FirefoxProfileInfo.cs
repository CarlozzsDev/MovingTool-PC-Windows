using System.IO;

namespace ConfigStudio.Models;

public class FirefoxProfileInfo
{
    public string Name { get; set; } = string.Empty;
    public string FullPath { get; set; } = string.Empty;
    public string PortablePath { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public bool IsConfiguredInSettings { get; set; }
    public bool HasPrefsJs { get; set; }
    public bool HasUserJs { get; set; }
    public bool HasChromeFolder { get; set; }

    public string UserJsPath => Path.Combine(FullPath, "user.js");

    public string DisplayLabel
    {
        get
        {
            var tag = IsConfiguredInSettings
                ? " [zapisany]"
                : IsDefault
                    ? " [domyślny]"
                    : string.Empty;

            var userJsFlag = HasUserJs ? "user.js ✓" : "brak user.js";
            return $"{Name}{tag} — {userJsFlag}";
        }
    }

    public override string ToString() => DisplayLabel;
}