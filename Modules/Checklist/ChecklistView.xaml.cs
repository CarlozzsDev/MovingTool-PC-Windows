#nullable enable
using System.Windows;
using System.Windows.Controls;

namespace ConfigStudio.Modules.Checklist;

public partial class ChecklistView : UserControl
{
    private ChecklistViewModel? _attachedVm;

    public ChecklistView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => AttachViewModel(DataContext as ChecklistViewModel);
        Unloaded += (_, _) => DetachViewModel();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        DetachViewModel();
        AttachViewModel(e.NewValue as ChecklistViewModel);
    }

    private void AttachViewModel(ChecklistViewModel? vm)
    {
        if (vm is null || ReferenceEquals(_attachedVm, vm))
            return;

        _attachedVm = vm;
        var comboStyle = TryFindResource("DarkComboBox") as Style;

        vm.RequestProgramDialog = (entry, priorities) =>
        {
            var owner = Window.GetWindow(this);
            var dialog = new ProgramDialogWindow(entry, priorities, comboStyle)
            {
                Owner = owner
            };
            return dialog.ShowDialog() == true ? dialog.Result : null;
        };

        vm.RequestPrioritiesDialog = () =>
        {
            var owner = Window.GetWindow(this);
            var dialog = new PrioritiesDialogWindow(vm, comboStyle)
            {
                Owner = owner
            };
            dialog.ShowDialog();
        };

        vm.ConfirmDelete = message =>
            MessageBox.Show(
                Window.GetWindow(this),
                message,
                "Potwierdzenie usunięcia",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question) == MessageBoxResult.Yes;
    }

    private void DetachViewModel()
    {
        if (_attachedVm is null)
            return;

        _attachedVm.RequestProgramDialog = null;
        _attachedVm.RequestPrioritiesDialog = null;
        _attachedVm.ConfirmDelete = null;
        _attachedVm = null;
    }
}
