using System.Collections.ObjectModel;
using System.Globalization;
using AgentKeel.Core.Catalog;
using AgentKeel.Core.Mcp;
using AgentKeel.Core.Vault;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

/// <summary>One environment variable or header. A secret is stored in the vault; its value is never shown again.</summary>
public sealed partial class KeyValueRow : ObservableObject
{
    [ObservableProperty] private string _key = string.Empty;
    [ObservableProperty] private string _value = string.Empty;
    [ObservableProperty] private bool _isSecret;
    [ObservableProperty] private bool _reveal;

    /// <summary>The vault reference the value already lives under, if any.</summary>
    public string? VaultReference { get; init; }

    public string Placeholder => VaultReference is null ? string.Empty : L.InVaultPlaceholder;

    public char Mask => IsSecret && !Reveal ? '•' : '\0';

    partial void OnIsSecretChanged(bool value) => OnPropertyChanged(nameof(Mask));

    partial void OnRevealChanged(bool value) => OnPropertyChanged(nameof(Mask));
}

/// <summary>The form of one catalog server. <see cref="Build"/> turns it into a catalog entry, storing new secrets in the vault.</summary>
public sealed partial class ServerEditorViewModel : ObservableObject
{
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _scope = CatalogServer.GlobalScope;
    [ObservableProperty] private int _typeIndex;
    [ObservableProperty] private string _command = string.Empty;
    [ObservableProperty] private string _args = string.Empty;
    [ObservableProperty] private string _url = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private bool _enabled = true;
    [ObservableProperty] private int _signInIndex;
    [ObservableProperty] private string _oAuthClientId = string.Empty;
    [ObservableProperty] private string _oAuthCallbackPort = string.Empty;
    [ObservableProperty] private string _scopeHint = string.Empty;
    [ObservableProperty] private bool _showValues;

    public static IReadOnlyList<string> Types { get; } = [L.TypeStdio, L.TypeHttp, L.TypeSse];

    public static IReadOnlyList<string> SignIns { get; } = [L.SignInNone, L.SignInOAuth];

    public ObservableCollection<KeyValueRow> Env { get; } = [];

    public ObservableCollection<KeyValueRow> Headers { get; } = [];

    public ObservableCollection<string> Scopes { get; } = [];

    /// <summary>The entry as loaded; null for a new server or one that is only in agents.</summary>
    public CatalogServer? Original { get; private set; }

    /// <summary>Include list of the entry; kept as is, agents are switched in the Agents tab.</summary>
    private IReadOnlyList<string> _include = [];
    private IReadOnlyList<string> _exclude = [];

    public bool IsStdio => TypeIndex == 0;

    public bool IsRemote => TypeIndex != 0;

    public bool UsesOAuth => SignInIndex == 1;

    public Func<string, string?>? FolderOfScope { get; set; }

