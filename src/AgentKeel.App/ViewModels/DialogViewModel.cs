using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AgentKeel.App.ViewModels;

/// <summary>One input of a dialog: a text box, a password box, or a choice when <see cref="Options"/> is set.</summary>
public sealed partial class DialogField(string label, string value = "", bool secret = false, IReadOnlyList<string>? options = null, string? hint = null)
    : ObservableObject
{
    [ObservableProperty] private string _value = value;

    public string Label { get; } = label;

    public string? Hint { get; } = hint;

    public bool IsSecret { get; } = secret;

    public IReadOnlyList<string>? Options { get; } = options;

    public bool IsChoice => Options is not null;

    public bool IsText => Options is null;

    public char Mask => IsSecret ? '•' : '\0';
}

/// <summary>A button in a dialog that does something and closes it.</summary>
public sealed record DialogChoice(string Label, string Hint, Action Run);

/// <summary>
/// A small modal question shown over the window. <see cref="OnConfirm"/> returns an error to show,
/// or null to close the dialog.
/// </summary>
public sealed partial class DialogViewModel : ObservableObject
{
    [ObservableProperty] private string? _error;

    public required string Title { get; init; }

    public string? Message { get; init; }

    /// <summary>Text to copy, shown large and selectable (a recovery code).</summary>
    public string? Code { get; init; }

    public ObservableCollection<DialogField> Fields { get; init; } = [];

    public IReadOnlyList<DialogChoice> Choices { get; init; } = [];

    public string? ConfirmText { get; init; }

    public string? CancelText { get; init; } = L.Cancel;

    public bool IsDanger { get; init; }

    public Func<DialogViewModel, string?> OnConfirm { get; init; } = _ => null;

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    public bool HasCode => !string.IsNullOrEmpty(Code);

    public bool HasChoices => Choices.Count > 0;

    public bool ShowConfirm => ConfirmText is not null && !IsDanger;

    public bool ShowDanger => ConfirmText is not null && IsDanger;

    public bool HasCancel => CancelText is not null;

    public string this[int index] => Fields[index].Value;
}
