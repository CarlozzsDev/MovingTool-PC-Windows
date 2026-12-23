#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ConfigStudio.Modules.Checklist;

public sealed class ProgramDialogWindow : Window
{
    public ProgramEntry? Result { get; private set; }

    public ProgramDialogWindow(
        ProgramEntry? existing,
        IReadOnlyList<PriorityItem> priorities,
        Style? darkComboStyle = null)
    {
        Title = existing is null ? "Dodaj program" : "Edytuj program";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = ToBrush(ChecklistDefaults.BgSurface);
        Foreground = ToBrush(ChecklistDefaults.TextPrimary);
        FontFamily = new FontFamily("Segoe UI");

        var root = new StackPanel { Margin = new Thickness(20) };

        var nameBox = MakeTextBox(existing?.Name ?? string.Empty);
        var urlBox = MakeTextBox(existing?.Url ?? string.Empty);
        var noteBox = MakeTextBox(existing?.Note ?? string.Empty);

        var catBox = MakeComboBox(darkComboStyle);
        foreach (var cat in ChecklistDefaults.Categories)
            catBox.Items.Add(new FilterOption(cat.Id, cat.Label));
        catBox.SelectedItem = catBox.Items.Cast<FilterOption>()
            .FirstOrDefault(c => c.Id == existing?.Category) ?? catBox.Items[0];

        var prioBox = MakeComboBox(darkComboStyle);
        foreach (var pr in priorities)
            prioBox.Items.Add(new FilterOption(pr.Id, pr.Name));
        prioBox.SelectedItem = prioBox.Items.Cast<FilterOption>()
            .FirstOrDefault(p => p.Id.Equals(existing?.Priority, StringComparison.OrdinalIgnoreCase))
            ?? prioBox.Items[0];

        var hlCheck = new CheckBox
        {
            Content = "Wyróżnij pozycję (złota ramka)",
            IsChecked = existing?.Highlight ?? false,
            Foreground = ToBrush(ChecklistDefaults.BorderGold),
            Margin = new Thickness(0, 6, 0, 14)
        };

        root.Children.Add(MakeLabel("Nazwa programu *"));
        root.Children.Add(nameBox);
        root.Children.Add(MakeLabel("Kategoria"));
        root.Children.Add(catBox);
        root.Children.Add(MakeLabel("Priorytet"));
        root.Children.Add(prioBox);
        root.Children.Add(MakeLabel("Adres URL pobierania"));
        root.Children.Add(urlBox);
        root.Children.Add(MakeLabel("Notatka"));
        root.Children.Add(noteBox);
        root.Children.Add(hlCheck);

        var btnPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 6, 0, 0)
        };

        var cancelBtn = new Button
        {
            Content = "Anuluj",
            IsCancel = true,
            Padding = new Thickness(16, 7, 16, 7),
            Margin = new Thickness(0, 0, 8, 0),
            Background = ToBrush(ChecklistDefaults.BgCardHeader),
            Foreground = ToBrush(ChecklistDefaults.TextPrimary),
            BorderBrush = ToBrush(ChecklistDefaults.BorderSubtle)
        };

        var saveBtn = new Button
        {
            Content = existing is null ? "Dodaj" : "Zapisz",
            IsDefault = true,
            Padding = new Thickness(18, 7, 18, 7),
            Background = ToBrush(ChecklistDefaults.AccentGreen),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            FontWeight = FontWeights.SemiBold
        };

        saveBtn.Click += (_, _) =>
        {
            var name = nameBox.Text.Trim();
            if (string.IsNullOrEmpty(name))
            {
                MessageBox.Show(this, "Podaj nazwę programu.", "Walidacja", MessageBoxButton.OK, MessageBoxImage.Warning);
                nameBox.Focus();
                return;
            }

            Result = new ProgramEntry
            {
                Id = existing?.Id ?? 0,
                Installed = existing?.Installed ?? false,
                Name = name,
                Category = (catBox.SelectedItem as FilterOption)?.Id ?? "Other",
                Priority = (prioBox.SelectedItem as FilterOption)?.Id ?? priorities[0].Id,
                Url = urlBox.Text.Trim(),
                Note = noteBox.Text.Trim(),
                Highlight = hlCheck.IsChecked == true
            };

            DialogResult = true;
            Close();
        };

        btnPanel.Children.Add(cancelBtn);
        btnPanel.Children.Add(saveBtn);
        root.Children.Add(btnPanel);

        Content = root;
        Loaded += (_, _) => nameBox.Focus();
    }

    private static TextBlock MakeLabel(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = ToBrush(ChecklistDefaults.TextSecondary),
        Margin = new Thickness(0, 4, 0, 4)
    };

    private static TextBox MakeTextBox(string initial) => new()
    {
        Text = initial,
        Background = ToBrush(ChecklistDefaults.BgRow),
        Foreground = ToBrush(ChecklistDefaults.TextPrimary),
        CaretBrush = ToBrush(ChecklistDefaults.TextPrimary),
        BorderBrush = ToBrush(ChecklistDefaults.BorderSubtle),
        Padding = new Thickness(8, 6, 8, 6),
        Margin = new Thickness(0, 0, 0, 8),
        FontSize = 13
    };

    private static ComboBox MakeComboBox(Style? darkComboStyle)
    {
        var cb = new ComboBox { Margin = new Thickness(0, 0, 0, 8) };
        if (darkComboStyle != null)
            cb.Style = darkComboStyle;
        else
            cb.Foreground = Brushes.Black;
        return cb;
    }

    private static SolidColorBrush ToBrush(string hex)
        => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
}
