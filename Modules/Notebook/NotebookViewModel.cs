#nullable enable
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace ConfigStudio.Modules.Notebook;

public sealed class NoteItemViewModel : ObservableObject
{
    private string _title;
    private string _color;
    private bool _pinned;
    private DateTime _updatedAt;
    private string _preview;
    private int _totalTasks;
    private int _doneTasks;

    public string Id { get; }
    public string FileName { get; }
    public DateTime CreatedAt { get; }

    public NoteItemViewModel(NoteMetadata meta)
    {
        Id = meta.Id;
        FileName = string.IsNullOrWhiteSpace(meta.FileName) ? $"{meta.Id}.xaml" : meta.FileName;
        CreatedAt = meta.CreatedAt;
        _title = meta.Title;
        _color = meta.Color;
        _pinned = meta.Pinned;
        _updatedAt = meta.UpdatedAt;
        _preview = meta.Preview;
        _totalTasks = meta.TotalTasks;
        _doneTasks = meta.DoneTasks;
    }

    public string Title { get => _title; set => SetProperty(ref _title, value); }
    public string Color { get => _color; set => SetProperty(ref _color, value); }
    public bool Pinned { get => _pinned; set => SetProperty(ref _pinned, value); }

    public DateTime UpdatedAt
    {
        get => _updatedAt;
        set
        {
            if (SetProperty(ref _updatedAt, value))
                OnPropertyChanged(nameof(UpdatedText));
        }
    }

    public string UpdatedText => UpdatedAt.ToString("dd.MM.yyyy HH:mm");
    public string Preview { get => _preview; set => SetProperty(ref _preview, value); }

    public int TotalTasks
    {
        get => _totalTasks;
        set
        {
            if (SetProperty(ref _totalTasks, value))
            {
                OnPropertyChanged(nameof(HasTasks));
                OnPropertyChanged(nameof(TaskBadgeText));
                OnPropertyChanged(nameof(AllTasksDone));
            }
        }
    }

    public int DoneTasks
    {
        get => _doneTasks;
        set
        {
            if (SetProperty(ref _doneTasks, value))
            {
                OnPropertyChanged(nameof(TaskBadgeText));
                OnPropertyChanged(nameof(AllTasksDone));
            }
        }
    }

    public bool HasTasks => _totalTasks > 0;
    public bool AllTasksDone => _totalTasks > 0 && _doneTasks >= _totalTasks;
    public string TaskBadgeText => $"{_doneTasks}/{_totalTasks}";

    public NoteMetadata ToMetadata() => new()
    {
        Id = Id,
        Title = string.IsNullOrWhiteSpace(Title) ? "Bez tytułu" : Title.Trim(),
        FileName = FileName,
        Color = Color,
        Pinned = Pinned,
        CreatedAt = CreatedAt,
        UpdatedAt = UpdatedAt,
        Preview = Preview,
        TotalTasks = TotalTasks,
        DoneTasks = DoneTasks
    };
}

public sealed class NotebookViewModel : ObservableObject
{
    public const string FilterAll = "all";
    public const string FilterPinned = "pinned";
    public const string FilterWithTasks = "tasks";

    private readonly NotebookDataService _dataService;
    private readonly DispatcherTimer _toastTimer;
    private readonly DispatcherTimer _titleSaveTimer;
    private bool _pendingTitleSave;
    private readonly List<NoteItemViewModel> _allNotes = new();

    private NoteItemViewModel? _selectedNote;
    private string _searchQuery = string.Empty;
    private FilterTabOption _selectedFilter;
    private bool _isSidebarVisible = true;
    private bool _suppressSelectionSave;

    private string _activeTitle = string.Empty;
    private bool _isUpdatingTitle;
    private int _wordCount;
    private int _charCount;
    private int _taskDoneCount;
    private int _taskTotalCount;

    private string _toastMessage = string.Empty;
    private string _toastColor = NotebookDefaults.AccentGreen;
    private bool _isToastVisible;
    private bool _hasNotes;

    public ObservableCollection<NoteItemViewModel> FilteredNotes { get; } = new();
    public ObservableCollection<FilterTabOption> FilterOptions { get; } = new();
    public IReadOnlyList<ColorOption> NoteColorPresets => NotebookDefaults.NoteColorPresets;

