using System.Text;
using AgentKeel.Core;
using AgentKeel.Core.Sync;
using AgentKeel.Core.Vault;

namespace AgentKeel.Cli;

/// <summary><c>keel vault …</c>: the encrypted secrets in the catalog.</summary>
internal static class VaultCommands
{
    private const string Usage = """
        Usage: keel vault <command>
          init                     create the vault and show the recovery code once
          unlock [--print-key]     cache the key in this machine's keychain (or print it for AGENTKEEL_VAULT_KEY)
          unlock --key-file        without a keychain: keep the key in a file only you can read
          lock                     remove the key from this machine
          status                   show whether the vault exists and is unlocked
          set <server> <NAME>      store a secret (read without echo, or from stdin)
          get <server> <NAME>      show a secret, masked unless --show
          delete <server> <NAME>   remove a secret
          list                     list the stored secrets
          migrate                  move plain-text secrets from the catalog into the vault
          passphrase               change the passphrase
        """;

    /// <summary>For import and adopt: the vault's sink when it is unlocked, otherwise null.</summary>
    public static SecretSink? SinkFor(KeelService service) =>
        VaultService.For(service) is { IsUnlocked: true } vault ? vault.Sink() : null;

    public static int Run(string[] args)
    {
        var rest = args.Skip(1).ToArray();
        return args.FirstOrDefault() switch
        {
            "init" => Init(),
            "unlock" => Unlock(rest),
            "lock" => Lock(),
            "status" => Status(),
            "set" when rest.Length == 2 => Set(rest[0], rest[1]),
            "get" when rest.Length is 2 or 3 => Get(rest[0], rest[1], rest.Contains("--show")),
            "delete" when rest.Length == 2 => Delete(rest[0], rest[1]),
            "list" => List(),
            "migrate" => Migrate(),
            "passphrase" => Passphrase(),
            _ => Help(),
        };
    }

    private static int Help()
    {
        Console.Error.WriteLine(Usage);
        return 2;
    }

    private static int Init()
    {
        var service = KeelService.Current();
        var vault = Require(service, mustExist: false);
        if (vault.Exists)
        {
            throw new InvalidOperationException($"A vault already exists in {vault.Directory}.");
        }
        var passphrase = ReadSecret("New passphrase: ");
        if (!Console.IsInputRedirected && ReadSecret("Repeat passphrase: ") != passphrase)
        {
            throw new InvalidOperationException("The passphrases do not match.");
        }

        var created = vault.CreateAndUnlock(passphrase);
        Console.WriteLine($"Vault created in {vault.Directory}.");
        Console.WriteLine();
        Console.WriteLine($"Recovery code: {created.RecoveryCode}");
        Console.WriteLine("Write it down and keep it safe. It is shown only now and unlocks the vault if you forget the passphrase.");
        Console.WriteLine();
        if (created.KeychainError is { } error)
        {
            ReportNoKeychain(error);
        }
        else
        {
            Console.WriteLine("Vault unlocked on this machine.");
        }
        return 0;
    }

    private static int Unlock(string[] args)
    {
        var vault = Require(KeelService.Current());
        var secret = ReadSecret("Passphrase or recovery code: ");
        if (args.Contains("--print-key"))
        {
            Console.WriteLine(vault.ExportKey(secret));
            Console.Error.WriteLine($"Set {Keychains.KeyVariable} to this value on machines without a keychain. Anyone with it can read the vault.");
            return 0;
        }
        if (args.Contains("--key-file"))
        {
            var path = vault.UnlockWithKeyFile(secret);
            Console.WriteLine($"Vault unlocked on this machine. The key is in {path}.");
            Console.Error.WriteLine("Any program running as you can read that file. 'keel vault lock' removes it.");
            return 0;
        }
        return TryCache(vault, secret) ? 0 : 1;
    }

    private static int Lock()
    {
        var vault = Require(KeelService.Current());
        vault.Lock();
        Console.WriteLine("Vault locked on this machine.");
        if (System.Environment.GetEnvironmentVariable(Keychains.KeyVariable) is { Length: > 0 })
        {
            Console.WriteLine($"Note: {Keychains.KeyVariable} is set, so the vault stays readable in this environment.");
        }
        return 0;
    }

    private static int Status()
    {
        var service = KeelService.Current();
        var vault = VaultService.For(service);
        if (vault is null || !vault.Exists)
        {
            Console.WriteLine("Vault: none (keel vault init)");
            return 0;
        }
        Console.WriteLine($"Vault:   {vault.Directory}");
        Console.WriteLine($"State:   {(vault.IsUnlocked ? "unlocked" : "locked (keel vault unlock)")}");
        if (System.Environment.GetEnvironmentVariable(Keychains.KeyVariable) is { Length: > 0 })
        {
            Console.WriteLine($"Key:     from {Keychains.KeyVariable}");
        }
        if (vault.KeyFilePath is { } keyFile)
        {
            Console.WriteLine($"Key:     in {keyFile}");
        }
        Console.WriteLine($"Secrets: {vault.List().Count}");
        return 0;
    }

