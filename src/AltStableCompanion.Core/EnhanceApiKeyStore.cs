using System.Security.Cryptography;
using System.Text;

namespace AltStableCompanion.Core;

internal static class EnhanceApiKeyStore
{
    private const string FileName = "enhance-api-key.bin";
    private static readonly byte[] Entropy = "AltStableCompanion/EnhanceApiKey/1"u8.ToArray();

    public static string? Load(string dataDir)
    {
        var path = Path.Combine(dataDir, FileName);
        try
        {
            if (!File.Exists(path)) return null;
            var plain = OperatingSystem.IsLinux()
                ? ApiClientFile.LinuxUnprotect(File.ReadAllBytes(path), Entropy, dataDir)
                : OperatingSystem.IsWindows()
                    ? ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy, DataProtectionScope.CurrentUser)
                    : null;
            return plain is null ? null : Encoding.UTF8.GetString(plain) is { Length: > 0 } key ? key : null;
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static void Save(string dataDir, string key)
    {
        if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("An API key is required.", nameof(key));
        Directory.CreateDirectory(dataDir);
        var path = Path.Combine(dataDir, FileName);
        var plain = Encoding.UTF8.GetBytes(key.Trim());
        var encrypted = OperatingSystem.IsLinux()
            ? ApiClientFile.LinuxProtect(plain, Entropy, dataDir)
            : OperatingSystem.IsWindows()
                ? ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser)
                : throw new PlatformNotSupportedException("API keys can only be stored on Windows and Linux.");
        File.WriteAllBytes(path + ".tmp", encrypted);
        File.Move(path + ".tmp", path, overwrite: true);
    }

    public static void Remove(string dataDir)
    {
        try { File.Delete(Path.Combine(dataDir, FileName)); }
        catch (DirectoryNotFoundException) { }
    }
}
