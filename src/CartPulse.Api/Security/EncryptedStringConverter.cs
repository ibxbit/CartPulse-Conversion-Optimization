using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace CartPulse.Api.Security;

public sealed class EncryptedStringConverter : ValueConverter<string, string>
{
    public const string EncryptedPrefix = "enc:v1:";

    public EncryptedStringConverter(IFieldEncryptor encryptor)
        : base(
            v => Encode(encryptor, v),
            v => Decode(encryptor, v))
    {
    }

    private static string Encode(IFieldEncryptor encryptor, string value)
    {
        if (value.StartsWith(EncryptedPrefix, StringComparison.Ordinal))
        {
            return value;
        }
        return EncryptedPrefix + encryptor.EncryptToBase64(value);
    }

    private static string Decode(IFieldEncryptor encryptor, string stored)
    {
        if (!stored.StartsWith(EncryptedPrefix, StringComparison.Ordinal))
        {
            return stored;
        }
        var payload = stored.Substring(EncryptedPrefix.Length);
        return encryptor.DecryptFromBase64(payload);
    }
}
