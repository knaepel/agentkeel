using AgentKeel.App.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;

namespace AgentKeel.App.Views;

public partial class AddView : UserControl
{
    public AddView()
    {
        InitializeComponent();
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private AddViewModel? ViewModel => DataContext as AddViewModel;

    /// <summary>Each time the page shows: offer the clipboard and put the cursor into the paste field.</summary>
    protected override async void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        PasteBox.Focus();
        if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard && await clipboard.TryGetTextAsync() is { } text)
        {
            ViewModel?.OfferClipboard(text);
        }
    }

    private void OnDragOver(object? sender, DragEventArgs e) =>
        e.DragEffects = e.DataTransfer.Contains(DataFormat.Text) || e.DataTransfer.Contains(DataFormat.File) ? DragDropEffects.Copy : DragDropEffects.None;

    /// <summary>A dropped link or text is pasted; a dropped file or folder is added by its path.</summary>
    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (ViewModel is not { } model)
        {
            return;
        }
        if (e.DataTransfer.TryGetFiles() is { Length: > 0 } files && files[0].TryGetLocalPath() is { } path)
        {
            model.Pasted = path;
        }
        else if (e.DataTransfer.TryGetText() is { } text)
        {
            model.Pasted = text;
        }
        e.Handled = true;
    }
}
