using AgentKeel.App.ViewModels;
using AgentKeel.App.Views;
using AgentKeel.Core;
using AgentKeel.Core.Skills;
using AgentKeel.Core.Sync;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;

namespace AgentKeel.App;

public partial class App : Application, IDisposable
{
    private MainWindowViewModel? _viewModel;
    private MainWindow? _window;
    private FileSystemWatcher? _catalogWatcher;
    private DispatcherTimer? _debounce;
    private SkillWatcher? _repositoryWatcher;
    private DispatcherTimer? _agentTimer;
    private DispatcherTimer? _updateTimer;
    private string? _watchedCatalog;
    private string _watchedWorkspaces = string.Empty;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var service = KeelService.Current();
            L.Use(service.Settings.Language);
            LinuxIntegration.Install(service);
            _viewModel = new MainWindowViewModel(service);
            _window = new MainWindow { DataContext = _viewModel };

            // "--page <n>" opens a sidebar page directly (handy for screenshots and docs).
            var pageArg = Array.IndexOf(desktop.Args ?? [], "--page");
            if (pageArg >= 0 && pageArg + 1 < desktop.Args!.Length && int.TryParse(desktop.Args[pageArg + 1], out var page))
            {
                var pages = _viewModel.Nav.Concat(_viewModel.Lower).ToList();
                _viewModel.SelectedNav = pages[Math.Clamp(page, 0, pages.Count - 1)];
            }
            // "--theme light|dark" overrides the system theme; "--open add|changes" opens a page without a sidebar entry.
            if (Option(desktop.Args, "--theme") is { } theme)
            {
                RequestedThemeVariant = theme == "light" ? ThemeVariant.Light : ThemeVariant.Dark;
            }
            switch (Option(desktop.Args, "--open"))
            {
                case "add":
                    _viewModel.OpenAdd();
                    break;
                case "changes":
                    _viewModel.ReviewCommand.Execute(null);
                    break;
            }
            // "--screenshot <file.png>" renders the window once it has settled, saves it and quits (for the docs).
            if (Option(desktop.Args, "--screenshot") is { } shot)
            {
                _window.Opened += async (_, _) =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(3));
                    var size = new PixelSize((int)_window.Bounds.Width, (int)_window.Bounds.Height);
                    using var bitmap = new RenderTargetBitmap(size);
                    bitmap.Render(_window);
                    bitmap.Save(shot, new PngBitmapEncoderOptions());
                    Environment.Exit(0);
                };
            }
            // "--tray" (autostart) starts without a window; the tray icon opens it.
            if (!(desktop.Args ?? []).Contains("--tray"))
            {
                desktop.MainWindow = _window;
            }

            // Closing the window keeps AgentKeel in the tray so it can follow catalog changes.
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            _window.Closing += (_, e) =>
            {
                e.Cancel = true;
                _window.Hide();
            };

            Watch(service);
            // A catalog or group folder chosen later is followed right away, without a restart.
            _viewModel.Refreshed += () => Watch(service);
            _viewModel.Quit = Quit;
            WatchAgents();
            WatchUpdates(startedInTray: (desktop.Args ?? []).Contains("--tray"));

            // Another start of AgentKeel shows this window instead of adding a second tray icon.
            if (Program.Instance is { } instance)
            {
                instance.Started += args => Dispatcher.UIThread.Post(() => OnStartedAgain(args));
                instance.Listen();
            }
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static string? Option(string[]? args, string name)
    {
        var index = Array.IndexOf(args ?? [], name);
        return index >= 0 && index + 1 < args!.Length ? args[index + 1] : null;
    }

    /// <summary>Starts the folder watchers, again whenever the catalog folder or a group folder changed.</summary>
    private void Watch(KeelService service)
    {
        var catalog = service.Settings.CatalogPath;
        if (catalog != _watchedCatalog)
        {
            _watchedCatalog = catalog;
            _catalogWatcher?.Dispose();
            _catalogWatcher = null;
            _debounce?.Stop();
            WatchCatalog(service);
        }
        var workspaces = string.Join('\n', service.Settings.Workspaces.Values.Order(StringComparer.Ordinal));
        if (workspaces != _watchedWorkspaces)
        {
            _watchedWorkspaces = workspaces;
            _repositoryWatcher?.Dispose();
            _repositoryWatcher = null;
            WatchWorkspaces(service);
        }
    }

    /// <summary>Refreshes when the shared catalog changes (another machine, or an edit by hand).</summary>
    private void WatchCatalog(KeelService service)
    {
        if (service.Settings.CatalogPath is not { } path || !Directory.Exists(path))
        {
            return;
        }

        _debounce = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _debounce.Tick += (_, _) =>
        {
            _debounce.Stop();
            _viewModel?.Refresh();
            if (service.Settings.AutoApply)
            {
                _viewModel?.Apply();
            }
        };

        _catalogWatcher = new FileSystemWatcher(path) { IncludeSubdirectories = true, EnableRaisingEvents = true };
        FileSystemEventHandler changed = (_, _) => Dispatcher.UIThread.Post(() => { _debounce.Stop(); _debounce.Start(); });
        _catalogWatcher.Changed += changed;
        _catalogWatcher.Created += changed;
        _catalogWatcher.Deleted += changed;
        _catalogWatcher.Renamed += (_, _) => Dispatcher.UIThread.Post(() => { _debounce.Stop(); _debounce.Start(); });
    }

    /// <summary>A new repository or worktree in a workspace gets its skill links and project servers right away.</summary>
    private void WatchWorkspaces(KeelService service)
    {
        var folders = service.Settings.Workspaces.Values.Where(Directory.Exists).ToList();
        if (folders.Count == 0)
        {
            return;
        }
        _repositoryWatcher = new SkillWatcher(folders);
        _repositoryWatcher.RepositoriesChanged += (_, _) => Dispatcher.UIThread.Post(() =>
        {
            if (service.Settings.AutoLink)
            {
                _viewModel?.ApplySkillLinks();
            }
            _viewModel?.Refresh();
            if (service.Settings.AutoApply)
            {
                _viewModel?.Apply();
            }
        });
    }

    private void ShowWindow()
    {
        _window?.Show();
        _window?.Activate();
    }

    private void OnStartedAgain(string[] args)
    {
        // Autostart while the app already runs: stay in the tray.
        if (args.Contains("--tray"))
        {
            return;
        }
        ShowWindow();
        switch (Option(args, "--open"))
        {
            case "add":
                _viewModel?.OpenAdd();
                break;
            case "changes":
                _viewModel?.ReviewCommand.Execute(null);
                break;
        }
    }

    private void TrayClicked(object? sender, EventArgs e) => ShowWindow();

    private void TrayOpen(object? sender, EventArgs e) => ShowWindow();

    private void TrayAdd(object? sender, EventArgs e)
    {
        ShowWindow();
        _viewModel?.OpenAdd();
    }

    /// <summary>
    /// Notices servers added directly in an agent (someone followed a README) and offers to take them into the
    /// catalog: in the window, and as a desktop notification with buttons on Linux.
    /// </summary>
    private void WatchAgents()
    {
        _viewModel?.CheckForNewServers();
        _agentTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(20) };
        _agentTimer.Tick += async (_, _) =>
        {
            if (_viewModel is not { } model)
            {
                return;
            }
            foreach (var notice in model.CheckForNewServers())
            {
                var choice = await DesktopNotification.AskAsync(notice.Title, notice.Text,
                    [("everywhere", LA.RollOutEverywhere), ("only", notice.OnlyLabel), ("ignore", LA.Ignore)]);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (!model.IsOpen(notice))
                    {
                        return;
                    }
                    switch (choice)
                    {
                        case "everywhere":
                            ShowWindow();
                            model.AdoptDiscovered(notice, everywhere: true);
                            break;
                        case "only":
                            model.AdoptDiscovered(notice, everywhere: false);
                            break;
                        case "ignore":
                            model.IgnoreDiscovered(notice);
                            break;
                    }
                });
            }
        };
        _agentTimer.Start();
    }

    /// <summary>
    /// Looks for a newer AgentKeel at start and then hourly; the check itself asks GitHub at most once a
    /// day. A version found while the window may be hidden is also announced as a desktop notification.
    /// </summary>
    private void WatchUpdates(bool startedInTray)
    {
        _ = LookForUpdate(announce: startedInTray);
        _updateTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(1) };
        _updateTimer.Tick += async (_, _) => await LookForUpdate(announce: true);
        _updateTimer.Start();
    }

    private async Task LookForUpdate(bool announce)
    {
        if (_viewModel is not { } model)
        {
            return;
        }
        var known = model.Update?.Latest;
        await model.CheckForUpdatesAsync(asked: false);
        if (!announce || model.Update is not { } update || update.Latest == known)
        {
            return;
        }
        var choice = await DesktopNotification.AskAsync(L.UpdateAvailable(update.Latest), L.UpdateInstalled(MainWindowViewModel.VersionText), [("show", L.WhatsNew)]);
        if (choice == "show")
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                ShowWindow();
                model.ShowUpdate();
            });
        }
    }

    private void TrayApply(object? sender, EventArgs e)
    {
        _viewModel?.Refresh();
        _viewModel?.Apply();
    }

    public void Dispose()
    {
        _catalogWatcher?.Dispose();
        _repositoryWatcher?.Dispose();
        _agentTimer?.Stop();
        _updateTimer?.Stop();
        GC.SuppressFinalize(this);
    }

    private void TrayQuit(object? sender, EventArgs e) => Quit();

    private void Quit()
    {
        Dispose();
        (ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Shutdown();
    }
}
