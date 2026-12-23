#nullable enable
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace ConfigStudio.Modules.Checklist;

public sealed class PrioritiesDialogWindow : Window
{
    private readonly ChecklistViewModel _vm;
    private readonly StackPanel _listPanel = new();

    public PrioritiesDialogWindow(ChecklistViewModel vm, Style? darkComboStyle = null)
    {
        _vm = vm;

        Title = "Zarządzanie priorytetami";
        Width = 440;
        Height = 460;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = ToBrush(ChecklistDefaults.BgSurface);
        Foreground = ToBrush(ChecklistDefaults.TextPrimary);
        FontFamily = new FontFamily("Segoe UI");

        var root = new Grid { Margin = new Thickness(18) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var header = new TextBlock
        {
            Text = "Aktywne priorytety",
            FontSize = 16,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 10)
        };
        Grid.SetRow(header, 0);
        root.Children.Add(header);

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = _listPanel,
            Margin = new Thickness(0, 0, 0, 12)
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        var addCard = new Border
        {
            Background = ToBrush(ChecklistDefaults.BgCard),
            BorderBrush = ToBrush(ChecklistDefaults.BorderSubtle),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Margin = new Thickness(0, 0, 0, 10)
        };

        var addStack = new StackPanel();
        addStack.Children.Add(new TextBlock
        {
            Text = "Nowy priorytet",
            FontSize = 12,
            Foreground = ToBrush(ChecklistDefaults.TextSecondary),
            Margin = new Thickness(0, 0, 0, 6)
        });

        var nameBox = new TextBox
        {
            Background = ToBrush(ChecklistDefaults.BgRow),
            Foreground = ToBrush(ChecklistDefaults.TextPrimary),
            CaretBrush = ToBrush(ChecklistDefaults.TextPrimary),
            BorderBrush = ToBrush(ChecklistDefaults.BorderSubtle),
            Padding = new Thickness(8, 6, 8, 6),
            Margin = new Thickness(0, 0, 0, 8),
            FontSize = 13
        };
        addStack.Children.Add(nameBox);

        var colorBox = new ComboBox { Margin = new Thickness(0, 0, 0, 10) };
        if (darkComboStyle != null)
            colorBox.Style = darkComboStyle;
        else
            colorBox.Foreground = Brushes.Black;

        foreach (var preset in ChecklistDefaults.PriorityColorPresets)
            colorBox.Items.Add(preset);
        colorBox.SelectedIndex = 0;
        addStack.Children.Add(colorBox);

        var addBtn = new Button
        {
            Content = "+ Dodaj priorytet",
            IsDefault = true,
            Padding = new Thickness(14, 7, 14, 7),
            Background = ToBrush(ChecklistDefaults.AccentBlue),
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            FontWeight = FontWeights.SemiBold
        };
        addBtn.Click += (_, _) =>
        {
            var preset = (colorBox.SelectedItem as ColorPreset) ?? ChecklistDefaults.PriorityColorPresets[0];
            if (!_vm.TryAddPriority(nameBox.Text, preset.Hex, out var error))
            {
                MessageBox.Show(this, error, "Walidacja", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            nameBox.Clear();
            RefreshList();
        };
        addStack.Children.Add(addBtn);

        addCard.Child = addStack;
        Grid.SetRow(addCard, 2);
        root.Children.Add(addCard);

        var closeBtn = new Button
        {
            Content = "Zamknij",
            IsCancel = true,
            HorizontalAlignment = HorizontalAlignment.Right,
            Padding = new Thickness(16, 7, 16, 7),
            Background = ToBrush(ChecklistDefaults.BgCardHeader),
            Foreground = ToBrush(ChecklistDefaults.TextPrimary),
            BorderBrush = ToBrush(ChecklistDefaults.BorderSubtle)
        };
        Grid.SetRow(closeBtn, 3);
        root.Children.Add(closeBtn);

        Content = root;
        RefreshList();
    }

    private void RefreshList()
    {
        _listPanel.Children.Clear();

        foreach (var pr in _vm.Priorities)
        {
            var row = new Border
            {
                Background = ToBrush(ChecklistDefaults.BgCard),
                BorderBrush = ToBrush(ChecklistDefaults.BorderSubtle),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(10, 7, 10, 7),
                Margin = new Thickness(0, 0, 0, 6)
            };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var dot = new Border
            {
                Width = 12,
                Height = 12,
                CornerRadius = new CornerRadius(6),
                Background = ToBrush(pr.Color),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(dot, 0);

            var label = new TextBlock
            {
                Text = pr.Name,
                Foreground = ToBrush(ChecklistDefaults.TextPrimary),
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 0)
            };
            Grid.SetColumn(label, 1);

            var delBtn = new Button
            {
                Content = "Usuń",
                Padding = new Thickness(10, 4, 10, 4),
                Background = ToBrush(ChecklistDefaults.AccentRedBg),
                Foreground = ToBrush(ChecklistDefaults.AccentRed),
                BorderBrush = ToBrush(ChecklistDefaults.AccentRedHover)
            };
            var capturedId = pr.Id;
            delBtn.Click += (_, _) =>
            {
                if (!_vm.TryRemovePriority(capturedId, out var error))
                {
                    MessageBox.Show(this, error, "Nie można usunąć", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                RefreshList();
            };
            Grid.SetColumn(delBtn, 2);

            grid.Children.Add(dot);
            grid.Children.Add(label);
            grid.Children.Add(delBtn);

            row.Child = grid;
            _listPanel.Children.Add(row);
        }
    }

    private static SolidColorBrush ToBrush(string hex)
        => (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;
}
