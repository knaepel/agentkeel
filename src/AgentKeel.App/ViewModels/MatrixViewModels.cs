using AgentKeel.Core.Matrix;
using Avalonia.Media;

namespace AgentKeel.App.ViewModels;

public sealed record AgentColumn(string Id, string Name, string FullName);

/// <summary>One entry of the matrix legend.</summary>
public sealed record LegendItem(string Text, Tone Tone, string Tip)
{
    public static LegendItem For(CellState state) => new(L.StateText(state), Tints.For(state), L.StateTip(state));

    public IBrush Background => Tones.Background(Tone);

    public IBrush Foreground => Tones.Foreground(Tone);

    public IBrush BorderBrush => Tones.Border(Tone);
}

/// <summary>The tone of each matrix state (docs/design: StatePill).</summary>
public static class Tints
{
    public static Tone For(CellState state) => state switch
    {
        CellState.Match => Tone.Ok,
        CellState.Differs => Tone.Warn,
        CellState.Missing => Tone.Info,
        CellState.Disabled or CellState.Projects => Tone.Neutral,
        CellState.Excluded => Tone.Off,
        _ => Tone.None,
    };
}

/// <summary>One cell of the matrix: a server in one agent.</summary>
public sealed class CellViewModel(ServerRowViewModel row, AgentColumn agent, MatrixCell cell)
{
    public ServerRowViewModel Row { get; } = row;

    public AgentColumn Agent { get; } = agent;

    public CellState State { get; } = cell.State;

    public string Symbol => L.StateText(State);

    public IBrush Background => Tones.Background(Tints.For(State));

    public IBrush Foreground => Tones.Foreground(Tints.For(State));

    public IBrush BorderBrush => Tones.Border(Tints.For(State));

    public string Tooltip => Agent.FullName + ": " + L.StateTip(State);

    /// <summary>Project-only and impossible cells cannot be switched per agent from the matrix.</summary>
    public bool CanToggle => State is not (CellState.Unsupported or CellState.Projects);
}

/// <summary>A matrix row: a server, or a group heading when <see cref="IsHeader"/>.</summary>
public sealed class ServerRowViewModel
{
    private ServerRowViewModel(string title)
    {
        Row = null!;
        Title = title;
        Cells = [];
        IsHeader = true;
    }

    public ServerRowViewModel(MatrixRow row, IReadOnlyList<AgentColumn> agents)
    {
        Row = row;
        Title = row.Name;
        Cells = row.Cells.Select((c, i) => new CellViewModel(this, agents[i], c)).ToList();
    }

    public static ServerRowViewModel Header(string title) => new(title);

    public string Heading => Title.ToUpper(System.Globalization.CultureInfo.CurrentCulture);

    public bool IsHeader { get; }

    public bool IsServer => !IsHeader;

    public string Title { get; }

    public MatrixRow Row { get; }

    public string Name => Title;

    public IReadOnlyList<CellViewModel> Cells { get; }
}
