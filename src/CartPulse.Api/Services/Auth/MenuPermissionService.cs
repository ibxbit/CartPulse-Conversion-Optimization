using CartPulse.Shared.Enums;

namespace CartPulse.Api.Services.Auth;

public sealed record MenuItem(
    string Key,
    string Label,
    string Path,
    string? Icon = null,
    IReadOnlyList<MenuItem>? Children = null);

public sealed record MenuResponse(UserRole Role, IReadOnlyList<MenuItem> Items);

public interface IMenuPermissionService
{
    MenuResponse GetMenuFor(UserRole role);
}

public sealed class MenuPermissionService : IMenuPermissionService
{
    public MenuResponse GetMenuFor(UserRole role) => role switch
    {
        UserRole.Admin => new MenuResponse(role, BuildAdminMenu()),
        UserRole.Analyst => new MenuResponse(role, BuildAnalystMenu()),
        _ => new MenuResponse(role, Array.Empty<MenuItem>())
    };

    private static IReadOnlyList<MenuItem> BuildAdminMenu() => new List<MenuItem>
    {
        new("dashboard", "Dashboard", "/", "dashboard"),
        new("campaigns", "Campaigns & Merchandising", "/campaigns", "campaigns",
            new List<MenuItem>
            {
                new("slots", "Recommendation Slots", "/campaigns/slots"),
                new("ads", "Ad Placements", "/campaigns/ads"),
                new("flash-sales", "Flash Sales", "/campaigns/flash-sales"),
                new("tag-sorting", "Product Tag Sorting", "/campaigns/tag-sorting")
            }),
        new("interventions", "Intervention Workbench", "/interventions", "interventions"),
        new("coupons", "Coupon Management", "/coupons", "coupons"),
        new("reports", "Reporting Center", "/reports", "reports"),
        new("admin", "Administration", "/admin", "admin",
            new List<MenuItem>
            {
                new("admin-users", "Users", "/admin/users"),
                new("admin-rules", "Abandonment Rules", "/admin/rules"),
                new("admin-audit", "Audit Log", "/admin/audit"),
                new("admin-notifications", "Notifications", "/admin/notifications"),
                new("admin-versions", "Configuration Versions", "/admin/versions")
            })
    };

    private static IReadOnlyList<MenuItem> BuildAnalystMenu() => new List<MenuItem>
    {
        new("dashboard", "Dashboard", "/", "dashboard"),
        new("interventions", "Intervention Performance", "/interventions", "interventions"),
        new("reports", "Reporting Center", "/reports", "reports")
    };
}
