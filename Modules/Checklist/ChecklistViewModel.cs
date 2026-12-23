#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ConfigStudio.Modules.Checklist;

public sealed class ProgramItemViewModel : ObservableBase
{
    private readonly Action<ProgramItemViewModel> _onInstalledChanged;
    private string _name;
    private string _category;
    private string _priorityId;
    private string _priorityName;
    private string _priorityColor;
    private bool _installed;
    private string _url;
    private string _note;
    private bool _highlight;

    public int Id { get; }

    public ProgramItemViewModel(
        ProgramEntry entry,
        PriorityItem priority,
        Action<ProgramItemViewModel> onInstalledChanged)
    {
        Id = entry.Id;
        _name = entry.Name;
        _category = entry.Category;
        _priorityId = priority.Id;
        _priorityName = priority.Name;
        _priorityColor = priority.Color;
        _installed = entry.Installed;
        _url = entry.Url;
        _note = entry.Note;
        _highlight = entry.Highlight;
        _onInstalledChanged = onInstalledChanged;
    }

    public string Name { get => _name; set => SetProperty(ref _name, value); }
    public string Category { get => _category; set => SetProperty(ref _category, value); }
    public string PriorityId { get => _priorityId; set => SetProperty(ref _priorityId, value); }
    public string PriorityName { get => _priorityName; set => SetProperty(ref _priorityName, value); }
    public string PriorityColor { get => _priorityColor; set => SetProperty(ref _priorityColor, value); }

    public bool Installed
    {
        get => _installed;
        set
        {
            if (SetProperty(ref _installed, value))
                _onInstalledChanged(this);
        }
    }

    public string Url
    {
        get => _url;
        set
        {
            if (SetProperty(ref _url, value))
                OnPropertyChanged(nameof(HasUrl));
        }
    }

    public bool HasUrl => !string.IsNullOrWhiteSpace(_url);

    public string Note
    {
        get => _note;
        set
        {
            if (SetProperty(ref _note, value))
                OnPropertyChanged(nameof(HasNote));
        }
    }

    public bool HasNote => !string.IsNullOrWhiteSpace(_note);
    public bool Highlight { get => _highlight; set => SetProperty(ref _highlight, value); }

    public void ApplyPriority(PriorityItem prio)
    {
        PriorityId = prio.Id;
        PriorityName = prio.Name;
        PriorityColor = prio.Color;
    }

    public ProgramEntry ToEntry() => new()
    {
        Id = Id,
        Name = Name,
        Category = Category,
        Priority = PriorityId,
        Installed = Installed,
        Url = Url,
        Note = Note,
        Highlight = Highlight
    };
}

public sealed class CategoryGroupViewModel : ObservableBase
{
    private bool _isExpanded = true;
    private bool _isVisible = true;
    private int _doneCount;
    private int _totalCount;
    private double _progressPercent;

    public string Id { get; }
    public string Label { get; }
    public string Color { get; }
    public ObservableCollection<ProgramItemViewModel> VisiblePrograms { get; } = new();
    public ICommand ToggleExpandCommand { get; }

    public CategoryGroupViewModel(CategoryDefinition def)
    {
        Id = def.Id;
        Label = def.Label;
        Color = def.Color;
        ToggleExpandCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
    }

    public bool IsExpanded { get => _isExpanded; set => SetProperty(ref _isExpanded, value); }
    public bool IsVisible { get => _isVisible; set => SetProperty(ref _isVisible, value); }

    public int DoneCount
    {
        get => _doneCount;
        set
        {
            if (SetProperty(ref _doneCount, value))
                OnPropertyChanged(nameof(CounterText));
        }
    }

    public int TotalCount
    {
        get => _totalCount;
        set
        {
            if (SetProperty(ref _totalCount, value))
                OnPropertyChanged(nameof(CounterText));
        }
    }

    public double ProgressPercent { get => _progressPercent; set => SetProperty(ref _progressPercent, value); }
    public string CounterText => $"{DoneCount} / {TotalCount}";
}

public sealed class ChecklistViewModel : ObservableObject
{
    private const string StatusAll = "all";
    private const string StatusPending = "pending";
    private const string StatusDone = "done";

    private readonly ChecklistDataService _dataService;
    private readonly DispatcherTimer _toastTimer;
    private readonly List<ProgramItemViewModel> _allPrograms = new();
    private ChecklistData _data = new();

    private string _searchQuery = string.Empty;
    private FilterOption _selectedCategoryFilter;
    private FilterOption _selectedPriorityFilter;
    private FilterOption _selectedStatusFilter;

    private int _totalCount;
    private int _installedCount;
    private int _remainingCount;
    private double _progressPercent;

    private bool _hasVisiblePrograms = true;
    private string _toastMessage = string.Empty;
    private string _toastColor = ChecklistDefaults.AccentGreen;
    private bool _isToastVisible;

