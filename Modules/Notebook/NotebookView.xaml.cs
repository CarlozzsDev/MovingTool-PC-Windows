#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ConfigStudio.Modules.Notebook;

public partial class NotebookView : UserControl
{
    private readonly DispatcherTimer _autoSaveTimer;
    private NotebookViewModel? _vm;
    private Window? _hostWindow;
    private bool _isLoadingDocument;
    private bool _isUpdatingToolbar;
    private bool _isDirty;
    private string _activeTextColorHex = NotebookDefaults.TextPrimary;
    private string _activeHighlightHex = "#854D0E";

    public NotebookView()
    {
        InitializeComponent();

        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };
        _autoSaveTimer.Tick += (_, _) => FlushAutoSave(showToast: false);

        HeadingCombo.ItemsSource = NotebookDefaults.HeadingStyles;
        HeadingCombo.SelectedIndex = 0;

        FontFamilyCombo.ItemsSource = NotebookDefaults.FontFamilies;
        FontFamilyCombo.SelectedItem = NotebookDefaults.DefaultFontFamily;

        FontSizeCombo.ItemsSource = NotebookDefaults.FontSizes;
        FontSizeCombo.SelectedItem = NotebookDefaults.DefaultFontSize;

        TextColorPalette.ItemsSource = NotebookDefaults.TextColorPresets;
        HighlightPalette.ItemsSource = NotebookDefaults.HighlightColorPresets;

