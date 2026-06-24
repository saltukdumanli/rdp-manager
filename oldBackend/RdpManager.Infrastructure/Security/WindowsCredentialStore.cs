using System.Runtime.InteropServices;
using System.Text;
using RdpManager.Core.Interfaces;

namespace RdpManager.Infrastructure.Security;

public sealed class WindowsCredentialStore : ICredentialStore
{
    private const int CredTypeGeneric = 1;
    private const int CredPersistLocalMachine = 2;

    public Task SavePasswordAsync(string key, string username, string password, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        cancellationToken.ThrowIfCancellationRequested();

        var passwordBytes = Encoding.Unicode.GetBytes(password);
        var passwordHandle = GCHandle.Alloc(passwordBytes, GCHandleType.Pinned);
        try
        {
            var credential = new NativeCredential
            {
                Type = CredTypeGeneric,
                TargetName = ServiceName(key),
                CredentialBlobSize = (uint)passwordBytes.Length,
                CredentialBlob = passwordHandle.AddrOfPinnedObject(),
                Persist = CredPersistLocalMachine,
                UserName = username
            };

            if (!CredWriteW(ref credential, 0))
            {
                throw new InvalidOperationException($"Windows Credential Manager save failed: {Marshal.GetLastWin32Error()}");
            }
        }
        finally
        {
            passwordHandle.Free();
        }

        return Task.CompletedTask;
    }

    public Task<string?> GetPasswordAsync(string key, string username, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        cancellationToken.ThrowIfCancellationRequested();

        if (!CredReadW(ServiceName(key), CredTypeGeneric, 0, out var credentialPointer))
        {
            return Task.FromResult<string?>(null);
        }

        try
        {
            var credential = Marshal.PtrToStructure<NativeCredential>(credentialPointer);
            if (!string.Equals(credential.UserName, username, StringComparison.OrdinalIgnoreCase))
            {
                return Task.FromResult<string?>(null);
            }

            var password = credential.CredentialBlob == IntPtr.Zero || credential.CredentialBlobSize == 0
                ? string.Empty
                : Marshal.PtrToStringUni(credential.CredentialBlob, checked((int)credential.CredentialBlobSize / 2));
            return Task.FromResult<string?>(password);
        }
        finally
        {
            CredFree(credentialPointer);
        }
    }

    public Task DeletePasswordAsync(string key, string username, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentException.ThrowIfNullOrWhiteSpace(username);
        cancellationToken.ThrowIfCancellationRequested();

        CredDeleteW(ServiceName(key), CredTypeGeneric, 0);
        return Task.CompletedTask;
    }

    private static string ServiceName(string key) => $"RdpManager:{key}";

    [DllImport("Advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWriteW(ref NativeCredential userCredential, uint flags);

    [DllImport("Advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string targetName, int type, uint reservedFlag, out IntPtr credential);

    [DllImport("Advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDeleteW(string targetName, int type, uint flags);

    [DllImport("Advapi32.dll", SetLastError = true)]
    private static extern void CredFree(IntPtr buffer);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NativeCredential
    {
        public uint Flags;
        public int Type;
        public string TargetName;
        public string? Comment;
        public long LastWritten;
        public uint CredentialBlobSize;
        public IntPtr CredentialBlob;
        public uint Persist;
        public uint AttributeCount;
        public IntPtr Attributes;
        public string? TargetAlias;
        public string UserName;
    }
}