    partial void OnTypeIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsStdio));
        OnPropertyChanged(nameof(IsRemote));
    }

    partial void OnSignInIndexChanged(int value) => OnPropertyChanged(nameof(UsesOAuth));

    partial void OnScopeChanged(string value) => ScopeHint = L.MoveHint(value, FolderOfScope?.Invoke(value));

    partial void OnShowValuesChanged(bool value)
    {
        foreach (var row in Env.Concat(Headers))
        {
            row.Reveal = value;
        }
    }

    public void Load(CatalogServer? entry, McpServer? reference, IEnumerable<string> scopes, string? scope = null)
    {
        Original = entry;
        var server = entry?.Server ?? reference ?? new McpServer { Name = string.Empty };
        Scopes.Clear();
        foreach (var s in scopes)
        {
            Scopes.Add(s);
        }
        Name = server.Name;
        Scope = entry?.Scope ?? scope ?? CatalogServer.GlobalScope;
        ScopeHint = L.MoveHint(Scope, FolderOfScope?.Invoke(Scope));
        if (!Scopes.Contains(Scope))
        {
            Scopes.Add(Scope);
        }
        TypeIndex = server.Transport switch { McpTransport.Http => 1, McpTransport.Sse => 2, _ => 0 };
        Command = server.Command ?? string.Empty;
        Args = string.Join('\n', server.Args);
        Url = server.Url ?? string.Empty;
        Description = entry?.Description ?? string.Empty;
        Enabled = server.Enabled;
        SignInIndex = server.UsesOAuth ? 1 : 0;
        OAuthClientId = server.OAuthClient?.ClientId ?? string.Empty;
        OAuthCallbackPort = server.OAuthClient?.CallbackPort?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        _include = entry?.Include ?? [];
        _exclude = entry?.Exclude ?? [];
        ShowValues = false;
        Fill(Env, server.Env);
        Fill(Headers, server.Headers);
    }

    /// <summary>A new server of the chosen kind.</summary>
    public void LoadBlank(bool remote, IEnumerable<string> scopes)
    {
        Load(null, null, scopes);
        TypeIndex = remote ? 1 : 0;
    }

    private static void Fill(ObservableCollection<KeyValueRow> rows, IReadOnlyDictionary<string, string> values)
    {
        rows.Clear();
        foreach (var (key, value) in values.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var isReference = value.StartsWith(Core.Mcp.Secrets.VaultPrefix, StringComparison.Ordinal);
            rows.Add(new KeyValueRow
            {
                Key = key,
                Value = isReference ? string.Empty : value,
                VaultReference = isReference ? value : null,
                IsSecret = isReference || Core.Mcp.Secrets.LooksSecret(key, value),
            });
        }
    }

    [RelayCommand]
    private void AddEnv() => Env.Add(new KeyValueRow());

    [RelayCommand]
    private void AddHeader() => Headers.Add(new KeyValueRow());

    [RelayCommand]
    private void AddTokenHeader() => Headers.Add(new KeyValueRow { Key = "Authorization", Value = "Bearer ", IsSecret = true, Reveal = true });

    [RelayCommand]
    private void RemoveRow(KeyValueRow row)
    {
        Env.Remove(row);
        Headers.Remove(row);
    }

    /// <summary>Null when the form can be saved, otherwise why not.</summary>
    public string? Validate()
    {
        var name = Name.Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return L.NameInvalid;
        }
        if (IsRemote && UsesOAuth && OAuthCallbackPort.Trim().Length > 0 && (OAuthClientId.Trim().Length == 0 || ParsePort() is null))
        {
            return L.PortInvalid;
        }
        return null;
    }

    /// <summary>The catalog entry. Secret values typed in are stored in <paramref name="vault"/> first.</summary>
    public CatalogServer Build(VaultService? vault)
    {
        var name = Name.Trim();
        var transport = TypeIndex switch { 1 => McpTransport.Http, 2 => McpTransport.Sse, _ => McpTransport.Stdio };
        var stdio = transport == McpTransport.Stdio;
        return new CatalogServer
        {
            Scope = string.IsNullOrWhiteSpace(Scope) ? CatalogServer.GlobalScope : Scope.Trim(),
            Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
            Include = _include,
            Exclude = _exclude,
            Server = new McpServer
            {
                Name = name,
                Transport = transport,
                Command = stdio ? Command.Trim() : null,
                Args = stdio ? Args.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) : [],
                Env = stdio ? Values(Env, name, vault, k => k) : new Dictionary<string, string>(),
                Url = stdio ? null : Url.Trim(),
                Headers = stdio ? new Dictionary<string, string>() : Values(Headers, name, vault, k => "HEADER_" + k.ToUpperInvariant().Replace('-', '_')),
                Enabled = Enabled,
                UsesOAuth = !stdio && UsesOAuth,
                OAuthClient = !stdio && UsesOAuth && OAuthClientId.Trim().Length > 0 ? new OAuthClient(OAuthClientId.Trim(), ParsePort()) : null,
            },
        };
    }

    /// <summary>True when a secret value was typed in that needs the vault.</summary>
    public bool NeedsVault => Env.Concat(Headers).Any(r => r.IsSecret && r.Value.Length > 0);

    private static Dictionary<string, string> Values(IEnumerable<KeyValueRow> rows, string server, VaultService? vault, Func<string, string> secretName)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in rows.Where(r => r.Key.Trim().Length > 0))
        {
            var key = row.Key.Trim();
            if (row.Value.Length == 0 && row.VaultReference is { } reference)
            {
                result[key] = reference;
            }
            else if (row.IsSecret && vault is not null && row.Value.Length > 0)
            {
                result[key] = vault.Set(server, SafeName(secretName(key)), row.Value);
            }
            else
            {
                result[key] = row.Value;
            }
        }
        return result;
    }

    private static string SafeName(string name) => new(name.Select(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.' ? c : '_').ToArray());

    private int? ParsePort() =>
        int.TryParse(OAuthCallbackPort.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port is > 0 and <= ushort.MaxValue
            ? port
            : null;
}
