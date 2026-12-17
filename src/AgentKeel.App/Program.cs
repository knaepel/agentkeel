using Avalonia;
using Avalonia.Media;

namespace AgentKeel.App;

internal static class Program
{
    /// <summary>The running instance; null for a screenshot run, which may run beside the app.</summary>
    internal static SingleInstance? Instance { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        if (!args.Contains("--screenshot"))
        {
            // A second start only shows the running app's window; otherwise the tray fills up with copies.
            Instance = SingleInstance.Claim(args);
            if (Instance is null)
            {
                return;
            }
        }
        using (Instance)
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
    }

    // Also used by the Avalonia designer.
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // The bundled fonts render the same everywhere; system fonts differ per platform (and drop the dots of Ä, Ö, Ü on macOS).
            .With(new FontManagerOptions { DefaultFamilyName = "avares://AgentKeel/Assets/Fonts#Instrument Sans" })
            .LogToTrace();
}
