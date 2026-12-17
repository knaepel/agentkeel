using Avalonia;
using Avalonia.Media;

namespace AgentKeel.App;

/// <summary>The status colours of the design system. Every status also carries a glyph and a word; colour only supports them.</summary>
public enum Tone
{
    Neutral,
    Ok,
    Warn,
    Info,
    Danger,
    Accent,
    Off,
    None,
}

/// <summary>Looks up a tone's brushes in the current theme (Theme/Colors.axaml).</summary>
public static class Tones
{
    /// <summary>Ground of a pill or matrix cell in this tone.</summary>
    public static IBrush Background(Tone tone) => tone switch
    {
        Tone.Ok => Brush("AkOkSoft"),
        Tone.Warn => Brush("AkWarnSoft"),
        Tone.Info => Brush("AkInfoSoft"),
        Tone.Danger => Brush("AkDangerSoft"),
        Tone.Accent => Brush("AkAccentSoft"),
        Tone.Neutral => Brush("AkSurfaceSunken"),
        _ => Brushes.Transparent,
    };

    /// <summary>Text on that ground, or text of this tone on any surface.</summary>
    public static IBrush Foreground(Tone tone) => tone switch
    {
        Tone.Ok => Brush("AkOk"),
        Tone.Warn => Brush("AkWarn"),
        Tone.Info => Brush("AkInfo"),
        Tone.Danger => Brush("AkDanger"),
        Tone.Accent => Brush("AkAccent"),
        Tone.None => Brush("AkInkFaint"),
        _ => Brush("AkInkMuted"),
    };

    /// <summary>Border of a pill: only "off" (turned off by you) is outlined.</summary>
    public static IBrush Border(Tone tone) => tone == Tone.Off ? Brush("AkLineStrong") : Brushes.Transparent;

    private static IBrush Brush(string key) =>
        Application.Current is { } app && app.TryGetResource(key, app.ActualThemeVariant, out var value) && value is IBrush brush
            ? brush
            : Brushes.Gray;
}
