using System.Collections.ObjectModel;
using AgentKeel.Core.Intake;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

/// <summary>One library entry as a row: what it is, where it comes from, how popular it is.</summary>
public sealed record LibraryRow(LibraryHit Hit)
{
    public string Title => Hit.Title;

    public string Description => Hit.Description ?? string.Empty;

    public string Meta => string.Join(" · ", new[] { LA.LibrarySourceName(Hit.Source), Hit.Name == Hit.Title ? null : Hit.Name, Hit.Category, LA.Popularity(Hit) }
        .Where(p => !string.IsNullOrEmpty(p)));

    public bool HasHomepage => Hit.Homepage is not null;
}

/// <summary>
/// The Library page: browse and search MCP servers (Docker's catalog, the MCP Registry) and skills (skills.sh,
/// well-known repositories). Adding an entry opens it on the Add page, prefilled.
/// </summary>
public sealed partial class LibraryViewModel : ObservableObject, IPage, IDisposable
{
    private readonly MainWindowViewModel _shell;
    private readonly HttpClient _http = IntakeResolver.CreateHttpClient();
    private readonly Library _library;
    private CancellationTokenSource _search = new();
    private IReadOnlyList<LibraryHit> _browsed = [];
    private bool _loaded;

    [ObservableProperty] private bool _isSkills;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string? _category;
    [ObservableProperty] private string _status = string.Empty;
    [ObservableProperty] private bool _busy;

    public LibraryViewModel(MainWindowViewModel shell)
    {
        _shell = shell;
        _library = new Library(_http, shell.Service.Env.Combine(shell.Service.Paths.StateDirectory, "library"));
    }

    public ObservableCollection<LibraryRow> Rows { get; } = [];

    public ObservableCollection<string> Categories { get; } = [];

    public bool IsServers => !IsSkills;

    public bool HasCategories => !IsSkills && Categories.Count > 0 && SearchText.Trim().Length == 0;

    public bool HasStatus => Status.Length > 0;

    public string Intro => IsSkills ? LA.LibrarySkillsIntro : LA.LibraryServersIntro;

    public void Refresh()
    {
        if (!_loaded)
        {
            _loaded = true;
            _ = LoadAsync();
        }
    }

    partial void OnIsSkillsChanged(bool value)
    {
        OnPropertyChanged(nameof(IsServers));
        OnPropertyChanged(nameof(Intro));
        SearchText = string.Empty;
        Category = null;
        _ = LoadAsync();
    }

    partial void OnStatusChanged(string value) => OnPropertyChanged(nameof(HasStatus));

    partial void OnCategoryChanged(string? value) => Show(_browsed);

    partial void OnSearchTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasCategories));
        if (value.Trim().Length == 0)
        {
            Show(_browsed);
        }
    }

    /// <summary>What can be browsed without a query; a search replaces it until the field is emptied.</summary>
    private async Task LoadAsync()
    {
        var kind = IsSkills ? LibraryKind.Skill : LibraryKind.Server;
        Busy = true;
        Status = string.Empty;
        try
        {
            var result = await _library.BrowseAsync(kind, Restart());
            if (kind != (IsSkills ? LibraryKind.Skill : LibraryKind.Server))
            {
                return;
            }
            _browsed = result.Hits;
            Categories.Clear();
            foreach (var category in result.Hits.Select(h => h.Category).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase))
            {
                Categories.Add(category);
            }
            OnPropertyChanged(nameof(HasCategories));
            Show(_browsed);
            Status = Failed(result.Failed);
        }
        catch (OperationCanceledException)
        {
            // switched tabs or started a search
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand]
    private async Task SearchAsync()
    {
        if (SearchText.Trim().Length < 2)
        {
            Show(_browsed);
            return;
        }
        LibrarySource[] sources = IsSkills ? [LibrarySource.Curated, LibrarySource.SkillsSh] : [LibrarySource.Docker, LibrarySource.Registry];
        Busy = true;
        Status = string.Empty;
        try
        {
            var result = await _library.SearchAsync(SearchText, sources, Restart());
            Show(result.Hits, filter: false);
            Status = Rows.Count == 0 ? LA.LibraryNothing : string.Empty;
            if (Failed(result.Failed) is { Length: > 0 } failed)
            {
                Status = failed;
            }
        }
        catch (OperationCanceledException)
        {
            // a newer search replaced this one
        }
        finally
        {
            Busy = false;
        }
    }

    [RelayCommand]
    private void ShowKind(string? kind) => IsSkills = kind == "skills";

    [RelayCommand]
    private void Add(LibraryRow? row)
    {
        if (row is null)
        {
            return;
        }
        _shell.OpenAdd();
        _shell.Add.AddFromLibrary(row.Hit);
    }

    [RelayCommand]
    private static void OpenHomepage(LibraryRow? row)
    {
        if (row?.Hit.Homepage is { } url && url.StartsWith("https://", StringComparison.Ordinal))
        {
            Launcher.Open(url);
        }
    }

    private void Show(IReadOnlyList<LibraryHit> hits, bool filter = true)
    {
        Rows.Clear();
        foreach (var hit in hits.Where(h => !filter || Category is null || string.Equals(h.Category, Category, StringComparison.OrdinalIgnoreCase)).Take(300))
        {
            Rows.Add(new LibraryRow(hit));
        }
    }

    private static string Failed(IReadOnlyList<LibrarySource> failed) =>
        failed.Count == 0 ? string.Empty : LA.LibraryUnreachable(string.Join(", ", failed.Select(LA.LibrarySourceName)));

    private CancellationToken Restart()
    {
        _search.Cancel();
        _search.Dispose();
        _search = new CancellationTokenSource();
        return _search.Token;
    }

    public void Dispose()
    {
        _search.Cancel();
        _search.Dispose();
        _http.Dispose();
    }
}
