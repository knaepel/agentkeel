using AgentKeel.App.ViewModels;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AgentKeel.App.Views;

public partial class ServersView : UserControl
{
    private const string ServerPrefix = "agentkeel-server:";

    public ServersView()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DragLeaveEvent, OnDragLeave);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private ServersViewModel ViewModel => (ServersViewModel)DataContext!;

    private async void StartServerDrag(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control { Tag: string name } || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        var data = new DataTransfer();
        data.Add(DataTransferItem.CreateText(ServerPrefix + name));
        await DragDrop.DoDragDropAsync(e, data, DragDropEffects.Copy);
    }

    private static Border? HeaderOf(DragEventArgs e) =>
        (e.Source as Control)?.FindAncestorOfType<Border>(includeSelf: true) is { } border && border.Classes.Contains("colhead")
            ? border
            : null;

    private static string? ServerOf(DragEventArgs e) =>
        e.DataTransfer.TryGetText() is { } text && text.StartsWith(ServerPrefix, StringComparison.Ordinal) ? text[ServerPrefix.Length..] : null;

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        var header = HeaderOf(e);
        e.DragEffects = header is not null && ServerOf(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        header?.Classes.Add("drop");
    }

    private void OnDragLeave(object? sender, DragEventArgs e) => HeaderOf(e)?.Classes.Remove("drop");

    private void OnDrop(object? sender, DragEventArgs e)
    {
        var header = HeaderOf(e);
        header?.Classes.Remove("drop");
        if (header is { Tag: string agentId } && ServerOf(e) is { } server)
        {
            ViewModel.IncludeServer(server, agentId);
        }
    }
}