    public ObservableCollection<CategoryGroupViewModel> Categories { get; } = new();
    public ObservableCollection<PriorityItem> Priorities { get; } = new();
    public ObservableCollection<FilterOption> CategoryFilterOptions { get; } = new();
    public ObservableCollection<FilterOption> PriorityFilterOptions { get; } = new();
    public ObservableCollection<FilterOption> StatusFilterOptions { get; } = new();

    public Func<ProgramEntry?, IReadOnlyList<PriorityItem>, ProgramEntry?>? RequestProgramDialog { get; set; }
    public Action? RequestPrioritiesDialog { get; set; }
    public Func<string, bool>? ConfirmDelete { get; set; }

    public ICommand ResetFiltersCommand { get; }
    public ICommand ExpandAllCommand { get; }
    public ICommand CollapseAllCommand { get; }
    public ICommand AddProgramCommand { get; }
    public ICommand EditProgramCommand { get; }
    public ICommand DeleteProgramCommand { get; }
    public ICommand OpenUrlCommand { get; }
    public ICommand ManagePrioritiesCommand { get; }

    public ChecklistViewModel(ChecklistDataService? dataService = null)
    {
        _dataService = dataService ?? new ChecklistDataService();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            IsToastVisible = false;
        };

        CategoryFilterOptions.Add(new FilterOption(string.Empty, "Wszystkie kategorie"));
        foreach (var cat in ChecklistDefaults.Categories)
        {
            Categories.Add(new CategoryGroupViewModel(cat));
            CategoryFilterOptions.Add(new FilterOption(cat.Id, cat.Label));
        }

        StatusFilterOptions.Add(new FilterOption(StatusAll, "Wszystkie"));
        StatusFilterOptions.Add(new FilterOption(StatusPending, "Do instalacji"));
        StatusFilterOptions.Add(new FilterOption(StatusDone, "Zainstalowane"));

        _selectedCategoryFilter = CategoryFilterOptions[0];
        _selectedStatusFilter = StatusFilterOptions[0];
        _selectedPriorityFilter = new FilterOption(string.Empty, "Wszystkie priorytety");

        ResetFiltersCommand = new RelayCommand(ResetFilters);
        ExpandAllCommand = new RelayCommand(() => SetAllExpanded(true));
        CollapseAllCommand = new RelayCommand(() => SetAllExpanded(false));
        AddProgramCommand = new RelayCommand(() => OpenProgramDialog(null));
        EditProgramCommand = new RelayCommand<ProgramItemViewModel>(p => { if (p != null) OpenProgramDialog(p); });
        DeleteProgramCommand = new RelayCommand<ProgramItemViewModel>(p => { if (p != null) DeleteProgram(p); });
        OpenUrlCommand = new RelayCommand<ProgramItemViewModel>(p => { if (p != null) OpenUrl(p); });
        ManagePrioritiesCommand = new RelayCommand(() => RequestPrioritiesDialog?.Invoke());

