using CartPulse.Api.Security;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Security;

public class EncryptedStringConverterTests
{
    [Fact]
    public void Converter_EncodesAndDecodes()
    {
        var enc = new FieldEncryptor(TestConfig.Build());
        var conv = new EncryptedStringConverter(enc);

        var encoded = conv.ConvertToProvider("hello world") as string;
        Assert.NotNull(encoded);
        Assert.StartsWith(EncryptedStringConverter.EncryptedPrefix, encoded);
        var decoded = conv.ConvertFromProvider(encoded!) as string;
        Assert.Equal("hello world", decoded);
    }

    [Fact]
    public void Converter_PassesThroughUnencryptedLegacyValues()
    {
        var enc = new FieldEncryptor(TestConfig.Build());
        var conv = new EncryptedStringConverter(enc);
        var decoded = conv.ConvertFromProvider("LEGACY_PLAINTEXT") as string;
        Assert.Equal("LEGACY_PLAINTEXT", decoded);
    }

    [Fact]
    public void Converter_IsIdempotentOnAlreadyEncryptedInput()
    {
        var enc = new FieldEncryptor(TestConfig.Build());
        var conv = new EncryptedStringConverter(enc);
        var once = conv.ConvertToProvider("payload") as string;
        var twice = conv.ConvertToProvider(once!) as string;
        Assert.Equal(once, twice);
    }
}
