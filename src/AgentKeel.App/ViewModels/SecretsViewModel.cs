using System.Collections.ObjectModel;
using AgentKeel.Core.Sync;
using AgentKeel.Core.Vault;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AgentKeel.App.ViewModels;

/// <summary>One secret: stored in the vault, used by servers, or used but missing.</summary>
public sealed record SecretRow(string Reference, string Server, string Name, string UsedBy, bool Stored)
{
    public bool Missing => !Stored;
}

/// <summary>Secrets: the vault's state and every stored or referenced secret, with set, replace and delete.</summary>
public sealed partial class SecretsViewModel(MainWindowViewModel shell) : ObservableObject, IPage
{
    [ObservableProperty] private bool _exists;
    [ObservableProperty] private bool _unlocked;
    [ObservableProperty] private string _state = string.Empty;
    [ObservableProperty] private int _plainCount;

    public ObservableCollection<SecretRow> Rows { get; } = [];

    public bool IsLocked => Exists && !Unlocked;

    public bool HasPlain => PlainCount > 0 && Unlocked;

    partial void OnExistsChanged(bool value) => OnPropertyChanged(nameof(IsLocked));

    partial void OnUnlockedChanged(bool value)
    {
        OnPropertyChanged(nameof(IsLocked));
        OnPropertyChanged(nameof(HasPlain));
    }

    partial void OnPlainCountChanged(int value) => OnPropertyChanged(nameof(HasPlain));

    private VaultService? Vault => shell.Vault;

    public void Refresh()
    {
        Rows.Clear();
        var vault = Vault;
        Exists = vault?.Exists ?? false;
        Unlocked = vault is { Exists: true } && SafeUnlocked(vault);
        State = vault is null ? L.NoCatalog : !Exists ? L.VaultNone : Unlocked ? L.VaultUnlocked : L.VaultLocked;
        PlainCount = SecretUsage.Plain(shell.Catalog.Servers).Select(p => p.Server).Distinct().Count();
        if (vault is not { Exists: true })
        {
            return;
        }
        var uses = SecretUsage.Uses(shell.Catalog.Servers);
        var stored = vault.List();
        foreach (var reference in stored.Union(uses.Select(u => u.Reference)).Order(StringComparer.Ordinal))
        {
            if (!VaultService.TryParseReference(reference, out var server, out var name))
            {
                continue;
            }
            var users = uses.Where(u => u.Reference == reference).Select(u => $"{u.Server} ({L.Field(u.Field, u.Key)})").ToList();
            Rows.Add(new SecretRow(reference, server, name, users.Count == 0 ? L.NotUsed : string.Join(", ", users), stored.Contains(reference)));
        }
    }