        LoadData();
    }

    public string DataFilePath => _dataService.DataFilePath;

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
                ApplyFilters();
        }
    }

    public FilterOption SelectedCategoryFilter
    {
        get => _selectedCategoryFilter;
        set
        {
            if (value != null && SetProperty(ref _selectedCategoryFilter, value))
                ApplyFilters();
        }
    }

    public FilterOption SelectedPriorityFilter
    {
        get => _selectedPriorityFilter;
        set
        {
            if (value != null && SetProperty(ref _selectedPriorityFilter, value))
                ApplyFilters();
        }
    }

    public FilterOption SelectedStatusFilter
    {
        get => _selectedStatusFilter;
        set
        {
            if (value != null && SetProperty(ref _selectedStatusFilter, value))
                ApplyFilters();
        }
    }

    public int TotalCount { get => _totalCount; set => SetProperty(ref _totalCount, value); }
    public int InstalledCount { get => _installedCount; set => SetProperty(ref _installedCount, value); }
    public int RemainingCount { get => _remainingCount; set => SetProperty(ref _remainingCount, value); }

    public double ProgressPercent
    {
        get => _progressPercent;
        set
        {
            if (SetProperty(ref _progressPercent, value))
                OnPropertyChanged(nameof(ProgressText));
        }
    }

    public string ProgressText => $"{ProgressPercent:0}%";
    public bool HasVisiblePrograms { get => _hasVisiblePrograms; set => SetProperty(ref _hasVisiblePrograms, value); }
    public string ToastMessage { get => _toastMessage; set => SetProperty(ref _toastMessage, value); }
    public string ToastColor { get => _toastColor; set => SetProperty(ref _toastColor, value); }
    public bool IsToastVisible { get => _isToastVisible; set => SetProperty(ref _isToastVisible, value); }

    public void LoadData()
    {
        _data = _dataService.Load(out var warning);

        Priorities.Clear();
        foreach (var prio in _data.Priorities)
            Priorities.Add(prio);

        RebuildPriorityFilterOptions();

        _allPrograms.Clear();
        foreach (var entry in _data.Programs)
            _allPrograms.Add(new ProgramItemViewModel(entry, GetPriorityOrDefault(entry.Priority), OnProgramToggled));

        ApplyFilters();
        UpdateStats();

        if (!string.IsNullOrWhiteSpace(warning))
            ShowToast(warning, ChecklistDefaults.BorderGold);
    }

    private PriorityItem GetPriorityOrDefault(string? priorityId)
    {
        return Priorities.FirstOrDefault(p => p.Id.Equals(priorityId, StringComparison.OrdinalIgnoreCase))
            ?? Priorities.FirstOrDefault()
            ?? new PriorityItem { Id = "p1", Name = "Prio 1", Color = "#64748B" };
    }

    private void RebuildPriorityFilterOptions(string? preserveId = null)
    {
        var currentId = preserveId ?? _selectedPriorityFilter?.Id ?? string.Empty;
        PriorityFilterOptions.Clear();
        PriorityFilterOptions.Add(new FilterOption(string.Empty, "Wszystkie priorytety"));
        foreach (var pr in Priorities)
            PriorityFilterOptions.Add(new FilterOption(pr.Id, pr.Name));

        _selectedPriorityFilter = PriorityFilterOptions.FirstOrDefault(o =>
                                      o.Id.Equals(currentId, StringComparison.OrdinalIgnoreCase))
                                  ?? PriorityFilterOptions[0];
        OnPropertyChanged(nameof(SelectedPriorityFilter));
    }

    private void OnProgramToggled(ProgramItemViewModel item)
    {
        SyncModelAndSave(silent: true);
        UpdateStats();
        UpdateCategoryCounters();
        if (_selectedStatusFilter.Id != StatusAll)
            ApplyFilters();

        ShowToast(item.Installed ? $"Odhaczono: {item.Name}" : $"Przywrócono: {item.Name}",
            item.Installed ? ChecklistDefaults.AccentGreen : ChecklistDefaults.AccentBlue);
    }

    private void SyncModelAndSave(bool silent = false)
    {
        _data.Priorities = Priorities.ToList();
        _data.Programs = _allPrograms.Select(p => p.ToEntry()).ToList();

        if (!_dataService.Save(_data, out var error))
            ShowToast(error ?? "Błąd zapisu pliku.", ChecklistDefaults.AccentRed);
        else if (!silent)
            ShowToast("Zapisano zmiany.", ChecklistDefaults.AccentGreen);
    }

    public void ApplyFilters()
    {
        var q = (_searchQuery ?? string.Empty).Trim();
        var catId = _selectedCategoryFilter?.Id ?? string.Empty;
        var prioId = _selectedPriorityFilter?.Id ?? string.Empty;
        var status = _selectedStatusFilter?.Id ?? StatusAll;

        var anyVisible = false;

        foreach (var group in Categories)
        {
            group.VisiblePrograms.Clear();

            var inCat = _allPrograms.Where(p => p.Category == group.Id).ToList();
            group.TotalCount = inCat.Count;
            group.DoneCount = inCat.Count(p => p.Installed);
            group.ProgressPercent = inCat.Count == 0 ? 0 : (double)group.DoneCount / inCat.Count * 100.0;

            if (!string.IsNullOrEmpty(catId) && group.Id != catId)
            {
                group.IsVisible = false;
                continue;
            }

            foreach (var p in inCat)
            {
                if (!string.IsNullOrEmpty(prioId) && !p.PriorityId.Equals(prioId, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (status == StatusPending && p.Installed)
                    continue;
                if (status == StatusDone && !p.Installed)
                    continue;

                if (!string.IsNullOrEmpty(q) &&
                    !p.Name.Contains(q, StringComparison.OrdinalIgnoreCase) &&
                    !p.Note.Contains(q, StringComparison.OrdinalIgnoreCase))
                    continue;

                group.VisiblePrograms.Add(p);
            }

            group.IsVisible = group.VisiblePrograms.Count > 0;
            if (group.IsVisible)
                anyVisible = true;
        }

        HasVisiblePrograms = anyVisible;
    }

    private void UpdateCategoryCounters()
    {
        foreach (var group in Categories)
        {
            var inCat = _allPrograms.Where(p => p.Category == group.Id).ToList();
            group.TotalCount = inCat.Count;
            group.DoneCount = inCat.Count(p => p.Installed);
            group.ProgressPercent = inCat.Count == 0 ? 0 : (double)group.DoneCount / inCat.Count * 100.0;
        }
    }

    public void UpdateStats()
    {
        var total = _allPrograms.Count;
        var done = _allPrograms.Count(p => p.Installed);
        TotalCount = total;
        InstalledCount = done;
        RemainingCount = total - done;
        ProgressPercent = total == 0 ? 0 : (double)done / total * 100.0;
    }

    public void ResetFilters()
    {
        _searchQuery = string.Empty;
        _selectedCategoryFilter = CategoryFilterOptions[0];
        _selectedPriorityFilter = PriorityFilterOptions[0];
        _selectedStatusFilter = StatusFilterOptions[0];

        OnPropertyChanged(nameof(SearchQuery));
        OnPropertyChanged(nameof(SelectedCategoryFilter));
        OnPropertyChanged(nameof(SelectedPriorityFilter));
        OnPropertyChanged(nameof(SelectedStatusFilter));

        ApplyFilters();
        ShowToast("Zresetowano filtry.", ChecklistDefaults.AccentBlue);
    }

    public void SetAllExpanded(bool expanded)
    {
        foreach (var group in Categories)
            group.IsExpanded = expanded;
    }

    private void OpenProgramDialog(ProgramItemViewModel? existing)
    {
        if (RequestProgramDialog is null)
            return;

        var result = RequestProgramDialog(existing?.ToEntry(), Priorities);
        if (result is null)
            return;

        var prio = GetPriorityOrDefault(result.Priority);

        if (existing is null)
        {
            var nextId = _allPrograms.Count == 0 ? 1 : _allPrograms.Max(p => p.Id) + 1;
            result.Id = nextId;
            result.Installed = false;
            _allPrograms.Add(new ProgramItemViewModel(result, prio, OnProgramToggled));
            ShowToast($"Dodano: {result.Name}", ChecklistDefaults.AccentGreen);
        }
        else
        {
            existing.Name = result.Name;
            existing.Category = result.Category;
            existing.ApplyPriority(prio);
            existing.Url = result.Url;
            existing.Note = result.Note;
            existing.Highlight = result.Highlight;
            ShowToast($"Zaktualizowano: {result.Name}", ChecklistDefaults.AccentBlue);
        }

        SyncModelAndSave(silent: true);
        ApplyFilters();
        UpdateStats();
    }

    private void DeleteProgram(ProgramItemViewModel target)
    {
        if (ConfirmDelete != null && !ConfirmDelete($"Usunąć program „{target.Name}” z listy?"))
            return;

        _allPrograms.Remove(target);
        SyncModelAndSave(silent: true);
        ApplyFilters();
        UpdateStats();
        ShowToast($"Usunięto: {target.Name}", ChecklistDefaults.AccentRed);
    }

    private void OpenUrl(ProgramItemViewModel item)
    {
        if (!ChecklistDataService.OpenUrlSafely(item.Url, out var error))
            ShowToast(error ?? "Nieprawidłowy adres URL.", ChecklistDefaults.AccentRed);
    }

    public bool TryAddPriority(string rawName, string colorHex, out string? error)
    {
        error = null;
        var name = (rawName ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(name))
        {
            error = "Podaj nazwę priorytetu.";
            return false;
        }

        if (Priorities.Any(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
        {
            error = "Priorytet o takiej nazwie już istnieje.";
            return false;
        }

        var idx = 1;
        string newId;
        do { newId = $"p{idx++}"; }
        while (Priorities.Any(p => p.Id.Equals(newId, StringComparison.OrdinalIgnoreCase)));

        Priorities.Add(new PriorityItem { Id = newId, Name = name, Color = colorHex });
        RebuildPriorityFilterOptions();
        SyncModelAndSave(silent: true);
        ShowToast($"Dodano priorytet: {name}", ChecklistDefaults.AccentGreen);
        return true;
    }

    public bool TryRemovePriority(string priorityId, out string? error)
    {
        error = null;
        if (Priorities.Count <= 1)
        {
            error = "Musi pozostać co najmniej jeden priorytet.";
            return false;
        }

        var target = Priorities.FirstOrDefault(p => p.Id.Equals(priorityId, StringComparison.OrdinalIgnoreCase));
        if (target is null)
        {
            error = "Nie znaleziono priorytetu.";
            return false;
        }

        Priorities.Remove(target);
        var fallback = Priorities[0];

        foreach (var prog in _allPrograms.Where(p => p.PriorityId.Equals(priorityId, StringComparison.OrdinalIgnoreCase)))
            prog.ApplyPriority(fallback);

        RebuildPriorityFilterOptions();
        SyncModelAndSave(silent: true);
        ApplyFilters();
        ShowToast($"Usunięto priorytet „{target.Name}” (przeniesiono do „{fallback.Name}”).", ChecklistDefaults.BorderGold);
        return true;
    }

    public void ShowToast(string text, string colorHex)
    {
        ToastMessage = text;
        ToastColor = colorHex;
        IsToastVisible = true;
        _toastTimer.Stop();
        _toastTimer.Start();
    }
}