using System.Reflection;
using CartPulse.Api.Services.Auth;
using CartPulse.Shared.Enums;
using Microsoft.AspNetCore.Components;
using Xunit;

namespace CartPulse.Tests.Routing;

/// <summary>
/// Pins SPA routing against the menu the API surfaces. The reviewer flagged:
///   - "/admin not found"
///   - "Ad placements page says page not found"
/// Both were menu-versus-page drift: <see cref="MenuPermissionService"/> linked
/// to /admin and /campaigns/ads, but no Razor component carried a matching
/// @page directive, so the SPA router fell through to its 404 view.
///
/// These tests scan the SPA assembly's RouteAttributes (the same metadata the
/// Blazor Router uses at runtime) and assert every menu link resolves to a
/// page. Adding a new menu item without a corresponding page now fails CI
/// instead of failing the user.
/// </summary>
public class ClientPageRoutingTests
{
    [Fact]
    public void AdminLandingRoute_IsRegistered()
    {
        Assert.Contains("/admin", GetAllRoutes(), StringComparer.Ordinal);
    }

    [Fact]
    public void AdPlacementsRoute_IsRegistered()
    {
        Assert.Contains("/campaigns/ads", GetAllRoutes(), StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(UserRole.Admin)]
    [InlineData(UserRole.Analyst)]
    public void EveryMenuPath_ResolvesToARazorPage(UserRole role)
    {
        var menu = new MenuPermissionService().GetMenuFor(role);
        var menuPaths = FlattenPaths(menu.Items).ToList();
        Assert.NotEmpty(menuPaths);

        var routes = GetAllRoutes();
        var missing = menuPaths
            .Where(p => !RouteMatches(routes, p))
            .ToList();

        Assert.True(
            missing.Count == 0,
            $"Menu links missing a Razor @page route: {string.Join(", ", missing)}");
    }

    private static HashSet<string> GetAllRoutes()
    {
        var asm = typeof(CartPulse.Client.App).Assembly;
        var routes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var t in asm.GetTypes())
        {
            foreach (var attr in t.GetCustomAttributes<RouteAttribute>(inherit: false))
            {
                if (!string.IsNullOrWhiteSpace(attr.Template))
                {
                    routes.Add(attr.Template);
                }
            }
        }
        return routes;
    }

    private static IEnumerable<string> FlattenPaths(IEnumerable<MenuItem> items)
    {
        foreach (var item in items)
        {
            yield return item.Path;
            if (item.Children is { Count: > 0 })
            {
                foreach (var child in FlattenPaths(item.Children))
                {
                    yield return child;
                }
            }
        }
    }

    // Accepts a literal match OR a parameterised template that begins with the
    // same prefix (so a menu link like /interventions matches a page whose
    // template is also /interventions, but does NOT silently match
    // /interventions/{id:guid}).
    private static bool RouteMatches(HashSet<string> routes, string menuPath)
    {
        if (routes.Contains(menuPath)) return true;
        // The router resolves "/" against either "/" or "" — guard explicitly.
        if (menuPath == "/" && (routes.Contains("/") || routes.Contains(string.Empty))) return true;
        return false;
    }
}
