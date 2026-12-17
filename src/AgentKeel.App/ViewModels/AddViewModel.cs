using System.Collections.ObjectModel;
using AgentKeel.Core;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Doctor;
using AgentKeel.Core.Intake;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Skills;
using AgentKeel.Core.Sync;
using AgentKeel.Core.Vault;
using Avalonia.Media;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

public enum AddStep
{
    Input,
    Server,
    Skills,
}

/// <summary>A value the snippet left open, as a form field.</summary>
public sealed partial class MissingField(MissingValue slot, string hint) : ObservableObject
{
    [ObservableProperty] private string _value = string.Empty;

    public MissingValue Slot { get; } = slot;

    public string Label => Slot.Name + (Slot.Description is { } d ? " · " + d : string.Empty);

    public bool Secret => Slot.Secret;

    public bool Plain => !Slot.Secret;

    public string Hint { get; } = hint;
}

/// <summary>One of several ways a source offers to run a server.</summary>
public sealed record DraftChoice(ServerDraft Draft, string Summary);

/// <summary>One installed agent and whether it takes the server.</summary>
public sealed record TargetChip(string Text, IBrush Background, IBrush Foreground);

/// <summary>A line of "AgentKeel checked".</summary>
public sealed record CheckLine(string Mark, IBrush Brush, string Title, string Text);

public sealed partial class SkillChoice(SkillCandidate skill) : ObservableObject
{
    [ObservableProperty] private bool _selected = skill.Preselected;

    public SkillCandidate Skill { get; } = skill;

    public string Name => Skill.Name;

    public bool Enabled => Skill.CanTake;

    public bool FromCommand => Skill.Preselected;

    public string Note => Skill.Problem ?? (Skill.ExistingScope is { } scope ? LA.SkillExists(scope) : Skill.Description ?? string.Empty);

    public string License => Skill.License ?? string.Empty;
}

/// <summary>
/// The Add page: one field for whatever a README says, then a prefilled server draft or a list of skills.
/// Recognition is offline and instant; lookups (packages, repositories, remote checks) run in the background.
/// Saving goes through the window like every other catalog change, so the changes bar and undo stay right.
/// </summary>
public sealed partial class AddViewModel : ObservableObject, IPage, IDisposable
{
    private static IBrush Green => Tones.Background(Tone.Info);
    private static IBrush GreenText => Tones.Foreground(Tone.Ok);
    private static IBrush Blue => Tones.Foreground(Tone.Info);
    private static IBrush Grey => Tones.Foreground(Tone.Neutral);
    private static IBrush Orange => Tones.Foreground(Tone.Warn);

    private readonly MainWindowViewModel _shell;
    private readonly HttpClient _http = IntakeResolver.CreateHttpClient();
    private readonly IntakeResolver _resolver;
    private CancellationTokenSource _lookup = new();
    private DispatcherTimer? _debounce;
    private ServerDraft? _draft;
    private SkillSet? _skillSet;

    [ObservableProperty] private AddStep _step = AddStep.Input;
    [ObservableProperty] private string _pasted = string.Empty;
    [ObservableProperty] private string _status = string.Empty;
    [ObservableProperty] private bool _busy;
    [ObservableProperty] private string? _clipboardText;
    [ObservableProperty] private string _clipboardLabel = string.Empty;

    [ObservableProperty] private string _recognised = string.Empty;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _nameHint = string.Empty;
    [ObservableProperty] private string _scope = CatalogServer.GlobalScope;
    [ObservableProperty] private string _transport = "stdio";
    [ObservableProperty] private string _url = string.Empty;
    [ObservableProperty] private string _toml = string.Empty;
    [ObservableProperty] private string _testResult = string.Empty;
    [ObservableProperty] private IBrush _testBrush = Tones.Foreground(Tone.Neutral);
    [ObservableProperty] private bool _testing;
    [ObservableProperty] private bool _vaultLocked;
    [ObservableProperty] private string _existsNote = string.Empty;
    [ObservableProperty] private DraftChoice? _selectedDraft;

