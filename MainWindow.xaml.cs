using ConfigStudio.ViewModels;
using Wpf.Ui.Controls;

namespace ConfigStudio;

public partial class MainWindow : FluentWindow
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}