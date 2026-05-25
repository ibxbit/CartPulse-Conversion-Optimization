using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;

namespace CartPulse.Api.Security;

public interface IFieldEncryptor
{
    string EncryptToBase64(string plaintext);
    string DecryptFromBase64(string ciphertextBase64);
}

public sealed class FieldEncryptor : IFieldEncryptor
{
    private const int KeySize = 32;
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly byte[] _key;

    public FieldEncryptor(IConfiguration configuration)
    {
        var raw = configuration["Encryption:Key"]
            ?? throw new InvalidOperationException("Encryption:Key is not configured.");

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(raw);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException("Encryption:Key must be a valid base64 string.", ex);
        }

        if (decoded.Length != KeySize)
        {
            throw new InvalidOperationException(
                $"Encryption:Key must decode to exactly {KeySize} bytes (current: {decoded.Length}).");
        }

        _key = decoded;
    }

    public string EncryptToBase64(string plaintext)
    {
        if (plaintext is null) throw new ArgumentNullException(nameof(plaintext));

        var pt = Encoding.UTF8.GetBytes(plaintext);
        var nonce = new byte[NonceSize];
        RandomNumberGenerator.Fill(nonce);

        var ciphertext = new byte[pt.Length];
        var tag = new byte[TagSize];

        using var aes = new AesGcm(_key, TagSize);
        aes.Encrypt(nonce, pt, ciphertext, tag);

        var payload = new byte[NonceSize + ciphertext.Length + TagSize];
        Buffer.BlockCopy(nonce, 0, payload, 0, NonceSize);
        Buffer.BlockCopy(ciphertext, 0, payload, NonceSize, ciphertext.Length);
        Buffer.BlockCopy(tag, 0, payload, NonceSize + ciphertext.Length, TagSize);

        return Convert.ToBase64String(payload);
    }

    public string DecryptFromBase64(string ciphertextBase64)
    {
        if (ciphertextBase64 is null) throw new ArgumentNullException(nameof(ciphertextBase64));

        var payload = Convert.FromBase64String(ciphertextBase64);
        if (payload.Length < NonceSize + TagSize)
        {
            throw new CryptographicException("Ciphertext payload is too short to be valid AES-GCM output.");
        }

        var nonce = new byte[NonceSize];
        var tag = new byte[TagSize];
        var ciphertext = new byte[payload.Length - NonceSize - TagSize];

        Buffer.BlockCopy(payload, 0, nonce, 0, NonceSize);
        Buffer.BlockCopy(payload, NonceSize, ciphertext, 0, ciphertext.Length);
        Buffer.BlockCopy(payload, NonceSize + ciphertext.Length, tag, 0, TagSize);

        var plaintext = new byte[ciphertext.Length];
        using var aes = new AesGcm(_key, TagSize);
        aes.Decrypt(nonce, ciphertext, tag, plaintext);

        return Encoding.UTF8.GetString(plaintext);
    }
}