    private static int Set(string server, string name)
    {
        var vault = Require(KeelService.Current());
        // A piped value may span lines (a private key); a typed one ends with Enter.
        var value = Console.IsInputRedirected ? Console.In.ReadToEnd().TrimEnd('\r', '\n') : ReadSecret($"Value for {server}/{name}: ");
        if (value.Length == 0)
        {
            throw new InvalidOperationException("The value is empty.");
        }
        var reference = vault.Set(server, name, value);
        Console.WriteLine(reference);
        Console.Error.WriteLine($"Use \"{reference}\" as the value in the catalog, then run 'keel sync'.");
        return 0;
    }

    private static int Get(string server, string name, bool show)
    {
        var value = Require(KeelService.Current()).Get(server, name);
        Console.WriteLine(show ? value : Mask(value));
        return 0;
    }

    private static int Delete(string server, string name)
    {
        if (!Require(KeelService.Current()).Delete(server, name))
        {
            throw new InvalidOperationException($"The vault has no secret {VaultService.Reference(server, name)}.");
        }
        Console.WriteLine($"Deleted {VaultService.Reference(server, name)}.");
        return 0;
    }

    private static int List()
    {
        foreach (var reference in Require(KeelService.Current()).List())
        {
            Console.WriteLine(reference);
        }
        return 0;
    }

    /// <summary>Moves every plain-text secret of every catalog server into the vault and saves the server file.</summary>
    private static int Migrate()
    {
        var service = KeelService.Current();
        var vault = Require(service);
        if (!vault.IsUnlocked)
        {
            throw new InvalidOperationException("The vault is locked. Run 'keel vault unlock' first.");
        }

        var store = service.Catalog!;
        var catalog = store.Load();
        var moved = 0;
        foreach (var entry in catalog.Servers)
        {
            var server = Importer.MoveSecrets(entry.Server, vault.Sink());
            var count = server.Env.Count(p => p.Value != entry.Server.Env[p.Key])
                + server.Headers.Count(p => p.Value != entry.Server.Headers[p.Key])
                + server.Args.Where((a, i) => a != entry.Server.Args[i]).Count();
            if (count == 0)
            {
                continue;
            }
            store.Save(entry with { Server = server });
            moved += count;
            Console.WriteLine($"{entry.Name}: {count} secret{(count == 1 ? string.Empty : "s")} moved into the vault");
        }
        foreach (var error in catalog.Errors)
        {
            Console.Error.WriteLine($"catalog: {error}");
        }
        Console.WriteLine(moved == 0 ? "No plain-text secrets found." : "Run 'keel sync' to start these servers through keel-run.");
        return 0;
    }

    private static int Passphrase()
    {
        var vault = Require(KeelService.Current());
        var current = ReadSecret("Current passphrase or recovery code: ");
        var next = ReadSecret("New passphrase: ");
        if (!Console.IsInputRedirected && ReadSecret("Repeat new passphrase: ") != next)
        {
            throw new InvalidOperationException("The passphrases do not match.");
        }
        vault.ChangePassphrase(current, next);
        Console.WriteLine("Passphrase changed. The recovery code stays valid.");
        return 0;
    }

    private static bool TryCache(VaultService vault, string secret)
    {
        try
        {
            vault.Unlock(secret);
            Console.WriteLine("Vault unlocked on this machine.");
            return true;
        }
        catch (KeychainUnavailableException e)
        {
            ReportNoKeychain(e.Message);
            return false;
        }
    }

    private static void ReportNoKeychain(string error)
    {
        Console.Error.WriteLine(error);
        Console.Error.WriteLine($"Without a keychain, run 'keel vault unlock --key-file' to keep the key in a file only you can read,");
        Console.Error.WriteLine($"or 'keel vault unlock --print-key' and set {Keychains.KeyVariable}.");
    }

    private static VaultService Require(KeelService service, bool mustExist = true)
    {
        var vault = VaultService.For(service) ?? throw new InvalidOperationException("No catalog configured. Run 'keel init <folder>' first.");
        if (mustExist && !vault.Exists)
        {
            throw new InvalidOperationException("No vault yet. Run 'keel vault init' first.");
        }
        return vault;
    }

    private static string Mask(string value) =>
        value.Length > 12 ? "•••" + value[^4..] : "•••";

    /// <summary>Reads a line without echo from the terminal, or plainly from redirected stdin.</summary>
    internal static string ReadSecret(string prompt)
    {
        if (Console.IsInputRedirected)
        {
            return Console.In.ReadLine() ?? string.Empty;
        }

        Console.Error.Write(prompt);
        var value = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                break;
            }
            if (key.Key == ConsoleKey.Backspace)
            {
                if (value.Length > 0)
                {
                    value.Length--;
                }
            }
            else if (!char.IsControl(key.KeyChar))
            {
                value.Append(key.KeyChar);
            }
        }
        Console.Error.WriteLine();
        return value.ToString();
    }
}
