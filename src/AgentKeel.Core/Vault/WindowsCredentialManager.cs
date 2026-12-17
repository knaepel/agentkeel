using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace AgentKeel.Core.Vault;

/// <summary>Windows Credential Manager, one generic credential per catalog.</summary>
[SupportedOSPlatform("windows")]
internal sealed partial class WindowsCredentialManager : IKeychain
{
    private const uint GenericCredential = 1;
    private const uint PersistLocalMachine = 2;
    private const int ErrorNotFound = 1168;

    public unsafe string? Read(string account)
    {
        if (!CredRead(Target(account), GenericCredential, 0, out var pointer))
        {
            var error = Marshal.GetLastPInvokeError();
            return error == ErrorNotFound ? null : throw Failure("CredRead", error);
        }

        try
        {
            var credential = *(Credential*)pointer;
            var blob = new byte[credential.CredentialBlobSize];
            Marshal.Copy(credential.CredentialBlob, blob, 0, blob.Length);
            return Encoding.UTF8.GetString(blob);
        }
        finally
        {
            CredFree(pointer);
        }
    }

    public void Store(string account, string secret)
    {
        var blob = Encoding.UTF8.GetBytes(secret);
        var target = Marshal.StringToHGlobalUni(Target(account));
        var user = Marshal.StringToHGlobalUni(account);
        var data = Marshal.AllocHGlobal(blob.Length);
        try
        {
            Marshal.Copy(blob, 0, data, blob.Length);
            var credential = new Credential
            {
                Type = GenericCredential,
                TargetName = target,
                CredentialBlobSize = (uint)blob.Length,
                CredentialBlob = data,
                Persist = PersistLocalMachine,
                UserName = user,
            };
            if (!CredWrite(credential, 0))
            {
                throw Failure("CredWrite", Marshal.GetLastPInvokeError());
            }
        }
        finally
        {
            Marshal.Copy(new byte[blob.Length], 0, data, blob.Length);
            Marshal.FreeHGlobal(data);
            Marshal.FreeHGlobal(target);
            Marshal.FreeHGlobal(user);
        }
    }

    public void Remove(string account)
    {
        if (!CredDelete(Target(account), GenericCredential, 0))
        {
            var error = Marshal.GetLastPInvokeError();
            if (error != ErrorNotFound)
            {
                throw Failure("CredDelete", error);
            }
        }
    }

    private static string Target(string account) => $"{Keychains.Service}:{account}";

    private static KeychainUnavailableException Failure(string call, int error) =>
        new($"Windows Credential Manager: {call} failed with error {error}.");

    [StructLayout(LayoutKind.Sequential)]
    private struct Credential
    {
        public uint Flags;
        public uint Type;
        public IntPtr TargetName;
        public IntPtr Comment;
        public uint LastWrittenLow;
        public uint LastWrittenHigh;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public IntPtr TargetAlias;
        public IntPtr UserName;
    }

    [LibraryImport("advapi32.dll", EntryPoint = "CredWriteW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredWrite(in Credential credential, uint flags);

    [LibraryImport("advapi32.dll", EntryPoint = "CredReadW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredRead(string target, uint type, uint flags, out IntPtr credential);

    [LibraryImport("advapi32.dll", EntryPoint = "CredDeleteW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CredDelete(string target, uint type, uint flags);

    [LibraryImport("advapi32.dll", EntryPoint = "CredFree")]
    private static partial void CredFree(IntPtr buffer);
}
