using CartPulse.Api.Services.Audit;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CartPulse.Api.Filters;

public sealed class AuditActionFilter : IAsyncActionFilter
{
    private const string AdminRoleName = "Admin";

    private readonly IAuditLogger _audit;

    public AuditActionFilter(IAuditLogger audit)
    {
        _audit = audit;
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var executed = await next();

        if (!IsPrivilegedEndpoint(context))
        {
            return;
        }

        var statusCode = executed.HttpContext.Response.StatusCode;
        var outcome = ResolveOutcome(statusCode);

        var resourceType = ResolveResourceType(context);
        var resourceId = ResolveResourceId(context);
        var action = $"{executed.HttpContext.Request.Method} {context.ActionDescriptor.DisplayName}";

        await _audit.LogAsync(
            executed.HttpContext,
            action,
            resourceType,
            resourceId,
            outcome,
            details: $"status={statusCode}");
    }

    internal static bool IsPrivilegedEndpoint(ActionExecutingContext context)
    {
        foreach (var meta in context.ActionDescriptor.EndpointMetadata)
        {
            if (meta is AuthorizeAttribute auth && !string.IsNullOrEmpty(auth.Roles))
            {
                foreach (var role in auth.Roles.Split(','))
                {
                    if (role.Trim().Equals(AdminRoleName, StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
        }
        return false;
    }

    private static string ResolveResourceType(ActionExecutingContext context)
    {
        var name = context.Controller.GetType().Name;
        if (name.EndsWith("Controller", StringComparison.Ordinal))
        {
            name = name[..^"Controller".Length];
        }
        return name;
    }

    private static string? ResolveResourceId(ActionExecutingContext context)
    {
        if (context.RouteData.Values.TryGetValue("id", out var idObj) && idObj is not null)
        {
            return idObj.ToString();
        }
        if (context.ActionArguments.TryGetValue("id", out var argId) && argId is not null)
        {
            return argId.ToString();
        }
        return null;
    }

    private static AuditOutcome ResolveOutcome(int statusCode)
    {
        if (statusCode is >= 200 and < 300)
        {
            return AuditOutcome.Success;
        }
        if (statusCode == StatusCodes.Status401Unauthorized
            || statusCode == StatusCodes.Status403Forbidden
            || statusCode == StatusCodes.Status423Locked)
        {
            return AuditOutcome.Denied;
        }
        return AuditOutcome.Denied;
    }
}

public sealed class AuditingAuthorizationMiddlewareResultHandler : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _inner = new();

    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        if (authorizeResult.Forbidden || authorizeResult.Challenged)
        {
            try
            {
                var audit = context.RequestServices.GetRequiredService<IAuditLogger>();
                var path = context.Request.Path.Value ?? string.Empty;
                var action = $"{context.Request.Method} {path}";
                var details = authorizeResult.Forbidden ? "policy_forbidden" : "policy_challenged";
                await audit.LogAsync(context, action, "Authorization", null, AuditOutcome.Denied, details);
            }
            catch
            {
                // never let audit failures break the response
            }
        }

        await _inner.HandleAsync(next, context, policy, authorizeResult);
    }
}