    // Events handled by NotebookView.xaml.cs to synchronize the RichTextBox FlowDocument
    public Func<NoteItemViewModel, FlowDocument?>? RequestCurrentDocument { get; set; }
    public Action<NoteItemViewModel, FlowDocument>? LoadDocumentIntoEditor { get; set; }
    public Action? ClearEditorRequested { get; set; }
    public Action? SaveNowRequested { get; set; }
    public Func<string, bool>? ConfirmDelete { get; set; }

    public ICommand NewNoteCommand { get; }
    public ICommand NewChecklistCommand { get; }
    public ICommand DuplicateNoteCommand { get; }
    public ICommand DeleteNoteCommand { get; }
    public ICommand TogglePinCommand { get; }
    public ICommand SetNoteColorCommand { get; }
    public ICommand ToggleSidebarCommand { get; }
    public ICommand ForceSaveCommand { get; }

    public NotebookViewModel(NotebookDataService? dataService = null)
    {
        _dataService = dataService ?? new NotebookDataService();

        _toastTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.6) };
        _toastTimer.Tick += (_, _) =>
        {
            _toastTimer.Stop();
            IsToastVisible = false;
        };

        _titleSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _titleSaveTimer.Tick += (_, _) => FlushPendingTitleSave();

        FilterOptions.Add(new FilterTabOption(FilterAll, "Wszystkie"));
        FilterOptions.Add(new FilterTabOption(FilterPinned, "Przypięte"));
        FilterOptions.Add(new FilterTabOption(FilterWithTasks, "Z checklistą"));
        _selectedFilter = FilterOptions[0];

        NewNoteCommand = new RelayCommand(() => CreateNote(asChecklist: false));
        NewChecklistCommand = new RelayCommand(() => CreateNote(asChecklist: true));
        DuplicateNoteCommand = new RelayCommand(DuplicateSelectedNote, () => SelectedNote is not null);
        DeleteNoteCommand = new RelayCommand<NoteItemViewModel>(DeleteNote);
        TogglePinCommand = new RelayCommand<NoteItemViewModel>(TogglePin);
        SetNoteColorCommand = new RelayCommand<string>(SetActiveNoteColor);
        ToggleSidebarCommand = new RelayCommand(() => IsSidebarVisible = !IsSidebarVisible);
        ForceSaveCommand = new RelayCommand(() => SaveNowRequested?.Invoke());

        LoadNotesIndex();
    }

    public string NotesDirectory => _dataService.NotesDirectory;

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
                RefreshFilteredNotes();
        }
    }

    public FilterTabOption SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (value is not null && SetProperty(ref _selectedFilter, value))
                RefreshFilteredNotes();
        }
    }

    public bool IsSidebarVisible
    {
        get => _isSidebarVisible;
        set => SetProperty(ref _isSidebarVisible, value);
    }

    public bool HasNotes
    {
        get => _hasNotes;
        private set => SetProperty(ref _hasNotes, value);
    }

    public NoteItemViewModel? SelectedNote
    {
        get => _selectedNote;
        set
        {
            if (ReferenceEquals(_selectedNote, value))
                return;

            var previous = _selectedNote;
            if (previous is not null && !_suppressSelectionSave)
                PersistDocumentForNote(previous, showToast: false);

            _selectedNote = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelectedNote));

            _isUpdatingTitle = true;
            ActiveTitle = _selectedNote?.Title ?? string.Empty;
            _isUpdatingTitle = false;

            if (_selectedNote is not null)
                LoadSelectedNoteIntoView(_selectedNote);
            else
                ClearEditorRequested?.Invoke();

            ((RelayCommand)DuplicateNoteCommand).NotifyCanExecuteChanged();
        }
    }

    public bool HasSelectedNote => _selectedNote is not null;

    public string ActiveTitle
    {
        get => _activeTitle;
        set
        {
            if (!SetProperty(ref _activeTitle, value))
                return;

            if (!_isUpdatingTitle && _selectedNote is not null)
            {
                var clean = string.IsNullOrWhiteSpace(value) ? "Bez tytułu" : value.Trim();
                _selectedNote.Title = clean;
                _selectedNote.UpdatedAt = DateTime.Now;
                _pendingTitleSave = true;
                _titleSaveTimer.Stop();
                _titleSaveTimer.Start();
            }
        }
    }

    public int WordCount
    {
        get => _wordCount;
        set => SetProperty(ref _wordCount, value);
    }

    public int CharCount
    {
        get => _charCount;
        set => SetProperty(ref _charCount, value);
    }

    public int TaskDoneCount
    {
        get => _taskDoneCount;
        set
        {
            if (SetProperty(ref _taskDoneCount, value))
                OnPropertyChanged(nameof(TaskSummaryText));
        }
    }

    public int TaskTotalCount
    {
        get => _taskTotalCount;
        set
        {
            if (SetProperty(ref _taskTotalCount, value))
            {
                OnPropertyChanged(nameof(HasActiveTasks));
                OnPropertyChanged(nameof(TaskSummaryText));
            }
        }
    }

    public bool HasActiveTasks => _taskTotalCount > 0;
    public string TaskSummaryText => $"Zadania: {_taskDoneCount}/{_taskTotalCount}";

    public string ToastMessage { get => _toastMessage; set => SetProperty(ref _toastMessage, value); }
    public string ToastColor { get => _toastColor; set => SetProperty(ref _toastColor, value); }
    public bool IsToastVisible { get => _isToastVisible; set => SetProperty(ref _isToastVisible, value); }

    public void InitializeEditorBinding()
    {
        if (_allNotes.Count == 0 && !File.Exists(_dataService.IndexFilePath))
        {
            SeedStarterNote();
            return;
        }

        if (_selectedNote is not null)
            LoadSelectedNoteIntoView(_selectedNote);
        else if (FilteredNotes.Count > 0)
            SelectedNote = FilteredNotes[0];
    }

    private void LoadNotesIndex()
    {
        var index = _dataService.LoadIndex(out var warning);
        _allNotes.Clear();

        foreach (var meta in index.Notes)
            _allNotes.Add(new NoteItemViewModel(meta));

        RefreshFilteredNotes();

        if (FilteredNotes.Count > 0)
            _selectedNote = FilteredNotes[0];

        HasNotes = _allNotes.Count > 0;
        OnPropertyChanged(nameof(SelectedNote));
        OnPropertyChanged(nameof(HasSelectedNote));

        _isUpdatingTitle = true;
        ActiveTitle = _selectedNote?.Title ?? string.Empty;
        _isUpdatingTitle = false;

        if (!string.IsNullOrWhiteSpace(warning))
            ShowToast(warning, NotebookDefaults.AccentGold);
    }

    private void SeedStarterNote()
    {
        var id = Guid.NewGuid().ToString("N")[..12];
        var starterDoc = NotebookDocumentHelper.CreateStarterDocument();
        var stats = NotebookDocumentHelper.ComputeStats(starterDoc);

        var meta = new NoteMetadata
        {
            Id = id,
            Title = "Witaj w Notatniku",
            FileName = $"{id}.xaml",
            Color = "#3B82F6",
            Pinned = true,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now,
            Preview = stats.Preview,
            TotalTasks = stats.TotalTasks,
            DoneTasks = stats.DoneTasks
        };

        var vm = new NoteItemViewModel(meta);
        _allNotes.Add(vm);
        _dataService.SaveDocument(meta, starterDoc, out _);
        SaveIndex(silent: true);

        HasNotes = true;
        RefreshFilteredNotes();

        _suppressSelectionSave = true;
        SelectedNote = vm;
        _suppressSelectionSave = false;
    }

    private void LoadSelectedNoteIntoView(NoteItemViewModel note)
    {
        var doc = _dataService.LoadDocument(note.ToMetadata(), out var warning);
        var stats = NotebookDocumentHelper.ComputeStats(doc);

        note.Preview = stats.Preview;
        note.TotalTasks = stats.TotalTasks;
        note.DoneTasks = stats.DoneTasks;

        WordCount = stats.WordCount;
        CharCount = stats.CharCount;
        TaskDoneCount = stats.DoneTasks;
        TaskTotalCount = stats.TotalTasks;

        LoadDocumentIntoEditor?.Invoke(note, doc);

        if (!string.IsNullOrWhiteSpace(warning))
            ShowToast(warning, NotebookDefaults.AccentGold);
    }

    public void RefreshFilteredNotes()
    {
        var query = (_searchQuery ?? string.Empty).Trim();
        var filterId = _selectedFilter?.Id ?? FilterAll;

        IEnumerable<NoteItemViewModel> items = _allNotes;

        if (filterId == FilterPinned)
            items = items.Where(n => n.Pinned);
        else if (filterId == FilterWithTasks)
            items = items.Where(n => n.TotalTasks > 0);

        if (!string.IsNullOrEmpty(query))
        {
            items = items.Where(n =>
                n.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                n.Preview.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        var ordered = items
            .OrderByDescending(n => n.Pinned)
            .ThenByDescending(n => n.UpdatedAt)
            .ToList();

        FilteredNotes.Clear();
        foreach (var item in ordered)
            FilteredNotes.Add(item);

        HasNotes = _allNotes.Count > 0;
    }

    public void CreateNote(bool asChecklist)
    {
        if (_selectedNote is not null)
            PersistDocumentForNote(_selectedNote, showToast: false);

        var id = Guid.NewGuid().ToString("N")[..12];
        var doc = asChecklist
            ? NotebookDocumentHelper.CreateChecklistTemplateDocument()
            : NotebookDocumentHelper.CreateBaseDocument();

        var stats = NotebookDocumentHelper.ComputeStats(doc);
        var meta = new NoteMetadata
        {
            Id = id,
            Title = asChecklist ? "Nowa checklista" : "Nowa notatka",
            FileName = $"{id}.xaml",
            Color = asChecklist ? "#10B981" : "#3B82F6",
            Pinned = false,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now,
            Preview = stats.Preview,
            TotalTasks = stats.TotalTasks,
            DoneTasks = stats.DoneTasks
        };

        var vm = new NoteItemViewModel(meta);
        _allNotes.Insert(0, vm);

        if (!_dataService.SaveDocument(meta, doc, out var err))
            ShowToast(err ?? "Błąd tworzenia notatki.", NotebookDefaults.AccentRed);

        SaveIndex(silent: true);

        // Make sure new note is visible even if a filter was active
        if (_selectedFilter.Id == FilterPinned || (asChecklist == false && _selectedFilter.Id == FilterWithTasks))
        {
            _selectedFilter = FilterOptions[0];
            OnPropertyChanged(nameof(SelectedFilter));
        }
        if (!string.IsNullOrEmpty(_searchQuery))
        {
            _searchQuery = string.Empty;
            OnPropertyChanged(nameof(SearchQuery));
        }

        RefreshFilteredNotes();

        _suppressSelectionSave = true;
        SelectedNote = vm;
        _suppressSelectionSave = false;

        ShowToast(asChecklist ? "Utworzono nową checklistę." : "Utworzono nową notatkę.", NotebookDefaults.AccentGreen);
    }

    private void DuplicateSelectedNote()
    {
        if (_selectedNote is null)
            return;

        PersistDocumentForNote(_selectedNote, showToast: false);
        var sourceDoc = _dataService.LoadDocument(_selectedNote.ToMetadata(), out _);
        var stats = NotebookDocumentHelper.ComputeStats(sourceDoc);

        var id = Guid.NewGuid().ToString("N")[..12];
        var meta = new NoteMetadata
        {
            Id = id,
            Title = $"{_selectedNote.Title} (kopia)",
            FileName = $"{id}.xaml",
            Color = _selectedNote.Color,
            Pinned = false,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now,
            Preview = stats.Preview,
            TotalTasks = stats.TotalTasks,
            DoneTasks = stats.DoneTasks
        };

        var copy = new NoteItemViewModel(meta);
        _allNotes.Insert(0, copy);
        _dataService.SaveDocument(meta, sourceDoc, out _);
        SaveIndex(silent: true);
        RefreshFilteredNotes();

        _suppressSelectionSave = true;
        SelectedNote = copy;
        _suppressSelectionSave = false;

        ShowToast("Zduplikowano notatkę.", NotebookDefaults.AccentBlue);
    }

    private void DeleteNote(NoteItemViewModel? target)
    {
        target ??= _selectedNote;
        if (target is null)
            return;

        if (ConfirmDelete is not null && !ConfirmDelete($"Czy na pewno usunąć notatkę „{target.Title}”?"))
            return;

        var wasSelected = ReferenceEquals(target, _selectedNote);
        _allNotes.Remove(target);
        _dataService.DeleteNoteFile(target.ToMetadata());
        SaveIndex(silent: true);
        RefreshFilteredNotes();

        if (wasSelected)
        {
            _suppressSelectionSave = true;
            SelectedNote = FilteredNotes.FirstOrDefault() ?? _allNotes.FirstOrDefault();
            _suppressSelectionSave = false;
        }

        ShowToast($"Usunięto: {target.Title}", NotebookDefaults.AccentRed);
    }

    private void TogglePin(NoteItemViewModel? target)
    {
        target ??= _selectedNote;
        if (target is null)
            return;

        target.Pinned = !target.Pinned;
        SaveIndex(silent: true);
        RefreshFilteredNotes();
        ShowToast(target.Pinned ? "Przypięto notatkę." : "Odpięto notatkę.", NotebookDefaults.AccentGold);
    }

    private void SetActiveNoteColor(string? hex)
    {
        if (_selectedNote is null || string.IsNullOrWhiteSpace(hex))
            return;

        _selectedNote.Color = hex;
        SaveIndex(silent: true);
    }

    public void UpdateDocumentMetricsAndSave(FlowDocument doc, bool showToast)
    {
        var active = _selectedNote;
        if (active is null)
            return;

        var stats = NotebookDocumentHelper.ComputeStats(doc);
        active.Preview = stats.Preview;
        active.TotalTasks = stats.TotalTasks;
        active.DoneTasks = stats.DoneTasks;
        active.UpdatedAt = DateTime.Now;

        WordCount = stats.WordCount;
        CharCount = stats.CharCount;
        TaskDoneCount = stats.DoneTasks;
        TaskTotalCount = stats.TotalTasks;

        _titleSaveTimer.Stop();
        _pendingTitleSave = false;
        if (!_dataService.SaveDocument(active.ToMetadata(), doc, out var err))
        {
            ShowToast(err ?? "Błąd zapisu notatki.", NotebookDefaults.AccentRed);
            return;
        }

        SaveIndex(silent: true);
        if (showToast)
            ShowToast("Zapisano notatkę.", NotebookDefaults.AccentGreen);
    }

    public void PersistDocumentForNote(NoteItemViewModel note, bool showToast)
    {
        var doc = RequestCurrentDocument?.Invoke(note);
        if (doc is null)
            return;

        var stats = NotebookDocumentHelper.ComputeStats(doc);
        note.Preview = stats.Preview;
        note.TotalTasks = stats.TotalTasks;
        note.DoneTasks = stats.DoneTasks;

        if (!_dataService.SaveDocument(note.ToMetadata(), doc, out var err))
        {
            ShowToast(err ?? "Błąd zapisu notatki.", NotebookDefaults.AccentRed);
            return;
        }

        SaveIndex(silent: true);
        if (showToast)
            ShowToast("Zapisano notatkę.", NotebookDefaults.AccentGreen);
    }

    public void FlushPendingTitleSave()
    {
        _titleSaveTimer.Stop();
        if (!_pendingTitleSave)
            return;
        _pendingTitleSave = false;
        SaveIndex(silent: true);
    }

    public void SaveIndex(bool silent)
    {
        var index = new NotesIndex
        {
            Notes = _allNotes.Select(n => n.ToMetadata()).ToList()
        };

        if (!_dataService.SaveIndex(index, out var err))
            ShowToast(err ?? "Błąd zapisu indeksu.", NotebookDefaults.AccentRed);
        else if (!silent)
            ShowToast("Zapisano indeks notatek.", NotebookDefaults.AccentGreen);
    }

    public NoteItemViewModel CreateNoteFromImportedDocument(string title, FlowDocument doc)
    {
        if (_selectedNote is not null)
            PersistDocumentForNote(_selectedNote, showToast: false);

        var stats = NotebookDocumentHelper.ComputeStats(doc);
        var id = Guid.NewGuid().ToString("N")[..12];
        var meta = new NoteMetadata
        {
            Id = id,
            Title = string.IsNullOrWhiteSpace(title) ? "Zaimportowana notatka" : title.Trim(),
            FileName = $"{id}.xaml",
            Color = stats.TotalTasks > 0 ? "#10B981" : "#3B82F6",
            Pinned = false,
            CreatedAt = DateTime.Now,
            UpdatedAt = DateTime.Now,
            Preview = stats.Preview,
            TotalTasks = stats.TotalTasks,
            DoneTasks = stats.DoneTasks
        };

        var vm = new NoteItemViewModel(meta);
        _allNotes.Insert(0, vm);
        _dataService.SaveDocument(meta, doc, out _);
        SaveIndex(silent: true);
        RefreshFilteredNotes();

        _suppressSelectionSave = true;
        SelectedNote = vm;
        _suppressSelectionSave = false;

        ShowToast($"Zaimportowano: {vm.Title}", NotebookDefaults.AccentGreen);
        return vm;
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
