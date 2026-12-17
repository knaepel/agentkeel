using AgentKeel.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;

namespace AgentKeel.App.Views;

public partial class LibraryView : UserControl
{
    public LibraryView() => InitializeComponent();

    private void SearchKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            (DataContext as LibraryViewModel)?.SearchCommand.Execute(null);
        }
    }
}
