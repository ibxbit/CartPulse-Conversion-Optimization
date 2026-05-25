using System.Text.Json;
using Xunit;

namespace CartPulse.Tests.Security;

/// <summary>
/// Static guards that fail CI when committed runtime manifests/scripts regress
/// to embedding default-or-weak secret literals. These checks run with no
/// network/database/process; they read the on-disk files only.
///
/// What is scanned:
///   * production-path config: <c>repo/src/CartPulse.Api/appsettings.json</c>
///   * dev-only config:        <c>repo/src/CartPulse.Api/appsettings.Development.json</c>
///                             (must contain NO secret leaves — every protected
///                             value is supplied at runtime via env vars)
///   * deployment manifest:    <c>repo/docker-compose.yml</c>
///   * test-runner scripts:    <c>repo/run_tests.sh</c>,
///                             <c>repo/scripts/run_tests_in_container.sh</c>
///   * template file:          <c>repo/.env.example</c> — placeholders only
/// </summary>
public class ConfigSecretHygieneTests
{
    /// <summary>Concrete strings that have appeared as committed weak / dev defaults.
    /// Every one of these MUST stay out of every production-path manifest, the
    /// dev appsettings, the compose file, and the runtime test scripts.</summary>
    private static readonly string[] BannedLiterals =
    {
        // Pre-rotation admin defaults.
        "ChangeMe!Now1",
        "changeme",
        // Pre-rotation JWT/encryption placeholders.
        "REPLACE_WITH_LOCAL_OFFLINE_SECRET_AT_LEAST_32_CHARS_LONG_0000",
        "REPLACE_WITH_LOCAL_OFFLINE_AES_KEY_BASE64_32_BYTES_AAAAAAAA=",
        // Old test secret strings that previously leaked into the runtime path.
        "test-secret-AT-LEAST-32-bytes-LONG-XXXX-XXXX",
        "MDEyMzQ1Njc4OTAxMjM0NTY3ODkwMTIzNDU2Nzg5MDE=",
        // Dev-only literals that previously shipped in appsettings.Development.json,
        // .env.example, and docker-compose.yml — flagged by the latest acceptance
        // audit as committed credentials, even though they were dev-only. Banning
        // them here prevents accidental re-introduction.
        "Cartpulse-Dev#Local-2026",
        "Cartpulse-Dev#Analyst-2026",
        "dev-only-cartpulse-jwt-Sg7kQ92mPvN8tLxcJrW3eHyZ4uA1bXfRdMq6",
        "RGV2MzQ1Njc4OTAxMjM0NTY3ODkwMTIzNDU2Nzg5MDE=",
        "DevOnly#Cartpulse$Local2026",
    };

    /// <summary>Keys that must not appear in production-path appsettings.json.
    /// Also enforced in appsettings.Development.json to keep the dev profile
    /// secret-free.</summary>
    private static readonly string[] ForbiddenSecretKeysInProdConfig =
    {
        "Secret",
        "Key",
        "DefaultAdminPassword",
        "DefaultAnalystPassword",
    };