    [ObservableProperty] private string _skillSource = string.Empty;
    [ObservableProperty] private string _skillScope = CatalogServer.GlobalScope;

    public AddViewModel(MainWindowViewModel shell)
    {
        _shell = shell;
        _resolver = new IntakeResolver(_http, shell.Service.Env.Combine(shell.Service.Paths.StateDirectory, "intake"));
    }

    /// <summary>The page to go back to.</summary>
    public IPage? Previous { get; set; }

    public ObservableCollection<string> Scopes { get; } = [];

    public ObservableCollection<DraftChoice> Drafts { get; } = [];

    public ObservableCollection<string> Args { get; } = [];

    public ObservableCollection<MissingField> Required { get; } = [];

    public ObservableCollection<MissingField> OptionalFields { get; } = [];

    public ObservableCollection<TargetChip> Targets { get; } = [];

    public ObservableCollection<CheckLine> Checks { get; } = [];

    public ObservableCollection<SkillChoice> Skills { get; } = [];

    public static IReadOnlyList<string> Formats => LA.Formats;

    public bool IsInput => Step == AddStep.Input;

    public bool IsServer => Step == AddStep.Server;

    public bool IsSkills => Step == AddStep.Skills;

    public bool IsStdio => Transport == "stdio";

    public bool IsRemote => !IsStdio;

    public bool HasClipboard => ClipboardText is not null;

    public bool HasSeveralDrafts => Drafts.Count > 1;

    public bool HasRequired => Required.Count > 0;

    public bool HasOptional => OptionalFields.Count > 0;

    public bool HasExistsNote => ExistsNote.Length > 0;

    public bool HasStatus => Status.Length > 0;

    public bool HasTestResult => TestResult.Length > 0;

    public string RequiredTitle => LA.StillNeeded(Required.Count);

    public string AddSkillsText => LA.AddSkills(Skills.Count(s => s.Selected));

    public string SkillsFoundText => LA.SkillsFound(Skills.Count);

    public void Refresh()
    {
        Scopes.Clear();
        foreach (var scope in _shell.Service.Catalog?.Scopes() ?? [CatalogServer.GlobalScope])
        {
            Scopes.Add(scope);
        }
    }

    /// <summary>Opens the page empty, ready for the next paste.</summary>
    public void Start()
    {
        Back();
        Pasted = string.Empty;
        ClipboardText = null;
    }

    partial void OnStepChanged(AddStep value)
    {
        OnPropertyChanged(nameof(IsInput));
        OnPropertyChanged(nameof(IsServer));
        OnPropertyChanged(nameof(IsSkills));
    }

    partial void OnTransportChanged(string value)
    {
        OnPropertyChanged(nameof(IsStdio));
        OnPropertyChanged(nameof(IsRemote));
    }

    partial void OnStatusChanged(string value) => OnPropertyChanged(nameof(HasStatus));

    partial void OnTestResultChanged(string value) => OnPropertyChanged(nameof(HasTestResult));

    partial void OnExistsNoteChanged(string value) => OnPropertyChanged(nameof(HasExistsNote));

    partial void OnClipboardTextChanged(string? value) => OnPropertyChanged(nameof(HasClipboard));

    partial void OnNameChanged(string value)
    {
        var scope = _shell.Service.Catalog?.ScopeOf(ServerNames.Clean(value));
        ExistsNote = scope is null ? string.Empty : LA.Exists(scope);
        UpdatePreview();
    }

    partial void OnScopeChanged(string value) => UpdatePreview();

    partial void OnUrlChanged(string value) => UpdatePreview();

    partial void OnSelectedDraftChanged(DraftChoice? value)
    {
        if (value is not null && value.Draft != _draft)
        {
            ShowDraft(value.Draft, enrich: true);
        }
    }

    /// <summary>An entry picked on the Library page: its drafts or skills, as if its source had been pasted.</summary>
    public void AddFromLibrary(LibraryHit hit) => _ = HandleAsync(hit.ToRecognition());

