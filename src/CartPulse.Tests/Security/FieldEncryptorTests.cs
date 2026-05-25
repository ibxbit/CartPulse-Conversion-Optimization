using CartPulse.Api.Security;
using CartPulse.Tests.TestHelpers;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace CartPulse.Tests.Security;

public class FieldEncryptorTests
{
    [Fact]
    public void EncryptDecrypt_RoundTrips()
    {
        var enc = new FieldEncryptor(TestConfig.Build());
        var plaintext = "the quick brown fox jumps over the lazy dog";
        var cipher = enc.EncryptToBase64(plaintext);
        Assert.NotEqual(plaintext, cipher);
        Assert.Equal(plaintext, enc.DecryptFromBase64(cipher));
    }

    [Fact]
    public void Encrypt_ProducesUniqueCiphertextPerCall()
    {
        var enc = new FieldEncryptor(TestConfig.Build());
        var c1 = enc.EncryptToBase64("same input");
        var c2 = enc.EncryptToBase64("same input");
        Assert.NotEqual(c1, c2);
        Assert.Equal("same input", enc.DecryptFromBase64(c1));
        Assert.Equal("same input", enc.DecryptFromBase64(c2));
    }

    [Fact]
    public void Constructor_RejectsBadKey()
    {
        var bad = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Encryption:Key"] = "not base64!!"
        }).Build();
        Assert.Throws<InvalidOperationException>(() => new FieldEncryptor(bad));
    }

    [Fact]
    public void Constructor_RejectsWrongLengthKey()
    {
        var bad = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Encryption:Key"] = Convert.ToBase64String(new byte[16])
        }).Build();
        Assert.Throws<InvalidOperationException>(() => new FieldEncryptor(bad));
    }
}
