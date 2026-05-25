using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using CartPulse.Api.Services.Confirmation;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace CartPulse.Api.Authorization;

[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false, Inherited = true)]
public sealed class RequiresConfirmationAttribute : Attribute, IAsyncActionFilter
{
    public const string ConfirmationHeader = "X-Confirmation-Token";

    public string ActionSignature { get; }

    public RequiresConfirmationAttribute(string actionSignature)
    {
        if (string.IsNullOrWhiteSpace(actionSignature))
        {
            throw new ArgumentException("actionSignature is required.", nameof(actionSignature));
        }
        ActionSignature = actionSignature.Trim();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;

        var userIdClaim = http.User.FindFirst(JwtRegisteredClaimNames.Sub)?.Value
            ?? http.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (!Guid.TryParse(userIdClaim, out var userId))
        {
            context.Result = new ObjectResult(new
            {
                error = "unauthenticated",
                message = "Confirmation requires an authenticated user."
            })
            {
                StatusCode = StatusCodes.Status401Unauthorized
            };
            return;
        }

        var token = http.Request.Headers.TryGetValue(ConfirmationHeader, out var values)
            ? values.ToString()
            : null;

        var service = http.RequestServices.GetRequiredService<IConfirmationTokenService>();
        var result = service.Validate(token, userId, ActionSignature, consume: true);

        if (result.Status != ConfirmationValidationStatus.Valid)
        {
            context.Result = new ObjectResult(new
            {
                error = "confirmation_required",
                reason = result.Status.ToString(),
                actionSignature = ActionSignature,
                header = ConfirmationHeader
            })
            {
                StatusCode = StatusCodes.Status412PreconditionFailed
            };
            return;
        }

        await next();
    }
}
