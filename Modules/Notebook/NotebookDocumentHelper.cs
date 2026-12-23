#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace ConfigStudio.Modules.Notebook;

public sealed record DocumentStats(
    string Preview,
    int TotalTasks,
    int DoneTasks,
    int WordCount,
    int CharCount);

public static class NotebookDocumentHelper
{
    private static readonly Regex MarkdownTaskRegex = new(
        @"^\s*(?:[-*•]\s+)?\[(?<state>[ xX])\]\s*(?<text>.*)$",
        RegexOptions.Compiled);

    private static readonly Regex WordRegex = new(@"\S+", RegexOptions.Compiled);

    public static SolidColorBrush CreateFrozenBrush(string hex)
    {
        var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
        brush.Freeze();
        return brush;
    }

    public static readonly SolidColorBrush DefaultTextBrush = CreateFrozenBrush(NotebookDefaults.TextPrimary);
    public static readonly SolidColorBrush CompletedTextBrush = CreateFrozenBrush(NotebookDefaults.TextDone);
    public static readonly SolidColorBrush Heading2Brush = CreateFrozenBrush("#93C5FD");
    public static readonly SolidColorBrush Heading3Brush = CreateFrozenBrush("#CBD5E1");
    public static readonly SolidColorBrush DividerBrush = CreateFrozenBrush("#334155");

    public static bool IsTaskCheckbox(CheckBox? cb)
        => cb is not null && string.Equals(cb.Tag as string, NotebookDefaults.TaskCheckboxTag, StringComparison.Ordinal);

    public static FlowDocument CreateBaseDocument()
    {
        return new FlowDocument
        {
            PagePadding = new Thickness(20, 16, 20, 24),
            FontFamily = new FontFamily(NotebookDefaults.DefaultFontFamily),
            FontSize = NotebookDefaults.DefaultFontSize,
            Foreground = DefaultTextBrush,
            Background = Brushes.Transparent,
            TextAlignment = TextAlignment.Left
        };
    }

    public static FlowDocument CreateStarterDocument()
    {
        var doc = CreateBaseDocument();

        var h1 = new Paragraph(new Run("Szybki start z Notatnikiem"))
        {
            FontSize = 24,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 0, 8)
        };
        doc.Blocks.Add(h1);

        var intro = new Paragraph { Margin = new Thickness(0, 0, 0, 10) };
        intro.Inlines.Add(new Run("To przenośny notatnik z "));
        intro.Inlines.Add(new Run("formatowaniem jak w Wordzie") { FontWeight = FontWeights.Bold, Foreground = CreateFrozenBrush("#60A5FA") });
        intro.Inlines.Add(new Run(" oraz interaktywną "));
        intro.Inlines.Add(new Run("checklistą") { FontStyle = FontStyles.Italic, TextDecorations = TextDecorations.Underline });
        intro.Inlines.Add(new Run(". Wszystkie notatki zapisują się automatycznie obok pliku "));
        intro.Inlines.Add(new Run("ConfigStudio.exe") { FontFamily = new FontFamily("Consolas"), Background = CreateFrozenBrush("#1E293B") });
        intro.Inlines.Add(new Run(" na pendrivie."));
        doc.Blocks.Add(intro);

        var h2 = new Paragraph(new Run("Przykładowa checklista"))
        {
            FontSize = 18,
            FontWeight = FontWeights.SemiBold,
            Foreground = Heading2Brush,
            Margin = new Thickness(0, 6, 0, 6)
        };
        doc.Blocks.Add(h2);

        doc.Blocks.Add(CreateChecklistParagraph("Naciśnij Enter na końcu punktu, aby dodać kolejny", isChecked: false));
        doc.Blocks.Add(CreateChecklistParagraph("Użyj Ctrl+Shift+L, aby wstawić lub usunąć checkbox w bieżącej linii", isChecked: false));
        doc.Blocks.Add(CreateChecklistParagraph("Kliknij pole obok tekstu (lub Ctrl+Enter), aby odhaczyć zadanie", isChecked: true));

