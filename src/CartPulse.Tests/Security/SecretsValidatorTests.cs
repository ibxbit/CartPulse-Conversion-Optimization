using System;
using CartPulse.Api.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace CartPulse.Tests.Security;

public class SecretsValidatorTests
{
    // Test-suite-only secret material that passes SecretsValidator
    // (>= 32 bytes for JWT, exactly 32 decoded bytes for AES, not on
    // KnownWeakSecrets / not a placeholder). NONE of these values are
    // ever written to disk or committed alongside production config —
    // they live inline in this test file only.
    private const string TestJwtSecret =
        "unit-test-jwt-secret-not-a-real-credential-1234567890abcdef";
    private static readonly string TestEncryptionKey =
        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
            "unit-test-aes-key-fixed-bytes-32")); // 32 bytes UTF-8 → valid AES-256 key
    private const string TestAdminPassword = "UnitTestAdmin#Pass-2026";
    private const string TestAnalystPassword = "UnitTestAnalyst#Pass-2026";

    private static IConfiguration Build(IDictionary<string, string?> overrides)
    {
        var baseDict = new Dictionary<string, string?>
        {
            ["Jwt:Secret"] = TestJwtSecret,
            ["Encryption:Key"] = TestEncryptionKey,
            ["Auth:DefaultAdminPassword"] = TestAdminPassword,
            ["Auth:DefaultAnalystPassword"] = TestAnalystPassword,
        };
        foreach (var kv in overrides) baseDict[kv.Key] = kv.Value;
        return new ConfigurationBuilder().AddInMemoryCollection(baseDict).Build();
    }

    private sealed class FakeEnv : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "test";
        public string ContentRootPath { get; set; } = ".";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    [Fact]
    public void Passes_WhenAllSecretsValid()
    {
        var ex = Record.Exception(() =>
            SecretsValidator.Validate(Build(new Dictionary<string, string?>()), new FakeEnv()));
        Assert.Null(ex);
    }

    [Fact]
    public void Fails_WhenJwtSecretMissing()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SecretsValidator.Validate(
                Build(new Dictionary<string, string?> { ["Jwt:Secret"] = null }),
                new FakeEnv()));
        Assert.Contains("Jwt:Secret is missing", ex.Message);
    }

    [Fact]
    public void Fails_WhenJwtSecretTooShort()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SecretsValidator.Validate(
                Build(new Dictionary<string, string?> { ["Jwt:Secret"] = "tiny" }),
                new FakeEnv()));
        Assert.Contains("at least 32 bytes", ex.Message);
    }

    [Fact]
    public void Fails_WhenJwtSecretIsKnownPlaceholder()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SecretsValidator.Validate(
                Build(new Dictionary<string, string?>
                {
                    ["Jwt:Secret"] = "REPLACE_WITH_LOCAL_OFFLINE_SECRET_AT_LEAST_32_CHARS_LONG_0000"
                }),
                new FakeEnv()));
        Assert.Contains("placeholder", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fails_WhenJwtSecretIsUneditedEnvExamplePlaceholder()
    {
        // The committed `.env.example` template uses `__SET_ME_VIA_ENV__*`
        // placeholders. Operators who forget to edit them must fail fast at
        // startup with an actionable error, not silently boot.
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SecretsValidator.Validate(
                Build(new Dictionary<string, string?>
                {
                    ["Jwt:Secret"] = "__SET_ME_VIA_ENV__JWT_HMAC_SECRET_AT_LEAST_32_BYTES"
                }),
                new FakeEnv()));
        Assert.Contains("placeholder", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Fails_WhenEncryptionKeyIsCommittedPlaceholder()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SecretsValidator.Validate(
                Build(new Dictionary<string, string?>
                {
                    ["Encryption:Key"] = "REPLACE_WITH_LOCAL_OFFLINE_AES_KEY_BASE64_32_BYTES_AAAAAAAA="
                }),
                new FakeEnv()));
        Assert.Contains("Encryption:Key", ex.Message);
    }

    [Fact]
    public void Fails_WhenEncryptionKeyHasWrongDecodedLength()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SecretsValidator.Validate(
                Build(new Dictionary<string, string?>
                {
                    // base64 of "short" — only 5 bytes.
                    ["Encryption:Key"] = "c2hvcnQ="
                }),
                new FakeEnv()));
        Assert.Contains("Encryption:Key", ex.Message);
        Assert.Contains("32 bytes", ex.Message);
    }

    [Fact]
    public void Fails_WhenAdminPasswordIsKnownWeakDefault()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SecretsValidator.Validate(
                Build(new Dictionary<string, string?>
                {
                    ["Auth:DefaultAdminPassword"] = "ChangeMe!Now1"
                }),
                new FakeEnv()));
        Assert.Contains("Auth:DefaultAdminPassword", ex.Message);
    }

    [Fact]
    public void Fails_WhenAdminPasswordMissing()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SecretsValidator.Validate(
                Build(new Dictionary<string, string?>
                {
                    ["Auth:DefaultAdminPassword"] = ""
                }),
                new FakeEnv()));
        Assert.Contains("Auth:DefaultAdminPassword is missing", ex.Message);
    }

    [Fact]
    public void Fails_WhenAnalystPasswordIsPlaceholder()
    {
        // The analyst password is validated with the same rules as admin.
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SecretsValidator.Validate(
                Build(new Dictionary<string, string?>
                {
                    ["Auth:DefaultAnalystPassword"] = "__SET_ME_VIA_ENV__STRONG_ANALYST_PASSWORD"
                }),
                new FakeEnv()));
        Assert.Contains("Auth:DefaultAnalystPassword", ex.Message);
    }

    [Fact]
    public void Fails_WhenAnyValueMatchesPreviouslyCommittedDevLiteral()
    {
        // The pre-rotation dev literals (Cartpulse-Dev#Local-2026, etc.) are
        // now on the KnownWeakSecrets list — even though they look strong on
        // paper, they were once committed and must never be reused.
        var ex = Assert.Throws<InvalidOperationException>(() =>
            SecretsValidator.Validate(
                Build(new Dictionary<string, string?>
                {
                    ["Auth:DefaultAdminPassword"] = "Cartpulse-Dev#Local-2026"
                }),
                new FakeEnv()));
        Assert.Contains("Auth:DefaultAdminPassword", ex.Message);
    }
}
