using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using QuickMinecraftDownloader.Data;

namespace QuickMinecraftDownloader.Services;

/// <summary>Stores the user-overridable CurseForge API key using Windows DPAPI.</summary>
public static class CurseForgeApiKeyStore
{
    // Supplied by the application owner as the initial default; users can replace it from Settings.
    private const string DefaultApiKey = "$2a$10$o8pygPrhvKBHuuh5imL2W.LCNFhB15zBYAExXx/TqTx/Zp5px2lxu";
    private const int CryptProtectUiForbidden = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    private struct DataBlob
    {
        public int Length;
        public IntPtr Data;
    }

    [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptProtectData(ref DataBlob input, string description,
        IntPtr optionalEntropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [DllImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CryptUnprotectData(ref DataBlob input, out IntPtr description,
        IntPtr optionalEntropy, IntPtr reserved, IntPtr prompt, int flags, out DataBlob output);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr memory);

    public static string Load()
    {
        string path = AppPaths.CurseForgeApiKeyFile;
        if (!File.Exists(path)) return DefaultApiKey;
        byte[] encrypted = File.ReadAllBytes(path);
        byte[] plain = Unprotect(encrypted);
        try
        {
            if (plain.Length == 1 && plain[0] == 0) return "";
            return Encoding.UTF8.GetString(plain);
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public static void Save(string apiKey)
    {
        ArgumentNullException.ThrowIfNull(apiKey);
        byte[] plain = Encoding.UTF8.GetBytes(apiKey.Trim());
        if (plain.Length == 0) plain = [0];
        byte[] encrypted;
        try { encrypted = Protect(plain); }
        finally { CryptographicOperations.ZeroMemory(plain); }
        AppPaths.EnsureRoot();
        string target = AppPaths.CurseForgeApiKeyFile;
        string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllBytes(temp, encrypted);
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(encrypted);
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static byte[] Protect(byte[] plain)
    {
        DataBlob input = CreateBlob(plain);
        try
        {
            if (!CryptProtectData(ref input, "QuickMinecraftDownloader CurseForge API key",
                    IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, CryptProtectUiForbidden, out DataBlob output))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法使用 Windows DPAPI 加密 CurseForge API 密钥。");
            try
            {
                byte[] encrypted = new byte[output.Length];
                Marshal.Copy(output.Data, encrypted, 0, output.Length);
                return encrypted;
            }
            finally { if (output.Data != IntPtr.Zero) LocalFree(output.Data); }
        }
        finally { FreeBlob(ref input, clear: true); }
    }

    private static byte[] Unprotect(byte[] encrypted)
    {
        DataBlob input = CreateBlob(encrypted);
        IntPtr description = IntPtr.Zero;
        try
        {
            if (!CryptUnprotectData(ref input, out description, IntPtr.Zero, IntPtr.Zero,
                    IntPtr.Zero, CryptProtectUiForbidden, out DataBlob output))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "无法解密 CurseForge API 密钥；请通过设置页重新输入。");
            try
            {
                byte[] plain = new byte[output.Length];
                Marshal.Copy(output.Data, plain, 0, output.Length);
                return plain;
            }
            finally { if (output.Data != IntPtr.Zero) LocalFree(output.Data); }
        }
        finally
        {
            if (description != IntPtr.Zero) LocalFree(description);
            FreeBlob(ref input, clear: true);
            CryptographicOperations.ZeroMemory(encrypted);
        }
    }

    private static DataBlob CreateBlob(byte[] bytes)
    {
        IntPtr memory = Marshal.AllocHGlobal(Math.Max(1, bytes.Length));
        if (bytes.Length > 0) Marshal.Copy(bytes, 0, memory, bytes.Length);
        return new DataBlob { Length = bytes.Length, Data = memory };
    }

    private static void FreeBlob(ref DataBlob blob, bool clear)
    {
        if (blob.Data == IntPtr.Zero) return;
        if (clear && blob.Length > 0)
        {
            byte[] zeros = new byte[blob.Length];
            Marshal.Copy(zeros, 0, blob.Data, zeros.Length);
        }
        Marshal.FreeHGlobal(blob.Data);
        blob = default;
    }
}