        DataContextChanged += OnDataContextChanged;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AttachHostWindow();
        AttachViewModel(DataContext as NotebookViewModel);
        _vm?.InitializeEditorBinding();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        FlushAutoSave(showToast: false);
        DetachHostWindow();
        DetachViewModel();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        FlushAutoSave(showToast: false);
        DetachViewModel();
        AttachViewModel(e.NewValue as NotebookViewModel);
        if (IsLoaded)
            _vm?.InitializeEditorBinding();
    }

    private void AttachHostWindow()
    {
        var win = Window.GetWindow(this);
        if (win is null || ReferenceEquals(_hostWindow, win))
            return;

        _hostWindow = win;
        _hostWindow.Closing += HostWindow_Closing;
    }

    private void DetachHostWindow()
    {
        if (_hostWindow is null)
            return;
        _hostWindow.Closing -= HostWindow_Closing;
        _hostWindow = null;
    }

    private void HostWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        => FlushAutoSave(showToast: false);

    private void AttachViewModel(NotebookViewModel? vm)
    {
        if (vm is null || ReferenceEquals(_vm, vm))
            return;

        _vm = vm;
        _vm.RequestCurrentDocument = note =>
        {
            if (_vm?.SelectedNote is not null && ReferenceEquals(_vm.SelectedNote, note))
                return Editor.Document;
            return null;
        };

        _vm.LoadDocumentIntoEditor = (_, doc) =>
        {
            _autoSaveTimer.Stop();
            _isDirty = false;
            _isLoadingDocument = true;
            try
            {
                WireAllCheckboxes(doc);
                Editor.Document = doc;
                SyncToolbarState();
            }
            finally
            {
                _isLoadingDocument = false;
            }
        };

        _vm.ClearEditorRequested = () =>
        {
            _autoSaveTimer.Stop();
            _isDirty = false;
            _isLoadingDocument = true;
            try
            {
                Editor.Document = NotebookDocumentHelper.CreateBaseDocument();
            }
            finally
            {
                _isLoadingDocument = false;
            }
        };

        _vm.SaveNowRequested = () => FlushAutoSave(showToast: true);

        _vm.ConfirmDelete = message =>
            MessageBox.Show(
                Window.GetWindow(this),
                message,
                "Potwierdzenie usunięcia",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    private void DetachViewModel()
    {
        if (_vm is null)
            return;

        _vm.RequestCurrentDocument = null;
        _vm.LoadDocumentIntoEditor = null;
        _vm.ClearEditorRequested = null;
        _vm.SaveNowRequested = null;
        _vm.ConfirmDelete = null;
        _vm = null;
    }

    private void WireAllCheckboxes(FlowDocument doc)
    {
        foreach (var para in NotebookDocumentHelper.EnumerateAllParagraphs(doc))
        {
            foreach (var inline in para.Inlines)
            {
                if (inline is InlineUIContainer container && container.Child is CheckBox cb && NotebookDocumentHelper.IsTaskCheckbox(cb))
                    WireCheckbox(cb);
            }
        }
    }

    private void WireCheckbox(CheckBox cb)
    {
        cb.Checked -= TaskCheckbox_Changed;
        cb.Unchecked -= TaskCheckbox_Changed;
        cb.Checked += TaskCheckbox_Changed;
        cb.Unchecked += TaskCheckbox_Changed;
        cb.Focusable = false;
        cb.IsTabStop = false;
        cb.Cursor = Cursors.Hand;
    }

    private void TaskCheckbox_Changed(object sender, RoutedEventArgs e)
    {
        if (_isLoadingDocument || sender is not CheckBox cb)
            return;

        var para = NotebookDocumentHelper.FindOwningParagraph(cb);
        if (para is not null)
        {
            var prevLoading = _isLoadingDocument;
            _isLoadingDocument = true;
            try
            {
                NotebookDocumentHelper.ApplyTaskCompletionStyle(para, cb.IsChecked == true);
            }
            finally
            {
                _isLoadingDocument = prevLoading;
            }
        }

        ScheduleAutoSave();
    }

    private void ScheduleAutoSave()
    {
        if (_isLoadingDocument || _vm?.SelectedNote is null)
            return;

        _isDirty = true;
        _autoSaveTimer.Stop();
        _autoSaveTimer.Start();
    }

    private void FlushAutoSave(bool showToast)
    {
        _autoSaveTimer.Stop();
        if (_vm?.SelectedNote is null)
            return;

        _vm.FlushPendingTitleSave();
        if (!_isDirty && !showToast)
            return;

        _isDirty = false;
        _vm.UpdateDocumentMetricsAndSave(Editor.Document, showToast);
    }

    private void Editor_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isLoadingDocument)
            return;

        // Re-wire any checkbox that might have been restored via Undo/Redo or internal paste
        WireAllCheckboxes(Editor.Document);
        ScheduleAutoSave();
    }

    private void Editor_SelectionChanged(object sender, RoutedEventArgs e)
    {
        if (_isLoadingDocument)
            return;
        SyncToolbarState();
    }

    private void Editor_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;

        if (e.Key == Key.S && mods == ModifierKeys.Control)
        {
            e.Handled = true;
            FlushAutoSave(showToast: true);
            return;
        }

        if (e.Key == Key.X && mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            e.Handled = true;
            NotebookDocumentHelper.ToggleDecorationOnSelection(Editor.Selection, TextDecorationLocation.Strikethrough);
            SyncToolbarState();
            ScheduleAutoSave();
            return;
        }

        if (e.Key == Key.L && mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            e.Handled = true;
            ToggleChecklistOnSelection();
            return;
        }

        if (e.Key == Key.Enter && mods == ModifierKeys.Control)
        {
            var para = Editor.CaretPosition.Paragraph;
            var cb = NotebookDocumentHelper.GetParagraphCheckbox(para);
            if (cb is not null)
            {
                e.Handled = true;
                cb.IsChecked = cb.IsChecked != true;
            }
            return;
        }

        if (e.Key == Key.V && mods == (ModifierKeys.Control | ModifierKeys.Shift))
        {
            if (Clipboard.ContainsText())
            {
                e.Handled = true;
                Editor.Selection.Text = Clipboard.GetText(TextDataFormat.UnicodeText);
                ScheduleAutoSave();
            }
            return;
        }

        // Smart Enter inside checklist lines
        if (e.Key == Key.Enter && mods == ModifierKeys.None)
        {
            var startPara = Editor.CaretPosition.Paragraph;
            var startCb = NotebookDocumentHelper.GetParagraphCheckbox(startPara);
            if (startCb is not null && startPara is not null)
            {
                var bodyText = NotebookDocumentHelper.GetParagraphTextWithoutCheckbox(startPara);
                if (Editor.Selection.IsEmpty && string.IsNullOrWhiteSpace(bodyText))
                {
                    e.Handled = true;
                    NotebookDocumentHelper.RemoveCheckboxFromParagraph(startPara);
                    ResetTypingFormattingForActiveItem();
                    ScheduleAutoSave();
                    return;
                }

                e.Handled = true;
                EditingCommands.EnterParagraphBreak.Execute(null, Editor);
                var newPara = Editor.CaretPosition.Paragraph;
                if (newPara is not null && !ReferenceEquals(newPara, startPara))
                {
                    if (NotebookDocumentHelper.GetParagraphCheckbox(newPara) is null)
                    {
                        var newCb = NotebookDocumentHelper.InsertCheckboxAtParagraphStart(newPara, isChecked: false);
                        WireCheckbox(newCb);
                        MoveCaretAfterCheckbox(newPara);
                    }
                    ResetTypingFormattingForActiveItem();
                }
                ScheduleAutoSave();
            }
        }
    }

    private void MoveCaretAfterCheckbox(Paragraph para)
    {
        var container = NotebookDocumentHelper.GetParagraphCheckboxContainer(para);
        if (container is null)
            return;

        var after = container.ElementEnd?.GetInsertionPosition(LogicalDirection.Forward)
                    ?? container.ElementEnd;
        if (after is not null)
            Editor.CaretPosition = after;
    }

    private void ResetTypingFormattingForActiveItem()
    {
        var sel = Editor.Selection;
        var dec = sel.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
        if (NotebookDocumentHelper.HasTextDecoration(dec, TextDecorationLocation.Strikethrough))
        {
            var cleaned = NotebookDocumentHelper.CloneDecorationsWithToggle(dec, TextDecorationLocation.Strikethrough, false);
            sel.ApplyPropertyValue(Inline.TextDecorationsProperty, cleaned);
        }

        var fg = NotebookDocumentHelper.BrushToHex(sel.GetPropertyValue(TextElement.ForegroundProperty) as SolidColorBrush);
        if (string.Equals(fg, NotebookDefaults.TextDone, StringComparison.OrdinalIgnoreCase))
            sel.ApplyPropertyValue(TextElement.ForegroundProperty, NotebookDocumentHelper.DefaultTextBrush);
    }

    private void SyncToolbarState()
    {
        _isUpdatingToolbar = true;
        try
        {
            var sel = Editor.Selection;

            var weight = sel.GetPropertyValue(TextElement.FontWeightProperty);
            BoldToggle.IsChecked = weight != DependencyProperty.UnsetValue && weight is FontWeight fw && fw >= FontWeights.SemiBold;

            var style = sel.GetPropertyValue(TextElement.FontStyleProperty);
            ItalicToggle.IsChecked = style != DependencyProperty.UnsetValue && style is FontStyle fs && fs == FontStyles.Italic;

            var decs = sel.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
            UnderlineToggle.IsChecked = NotebookDocumentHelper.HasTextDecoration(decs, TextDecorationLocation.Underline);
            StrikeToggle.IsChecked = NotebookDocumentHelper.HasTextDecoration(decs, TextDecorationLocation.Strikethrough);

            var align = sel.GetPropertyValue(Paragraph.TextAlignmentProperty);
            var ta = align is TextAlignment a ? a : TextAlignment.Left;
            AlignLeftToggle.IsChecked = ta == TextAlignment.Left;
            AlignCenterToggle.IsChecked = ta == TextAlignment.Center;
            AlignRightToggle.IsChecked = ta == TextAlignment.Right;
            AlignJustifyToggle.IsChecked = ta == TextAlignment.Justify;

            var font = sel.GetPropertyValue(TextElement.FontFamilyProperty) as FontFamily;
            if (font is not null)
            {
                var match = NotebookDefaults.FontFamilies.FirstOrDefault(f => f.Equals(font.Source, StringComparison.OrdinalIgnoreCase));
                if (match is not null)
                    FontFamilyCombo.SelectedItem = match;
            }

            var size = sel.GetPropertyValue(TextElement.FontSizeProperty);
            if (size is double d)
            {
                var closest = NotebookDefaults.FontSizes.OrderBy(s => Math.Abs(s - d)).First();
                FontSizeCombo.SelectedItem = closest;

                HeadingCombo.SelectedIndex = d >= 23 ? 1 : d >= 18 ? 2 : d >= 15.5 ? 3 : 0;
            }

            var listParent = sel.Start.Paragraph?.Parent as ListItem;
            var marker = listParent?.List?.MarkerStyle;
            BulletToggle.IsChecked = marker == TextMarkerStyle.Disc;
            NumberToggle.IsChecked = marker == TextMarkerStyle.Decimal;
        }
        finally
        {
            _isUpdatingToolbar = false;
        }
    }

    private void UndoButton_Click(object sender, RoutedEventArgs e)
    {
        if (Editor.CanUndo)
            Editor.Undo();
        Editor.Focus();
    }

    private void RedoButton_Click(object sender, RoutedEventArgs e)
    {
        if (Editor.CanRedo)
            Editor.Redo();
        Editor.Focus();
    }

    private void HeadingCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingToolbar || HeadingCombo.SelectedItem is not HeadingOption opt)
            return;

        foreach (var para in NotebookDocumentHelper.GetParagraphsInSelection(Editor.Document, Editor.Selection))
            NotebookDocumentHelper.ApplyHeadingPreset(para, opt.Id);

        Editor.Focus();
        SyncToolbarState();
        ScheduleAutoSave();
    }

    private void FontFamilyCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingToolbar || FontFamilyCombo.SelectedItem is not string fontName)
            return;

        Editor.Selection.ApplyPropertyValue(TextElement.FontFamilyProperty, new FontFamily(fontName));
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void FontSizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_isUpdatingToolbar || FontSizeCombo.SelectedItem is not double size)
            return;

        Editor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, size);
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void GrowFontButton_Click(object sender, RoutedEventArgs e) => StepFontSize(step: 1);
    private void ShrinkFontButton_Click(object sender, RoutedEventArgs e) => StepFontSize(step: -1);

    private void StepFontSize(int step)
    {
        var cur = Editor.Selection.GetPropertyValue(TextElement.FontSizeProperty) is double d
            ? d
            : NotebookDefaults.DefaultFontSize;
        var sizes = NotebookDefaults.FontSizes;
        var idx = 0;
        var bestDiff = double.MaxValue;
        for (var i = 0; i < sizes.Count; i++)
        {
            var diff = Math.Abs(sizes[i] - cur);
            if (diff < bestDiff)
            {
                bestDiff = diff;
                idx = i;
            }
        }
        var nextIdx = Math.Clamp(idx + step, 0, sizes.Count - 1);
        Editor.Selection.ApplyPropertyValue(TextElement.FontSizeProperty, sizes[nextIdx]);
        SyncToolbarState();
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void BoldToggle_Click(object sender, RoutedEventArgs e)
    {
        EditingCommands.ToggleBold.Execute(null, Editor);
        SyncToolbarState();
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void ItalicToggle_Click(object sender, RoutedEventArgs e)
    {
        EditingCommands.ToggleItalic.Execute(null, Editor);
        SyncToolbarState();
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void UnderlineToggle_Click(object sender, RoutedEventArgs e)
    {
        NotebookDocumentHelper.ToggleDecorationOnSelection(Editor.Selection, TextDecorationLocation.Underline);
        SyncToolbarState();
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void StrikeToggle_Click(object sender, RoutedEventArgs e)
    {
        NotebookDocumentHelper.ToggleDecorationOnSelection(Editor.Selection, TextDecorationLocation.Strikethrough);
        SyncToolbarState();
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void TextColorSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string hex)
            return;

        _activeTextColorHex = hex;
        var brush = NotebookDocumentHelper.TryCreateBrush(hex) ?? NotebookDocumentHelper.DefaultTextBrush;
        TextColorBar.Background = brush;
        Editor.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, brush);
        TextColorBtn.IsChecked = false;
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void HighlightSwatch_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string hex)
            return;

        _activeHighlightHex = hex;
        if (string.IsNullOrWhiteSpace(hex))
        {
            HighlightColorBar.Background = Brushes.Transparent;
            Editor.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, Brushes.Transparent);
        }
        else
        {
            var brush = NotebookDocumentHelper.TryCreateBrush(hex) ?? Brushes.Transparent;
            HighlightColorBar.Background = brush;
            Editor.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, brush);
        }

        HighlightBtn.IsChecked = false;
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void ClearFormatting_Click(object sender, RoutedEventArgs e)
    {
        NotebookDocumentHelper.ClearFormattingKeepingCheckboxes(Editor.Document, Editor.Selection);
        SyncToolbarState();
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void AlignLeft_Click(object sender, RoutedEventArgs e) => ApplyAlignment(TextAlignment.Left);
    private void AlignCenter_Click(object sender, RoutedEventArgs e) => ApplyAlignment(TextAlignment.Center);
    private void AlignRight_Click(object sender, RoutedEventArgs e) => ApplyAlignment(TextAlignment.Right);
    private void AlignJustify_Click(object sender, RoutedEventArgs e) => ApplyAlignment(TextAlignment.Justify);

    private void ApplyAlignment(TextAlignment alignment)
    {
        Editor.Selection.ApplyPropertyValue(Paragraph.TextAlignmentProperty, alignment);
        SyncToolbarState();
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void BulletList_Click(object sender, RoutedEventArgs e)
    {
        EditingCommands.ToggleBullets.Execute(null, Editor);
        SyncToolbarState();
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void NumberList_Click(object sender, RoutedEventArgs e)
    {
        EditingCommands.ToggleNumbering.Execute(null, Editor);
        SyncToolbarState();
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void ToggleChecklist_Click(object sender, RoutedEventArgs e)
    {
        ToggleChecklistOnSelection();
        Editor.Focus();
    }

    private void ToggleChecklistOnSelection()
    {
        var paragraphs = NotebookDocumentHelper.GetParagraphsInSelection(Editor.Document, Editor.Selection);
        if (paragraphs.Count == 0)
        {
            var newP = NotebookDocumentHelper.CreateChecklistParagraph(string.Empty, isChecked: false);
            var firstCb = NotebookDocumentHelper.GetParagraphCheckbox(newP);
            if (firstCb is not null)
                WireCheckbox(firstCb);
            Editor.Document.Blocks.Add(newP);
            MoveCaretAfterCheckbox(newP);
            ScheduleAutoSave();
            return;
        }

        var allHaveCheckbox = paragraphs.All(p => NotebookDocumentHelper.GetParagraphCheckbox(p) is not null);

        foreach (var p in paragraphs)
        {
            if (allHaveCheckbox)
            {
                NotebookDocumentHelper.RemoveCheckboxFromParagraph(p);
            }
            else if (NotebookDocumentHelper.GetParagraphCheckbox(p) is null)
            {
                var cb = NotebookDocumentHelper.InsertCheckboxAtParagraphStart(p, isChecked: false);
                WireCheckbox(cb);
            }
        }

        if (!allHaveCheckbox && paragraphs.Count == 1 && Editor.Selection.IsEmpty)
            MoveCaretAfterCheckbox(paragraphs[0]);

        ScheduleAutoSave();
    }

    private void UncheckAll_Click(object sender, RoutedEventArgs e)
    {
        var count = 0;
        foreach (var p in NotebookDocumentHelper.EnumerateAllParagraphs(Editor.Document))
        {
            var cb = NotebookDocumentHelper.GetParagraphCheckbox(p);
            if (cb is not null && cb.IsChecked == true)
            {
                cb.IsChecked = false;
                count++;
            }
        }

        _vm?.ShowToast(
            count > 0 ? $"Odznaczono zadań: {count}" : "Brak zaznaczonych zadań.",
            count > 0 ? NotebookDefaults.AccentBlue : NotebookDefaults.TextSecondary);
        Editor.Focus();
    }

    private void RemoveDoneTasks_Click(object sender, RoutedEventArgs e)
    {
        var doneParas = NotebookDocumentHelper.EnumerateAllParagraphs(Editor.Document)
            .Where(p => NotebookDocumentHelper.GetParagraphCheckbox(p)?.IsChecked == true)
            .ToList();

        if (doneParas.Count == 0)
        {
            _vm?.ShowToast("Brak ukończonych zadań do usunięcia.", NotebookDefaults.TextSecondary);
            return;
        }

        var confirm = MessageBox.Show(
            Window.GetWindow(this),
            $"Usunąć ukończone punkty checklisty ({doneParas.Count})?",
            "Usuń ukończone zadania",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
            return;

        foreach (var p in doneParas)
        {
            if (p.Parent is FlowDocument fd)
                fd.Blocks.Remove(p);
            else if (p.Parent is Section sec)
                sec.Blocks.Remove(p);
            else if (p.Parent is ListItem li)
                li.Blocks.Remove(p);
            else if (p.Parent is TableCell cell)
                cell.Blocks.Remove(p);
        }

        if (Editor.Document.Blocks.Count == 0)
            Editor.Document.Blocks.Add(new Paragraph());

        ScheduleAutoSave();
        _vm?.ShowToast($"Usunięto ukończonych zadań: {doneParas.Count}", NotebookDefaults.AccentGreen);
        Editor.Focus();
    }

    private void InsertDate_Click(object sender, RoutedEventArgs e)
    {
        Editor.Selection.Text = DateTime.Now.ToString("dd.MM.yyyy HH:mm");
        Editor.CaretPosition = Editor.Selection.End;
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void InsertDivider_Click(object sender, RoutedEventArgs e)
    {
        var currentPara = Editor.CaretPosition.Paragraph;
        var divider = new Paragraph(new Run("────────────────────────────────────────"))
        {
            Foreground = NotebookDocumentHelper.DividerBrush,
            Margin = new Thickness(0, 6, 0, 6)
        };
        var after = new Paragraph { Margin = new Thickness(0, 0, 0, 5) };

        if (currentPara?.Parent is FlowDocument fd)
        {
            fd.Blocks.InsertAfter(currentPara, divider);
            fd.Blocks.InsertAfter(divider, after);
        }
        else
        {
            Editor.Document.Blocks.Add(divider);
            Editor.Document.Blocks.Add(after);
        }

        Editor.CaretPosition = after.ContentStart;
        Editor.Focus();
        ScheduleAutoSave();
    }

    private void ExportButton_Click(object sender, RoutedEventArgs e)
    {
        if (_vm?.SelectedNote is null)
            return;

        FlushAutoSave(showToast: false);

        var safeName = string.Join("_", _vm.SelectedNote.Title.Split(Path.GetInvalidFileNameChars())).Trim();
        if (string.IsNullOrWhiteSpace(safeName))
            safeName = "notatka";

        var dlg = new SaveFileDialog
        {
            Title = "Eksportuj notatkę",
            FileName = safeName,
            Filter = "Dokument RTF (Word) (*.rtf)|*.rtf|Strona HTML (*.html)|*.html|Plik tekstowy (*.txt)|*.txt"
        };

        if (dlg.ShowDialog(Window.GetWindow(this)) != true)
            return;

        try
        {
            var ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
            if (ext == ".rtf")
            {
                NotebookDocumentHelper.ExportToRtf(Editor.Document, dlg.FileName);
            }
            else if (ext == ".html" || ext == ".htm")
            {
                var html = NotebookDocumentHelper.ExportToHtml(Editor.Document, _vm.SelectedNote.Title);
                File.WriteAllText(dlg.FileName, html, new UTF8Encoding(false));
            }
            else
            {
                var txt = NotebookDocumentHelper.ExportToPlainText(Editor.Document);
                File.WriteAllText(dlg.FileName, txt, new UTF8Encoding(false));
            }

            _vm.ShowToast($"Wyeksportowano: {Path.GetFileName(dlg.FileName)}", NotebookDefaults.AccentGreen);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Nie udało się wyeksportować pliku:\n{ex.Message}", "Błąd eksportu", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ImportButton_Click(object sender, RoutedEventArgs e)
    {
        if (_vm is null)
            return;

        var dlg = new OpenFileDialog
        {
            Title = "Importuj notatkę",
            Filter = "Obsługiwane (*.txt;*.md;*.rtf)|*.txt;*.md;*.rtf|Pliki tekstowe (*.txt;*.md)|*.txt;*.md|Dokumenty RTF (*.rtf)|*.rtf"
        };

        if (dlg.ShowDialog(Window.GetWindow(this)) != true)
            return;

        try
        {
            var ext = Path.GetExtension(dlg.FileName).ToLowerInvariant();
            var doc = ext == ".rtf"
                ? NotebookDocumentHelper.ImportFromRtf(dlg.FileName)
                : NotebookDocumentHelper.ImportFromPlainText(File.ReadAllText(dlg.FileName, Encoding.UTF8));

            var title = Path.GetFileNameWithoutExtension(dlg.FileName);
            _vm.CreateNoteFromImportedDocument(title, doc);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Window.GetWindow(this), $"Nie udało się zaimportować pliku:\n{ex.Message}", "Błąd importu", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
