using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Authorization;

namespace CartPulse.Api.Authorization;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class RequireRoleAttribute : AuthorizeAttribute
{
    public RequireRoleAttribute(UserRole role)
    {
        Roles = role.ToString();
    }

    public RequireRoleAttribute(UserRole first, params UserRole[] additional)
    {
        var all = new List<string> { first.ToString() };
        all.AddRange(additional.Select(r => r.ToString()));
        Roles = string.Join(",", all);
    }
}
