using CartPulse.Api.Services.Auth;
using CartPulse.Shared.Enums;
using Xunit;

namespace CartPulse.Tests.Services.Auth;

public class MenuPermissionServiceTests
{
    [Fact]
    public void Admin_GetsAdminGroup()
    {
        var svc = new MenuPermissionService();
        var menu = svc.GetMenuFor(UserRole.Admin);
        Assert.Equal(UserRole.Admin, menu.Role);
        Assert.Contains(menu.Items, m => m.Key == "admin");
        Assert.Contains(menu.Items, m => m.Key == "campaigns");
    }

    [Fact]
    public void Analyst_DoesNotGetAdminGroup()
    {
        var svc = new MenuPermissionService();
        var menu = svc.GetMenuFor(UserRole.Analyst);
        Assert.Equal(UserRole.Analyst, menu.Role);
        Assert.DoesNotContain(menu.Items, m => m.Key == "admin");
        Assert.Contains(menu.Items, m => m.Key == "dashboard");
    }
}
