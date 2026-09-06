using System.Globalization;
using BidPit.Infrastructure;
using BidPit.Infrastructure.Data;

// Money is formatted server-side in Razor and client-side by Intl.NumberFormat. Left to
// the machine locale those disagree - a developer box rendered the opening price as
// "₱975" and the live poll then replaced it with "$975" - so the culture is pinned
// rather than inherited from whatever the host happens to be set to.
var culture = CultureInfo.GetCultureInfo("en-US");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

var builder = WebApplication.CreateBuilder(args);

// Personal overrides that must never be committed - a real connection string, an API key.
// This is the closest thing here to a .env file: gitignored, optional, and layered over
// appsettings.json. Environment variables still win over it, which is how the container
// and CI inject their own settings.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true);

// Railway, Render, Heroku and Cloud Run all assign a port at run time and expect the
// process to listen on it. Without this the container binds 8080, the platform probes
// whatever it assigned, gets nothing, and kills the deploy as unhealthy.
var assignedPort = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(assignedPort))
{
    builder.WebHost.UseUrls($"http://+:{assignedPort}");
}

builder.Services.AddControllersWithViews();
builder.Services.AddBidPit(builder.Configuration);
builder.Services.AddResponseCompression();

// Probed by the deploy workflow and by the keep-alive schedule, so a container that
// comes up with a broken database never gets traffic.
builder.Services
    .AddHealthChecks()
    .AddDbContextCheck<BidPitDbContext>("database");

var app = builder.Build();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/error");
    app.UseHsts();
}

app.UseResponseCompression();
app.UseStaticFiles();
app.UseRouting();

app.MapHealthChecks("/health");

app.MapControllerRoute(
    name: "lot",
    pattern: "lot/{slug}",
    defaults: new { controller = "Auctions", action = "Details" });

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Auctions}/{action=Index}/{id?}");

app.Run();

/// <summary>Exposed so the integration tests can spin the real app up in-process.</summary>
public partial class Program;
