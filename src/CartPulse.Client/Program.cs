using CartPulse.Client;
using CartPulse.Client.Auth;
using CartPulse.Client.Services;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Components.WebAssembly.Hosting;

var builder = WebAssemblyHostBuilder.CreateDefault(args);
builder.RootComponents.Add<App>("#app");
builder.RootComponents.Add<HeadOutlet>("head::after");

builder.Services.AddScoped(sp => new HttpClient
{
    BaseAddress = new Uri(builder.HostEnvironment.BaseAddress)
});

builder.Services.AddAuthorizationCore();
builder.Services.AddScoped<JwtAuthenticationStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp =>
    sp.GetRequiredService<JwtAuthenticationStateProvider>());
builder.Services.AddScoped<ApiClient>();
builder.Services.AddScoped<CampaignClient>();
builder.Services.AddScoped<InterventionClient>();
builder.Services.AddScoped<CouponClient>();
builder.Services.AddScoped<ReportClient>();
builder.Services.AddScoped<AdminClient>();

await builder.Build().RunAsync();
