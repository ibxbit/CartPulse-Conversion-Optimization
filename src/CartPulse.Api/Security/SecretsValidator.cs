using System.Text;

namespace CartPulse.Api.Security;

/// <summary>
/// Startup gate that blocks the application from running with missing,
/// weak, or known-placeholder secret material. Failures here are fatal —
/// the process must exit rather than serve traffic with insecure config.
/// </summary>
public static class SecretsValidator
{
    public const int MinJwtSecretBytes = 32;
    public const int RequiredEncryptionKeyBytes = 32;

    /// <summary>
    /// Concrete strings that have appeared in committed config / fixtures
    /// over the project's history. Reaching production with any of these
    /// means a secret was never rotated, so we hard-fail in every environment.
    /// </summary>
    public static readonly IReadOnlySet<string> KnownWeakSecrets = new HashSet<string>(StringComparer.Ordinal)
    {
        // Old appsettings.json placeholders.
        "REPLACE_WITH_LOCAL_OFFLINE_SECRET_AT_LEAST_32_CHARS_LONG_0000",
        "REPLACE_WITH_LOCAL_OFFLINE_AES_KEY_BASE64_32_BYTES_AAAAAAAA=",
        // Common bootstrap defaults that should never reach prod.
        "ChangeMe!Now1",
        "changeme",
        "password",
        "Password1!",
        "admin",
        "secret",
        // Dev literals that previously shipped in tracked config files
        // (appsettings.Development.json / .env.example / docker-compose.yml).
        // Banning them at runtime means a stale .env carrying these values
        // also fails fast, not just the on-disk hygiene scan.
        "Cartpulse-Dev#Local-2026",
        "Cartpulse-Dev#Analyst-2026",
        "dev-only-cartpulse-jwt-Sg7kQ92mPvN8tLxcJrW3eHyZ4uA1bXfRdMq6",
        "RGV2MzQ1Njc4OTAxMjM0NTY3ODkwMTIzNDU2Nzg5MDE=",
        "DevOnly#Cartpulse$Local2026",
    };

    public static readonly IReadOnlySet<string> PlaceholderTokens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "REPLACE_ME",
        "CHANGE_ME",
        "TODO",
        "PLACEHOLDER",
        // The canonical .env.example placeholder marker. Any startup that
        // sees this string in a secret value is using the unedited template
        // and must be rejected.
        "SET_ME_VIA_ENV",
    };

    public static void Validate(IConfiguration configuration, IHostEnvironment env)
    {
        var issues = new List<string>();

        ValidateJwtSecret(configuration, issues);
        ValidateEncryptionKey(configuration, issues);
        ValidateBootstrapPassword(configuration, "Auth:DefaultAdminPassword", issues);
        ValidateBootstrapPassword(configuration, "Auth:DefaultAnalystPassword", issues);

        if (issues.Count == 0) return;

        var msg = "Refusing to start: insecure or missing secret configuration detected." +
                  Environment.NewLine +
                  "Inject secrets via environment variables / a secret store before launching." +
                  Environment.NewLine +
                  "  - Jwt__Secret              : symmetric JWT signing key (>= 32 bytes)" +
                  Environment.NewLine +
                  "  - Encryption__Key          : base64-encoded 32-byte AES key" +
                  Environment.NewLine +
                  "  - Auth__DefaultAdminPassword : bootstrap admin password (must not match a known weak value)" +
                  Environment.NewLine + Environment.NewLine +
                  "Issues:" + Environment.NewLine +
                  string.Join(Environment.NewLine, issues.Select(i => "  * " + i));
        throw new InvalidOperationException(msg);
    }

    private static void ValidateJwtSecret(IConfiguration configuration, List<string> issues)
    {
        var value = configuration["Jwt:Secret"];
        if (string.IsNullOrWhiteSpace(value))
        {
            issues.Add("Jwt:Secret is missing (must be injected via Jwt__Secret env var or secret store).");
            return;
        }
        if (LooksLikePlaceholder(value))
        {
            issues.Add("Jwt:Secret looks like a placeholder. Inject a real, randomly generated secret.");
            return;
        }
        if (KnownWeakSecrets.Contains(value))
        {
            issues.Add("Jwt:Secret matches a known committed placeholder/weak value. Rotate it before starting.");
            return;
        }
        if (Encoding.UTF8.GetByteCount(value) < MinJwtSecretBytes)
        {
            issues.Add($"Jwt:Secret must be at least {MinJwtSecretBytes} bytes (256 bits). Current length is too short.");
        }
    }

    private static void ValidateEncryptionKey(IConfiguration configuration, List<string> issues)
    {
        var value = configuration["Encryption:Key"];
        if (string.IsNullOrWhiteSpace(value))
        {
            issues.Add("Encryption:Key is missing (must be injected via Encryption__Key env var or secret store).");
            return;
        }
        if (LooksLikePlaceholder(value))
        {
            issues.Add("Encryption:Key looks like a placeholder. Inject a real, randomly generated 32-byte AES key.");
            return;
        }
        if (KnownWeakSecrets.Contains(value))
        {
            issues.Add("Encryption:Key matches a known committed placeholder. Rotate it before starting.");
            return;
        }
        try
        {
            var decoded = Convert.FromBase64String(value);
            if (decoded.Length != RequiredEncryptionKeyBytes)
            {
                issues.Add($"Encryption:Key must decode to exactly {RequiredEncryptionKeyBytes} bytes (got {decoded.Length}).");
            }
        }
        catch (FormatException)
        {
            issues.Add("Encryption:Key must be a valid base64 string encoding 32 bytes.");
        }
    }

    private static void ValidateBootstrapPassword(IConfiguration configuration, string configKey, List<string> issues)
    {
        var envKey = configKey.Replace(':', '_').Replace("_", "__");
        var value = configuration[configKey];
        if (string.IsNullOrWhiteSpace(value))
        {
            issues.Add($"{configKey} is missing (must be injected via {envKey} env var).");
            return;
        }
        if (LooksLikePlaceholder(value))
        {
            issues.Add($"{configKey} looks like a placeholder (e.g. value from `.env.example`). Set a real bootstrap password.");
            return;
        }
        if (KnownWeakSecrets.Contains(value))
        {
            issues.Add($"{configKey} matches a known committed weak/dev-default value. Rotate it before starting.");
        }
    }

    private static bool LooksLikePlaceholder(string value)
    {
        foreach (var token in PlaceholderTokens)
        {
            if (value.Contains(token, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }
}
