using CartPulse.Api.Data;
using CartPulse.Api.Models;
using CartPulse.Api.Services.Recommendations;
using CartPulse.Tests.TestHelpers;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace CartPulse.Tests.Services.Recommendations;

public class PopularityRankerTests
{
    [Fact]
    public async Task Recompute_ReflectsTouches()
    {
        using var f = new DbFactory();
        var services = new ServiceCollection();
        services.AddSingleton(f);
        services.AddScoped<AppDbContext>(_ => f.CreateContext());
        var sp = services.BuildServiceProvider();
        var ranker = new PopularityRanker(sp.GetRequiredService<IServiceScopeFactory>());

        await using (var seed = f.CreateContext())
        {
            seed.Products.Add(new Product { Sku = "POP-1", Name = "Hot", Category = "C", PriceUsd = 5 });
            seed.Products.Add(new Product { Sku = "POP-2", Name = "Cold", Category = "C", PriceUsd = 5 });
            seed.Sessions.Add(new Session
            {
                VisitorId = "v",
                TimestampUtc = DateTime.UtcNow,
                ExitPage = "/checkout",
                PageViews = new List<SessionPageView>
                {
                    new() { PageUrl = "/product/POP-1", DwellSeconds = 5 },
                    new() { PageUrl = "/product/POP-1", DwellSeconds = 5 }
                }
            });
            await seed.SaveChangesAsync();
        }

        var n = await ranker.RecomputeAsync(default);
        Assert.Equal(2, n);
        var top = ranker.GetTopGlobal(1);
        Assert.Equal("POP-1", top[0].Sku);
    }
}