        var tip = new Paragraph { Margin = new Thickness(0, 12, 0, 0) };
        tip.Inlines.Add(new Run("Wskazówka: ") { FontWeight = FontWeights.Bold, Foreground = CreateFrozenBrush("#F59E0B") });
        tip.Inlines.Add(new Run("Przez przycisk Eksportuj zapiszesz notatkę do .rtf, .html lub .txt (z [x]/[ ])."));
        doc.Blocks.Add(tip);

        return doc;
    }

    public static FlowDocument CreateChecklistTemplateDocument()
    {
        var doc = CreateBaseDocument();

        doc.Blocks.Add(new Paragraph(new Run("Lista zadań"))
        {
            FontSize = 20,
            FontWeight = FontWeights.Bold,
            Foreground = Brushes.White,
            Margin = new Thickness(0, 0, 0, 8)
        });

        doc.Blocks.Add(CreateChecklistParagraph("Pierwsze zadanie", isChecked: false));
        doc.Blocks.Add(CreateChecklistParagraph("Drugie zadanie", isChecked: false));
        doc.Blocks.Add(CreateChecklistParagraph("Trzecie zadanie", isChecked: false));

        return doc;
    }

    public static CheckBox CreateTaskCheckbox(bool isChecked)
    {
        return new CheckBox
        {
            Tag = NotebookDefaults.TaskCheckboxTag,
            IsChecked = isChecked,
            Focusable = false,
            IsTabStop = false,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        };
    }

    public static Paragraph CreateChecklistParagraph(string text, bool isChecked)
    {
        var para = new Paragraph { Margin = new Thickness(0, 0, 0, 5) };
        var cb = CreateTaskCheckbox(isChecked);
        para.Inlines.Add(new InlineUIContainer(cb) { BaselineAlignment = BaselineAlignment.Center });
        if (!string.IsNullOrEmpty(text))
        {
            para.Inlines.Add(new Run(text));
            if (isChecked)
                ApplyTaskCompletionStyle(para, true);
        }
        return para;
    }

    public static CheckBox? GetParagraphCheckbox(Paragraph? paragraph)
    {
        if (paragraph is null)
            return null;

        foreach (var inline in paragraph.Inlines)
        {
            if (inline is InlineUIContainer container && container.Child is CheckBox cb && IsTaskCheckbox(cb))
                return cb;

            if (inline is Run r && string.IsNullOrEmpty(r.Text))
                continue;

            break;
        }
        return null;
    }

    public static InlineUIContainer? GetParagraphCheckboxContainer(Paragraph? paragraph)
    {
        if (paragraph is null)
            return null;

        foreach (var inline in paragraph.Inlines)
        {
            if (inline is InlineUIContainer container && container.Child is CheckBox cb && IsTaskCheckbox(cb))
                return container;

            if (inline is Run r && string.IsNullOrEmpty(r.Text))
                continue;

            break;
        }
        return null;
    }

    public static CheckBox InsertCheckboxAtParagraphStart(Paragraph paragraph, bool isChecked = false)
    {
        var existing = GetParagraphCheckbox(paragraph);
        if (existing is not null)
            return existing;

        var cb = CreateTaskCheckbox(isChecked);
        var container = new InlineUIContainer(cb) { BaselineAlignment = BaselineAlignment.Center };

        if (paragraph.Inlines.FirstInline is not null)
            paragraph.Inlines.InsertBefore(paragraph.Inlines.FirstInline, container);
        else
            paragraph.Inlines.Add(container);

        return cb;
    }

    public static bool RemoveCheckboxFromParagraph(Paragraph paragraph)
    {
        var container = GetParagraphCheckboxContainer(paragraph);
        if (container is null)
            return false;

        var wasChecked = (container.Child as CheckBox)?.IsChecked == true;
        paragraph.Inlines.Remove(container);

        if (wasChecked)
            ApplyTaskCompletionStyle(paragraph, false);

        return true;
    }

    public static string GetParagraphTextWithoutCheckbox(Paragraph paragraph)
    {
        var sb = new StringBuilder();
        foreach (var inline in paragraph.Inlines)
        {
            if (inline is InlineUIContainer)
                continue;
            sb.Append(ExtractInlinePlainText(inline));
        }
        return sb.ToString();
    }

    public static void ApplyTaskCompletionStyle(Paragraph paragraph, bool isDone)
    {
        foreach (var inline in paragraph.Inlines)
        {
            if (inline is InlineUIContainer)
                continue;
            ApplyTaskCompletionToInline(inline, isDone);
        }
    }

    private static void ApplyTaskCompletionToInline(Inline inline, bool isDone)
    {
        if (inline is Span span)
        {
            foreach (var child in span.Inlines.ToList())
                ApplyTaskCompletionToInline(child, isDone);
            return;
        }

        if (inline is not Run run)
            return;

        var current = run.TextDecorations;
        var updated = CloneDecorationsWithToggle(current, TextDecorationLocation.Strikethrough, isDone);
        run.TextDecorations = (updated is null || updated.Count == 0) ? null : updated;

        if (isDone)
        {
            var existingFg = BrushToHex(run.ReadLocalValue(TextElement.ForegroundProperty) as SolidColorBrush);
            var tagStr = run.Tag as string;
            if (string.IsNullOrEmpty(tagStr) || !tagStr.StartsWith(NotebookDefaults.OriginalForegroundTagPrefix, StringComparison.Ordinal))
            {
                if (!string.IsNullOrEmpty(existingFg) &&
                    !existingFg.Equals(NotebookDefaults.TextDone, StringComparison.OrdinalIgnoreCase))
                {
                    run.Tag = NotebookDefaults.OriginalForegroundTagPrefix + existingFg;
                }
            }
            run.Foreground = CompletedTextBrush;
        }
        else
        {
            if (run.Tag is string tag && tag.StartsWith(NotebookDefaults.OriginalForegroundTagPrefix, StringComparison.Ordinal))
            {
                var origHex = tag[NotebookDefaults.OriginalForegroundTagPrefix.Length..];
                run.Foreground = TryCreateBrush(origHex) ?? DefaultTextBrush;
                run.Tag = null;
            }
            else if (string.Equals(BrushToHex(run.ReadLocalValue(TextElement.ForegroundProperty) as SolidColorBrush),
                         NotebookDefaults.TextDone, StringComparison.OrdinalIgnoreCase))
            {
                run.Foreground = DefaultTextBrush;
            }
        }
    }

    public static TextDecorationCollection? CloneDecorationsWithToggle(
        TextDecorationCollection? source,
        TextDecorationLocation location,
        bool enable)
    {
        var list = new TextDecorationCollection();
        if (source is not null)
        {
            foreach (var td in source)
            {
                if (td.Location != location)
                    list.Add(td.Clone());
            }
        }

        if (enable)
        {
            var preset = location == TextDecorationLocation.Underline
                ? TextDecorations.Underline[0]
                : TextDecorations.Strikethrough[0];
            list.Add(preset.Clone());
        }

        return list;
    }

    public static bool HasTextDecoration(TextDecorationCollection? collection, TextDecorationLocation location)
        => collection is not null && collection.Any(td => td.Location == location);

    public static void ToggleDecorationOnSelection(TextSelection selection, TextDecorationLocation location)
    {
        if (selection.IsEmpty)
        {
            var currentObj = selection.GetPropertyValue(Inline.TextDecorationsProperty);
            var current = currentObj as TextDecorationCollection;
            var hasIt = HasTextDecoration(current, location);
            var updated = CloneDecorationsWithToggle(current, location, !hasIt);
            selection.ApplyPropertyValue(Inline.TextDecorationsProperty, updated);
            return;
        }

        var rawVal = selection.GetPropertyValue(Inline.TextDecorationsProperty);
        if (rawVal != DependencyProperty.UnsetValue)
        {
            var col = rawVal as TextDecorationCollection;
            var enable = !HasTextDecoration(col, location);
            var updated = CloneDecorationsWithToggle(col, location, enable);
            selection.ApplyPropertyValue(Inline.TextDecorationsProperty, updated);
            return;
        }

        // Mixed selection: normalize runs inside range
        var runs = GetRunsInRange(selection.Start, selection.End);
        if (runs.Count == 0)
            return;

        var allHave = runs.All(r => HasTextDecoration(r.TextDecorations, location));
        var enableTarget = !allHave;

        foreach (var run in runs)
        {
            var newDec = CloneDecorationsWithToggle(run.TextDecorations, location, enableTarget);
            run.TextDecorations = (newDec is null || newDec.Count == 0) ? null : newDec;
        }
    }

    public static List<Run> GetRunsInRange(TextPointer start, TextPointer end)
    {
        var result = new List<Run>();
        var visited = new HashSet<Run>();

        var p = start;
        while (p is not null && p.CompareTo(end) < 0)
        {
            if (p.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text &&
                p.Parent is Run run &&
                visited.Add(run))
            {
                result.Add(run);
            }

            var next = p.GetNextContextPosition(LogicalDirection.Forward);
            if (next is null || next.CompareTo(p) <= 0)
                break;
            p = next;
        }

        return result;
    }

    public static List<Paragraph> EnumerateAllParagraphs(FlowDocument doc)
    {
        var list = new List<Paragraph>();
        CollectParagraphs(doc.Blocks, list);
        return list;
    }

    private static void CollectParagraphs(BlockCollection blocks, List<Paragraph> output)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case Paragraph p:
                    output.Add(p);
                    break;
                case Section s:
                    CollectParagraphs(s.Blocks, output);
                    break;
                case List l:
                    foreach (var item in l.ListItems)
                        CollectParagraphs(item.Blocks, output);
                    break;
                case Table t:
                    foreach (var rg in t.RowGroups)
                        foreach (var row in rg.Rows)
                            foreach (var cell in row.Cells)
                                CollectParagraphs(cell.Blocks, output);
                    break;
            }
        }
    }

    public static List<Paragraph> GetParagraphsInSelection(FlowDocument doc, TextSelection selection)
    {
        var all = EnumerateAllParagraphs(doc);
        var start = selection.Start;
        var end = selection.End;

        if (selection.IsEmpty)
        {
            var single = selection.Start.Paragraph;
            return single is not null ? new List<Paragraph> { single } : new List<Paragraph>();
        }

        var selected = new List<Paragraph>();
        foreach (var p in all)
        {
            if (p.ContentEnd.CompareTo(start) >= 0 && p.ContentStart.CompareTo(end) <= 0)
            {
                // Avoid trailing paragraph when selection ends strictly at its ContentStart
                if (p.ContentStart.CompareTo(end) == 0 && start.CompareTo(end) < 0)
                    continue;
                selected.Add(p);
            }
        }

        if (selected.Count == 0 && start.Paragraph is not null)
            selected.Add(start.Paragraph);

        return selected;
    }

    public static void ApplyHeadingPreset(Paragraph paragraph, string headingId)
    {
        switch (headingId)
        {
            case "h1":
                paragraph.FontSize = 24;
                paragraph.FontWeight = FontWeights.Bold;
                paragraph.Foreground = Brushes.White;
                paragraph.Margin = new Thickness(0, 10, 0, 8);
                ResetChildInlineOverrides(paragraph, 24, FontWeights.Bold, Brushes.White);
                break;
            case "h2":
                paragraph.FontSize = 19;
                paragraph.FontWeight = FontWeights.SemiBold;
                paragraph.Foreground = Heading2Brush;
                paragraph.Margin = new Thickness(0, 8, 0, 6);
                ResetChildInlineOverrides(paragraph, 19, FontWeights.SemiBold, Heading2Brush);
                break;
            case "h3":
                paragraph.FontSize = 16;
                paragraph.FontWeight = FontWeights.SemiBold;
                paragraph.Foreground = Heading3Brush;
                paragraph.Margin = new Thickness(0, 6, 0, 4);
                ResetChildInlineOverrides(paragraph, 16, FontWeights.SemiBold, Heading3Brush);
                break;
            default:
                paragraph.FontSize = NotebookDefaults.DefaultFontSize;
                paragraph.FontWeight = FontWeights.Normal;
                paragraph.Foreground = DefaultTextBrush;
                paragraph.Margin = new Thickness(0, 0, 0, 5);
                ResetChildInlineOverrides(paragraph, NotebookDefaults.DefaultFontSize, FontWeights.Normal, DefaultTextBrush);
                break;
        }
    }

    private static void ResetChildInlineOverrides(Paragraph paragraph, double fontSize, FontWeight fontWeight, Brush fg)
    {
        foreach (var inline in paragraph.Inlines)
        {
            if (inline is InlineUIContainer)
                continue;
            ApplyOverrideRecursive(inline, fontSize, fontWeight, fg);
        }
    }

    private static void ApplyOverrideRecursive(Inline inline, double fontSize, FontWeight fontWeight, Brush fg)
    {
        if (inline is Span span)
        {
            foreach (var child in span.Inlines)
                ApplyOverrideRecursive(child, fontSize, fontWeight, fg);
            return;
        }
        if (inline is Run r)
        {
            r.FontSize = fontSize;
            r.FontWeight = fontWeight;
            r.Foreground = fg;
        }
    }

    public static void ClearFormattingKeepingCheckboxes(FlowDocument doc, TextSelection selection)
    {
        if (selection.IsEmpty)
        {
            selection.ApplyPropertyValue(TextElement.FontFamilyProperty, new FontFamily(NotebookDefaults.DefaultFontFamily));
            selection.ApplyPropertyValue(TextElement.FontSizeProperty, NotebookDefaults.DefaultFontSize);
            selection.ApplyPropertyValue(TextElement.FontWeightProperty, FontWeights.Normal);
            selection.ApplyPropertyValue(TextElement.FontStyleProperty, FontStyles.Normal);
            selection.ApplyPropertyValue(Inline.TextDecorationsProperty, new TextDecorationCollection());
            selection.ApplyPropertyValue(TextElement.ForegroundProperty, DefaultTextBrush);
            selection.ApplyPropertyValue(TextElement.BackgroundProperty, Brushes.Transparent);
            return;
        }

        var paragraphs = GetParagraphsInSelection(doc, selection);
        var hasCheckbox = paragraphs.Any(p => GetParagraphCheckbox(p) is not null);

        if (!hasCheckbox)
        {
            selection.ClearAllProperties();
            selection.ApplyPropertyValue(TextElement.ForegroundProperty, DefaultTextBrush);
            selection.ApplyPropertyValue(TextElement.FontFamilyProperty, new FontFamily(NotebookDefaults.DefaultFontFamily));
            selection.ApplyPropertyValue(TextElement.FontSizeProperty, NotebookDefaults.DefaultFontSize);
            return;
        }

        foreach (var run in GetRunsInRange(selection.Start, selection.End))
        {
            run.FontFamily = new FontFamily(NotebookDefaults.DefaultFontFamily);
            run.FontSize = NotebookDefaults.DefaultFontSize;
            run.FontWeight = FontWeights.Normal;
            run.FontStyle = FontStyles.Normal;
            run.TextDecorations = null;
            run.Foreground = DefaultTextBrush;
            run.Background = Brushes.Transparent;
            run.Tag = null;
        }
    }

    public static DocumentStats ComputeStats(FlowDocument doc)
    {
        var totalTasks = 0;
        var doneTasks = 0;
        var wordCount = 0;
        var charCount = 0;
        var previewParts = new List<string>();

        foreach (var para in EnumerateAllParagraphs(doc))
        {
            var cb = GetParagraphCheckbox(para);
            if (cb is not null)
            {
                totalTasks++;
                if (cb.IsChecked == true)
                    doneTasks++;
            }

            var txt = GetParagraphTextWithoutCheckbox(para);
            charCount += txt.Length;
            if (!string.IsNullOrWhiteSpace(txt))
            {
                wordCount += WordRegex.Matches(txt).Count;
                if (previewParts.Count < 2)
                {
                    var trimmed = txt.Trim();
                    if (cb is not null)
                        trimmed = (cb.IsChecked == true ? "☑ " : "☐ ") + trimmed;
                    previewParts.Add(trimmed);
                }
            }
        }

        var preview = string.Join(" • ", previewParts);
        if (preview.Length > 100)
            preview = preview[..97] + "...";

        return new DocumentStats(preview, totalTasks, doneTasks, wordCount, charCount);
    }

    public static Paragraph? FindOwningParagraph(DependencyObject obj)
    {
        var current = obj;
        while (current is not null)
        {
            if (current is Paragraph p)
                return p;
            if (current is FrameworkContentElement fce)
                current = fce.Parent;
            else
                current = LogicalTreeHelper.GetParent(current);
        }
        return null;
    }

    public static string SerializeToXaml(FlowDocument doc)
    {
        // Save cleanly with standard WPF XamlWriter
        return XamlWriter.Save(doc);
    }

    public static FlowDocument DeserializeFromXaml(string xaml)
    {
        var parsed = XamlReader.Parse(xaml);
        if (parsed is FlowDocument doc)
        {
            doc.Background = Brushes.Transparent;
            return doc;
        }
        throw new InvalidDataException("Zawartość pliku notatki nie jest poprawnym dokumentem FlowDocument.");
    }

    public static string ExportToPlainText(FlowDocument doc)
    {
        var sb = new StringBuilder();
        ExportBlocksToText(doc.Blocks, sb, indent: string.Empty);
        return sb.ToString().TrimEnd() + Environment.NewLine;
    }

    private static void ExportBlocksToText(BlockCollection blocks, StringBuilder sb, string indent)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case Paragraph p:
                    var cb = GetParagraphCheckbox(p);
                    if (cb is not null)
                        sb.Append(indent).Append(cb.IsChecked == true ? "[x] " : "[ ] ");
                    else if (!string.IsNullOrEmpty(indent))
                        sb.Append(indent);
                    sb.AppendLine(GetParagraphTextWithoutCheckbox(p));
                    break;
                case Section s:
                    ExportBlocksToText(s.Blocks, sb, indent);
                    break;
                case List l:
                    var idx = l.StartIndex;
                    foreach (var item in l.ListItems)
                    {
                        var prefix = l.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman
                            ? $"{idx++}. "
                            : "• ";
                        var first = true;
                        foreach (var childBlock in item.Blocks)
                        {
                            if (childBlock is Paragraph lp)
                            {
                                sb.Append(indent).Append(first ? prefix : new string(' ', prefix.Length));
                                var lcb = GetParagraphCheckbox(lp);
                                if (lcb is not null)
                                    sb.Append(lcb.IsChecked == true ? "[x] " : "[ ] ");
                                sb.AppendLine(GetParagraphTextWithoutCheckbox(lp));
                                first = false;
                            }
                            else if (childBlock is Section subSec)
                            {
                                ExportBlocksToText(subSec.Blocks, sb, indent + "  ");
                            }
                        }
                    }
                    break;
                case Table t:
                    foreach (var rg in t.RowGroups)
                    {
                        foreach (var row in rg.Rows)
                        {
                            var cells = row.Cells.Select(c =>
                            {
                                var csb = new StringBuilder();
                                ExportBlocksToText(c.Blocks, csb, string.Empty);
                                return csb.ToString().Trim().Replace(Environment.NewLine, " ");
                            });
                            sb.Append(indent).AppendLine(string.Join(" | ", cells));
                        }
                    }
                    break;
            }
        }
    }

    public static void ExportToRtf(FlowDocument doc, string targetPath)
    {
        // Clone via XAML so we can replace interactive CheckBoxes with Unicode symbols for Word/WordPad
        var xaml = SerializeToXaml(doc);
        var clone = DeserializeFromXaml(xaml);
        clone.Background = Brushes.White;
        clone.Foreground = Brushes.Black;

        foreach (var para in EnumerateAllParagraphs(clone))
        {
            var container = GetParagraphCheckboxContainer(para);
            if (container is not null)
            {
                var isChecked = (container.Child as CheckBox)?.IsChecked == true;
                var replacement = new Run(isChecked ? "☑ " : "☐ ");
                para.Inlines.InsertBefore(container, replacement);
                para.Inlines.Remove(container);
            }
            NormalizeColorsForLightPrint(para);
        }

        using var fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.None);
        var range = new TextRange(clone.ContentStart, clone.ContentEnd);
        range.Save(fs, DataFormats.Rtf);
    }

    private static void NormalizeColorsForLightPrint(Paragraph para)
    {
        foreach (var inline in para.Inlines)
            NormalizeInlineForLightPrint(inline);
    }

    private static void NormalizeInlineForLightPrint(Inline inline)
    {
        if (inline is Span s)
        {
            foreach (var c in s.Inlines)
                NormalizeInlineForLightPrint(c);
            return;
        }
        if (inline is Run r)
        {
            var hex = BrushToHex(r.ReadLocalValue(TextElement.ForegroundProperty) as SolidColorBrush);
            if (string.IsNullOrEmpty(hex) ||
                hex.Equals("#F1F5F9", StringComparison.OrdinalIgnoreCase) ||
                hex.Equals("#FFFFFF", StringComparison.OrdinalIgnoreCase))
            {
                r.Foreground = Brushes.Black;
            }
            else if (hex.Equals(NotebookDefaults.TextDone, StringComparison.OrdinalIgnoreCase))
            {
                r.Foreground = CreateFrozenBrush("#047857");
            }
        }
    }

    public static string ExportToHtml(FlowDocument doc, string title)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine("<html lang="pl">");
        sb.AppendLine("<head>");
        sb.AppendLine("<meta charset="utf-8">");
        sb.AppendLine($"<title>{WebUtility.HtmlEncode(title)}</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("body { font-family: 'Segoe UI', Arial, sans-serif; max-width: 820px; margin: 36px auto; padding: 0 20px; color: #0f172a; line-height: 1.55; }");
        sb.AppendLine("h1.doc-title { border-bottom: 2px solid #e2e8f0; padding-bottom: 10px; margin-bottom: 22px; }");
        sb.AppendLine("p { margin: 0 0 8px 0; }");
        sb.AppendLine(".task { display: flex; align-items: baseline; gap: 8px; }");
        sb.AppendLine(".task-box { font-size: 1.05em; user-select: none; }");
        sb.AppendLine(".done { color: #64748b; text-decoration: line-through; }");
        sb.AppendLine("ul, ol { margin: 4px 0 10px 24px; }");
        sb.AppendLine("</style>");
        sb.AppendLine("</head>");
        sb.AppendLine("<body>");
        sb.AppendLine($"<h1 class="doc-title">{WebUtility.HtmlEncode(title)}</h1>");

        RenderBlocksToHtml(doc.Blocks, sb);

        sb.AppendLine("</body>");
        sb.AppendLine("</html>");
        return sb.ToString();
    }

    private static void RenderBlocksToHtml(BlockCollection blocks, StringBuilder sb)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case Paragraph p:
                    var cb = GetParagraphCheckbox(p);
                    var align = p.TextAlignment switch
                    {
                        TextAlignment.Center => "center",
                        TextAlignment.Right => "right",
                        TextAlignment.Justify => "justify",
                        _ => "left"
                    };
                    var pStyle = align != "left" ? $" style="text-align:{align};"" : string.Empty;

                    if (cb is not null)
                    {
                        var isDone = cb.IsChecked == true;
                        var cls = isDone ? "task done" : "task";
                        sb.Append($"<p class="{cls}"{pStyle}><span class="task-box">{(isDone ? "&#9745;" : "&#9744;")}</span><span>");
                        RenderParagraphInlinesToHtml(p, sb);
                        sb.AppendLine("</span></p>");
                    }
                    else
                    {
                        sb.Append($"<p{pStyle}>");
                        RenderParagraphInlinesToHtml(p, sb);
                        sb.AppendLine("</p>");
                    }
                    break;
                case Section s:
                    RenderBlocksToHtml(s.Blocks, sb);
                    break;
                case List l:
                    var tag = l.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman ? "ol" : "ul";
                    sb.AppendLine($"<{tag}>");
                    foreach (var item in l.ListItems)
                    {
                        sb.Append("<li>");
                        RenderBlocksToHtml(item.Blocks, sb);
                        sb.AppendLine("</li>");
                    }
                    sb.AppendLine($"</{tag}>");
                    break;
            }
        }
    }

    private static void RenderParagraphInlinesToHtml(Paragraph p, StringBuilder sb)
    {
        foreach (var inline in p.Inlines)
        {
            if (inline is InlineUIContainer)
                continue;
            RenderInlineToHtml(inline, sb);
        }
    }

    private static void RenderInlineToHtml(Inline inline, StringBuilder sb)
    {
        if (inline is LineBreak)
        {
            sb.Append("<br/>");
            return;
        }
        if (inline is Span span)
        {
            foreach (var child in span.Inlines)
                RenderInlineToHtml(child, sb);
            return;
        }
        if (inline is not Run run)
            return;

        var styles = new List<string>();
        var size = run.FontSize;
        if (Math.Abs(size - NotebookDefaults.DefaultFontSize) > 0.5)
            styles.Add($"font-size:{size:0.#}px");
        if (run.FontWeight == FontWeights.Bold || run.FontWeight == FontWeights.SemiBold)
            styles.Add($"font-weight:{(run.FontWeight == FontWeights.Bold ? "700" : "600")}");
        if (run.FontStyle == FontStyles.Italic)
            styles.Add("font-style:italic");

        var decs = new List<string>();
        if (HasTextDecoration(run.TextDecorations, TextDecorationLocation.Underline))
            decs.Add("underline");
        if (HasTextDecoration(run.TextDecorations, TextDecorationLocation.Strikethrough))
            decs.Add("line-through");
        if (decs.Count > 0)
            styles.Add($"text-decoration:{string.Join(" ", decs)}");

        var fgHex = BrushToHex(run.ReadLocalValue(TextElement.ForegroundProperty) as SolidColorBrush);
        if (!string.IsNullOrEmpty(fgHex) &&
            !fgHex.Equals("#F1F5F9", StringComparison.OrdinalIgnoreCase) &&
            !fgHex.Equals("#FFFFFF", StringComparison.OrdinalIgnoreCase))
        {
            styles.Add(fgHex.Equals(NotebookDefaults.TextDone, StringComparison.OrdinalIgnoreCase)
                ? "color:#047857"
                : $"color:{fgHex}");
        }

        var ff = run.FontFamily?.Source;
        if (!string.IsNullOrEmpty(ff) && !ff.Equals(NotebookDefaults.DefaultFontFamily, StringComparison.OrdinalIgnoreCase))
            styles.Add($"font-family:'{WebUtility.HtmlEncode(ff)}', sans-serif");

        var text = WebUtility.HtmlEncode(run.Text);
        if (styles.Count == 0)
            sb.Append(text);
        else
            sb.Append($"<span style="{string.Join(";", styles)}">{text}</span>");
    }

    public static FlowDocument ImportFromPlainText(string content)
    {
        var doc = CreateBaseDocument();
        var normalized = content.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n');

        foreach (var line in lines)
        {
            var match = MarkdownTaskRegex.Match(line);
            if (match.Success)
            {
                var isChecked = !string.IsNullOrWhiteSpace(match.Groups["state"].Value);
                var text = match.Groups["text"].Value;
                doc.Blocks.Add(CreateChecklistParagraph(text, isChecked));
            }
            else
            {
                var p = new Paragraph { Margin = new Thickness(0, 0, 0, 5) };
                if (!string.IsNullOrEmpty(line))
                    p.Inlines.Add(new Run(line));
                doc.Blocks.Add(p);
            }
        }

        if (doc.Blocks.Count == 0)
            doc.Blocks.Add(new Paragraph());

        return doc;
    }

    public static FlowDocument ImportFromRtf(string filePath)
    {
        var doc = CreateBaseDocument();
        using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        var range = new TextRange(doc.ContentStart, doc.ContentEnd);
        range.Load(fs, DataFormats.Rtf);
        return doc;
    }

    public static string ExtractInlinePlainText(Inline inline)
    {
        return inline switch
        {
            Run r => r.Text,
            LineBreak => " ",
            Span s => string.Concat(s.Inlines.Select(ExtractInlinePlainText)),
            _ => string.Empty
        };
    }

    public static string? BrushToHex(SolidColorBrush? brush)
    {
        if (brush is null || brush.Color.A == 0)
            return null;
        return $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}";
    }

    public static SolidColorBrush? TryCreateBrush(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return null;
        try
        {
            var brush = (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
            brush.Freeze();
            return brush;
        }
        catch
        {
            return null;
        }
    }
}