    /// <summary>Typing or pasting: recognise after a short pause.</summary>
    partial void OnPastedChanged(string value)
    {
        _debounce ??= new DispatcherTimer(TimeSpan.FromMilliseconds(350), DispatcherPriority.Background, (_, _) =>
        {
            _debounce!.Stop();
            Recognise(Pasted);
        });
        _debounce.Stop();
        if (value.Trim().Length > 0)
        {
            _debounce.Start();
        }
    }

    /// <summary>Called when the page shows: offers what the clipboard holds if it is recognisable.</summary>
    public void OfferClipboard(string? text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 100_000 || text == Pasted)
        {
            return;
        }
        var recognition = Recognizer.Recognize(text);
        if (recognition.IsEmpty)
        {
            return;
        }
        ClipboardText = text;
        var subject = (recognition.Servers.Count > 0 ? recognition.Servers[0].Server.Name : null)
            ?? recognition.Source?.Git?.Repository ?? recognition.Source?.Value ?? string.Empty;
        ClipboardLabel = $"{LA.Kind(recognition.Kind)} · {subject}";
    }

    [RelayCommand]
    private void UseClipboard()
    {
        if (ClipboardText is { } text)
        {
            Pasted = text;
            Recognise(text);
        }
    }

    [RelayCommand]
    private void OpenLibrary() => _shell.ShowPage(_shell.Library);

    public void Recognise(string text)
    {
        var recognition = Recognizer.Recognize(text);
        if (recognition.IsEmpty)
        {
            Status = text.Trim().Length > 0 ? LA.Nothing : string.Empty;
            return;
        }
        _ = HandleAsync(recognition);
    }

    private async Task HandleAsync(Recognition recognition)
    {
        Status = string.Empty;
        Recognised = LA.RecognisedAs(recognition.Kind);
        var drafts = recognition.Servers;
        if (recognition.Source is { } source)
        {
            Busy = true;
            Status = LA.Looking;
            try
            {
                var existing = SkillCatalog.Load(_shell.Service.Catalog?.SkillsDirectory ?? string.Empty).Skills
                    .ToDictionary(s => s.Name, s => s.Scope, StringComparer.Ordinal);
                var resolution = await _resolver.ResolveAsync(source, existing, Restart());
                Status = string.Empty;
                if (resolution.IsEmpty)
                {
                    Status = resolution.Message ?? LA.Nothing;
                    resolution.Skills?.Clean();
                    return;
                }
                if (resolution.Skills is { Skills.Count: 0 } empty)
                {
                    empty.Clean();
                }
                if (resolution.Skills is { Skills.Count: > 0 } set)
                {
                    ShowSkills(set, source);
                    if (resolution.Servers.Count == 0 || source.SkillsOnly)
                    {
                        return;
                    }
                }
                drafts = resolution.Servers;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception e) when (e is InvalidOperationException or HttpRequestException or IOException)
            {
                Status = e.Message;
                return;
            }
            finally
            {
                Busy = false;
            }
        }
        if (drafts.Count == 0)
        {
            return;
        }
        Drafts.Clear();
        foreach (var draft in drafts)
        {
            Drafts.Add(new DraftChoice(draft, Summary(draft.Server)));
        }
        OnPropertyChanged(nameof(HasSeveralDrafts));
        ShowDraft(drafts[0], enrich: true);
        SelectedDraft = Drafts[0];
    }

    private void ShowDraft(ServerDraft draft, bool enrich)
    {
        _draft = draft;
        Step = AddStep.Server;
        Transport = draft.Server.Transport.ToString().ToLowerInvariant();
        Url = draft.Server.Url ?? string.Empty;
        Args.Clear();
        if (draft.Server.Command is { } command)
        {
            Args.Add(command);
            foreach (var arg in draft.Server.Args)
            {
                Args.Add(arg);
            }
        }
        var previousValues = Required.Concat(OptionalFields).ToDictionary(f => f.Slot.Kind + "/" + f.Slot.Name, f => f.Value, StringComparer.Ordinal);
        Required.Clear();
        OptionalFields.Clear();
        Name = draft.Server.Name;
        NameHint = LA.NameHint(draft.NameOrigin);
        foreach (var slot in draft.Missing)
        {
            var field = new MissingField(slot, LA.SlotHint(slot, Name)) { Value = previousValues.GetValueOrDefault(slot.Kind + "/" + slot.Name) ?? string.Empty };
            field.PropertyChanged += (_, _) => UpdatePreview();
            (slot.Optional ? OptionalFields : Required).Add(field);
        }
        OnPropertyChanged(nameof(HasRequired));
        OnPropertyChanged(nameof(HasOptional));
        OnPropertyChanged(nameof(RequiredTitle));
        VaultLocked = draft.Missing.Any(m => m.Secret) && _shell.Vault is not { IsUnlocked: true };
        TestResult = string.Empty;
        TestBrush = Grey;
        UpdatePreview();
        UpdateTargets();

        Checks.Clear();
        if (draft.Server.Transport != McpTransport.Stdio && draft.Missing.All(m => m.Kind != SlotKind.Url))
        {
            _ = ProbeAsync(draft);
        }
        else if (enrich && draft.Server.Transport == McpTransport.Stdio)
        {
            _ = EnrichAsync(draft);
        }
    }

    private async Task EnrichAsync(ServerDraft draft)
    {
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var enriched = await _resolver.Registry.EnrichAsync(draft, cts.Token);
            if (_draft == draft && (enriched.Missing.Count != draft.Missing.Count || enriched.Missing.Any(m => m.Description is not null)))
            {
                ShowDraft(enriched, enrich: false);
            }
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException)
        {
            // the registry is a bonus; the snippet alone is enough
        }
    }

    private async Task ProbeAsync(ServerDraft draft)
    {
        Checks.Add(new CheckLine("…", Grey, LA.Checking, string.Empty));
        var result = await RemoteProbe.ProbeAsync(draft, _http, CancellationToken.None);
        if (_draft != draft)
        {
            return;
        }
        _draft = RemoteProbe.Apply(draft, result);
        Checks.Clear();
        if (draft.Server.Transport == McpTransport.Sse)
        {
            Checks.Add(new CheckLine("!", Orange, LA.CheckSse, LA.CheckSseText));
        }
        else if (result.Outcome != ProbeOutcome.Unknown)
        {
            Checks.Add(new CheckLine("✓", GreenText, LA.CheckStreamable, LA.CheckStreamableText));
        }
        Checks.Add(result.Outcome switch
        {
            ProbeOutcome.OAuth => new CheckLine("→", Blue, LA.CheckOAuth, LA.CheckOAuthText),
            ProbeOutcome.NeedsToken => new CheckLine("!", Orange, LA.CheckToken, LA.CheckTokenText),
            ProbeOutcome.Works => new CheckLine("✓", GreenText, LA.CheckOpen, $"{result.Check.ToolCount} Tools"),
            _ => new CheckLine("?", Grey, LA.CheckUnknown, result.Check.Error ?? string.Empty),
        });
        if (draft.NameOrigin == NameOrigin.Host)
        {
            Checks.Add(new CheckLine("✓", GreenText, LA.CheckName, Name));
        }
        UpdatePreview();
        UpdateTargets();
    }

    private List<string?> Values() => _draft is null
        ? []
        : _draft.Missing.Select(m => Required.Concat(OptionalFields).FirstOrDefault(f => f.Slot == m)?.Value is { Length: > 0 } v ? v : null).ToList();

    private ServerDraft? Current() => _draft is null
        ? null
        : _draft.Server.Transport == McpTransport.Stdio ? _draft : _draft with { Server = _draft.Server with { Url = Url.Trim() } };

    /// <summary>The server as it would be saved; secrets shown as their vault references.</summary>
    private McpServer? Preview() => Current() is { } draft
        ? Core.Intake.Drafts.Complete(draft, ServerNames.Clean(Name), Values(), (s, n, _) => VaultService.Reference(s, n))
        : null;

    private void UpdatePreview()
    {
        if (Preview() is { } server)
        {
            Toml = CatalogStore.Serialize(new CatalogServer { Server = server, Scope = Scope });
        }
    }

    private void UpdateTargets()
    {
        Targets.Clear();
        if (Preview() is not { } server)
        {
            return;
        }
        foreach (var target in Core.Intake.Targets.For(_shell.Service, server, _shell.Snapshots))
        {
            Targets.Add(target.Supported
                ? new TargetChip(target.Name + (target.Note is { } note ? " · " + LA.TargetAfter(note) : string.Empty), Green, Tones.Foreground(Tone.Info))
                : new TargetChip("× " + target.Name + ": " + (target.Note == "connectors" ? LA.TargetConnectors : LA.TargetUnsupported), Brushes.Transparent, Tones.Foreground(Tone.None)));
        }
    }

    [RelayCommand]
    private async Task TestAsync()
    {
        if (Current() is not { } draft)
        {
            return;
        }
        Testing = true;
        TestResult = LA.Testing;
        TestBrush = Grey;
        var server = Core.Intake.Drafts.Complete(draft, ServerNames.Clean(Name), Values(), null);
        var vault = _shell.Vault;
        var check = await McpDoctor.CheckAsync(server, TimeSpan.FromSeconds(45), CancellationToken.None, vault is { IsUnlocked: true } ? vault.Resolve : null, _http);
        Testing = false;
        TestBrush = check.Ok ? GreenText : check.Status == DoctorStatus.NeedsAuth ? Blue : Orange;
        TestResult = check.Status switch
        {
            DoctorStatus.Ok => L.T($"Works · {check.ToolCount} tools · about {check.ToolTokens} tokens · {check.Duration.TotalSeconds:0.0} s",
                $"Läuft · {check.ToolCount} Tools · ca. {check.ToolTokens} Tokens · {check.Duration.TotalSeconds:0.0} s"),
            DoctorStatus.NeedsAuth => L.T("Needs sign-in: the agents do that on first start.", "Braucht eine Anmeldung: Das erledigen die Agenten beim ersten Start."),
            _ => $"{check.Status}: {check.Error}",
        };
    }

    [RelayCommand]
    private void SaveServer(string? rollOut)
    {
        if (Current() is not { } draft || _shell.Service.Catalog is not { } store)
        {
            _shell.Notify(L.NoCatalog, true);
            return;
        }
        var name = ServerNames.Clean(Name);
        if (Name.Trim().Length == 0)
        {
            Status = LA.BadName;
            return;
        }
        var values = Values();
        if (Core.Intake.Drafts.StillMissing(draft, values) is { Count: > 0 } open)
        {
            Status = LA.MissingValues(string.Join(", ", open.Select(m => m.Name)));
            return;
        }
        var vault = _shell.Vault;
        SecretSink? sink = vault is { IsUnlocked: true } ? vault.Sink() : null;
        if (sink is null && draft.Missing.Where((m, i) => m.Secret && !string.IsNullOrEmpty(values[i])).Any())
        {
            Status = LA.VaultLocked;
            VaultLocked = true;
            return;
        }
        var server = Core.Intake.Drafts.Complete(draft, name, values, sink);
        var previous = store.ScopeOf(name) is { } existingScope ? _shell.Catalog.Servers.FirstOrDefault(s => s.Name == name && s.Scope == existingScope) : null;
        var scope = string.IsNullOrWhiteSpace(Scope) ? CatalogServer.GlobalScope : Scope;
        var entry = (previous ?? new CatalogServer { Server = server }) with { Server = server, Scope = scope };
        if (!_shell.Try(() => _shell.SaveEntry(entry, previous)))
        {
            return;
        }
        _shell.Notify(LA.Saved(name));
        Start();
        _shell.ShowPage(_shell.Servers);
        _shell.Servers.Select(name);
        if (rollOut == "rollout")
        {
            _shell.RollOut(name);
        }
    }

    /// <summary>Opens the draft in the full server editor, with the values entered so far.</summary>
    [RelayCommand]
    private void EditInForm()
    {
        if (Current() is not { } draft)
        {
            return;
        }
        var server = Core.Intake.Drafts.Complete(draft, ServerNames.Clean(Name), Values(), null);
        _shell.ShowPage(_shell.Servers);
        _shell.Servers.EditDraft(server, Scope);
        Start();
    }

    [RelayCommand]
    private void EmptyForm()
    {
        _shell.ShowPage(_shell.Servers);
        _shell.Servers.AskNewCommand.Execute(null);
    }

    [RelayCommand]
    private void NewSkill()
    {
        _shell.ShowPage(_shell.Skills);
        _shell.Skills.AskNewCommand.Execute(null);
    }

    [RelayCommand]
    private void OpenVault() => _shell.ShowPage(_shell.Secrets);

    /// <summary>One step back: from a draft to the paste field, from the paste field to the previous page.</summary>
    [RelayCommand]
    private void GoBack()
    {
        if (Step != AddStep.Input)
        {
            Back();
            return;
        }
        _shell.ShowPage(Previous ?? _shell.Servers);
    }

    private void Back()
    {
        _lookup.Cancel();
        _skillSet?.Clean();
        _skillSet = null;
        _draft = null;
        Status = string.Empty;
        Step = AddStep.Input;
    }

    private void ShowSkills(SkillSet set, SourceReference source)
    {
        _skillSet?.Clean();
        _skillSet = set;
        Skills.Clear();
        foreach (var skill in set.Skills)
        {
            var choice = new SkillChoice(skill);
            choice.PropertyChanged += (_, _) => OnPropertyChanged(nameof(AddSkillsText));
            Skills.Add(choice);
        }
        SkillSource = set.Origin?.Describe() ?? source.Value;
        OnPropertyChanged(nameof(AddSkillsText));
        OnPropertyChanged(nameof(SkillsFoundText));
        Step = AddStep.Skills;
    }

    [RelayCommand]
    private void SelectAllSkills(string? all)
    {
        foreach (var skill in Skills.Where(s => s.Enabled))
        {
            skill.Selected = all == "all";
        }
    }

    [RelayCommand]
    private void AddSelectedSkills()
    {
        if (_skillSet is null || _shell.Linker is not { } linker)
        {
            _shell.Notify(L.NoCatalog, true);
            return;
        }
        var chosen = Skills.Where(s => s.Selected && s.Enabled).Select(s => s.Skill).ToList();
        if (chosen.Count == 0)
        {
            return;
        }
        var backups = _shell.BackupFolder();
        var set = _skillSet;
        if (!_shell.Try(() =>
            {
                foreach (var skill in chosen)
                {
                    SkillImport.Install(skill, linker.Setup.SkillsDirectory, SkillScope, set.Origin, backups);
                }
            }))
        {
            return;
        }
        _shell.Refresh();
        _shell.ApplySkillLinks();
        _shell.Refresh();
        _shell.Notify(LA.SkillsAdded(chosen.Count));
        Start();
        _shell.ShowPage(_shell.Skills);
    }

    private CancellationToken Restart()
    {
        _lookup.Cancel();
        _lookup.Dispose();
        _lookup = new CancellationTokenSource();
        return _lookup.Token;
    }

    private static string Summary(McpServer s) => s.Transport == McpTransport.Stdio
        ? $"{s.Command} {string.Join(' ', s.Args)}"
        : $"{s.Transport.ToString().ToUpperInvariant()} {s.Url}";

    public void Dispose()
    {
        _lookup.Cancel();
        _lookup.Dispose();
        _skillSet?.Clean();
        _http.Dispose();
    }
}
