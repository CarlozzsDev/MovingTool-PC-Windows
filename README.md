# ConfigStudio

![.NET 10](https://img.shields.io/badge/.NET-10.0--windows-512BD4?style=flat-square)
![UI](https://img.shields.io/badge/UI-WPF%20%2B%20WPF--UI%204.3-0078D4?style=flat-square)
![Platform](https://img.shields.io/badge/Platform-Windows%20x64-0078D6?style=flat-square)

Przenośna aplikacja desktopowa (WPF / .NET 10) do szybkiej konfiguracji świeżo zainstalowanego systemu Windows. Projektowana pod uruchamianie bezpośrednio z pendrive'a — dane robocze modułów wędrują obok pliku wykonywalnego `ConfigStudio.exe`, a pliki systemowe i logi zapisywane są lokalnie na danym komputerze.

<!-- ![Zrzut ekranu aplikacji](docs/screenshot.png) -->

## Moduły

Aplikacja opiera się na interfejsie `IConfigModule` — każdy moduł jest rejestrowany przez Dependency Injection i pojawia się automatycznie na Dashboardzie oraz w panelu bocznym.

### Firefox + Betterfox
- Automatyczne wykrywanie profili Firefoxa z `%APPDATA%\Mozilla\Firefox\profiles.ini` (z awaryjnym skanowaniem folderu `Profiles\` oraz możliwością ręcznego wskazania folderu).
- Odczyt presetów Betterfox (`user.js`, `Fastfox.js`, `Peskyfox.js`, `Securefox.js`, `Smoothfox.js`) z folderu `Betterfox\` obok `.exe` (lub z własnej ścieżki zapisanej w lokalnym `settings.json`).
- Przeglądanie i przełączanie ustawień do sekcji `SMOOTHFOX` oraz `MY OVERRIDES` z wykrywaniem brakujących znaczników i ostrzeżeniami o niezgodności wersji plików.
- Przełącznik pozostawiania otwartego okna Firefoxa po zamknięciu ostatniej karty (`browser.tabs.closeWindowWithLastTab`).
- Atomowy zapis pliku `user.js` z automatyczną kopią zapasową (`.bak`), weryfikacją SHA-256 i opcjonalnym zamknięciem Firefoxa przed zapisem.

### Windhawk
- Zarządzanie konfiguracją modów Windhawk w rejestrze systemowym `HKLM\SOFTWARE\Windhawk`.
- Zapis wymaga uruchomienia aplikacji z uprawnieniami administratora.
- Eksport kopii konfiguracji do wybranego folderu (np. bezpośrednio na pendrive).

### Checklista PC
- Lista programów do zainstalowania po postawieniu systemu: status instalacji, kategorie (`Tool`, `Cosmetic`, `General`, `Games`, `Other`), linki pobierania, notatki i wyróżnianie wierszy.
- Edytowalne priorytety z własnymi kolorami (domyślnie `Prio 1`–`Prio 3`).
- Wyszukiwarka, filtry (kategoria, priorytet, status) oraz zwijanie/rozwijanie grup.
- Atomowy zapis w pliku `checklista_data.json` obok `ConfigStudio.exe` z kopią `.bak` w razie błędu odczytu.

### Notatnik
- Edytor tekstu sformatowanego (`RichTextBox` / `FlowDocument`): style akapitu (`Normalny`, `Nagłówek 1–3`), wybór czcionki i rozmiaru (`A+`/`A−`), niezależne **B / I / U / S**, paleta kolorów tekstu i zakreślacza, czyszczenie formatowania (z zachowaniem checkboxów), wyrównanie akapitów, listy punktowane i numerowane, cofanie/ponawianie, wstawianie daty i linii rozdzielającej.
- Interaktywna checklista osadzona bezpośrednio w treści notatki: automatyczne przekreślenie i przygaszenie ukończonego punktu (z przywróceniem poprzedniego koloru po odznaczeniu), zbiorcze odznaczanie i usuwanie ukończonych zadań.
- Zarządzanie wieloma notatkami: zwijany panel boczny, osobne tworzenie pustej notatki i szablonu listy, wyszukiwarka, filtry (`Wszystkie`, `Przypięte`, `Z checklistą`), przypinanie, 6 kolorów akcentów, duplikowanie, usuwanie z potwierdzeniem, licznik słów/znaków i postęp zadań (`done/total`).
- Automatyczny zapis z opóźnieniem 450 ms (debounce) do folderu `notes\` obok `.exe` (`notes_index.json` + pliki `<id>.xaml`), wymuszany także przy zmianie notatki, wyjściu z modułu i zamknięciu okna.
- Import z `.txt` / `.md` (linie `[ ]` i `[x]` zamieniane są na klikalne checkboxy) oraz `.rtf`; eksport do `.rtf` (dostosowany do jasnego druku z symbolami `☑`/`☐`), `.html` i `.txt`.

| Skrót w Notatniku | Działanie |
| :--- | :--- |
| `Ctrl+S` | Natychmiastowy zapis |
| `Ctrl+B` / `Ctrl+I` / `Ctrl+U` | Pogrubienie / kursywa / podkreślenie |
| `Ctrl+Shift+X` | Przekreślenie |
| `Ctrl+Shift+L` | Wstawienie lub usunięcie pola checklisty w linii |
| `Ctrl+Enter` | Zaznaczenie / odznaczenie zadania |
| `Enter` *(na liście zadań)* | Nowy punkt checklisty (na pustym punkcie kończy listę) |
| `Ctrl+Shift+V` | Wklejenie czystego tekstu |
| `Ctrl+Z` / `Ctrl+Y` | Cofnij / ponów |

## Dane: pendrive vs komputer lokalny

| Lokalizacja | Ścieżka | Zawartość |
| :--- | :--- | :--- |
| **Pendrive** | `<folder z exe>\checklista_data.json` | Programy, statusy instalacji, priorytety, linki i notatki Checklisty PC |
| **Pendrive** | `<folder z exe>\notes\` | Indeks `notes_index.json` oraz pliki notatek (`<id>.xaml`) |
| **Pendrive** | `<folder z exe>\Betterfox\*.js` | Presety Betterfox (tylko odczyt; dokładna nazwa folderu bez końcowego `s`) |
| **Pendrive** *(opcjonalnie)* | Wskazany folder eksportu | Kopie konfiguracji Windhawk wyeksportowane ręcznie |
| **Lokalnie (PC)** | `%LOCALAPPDATA%\ConfigStudio\settings.json` | Ustawienia na danym komputerze (`FirefoxProfilePath`, `BetterfoxSourceDirectory`, `AutoCloseFirefoxBeforeWrite`) |
| **Lokalnie (PC)** | `%LOCALAPPDATA%\ConfigStudio\backups\<moduł>\*.bak` | Kopie zapasowe tworzone przed atomowym nadpisaniem plików |
| **Lokalnie (PC)** | `%LOCALAPPDATA%\ConfigStudio\logs\app-RRRR-MM-DD.log` | Codzienne logi aplikacji |
| **Lokalnie (PC)** | `%LOCALAPPDATA%\ConfigStudio\betterfox\` | Awaryjny folder tworzony tylko wtedy, gdy brakuje plików w `settings.json` i obok `.exe` |
| **Lokalnie (PC)** | `%APPDATA%\Mozilla\Firefox\Profiles\<profil>\user.js` | Docelowa konfiguracja wybranego profilu Firefoxa |
| **Lokalnie (PC)** | `HKLM\SOFTWARE\Windhawk` | Docelowe wpisy rejestru Windhawk |
| **Lokalnie (PC)** | `%TEMP%\.net\ConfigStudio\...` | Cache .NET 10 rozpakowanych bibliotek natywnych single-file |

Kolejność wyszukiwania presetów Betterfox: `BetterfoxSourceDirectory` z lokalnego `settings.json` → `<folder z exe>\Betterfox\` → `%LOCALAPPDATA%\ConfigStudio\betterfox\`. Dzięki temu na każdym nowym komputerze aplikacja automatycznie wykryje folder z pendrive'a niezależnie od przypisanej litery dysku.

## Stos technologiczny

- **C# / .NET 10** (`net10.0-windows`)
- **WPF** + **WPF-UI** `4.3.0` (ciemny motyw Fluent)
- **CommunityToolkit.Mvvm** `8.4.2`
- **Microsoft.Extensions.DependencyInjection** `11.0.1`

## Struktura projektu

Projekt jest w formacie SDK-style, dzięki czemu moduły można wygodnie dzielić na podfoldery (`Models/`, `Services/`, `ViewModels/`, `Views/`) bez ręcznego dopisywania plików do `.csproj`.

```text
ConfigStudio/
├── App.xaml(.cs)                 # Rejestracja serwisów, modułów i DI
├── MainWindow.xaml(.cs)          # Okno główne i DataTemplate dla modułów
├── MainViewModel.cs              # Nawigacja między Dashboardem i modułami
├── Core/
│   └── IConfigModule.cs          # Wspólny kontrakt modułów
├── Models/
│   ├── AppSettings.cs
│   └── ModuleStatus.cs
├── Services/
│   ├── AtomicFileService.cs      # Atomowy zapis plików + backup + SHA-256
│   ├── BackupService.cs
│   ├── LogService.cs
│   ├── PathResolverService.cs
│   ├── ProcessService.cs
│   └── SettingsService.cs
└── Modules/
    ├── FirefoxBetterfox/         # Firefox + Betterfox (user.js, presety)
    ├── Windhawk/                 # Integracja z rejestrem HKLM\SOFTWARE\Windhawk
    ├── Checklist/                # Checklista PC (checklista_data.json)
    └── Notebook/                 # Notatnik (FlowDocument + checklisty)
```

*(Folder `Betterfox\` z plikami `.js` jest zbiorem danych zewnętrznych — umieszcza się go obok opublikowanego `ConfigStudio.exe`, poza kodem źródłowym.)*

## Wymagania i uruchamianie

- Windows 10 lub 11 (x64)
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (lub Visual Studio 2026)

```powershell
git clone https://github.com/<twoj-nick>/ConfigStudio.git
cd ConfigStudio
dotnet build
dotnet run
```

## Publikacja wersji przenośnej (single-file na pendrive)

```powershell
dotnet publish -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true
```

Gotowy plik `ConfigStudio.exe` znajdziesz w `bin\Release\net10.0-windows\win-x64\publish\`.

Przykładowy układ plików na pendrivie:

```text
<PENDRIVE>\ConfigStudio\
├── ConfigStudio.exe
├── Betterfox\              # user.js, Fastfox.js, Peskyfox.js, Securefox.js, Smoothfox.js
├── checklista_data.json     # tworzy się automatycznie przy pierwszym użyciu
└── notes\                  # tworzy się automatycznie przy pierwszym użyciu
```

> Przy przenoszeniu lub zmianie struktury podfolderów z kodem w repozytorium wyczyść cache kompilacji przed pierwszym buildem: `Remove-Item obj -Recurse -Force`.

## Dodawanie nowego modułu

1. Utwórz folder `Modules\<NazwaModulu>\` i klasę implementującą `IConfigModule` (`Id`, `DisplayName`, `ShortDescription`, `IconGlyph`, `RequiresAdminForWrite`, `SortOrder`, `ShowOnDashboard`, `GetStatus()`, `CreateViewModel()`).
2. Zarejestruj serwisy, moduł i ViewModel w `App.xaml.cs`:
   ```csharp
   services.AddSingleton<IConfigModule, TwojModule>();
   services.AddTransient<TwojViewModel>();
   ```
3. Dodaj `DataTemplate` mapujący ViewModel na widok w `MainWindow.xaml`.

<!-- Jeśli publikujesz repozytorium publicznie, dodaj plik LICENSE i uzupełnij sekcję Licencja. -->
