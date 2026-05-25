using System.Net;
using System.Reflection;
using CartPulse.Api.Controllers;
using CartPulse.Api.Services.Reporting;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace CartPulse.Tests.Routing;

/// <summary>
/// Backend tests pinning the report download URL to its controller route.
///
/// Background — feedback item "Aquila URL 404" (CHANGES_REQUESTED):
///   Reviewer reported that the download URL surfaced in
///   <c>POST /api/reports/export</c> responses occasionally 404'd. The URL is
///   built by <see cref="ReportExportService.BuildDownloadUrl"/> from a hard-
///   coded constant (<see cref="ReportExportService.DownloadUrlPrefix"/>),
///   while the controller route lives on <see cref="ReportsController.Download"/>.
///   Nothing in CI statically tied the two together — a controller-attribute
///   rename, a typo in the constant, or a routing-template change would
///   produce a silent 404 only at runtime.
///
/// What these tests prove (without external services):
///   1) The committed prefix string equals the route resolved from the
///      controller's [Route("api/[controller]")] + [HttpGet("download/...")]
///      attributes (catches drift on either side).
///   2) The URL <see cref="ReportExportService.BuildDownloadUrl"/> emits has
///      shape "<prefix>{guid}" with a round-trippable Guid.
///   3) A live host (booted via WebApplicationFactory&lt;Program&gt;) accepts
///      the URL and responds 401 — NOT 404 — to an anonymous GET. A 404
///      here would mean the route never matched in the first place.
/// </summary>
public class ReportDownloadRouteTests
    : IClassFixture<ReportDownloadRouteTests.ReportRouteAppFactory>
{
    private readonly ReportRouteAppFactory _factory;

    public ReportDownloadRouteTests(ReportRouteAppFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void DownloadUrlPrefix_MatchesControllerRouteTemplate()
    {
        var controllerType = typeof(ReportsController);

        var routeAttr = controllerType
            .GetCustomAttributes<RouteAttribute>(inherit: false)
            .Single();
        Assert.Equal("api/[controller]", routeAttr.Template);

        var actionMethod = controllerType.GetMethod(nameof(ReportsController.Download))!;
        var httpGet = actionMethod
            .GetCustomAttributes<HttpGetAttribute>(inherit: false)
            .Single();
        Assert.Equal("download/{reportId:guid}", httpGet.Template);

        // Resolve [controller] the way ASP.NET Core does (lowercase token
        // value, NameOf trimmed of the "Controller" suffix). Compose the
        // prefix the export response is committed to emitting.
        var controllerToken = nameof(ReportsController)
            .Replace("Controller", string.Empty)
            .ToLowerInvariant();
        var resolvedPrefix = "/api/" + controllerToken + "/download/";

        Assert.Equal(ReportExportService.DownloadUrlPrefix, resolvedPrefix);
    }

    [Fact]
    public void BuildDownloadUrl_EndsInRoundTrippableGuid()
    {
        var reportId = Guid.NewGuid();
        var url = ReportExportService.BuildDownloadUrl(reportId);

        Assert.StartsWith(
            ReportExportService.DownloadUrlPrefix,
            url,
            StringComparison.Ordinal);

        var idSegment = url.Substring(ReportExportService.DownloadUrlPrefix.Length);
        Assert.True(
            Guid.TryParseExact(idSegment, "D", out var parsed),
            $"trailing segment '{idSegment}' is not a route-constraint-compatible GUID");
        Assert.Equal(reportId, parsed);
    }

    [Fact]
    public async Task DownloadEndpoint_AnonymousRequest_Returns401_NotFallback()
    {
        // A 404 here would mean the route never matched (the historical
        // "Aquila URL 404" failure mode). 401 proves the endpoint resolved
        // and only the auth gate stopped the request.
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var url = ReportExportService.BuildDownloadUrl(Guid.NewGuid());
        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>
    /// Boots the real <see cref="CartPulse.Api.Program"/> entrypoint with
    /// in-memory SQLite + ephemeral secrets so the SecretsValidator gate
    /// passes. The test asserts only routing behavior; database is empty.
    ///
    /// Implementation note: <see cref="CartPulse.Api.Security.SecretsValidator"/>
    /// runs against <c>builder.Configuration</c> immediately inside
    /// <c>Program.Main</c> — *before* ASP.NET Core's
    /// <c>ConfigureAppConfiguration</c> callbacks have a chance to add an
    /// in-memory provider. We therefore inject the secrets via environment
    /// variables (a default configuration source) in the fixture constructor,
    /// which guarantees they are visible to the validator.
    /// </summary>
    public sealed class ReportRouteAppFactory : WebApplicationFactory<Program>
    {
        // Per-process unique on-disk SQLite path so parallel test runs
        // don't collide and so the schema persists across the multiple
        // connections EF opens during seed + request handling. The file
        // is cleaned up in Dispose.
        private readonly string _dbPath = Path.Combine(
            Path.GetTempPath(),
            $"cartpulse-route-tests-{Guid.NewGuid():N}.db");

        public ReportRouteAppFactory()
        {
            // Deterministic 32-byte AES key (base64) for SecretsValidator.
            // Computed inline so the encoding shape can never drift from
            // the byte length the validator demands.
            var encryptionKey = Convert.ToBase64String(
                Enumerable.Repeat((byte)0x5A, 32).ToArray());

            // .NET configuration reads `__` as the section separator,
            // so `Auth__DefaultAdminPassword` maps to `Auth:DefaultAdminPassword`.
            // Setting these as env vars (a default config source) makes
            // them visible to SecretsValidator, which runs against
            // builder.Configuration BEFORE WebApplicationFactory's
            // ConfigureAppConfiguration callback can register an
            // in-memory provider.
            Environment.SetEnvironmentVariable(
                "ConnectionStrings__Default", $"Data Source={_dbPath}");
            Environment.SetEnvironmentVariable("Encryption__Key", encryptionKey);
            Environment.SetEnvironmentVariable(
                "Jwt__Secret",
                "route-test-only-cartpulse-jwt-secret-NOT-PROD-2026-AAA");
            Environment.SetEnvironmentVariable(
                "Auth__DefaultAdminPassword", "RouteTestAdmin#Pw-2026");
            Environment.SetEnvironmentVariable(
                "Auth__DefaultAnalystPassword", "RouteTestAnalyst#Pw-2026");
            Environment.SetEnvironmentVariable(
                "PasswordPolicy__BcryptWorkFactor", "4");
            Environment.SetEnvironmentVariable(
                "Reports__PdfOutputPath",
                Path.Combine(Path.GetTempPath(), "cartpulse-route-test-reports"));
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment("Testing");
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                try { if (File.Exists(_dbPath)) File.Delete(_dbPath); }
                catch { /* best-effort cleanup */ }
            }
        }
    }
}