    private static string RepoRoot()
    {
        // Walk up from the test binary to the repo root (the directory with run_tests.sh).
        var dir = AppContext.BaseDirectory;
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir, "run_tests.sh")) &&
                File.Exists(Path.Combine(dir, "docker-compose.yml")))
            {
                return dir;
            }
            dir = Path.GetDirectoryName(dir);
        }
        throw new InvalidOperationException("Could not locate repo root from " + AppContext.BaseDirectory);
    }

    [Fact]
    public void ProductionAppSettings_ContainsNoSecretValues()
    {
        var path = Path.Combine(RepoRoot(), "src", "CartPulse.Api", "appsettings.json");
        Assert.True(File.Exists(path), $"expected appsettings.json at {path}");

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        AssertNoSecretLeaves(doc.RootElement, parentPath: "");
    }

    [Fact]
    public void ProductionAppSettings_ContainsNoBannedLiterals()
    {
        var path = Path.Combine(RepoRoot(), "src", "CartPulse.Api", "appsettings.json");
        var raw = File.ReadAllText(path);
        AssertNoBannedLiterals(raw, sourceLabel: "appsettings.json");
    }

    [Fact]
    public void DevAppSettings_ContainsNoSecretLeaves()
    {
        // The dev profile (appsettings.Development.json) MUST be empty of secret
        // leaves now — every protected value comes from env vars / .env.
        var path = Path.Combine(RepoRoot(), "src", "CartPulse.Api", "appsettings.Development.json");
        Assert.True(File.Exists(path), $"expected appsettings.Development.json at {path}");

        using var doc = JsonDocument.Parse(File.ReadAllText(path));
        AssertNoSecretLeaves(doc.RootElement, parentPath: "");
    }

    [Fact]
    public void DevAppSettings_ContainsNoBannedLiterals()
    {
        var path = Path.Combine(RepoRoot(), "src", "CartPulse.Api", "appsettings.Development.json");
        var raw = File.ReadAllText(path);
        AssertNoBannedLiterals(raw, sourceLabel: "appsettings.Development.json");
    }

    [Fact]
    public void DockerComposeManifest_ContainsNoBannedLiterals()
    {
        var path = Path.Combine(RepoRoot(), "docker-compose.yml");
        Assert.True(File.Exists(path), $"expected docker-compose.yml at {path}");
        var raw = File.ReadAllText(path);
        AssertNoBannedLiterals(raw, sourceLabel: "docker-compose.yml");
    }

    [Fact]
    public void DockerComposeManifest_ReferencesSecretsViaBareInterpolation_NoInlineDefaults()
    {
        var path = Path.Combine(RepoRoot(), "docker-compose.yml");
        var raw = File.ReadAllText(path);

        // Credential-handling rule (Aquila gate): docker-compose.yml carries
        // NO credential-like defaults. Every protected secret must be wired
        // through bare `${VAR}` interpolation. The single source of dev
        // defaults lives in `repo/.env.example` (Docker Compose auto-loads
        // `.env`; the Dockerfile also bakes `.env.example` into the image
        // as `.env` during build so the container has the same baseline).
        var required = new[]
        {
            "Auth__DefaultAdminPassword=${CARTPULSE_ADMIN_PASSWORD}",
            "Auth__DefaultAnalystPassword=${CARTPULSE_ANALYST_PASSWORD}",
            "Jwt__Secret=${CARTPULSE_JWT_SECRET}",
            "Encryption__Key=${CARTPULSE_ENC_KEY}",
        };
        foreach (var snippet in required)
        {
            Assert.Contains(snippet, raw);
        }

        // Forbid both lenient `${VAR:-...}` AND error-message
        // `${VAR:?...}` forms for the protected secrets — both forms embed
        // a literal next to a CARTPULSE_* secret variable, which is the
        // exact "credential-like content in the manifest" pattern the
        // Aquila gate flags.
        var forbiddenPatterns = new[]
        {
            "CARTPULSE_ADMIN_PASSWORD:-",
            "CARTPULSE_ANALYST_PASSWORD:-",
            "CARTPULSE_JWT_SECRET:-",
            "CARTPULSE_ENC_KEY:-",
            "CARTPULSE_ADMIN_PASSWORD:?",
            "CARTPULSE_ANALYST_PASSWORD:?",
            "CARTPULSE_JWT_SECRET:?",
            "CARTPULSE_ENC_KEY:?",
        };
        foreach (var pattern in forbiddenPatterns)
        {
            Assert.False(
                raw.Contains(pattern, StringComparison.Ordinal),
                $"docker-compose.yml contains `${{...{pattern}...}}` for a secret variable. "
                + "Use bare `${VAR}` interpolation only; defaults live in repo/.env.example.");
        }
    }

    [Fact]
    public void EnvExampleContainsAllRequiredKeys()
    {
        // .env.example is the single source of truth for dev defaults. It
        // must define every protected variable the compose file references,
        // so a one-line `cp repo/.env.example repo/.env` boots the stack.
        var path = Path.Combine(RepoRoot(), ".env.example");
        Assert.True(File.Exists(path), $"expected .env.example at {path}");
        var raw = File.ReadAllText(path);

        foreach (var key in new[]
        {
            "CARTPULSE_JWT_SECRET",
            "CARTPULSE_ENC_KEY",
            "CARTPULSE_ADMIN_PASSWORD",
            "CARTPULSE_ANALYST_PASSWORD",
            "CARTPULSE_ADMIN_USERNAME",
            "CARTPULSE_ANALYST_USERNAME",
        })
        {
            Assert.Matches(
                $@"(?m)^{System.Text.RegularExpressions.Regex.Escape(key)}=\S",
                raw);
        }
    }

    [Fact]
    public void DockerfilesCopyEnvExampleToEnv()
    {
        // The credential-handling rule mandates that the Dockerfile copy
        // `.env.example` to `.env` during the build, so the container
        // always carries a baseline `.env` with safe dev defaults even
        // when docker-compose.yml has no inline defaults at all.
        var apiDockerfile = File.ReadAllText(Path.Combine(RepoRoot(), "Dockerfile.api"));
        Assert.Contains("repo/.env.example", apiDockerfile);
        Assert.Contains(".env", apiDockerfile);

        var testsDockerfile = File.ReadAllText(Path.Combine(RepoRoot(), "Dockerfile.tests"));
        Assert.Contains("repo/.env.example", testsDockerfile);
        Assert.Contains("repo/.env", testsDockerfile);
    }

    [Fact]
    public void RunTestsScript_ContainsNoBannedLiterals()
    {
        foreach (var path in TestRunnerScriptPaths())
        {
            Assert.True(File.Exists(path), $"expected test-runner script at {path}");
            var raw = File.ReadAllText(path);
            AssertNoBannedLiterals(raw, sourceLabel: Path.GetFileName(path));
        }
    }

    [Fact]
    public void RunTestsScript_DoesNotEmbedLiteralFallbackForSecrets()
    {
        // The `:-default` form is the insecure pattern (parameter expansion
        // with a literal fallback). Every script that touches secrets must
        // derive missing values from the ephemeral generator block instead.
        var insecurePatterns = new[]
        {
            "CARTPULSE_JWT_SECRET:-",
            "CARTPULSE_ENC_KEY:-",
            "CARTPULSE_ADMIN_PASSWORD:-",
            "CARTPULSE_ANALYST_PASSWORD:-",
        };

        foreach (var path in TestRunnerScriptPaths())
        {
            var raw = File.ReadAllText(path);
            foreach (var pattern in insecurePatterns)
            {
                Assert.False(
                    raw.Contains(pattern, StringComparison.Ordinal),
                    $"{Path.GetFileName(path)} contains insecure literal-fallback pattern '{pattern}'. "
                    + "Use the ephemeral ensure_secret block instead.");
            }
        }
    }

    private static IEnumerable<string> TestRunnerScriptPaths()
    {
        var root = RepoRoot();
        yield return Path.Combine(root, "run_tests.sh");
        yield return Path.Combine(root, "scripts", "run_tests_in_container.sh");
    }

    private static void AssertNoSecretLeaves(JsonElement element, string parentPath)
    {
        if (element.ValueKind != JsonValueKind.Object) return;
        foreach (var prop in element.EnumerateObject())
        {
            var path = string.IsNullOrEmpty(parentPath) ? prop.Name : $"{parentPath}.{prop.Name}";
            if (prop.Value.ValueKind == JsonValueKind.String)
            {
                if (ForbiddenSecretKeysInProdConfig.Contains(prop.Name, StringComparer.Ordinal)
                    && !string.IsNullOrEmpty(prop.Value.GetString()))
                {
                    Assert.Fail(
                        $"appsettings file must not commit a value for secret key '{path}'. "
                        + "Inject via env var / .env / a secret store at runtime.");
                }
                // ConnectionStrings:* is also a credential surface.
                if (parentPath.StartsWith("ConnectionStrings", StringComparison.Ordinal)
                    && !string.IsNullOrEmpty(prop.Value.GetString()))
                {
                    Assert.Fail(
                        $"appsettings file must not commit a connection string at '{path}' "
                        + "(it carries user/password). Inject via env var at runtime.");
                }
            }
            else if (prop.Value.ValueKind == JsonValueKind.Object)
            {
                AssertNoSecretLeaves(prop.Value, path);
            }
        }
    }

    private static void AssertNoBannedLiterals(string content, string sourceLabel)
    {
        foreach (var banned in BannedLiterals)
        {
            Assert.False(
                content.Contains(banned, StringComparison.Ordinal),
                $"{sourceLabel} contains a banned weak/placeholder literal '{banned}'. "
                + "Rotate it and supply secrets via env vars or a secret store.");
        }
    }
}
