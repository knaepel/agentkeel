using System.ComponentModel;
using System.Diagnostics;
using AgentKeel.Core.Environment;

namespace AgentKeel.Core.Vault;

/// <summary>
/// The machine's secret store, holding the unwrapped vault master key (base64) under the service
/// <see cref="Keychains.Service"/> and an account per catalog.
/// </summary>
public interface IKeychain
{
    /// <returns>The stored value, or null when there is none.</returns>
    /// <exception cref="KeychainUnavailableException">No keychain can be used on this machine.</exception>
    string? Read(string account);

    /// <exception cref="KeychainUnavailableException">No keychain can be used on this machine.</exception>
    void Store(string account, string secret);

    /// <exception cref="KeychainUnavailableException">No keychain can be used on this machine.</exception>
    void Remove(string account);
}

public static class Keychains
{
    public const string Service = "agentkeel";

    /// <summary>Base64 master key for headless machines; takes precedence over the keychain.</summary>
    public const string KeyVariable = "AGENTKEEL_VAULT_KEY";

    /// <summary>The platform keychain, with <see cref="KeyVariable"/> in front of it.</summary>
    public static IKeychain ForCurrentPlatform(HostEnvironment env)
    {
        IKeychain platform = OperatingSystem.IsWindows() ? new WindowsCredentialManager()
            : OperatingSystem.IsMacOS() ? new MacKeychain()
            : new SecretToolKeychain();
        return new EnvironmentKeychain(env, platform);
    }
}

/// <summary>Reads the key from <see cref="Keychains.KeyVariable"/> when set; everything else goes to the inner keychain.</summary>
public sealed class EnvironmentKeychain(HostEnvironment env, IKeychain inner) : IKeychain
{
    public bool HasVariable => env.Variable(Keychains.KeyVariable) is not null;

    public string? Read(string account) => env.Variable(Keychains.KeyVariable)?.Trim() ?? inner.Read(account);

    public void Store(string account, string secret) => inner.Store(account, secret);

    public void Remove(string account) => inner.Remove(account);
}

/// <summary>macOS login keychain through <c>security</c>. Writes go through <c>security -i</c> so the key never appears on a command line.</summary>
internal sealed class MacKeychain : IKeychain
{
    private const int NotFound = 44;

    public string? Read(string account)
    {
        var result = Tool.Run("security", ["find-generic-password", "-s", Keychains.Service, "-a", account, "-w"]);
        return result.ExitCode switch
        {
            0 => result.Output.Trim(),
            NotFound => null,
            _ => throw new KeychainUnavailableException($"security find-generic-password failed: {result.Error.Trim()}"),
        };
    }

    public void Store(string account, string secret)
    {
        // Account (hex) and secret (base64) contain no characters that need quoting.
        var command = $"add-generic-password -U -s {Keychains.Service} -a {account} -l \"AgentKeel vault\" -w {secret}\n";
        var result = Tool.Run("security", ["-i"], command);
        if (result.ExitCode != 0 || result.Error.Contains("error", StringComparison.OrdinalIgnoreCase))
        {
            throw new KeychainUnavailableException($"security add-generic-password failed: {result.Error.Trim()}");
        }
    }

    public void Remove(string account)
    {
        var result = Tool.Run("security", ["delete-generic-password", "-s", Keychains.Service, "-a", account]);
        if (result.ExitCode is not 0 and not NotFound)
        {
            throw new KeychainUnavailableException($"security delete-generic-password failed: {result.Error.Trim()}");
        }
    }
}

/// <summary>Secret Service (GNOME Keyring, KWallet) through <c>secret-tool</c>; the secret goes over stdin.</summary>
internal sealed class SecretToolKeychain : IKeychain
{
    public string? Read(string account)
    {
        var result = Tool.Run("secret-tool", ["lookup", "service", Keychains.Service, "account", account]);
        if (result.ExitCode == 0)
        {
            return result.Output.Trim();
        }
        if (result.Error.Trim().Length > 0)
        {
            throw new KeychainUnavailableException($"secret-tool lookup failed: {result.Error.Trim()}");
        }
        return null;
    }

    public void Store(string account, string secret)
    {
        var result = Tool.Run("secret-tool", ["store", "--label=AgentKeel vault", "service", Keychains.Service, "account", account], secret);
        if (result.ExitCode != 0)
        {
            throw new KeychainUnavailableException($"secret-tool store failed: {result.Error.Trim()}");
        }
    }

    public void Remove(string account)
    {
        var result = Tool.Run("secret-tool", ["clear", "service", Keychains.Service, "account", account]);
        if (result.ExitCode != 0 && result.Error.Trim().Length > 0)
        {
            throw new KeychainUnavailableException($"secret-tool clear failed: {result.Error.Trim()}");
        }
    }
}

internal static class Tool
{
    public sealed record Result(int ExitCode, string Output, string Error);

    public static Result Run(string file, IEnumerable<string> args, string? input = null)
    {
        var start = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        Process process;
        try
        {
            process = Process.Start(start) ?? throw new KeychainUnavailableException($"{file} could not be started.");
        }
        catch (Win32Exception)
        {
            throw new KeychainUnavailableException(
                $"No keychain available: '{file}' was not found.");
        }

        using (process)
        {
            var error = process.StandardError.ReadToEndAsync();
            var output = process.StandardOutput.ReadToEndAsync();
            if (input is not null)
            {
                process.StandardInput.Write(input);
            }
            process.StandardInput.Close();
            process.WaitForExit();
            return new Result(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
        }
    }
}
