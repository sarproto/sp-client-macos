using System.Security.Cryptography;
using System.Text;
using Saturn.Core.Platform;
using Saturn.Core.Utils;

namespace Saturn.Platform.Mac;

/// <summary>Keychain persistence abstraction so unit tests can run without macOS Keychain access.</summary>
public interface IMacKeychainStore
{
    void SetPassword(string service, string account, string secret);
    string? GetPassword(string service, string account);
}

/// <summary>
/// macOS Keychain Services protector using AES-256-GCM envelope keys stored in Keychain
/// (with read compatibility for legacy <c>plain1:</c> entries).
/// </summary>
public sealed class MacSecretProtector : ISecretProtector
{
    public const string Prefix = "mac1:";
    public const string KeychainService = "org.saturn.ui.vault";
    public const string KeychainAccount = "master-key";

    private readonly IMacKeychainStore _keychain;
    private readonly Base64SecretProtector _legacy = new();
    private readonly object _keyLock = new();
    private byte[]? _cachedKey;

    public MacSecretProtector(IMacKeychainStore? keychain = null)
    {
        _keychain = keychain ?? new SecurityCliKeychainStore();
    }

    public string Protect(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        try
        {
            var key = GetOrCreateMasterKey();
            var plaintext = Encoding.UTF8.GetBytes(value);
            var nonce = RandomNumberGenerator.GetBytes(12);
            var tag = new byte[16];
            var ciphertext = new byte[plaintext.Length];
            using var aes = new AesGcm(key, 16);
            aes.Encrypt(nonce, plaintext, ciphertext, tag);

            var payload = new byte[nonce.Length + tag.Length + ciphertext.Length];
            nonce.CopyTo(payload, 0);
            tag.CopyTo(payload, 12);
            ciphertext.CopyTo(payload, 28);
            return Prefix + Convert.ToBase64String(payload);
        }
        catch (Exception ex)
        {
            AppLog.Warn("secrets", "macOS Keychain encryption failed; falling back to legacy encoding: " + ex.Message);
            return _legacy.Protect(value);
        }
    }

    public string Unprotect(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        if (value.StartsWith(Prefix, StringComparison.Ordinal))
        {
            try
            {
                var payload = Convert.FromBase64String(value[Prefix.Length..]);
                if (payload.Length < 28) return "";
                var nonce = payload.AsSpan(0, 12);
                var tag = payload.AsSpan(12, 16);
                var ciphertext = payload.AsSpan(28);
                var plaintext = new byte[ciphertext.Length];
                var key = GetOrCreateMasterKey();
                using var aes = new AesGcm(key, 16);
                aes.Decrypt(nonce, ciphertext, tag, plaintext);
                return Encoding.UTF8.GetString(plaintext);
            }
            catch (Exception ex)
            {
                AppLog.Warn("secrets", "macOS Keychain decryption failed: " + ex.Message);
                return "";
            }
        }
        if (value.StartsWith(Base64SecretProtector.Prefix, StringComparison.Ordinal))
            return _legacy.Unprotect(value);
        return "";
    }

    private byte[] GetOrCreateMasterKey()
    {
        lock (_keyLock)
        {
            if (_cachedKey != null) return _cachedKey;
            var existing = _keychain.GetPassword(KeychainService, KeychainAccount);
            if (!string.IsNullOrWhiteSpace(existing))
            {
                var decoded = Convert.FromBase64String(existing);
                if (decoded.Length == 32)
                {
                    _cachedKey = decoded;
                    return _cachedKey;
                }
            }
            var created = RandomNumberGenerator.GetBytes(32);
            _keychain.SetPassword(KeychainService, KeychainAccount, Convert.ToBase64String(created));
            _cachedKey = created;
            return _cachedKey;
        }
    }
}

/// <summary>Calls macOS <c>/usr/bin/security</c> to read/write generic passwords in the user login Keychain.</summary>
public sealed class SecurityCliKeychainStore : IMacKeychainStore
{
    public void SetPassword(string service, string account, string secret)
    {
        if (!OperatingSystem.IsMacOS())
            throw new PlatformNotSupportedException("macOS Keychain is only available on macOS.");
        static string Escape(string s) => s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "").Replace("\r", "");
        var command = $"add-generic-password -U -s \"{Escape(service)}\" -a \"{Escape(account)}\" -w \"{Escape(secret)}\"\n";
        var (code, _) = MacCommandRunner.RunWithInput("/usr/bin/security", ["-i"], command);
        if (code != 0)
            throw new InvalidOperationException($"/usr/bin/security failed to store Keychain item (exit code {code}).");
    }

    public string? GetPassword(string service, string account)
    {
        if (!OperatingSystem.IsMacOS()) return null;
        var (code, output) = MacCommandRunner.Run("/usr/bin/security",
            ["find-generic-password", "-s", service, "-a", account, "-w"]);
        return code == 0 ? output.Trim() : null;
    }
}
