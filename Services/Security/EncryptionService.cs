using System.Security.Cryptography;
using System.Text;

namespace DevApi.Services.Security;

/// <summary>
/// Service for encrypting/decrypting sensitive data at rest
/// Uses AES-256-GCM for authenticated encryption
/// </summary>
public interface IEncryptionService
{
    string Encrypt(string plainText);
    string Decrypt(string cipherText);
    bool TryDecrypt(string cipherText, out string? plainText);
}

public class EncryptionService : IEncryptionService
{
    private readonly byte[] _key;
    private readonly ILogger<EncryptionService> _logger;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    public EncryptionService(IConfiguration configuration, ILogger<EncryptionService> logger)
    {
        _logger = logger;

        var keyString = configuration["Encryption:Key"];
        if (string.IsNullOrWhiteSpace(keyString) || keyString.Length < 32)
        {
            throw new InvalidOperationException(
                "Encryption key must be configured in appsettings.json and be at least 32 characters. " +
                "Set Encryption:Key in your configuration or environment variables.");
        }

        // Derive a 256-bit key from the configuration key using SHA256
        _key = SHA256.HashData(Encoding.UTF8.GetBytes(keyString));
    }

    /// <summary>
    /// Encrypts plaintext using AES-256-GCM
    /// Returns Base64-encoded string: nonce + ciphertext + tag
    /// </summary>
    public string Encrypt(string plainText)
    {
        if (string.IsNullOrEmpty(plainText))
            return string.Empty;

        try
        {
            var plainBytes = Encoding.UTF8.GetBytes(plainText);
            var nonce = new byte[NonceSize];
            RandomNumberGenerator.Fill(nonce);

            var cipherText = new byte[plainBytes.Length];
            var tag = new byte[TagSize];

            using var aes = new AesGcm(_key, TagSize);
            aes.Encrypt(nonce, plainBytes, cipherText, tag);

            // Combine nonce + ciphertext + tag
            var result = new byte[NonceSize + cipherText.Length + TagSize];
            Buffer.BlockCopy(nonce, 0, result, 0, NonceSize);
            Buffer.BlockCopy(cipherText, 0, result, NonceSize, cipherText.Length);
            Buffer.BlockCopy(tag, 0, result, NonceSize + cipherText.Length, TagSize);

            return Convert.ToBase64String(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Encryption failed");
            throw new CryptographicException("Encryption failed", ex);
        }
    }

    /// <summary>
    /// Decrypts AES-256-GCM encrypted text
    /// </summary>
    public string Decrypt(string cipherText)
    {
        if (string.IsNullOrEmpty(cipherText))
            return string.Empty;

        try
        {
            var combined = Convert.FromBase64String(cipherText);

            if (combined.Length < NonceSize + TagSize)
            {
                throw new CryptographicException("Invalid ciphertext format");
            }

            var nonce = new byte[NonceSize];
            var tag = new byte[TagSize];
            var cipherBytes = new byte[combined.Length - NonceSize - TagSize];

            Buffer.BlockCopy(combined, 0, nonce, 0, NonceSize);
            Buffer.BlockCopy(combined, NonceSize, cipherBytes, 0, cipherBytes.Length);
            Buffer.BlockCopy(combined, NonceSize + cipherBytes.Length, tag, 0, TagSize);

            var plainBytes = new byte[cipherBytes.Length];

            using var aes = new AesGcm(_key, TagSize);
            aes.Decrypt(nonce, cipherBytes, tag, plainBytes);

            return Encoding.UTF8.GetString(plainBytes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Decryption failed");
            throw new CryptographicException("Decryption failed - data may be corrupted or key mismatch", ex);
        }
    }

    /// <summary>
    /// Attempts to decrypt, returning false if decryption fails
    /// Useful for migrating unencrypted data
    /// </summary>
    public bool TryDecrypt(string cipherText, out string? plainText)
    {
        plainText = null;

        if (string.IsNullOrEmpty(cipherText))
        {
            plainText = string.Empty;
            return true;
        }

        try
        {
            // Check if it looks like Base64-encoded encrypted data
            if (!IsLikelyEncrypted(cipherText))
            {
                // Probably plain text - return as-is for migration
                plainText = cipherText;
                return true;
            }

            plainText = Decrypt(cipherText);
            return true;
        }
        catch
        {
            // Not encrypted or wrong key - return original for migration
            plainText = cipherText;
            return false;
        }
    }

    /// <summary>
    /// Checks if a string looks like it might be encrypted (Base64 of sufficient length)
    /// </summary>
    private static bool IsLikelyEncrypted(string text)
    {
        if (string.IsNullOrEmpty(text))
            return false;

        // Minimum encrypted length: nonce (12) + tag (16) + at least 1 byte = 29 bytes = ~40 Base64 chars
        if (text.Length < 40)
            return false;

        // Check if it's valid Base64
        try
        {
            var bytes = Convert.FromBase64String(text);
            return bytes.Length >= NonceSize + TagSize;
        }
        catch
        {
            return false;
        }
    }
}