    private static bool SafeUnlocked(VaultService vault)
    {
        try
        {
            return vault.IsUnlocked;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    [RelayCommand]
    public void AskCreate()
    {
        if (Vault is not { } vault)
        {
            return;
        }
        shell.Ask(new DialogViewModel
        {
            Title = L.CreateVault.TrimEnd('…'),
            Message = L.SecretsIntro,
            Fields = [new DialogField(L.NewPassphrase, secret: true), new DialogField(L.RepeatPassphrase, secret: true)],
            ConfirmText = L.CreateVault.TrimEnd('…'),
            OnConfirm = d =>
            {
                if (d[0] != d[1])
                {
                    return L.PassphrasesDiffer;
                }
                var passphrase = d[0];
                var created = vault.CreateAndUnlock(passphrase);
                shell.Refresh();
                shell.Ask(new DialogViewModel
                {
                    Title = L.RecoveryTitle,
                    Message = created.KeychainError is null ? L.RecoveryText : L.RecoveryTextLocked,
                    Code = created.RecoveryCode,
                    ConfirmText = L.RecoveryDone,
                    CancelText = null,
                    OnConfirm = _ =>
                    {
                        if (created.KeychainError is { } error)
                        {
                            AskKeyFile(vault, passphrase, error);
                        }
                        return null;
                    },
                });
                return null;
            },
        });
    }

    [RelayCommand]
    public void AskUnlock()
    {
        if (Vault is not { } vault)
        {
            return;
        }
        shell.Ask(new DialogViewModel
        {
            Title = L.Unlock.TrimEnd('…'),
            Fields = [new DialogField(L.PassphraseOrCode, secret: true)],
            ConfirmText = L.Unlock.TrimEnd('…'),
            OnConfirm = d =>
            {
                try
                {
                    vault.Unlock(d[0]);
                }
                catch (KeychainUnavailableException e)
                {
                    AskKeyFile(vault, d[0], e.Message);
                    return null;
                }
                shell.Notify(L.Unlocked);
                shell.Refresh();
                return null;
            },
        });
    }

    /// <summary>
    /// A machine without a keychain: the key can live in a file only the user can read. That is the
    /// user's call, so it is asked and never done silently.
    /// </summary>
    private void AskKeyFile(VaultService vault, string passphrase, string keychainError) => shell.Ask(new DialogViewModel
    {
        Title = L.KeyFileTitle,
        Message = L.KeyFileText(keychainError),
        ConfirmText = L.KeyFileConfirm,
        OnConfirm = _ =>
        {
            vault.UnlockWithKeyFile(passphrase);
            shell.Notify(L.UnlockedKeyFile);
            shell.Refresh();
            return null;
        },
    });

    [RelayCommand]
    private void Lock()
    {
        if (Vault is { } vault && shell.Try(vault.Lock))
        {
            shell.Notify(L.Locked);
            shell.Refresh();
        }
    }

    [RelayCommand]
    private void AskChangePassphrase()
    {
        if (Vault is not { } vault)
        {
            return;
        }
        shell.Ask(new DialogViewModel
        {
            Title = L.ChangePassphrase.TrimEnd('…'),
            Fields =
            [
                new DialogField(L.PassphraseOrCode, secret: true),
                new DialogField(L.NewPassphrase, secret: true),
                new DialogField(L.RepeatPassphrase, secret: true),
            ],
            ConfirmText = L.Save,
            OnConfirm = d =>
            {
                if (d[1] != d[2])
                {
                    return L.PassphrasesDiffer;
                }
                vault.ChangePassphrase(d[0], d[1]);
                shell.Notify(L.PassphraseChanged);
                return null;
            },
        });
    }

    [RelayCommand]
    private void AskSet(SecretRow row)
    {
        if (Vault is not { } vault)
        {
            return;
        }
        shell.Ask(new DialogViewModel
        {
            Title = row.Reference,
            Message = row.UsedBy,
            Fields = [new DialogField(L.NewValue, secret: true)],
            ConfirmText = L.Save,
            OnConfirm = d =>
            {
                vault.Set(row.Server, row.Name, d[0]);
                shell.Notify(L.SecretSaved(row.Reference));
                shell.Refresh();
                return null;
            },
        });
    }

    [RelayCommand]
    private void AskDelete(SecretRow row)
    {
        if (Vault is not { } vault)
        {
            return;
        }
        var users = row.UsedBy == L.NotUsed ? string.Empty : row.UsedBy;
        shell.Ask(new DialogViewModel
        {
            Title = L.SecretDeleteTitle(row.Reference),
            Message = L.SecretDeleteText(users),
            ConfirmText = L.Delete.TrimEnd('…'),
            IsDanger = true,
            OnConfirm = _ =>
            {
                vault.Delete(row.Server, row.Name);
                shell.Notify(L.SecretDeleted(row.Reference));
                shell.Refresh();
                return null;
            },
        });
    }

    /// <summary>Moves secret-looking values from every catalog file into the vault.</summary>
    [RelayCommand]
    public void Migrate()
    {
        if (Vault is not { } vault || shell.Service.Catalog is not { } store)
        {
            return;
        }
        shell.Try(() =>
        {
            var moved = 0;
            foreach (var entry in store.Load().Servers)
            {
                var server = Importer.MoveSecrets(entry.Server, vault.Sink());
                if (server.DefinitionKey() != entry.Server.DefinitionKey())
                {
                    store.Save(entry with { Server = server });
                    moved++;
                }
            }
            shell.Notify(L.Moved(moved));
        });
        shell.Refresh();
    }
}
