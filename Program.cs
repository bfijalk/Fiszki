using Fiszki.AiGeneration;
using Fiszki.Authentication;
using Fiszki.Components;
using Fiszki.Database;
using Fiszki.Observability;
using Fiszki.OAuth;
using Fiszki.OAuth.Setup;
using Fiszki.Services;
using Fiszki.Services.Hosting;
using Fiszki.Services.Services;
using Microsoft.EntityFrameworkCore;
using MudBlazor.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components.Authorization; // added

var builder = WebApplication.CreateBuilder(args);

// Add HTTP context accessor for pages
builder.Services.AddHttpContextAccessor();

// Add Razor pages and server components
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// Add MudBlazor services
builder.Services.AddMudServices();

// (Optional cookie auth left; not used by custom provider but can stay for future)
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.LogoutPath = "/logout";
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
    });

// Authorization services needed for components
builder.Services.AddAuthorizationCore(); // per docs for custom auth state provider
builder.Services.AddCascadingAuthenticationState();
// One provider per circuit, seen by Blazor as AuthenticationStateProvider and by pages as IUserSession.
builder.Services.AddScoped<CustomAuthStateProvider>();
builder.Services.AddScoped<AuthenticationStateProvider>(sp => sp.GetRequiredService<CustomAuthStateProvider>());
builder.Services.AddScoped<IUserSession>(sp => sp.GetRequiredService<CustomAuthStateProvider>());

// Database configuration - support for test mode with in-memory database
var isTestMode = builder.Environment.IsEnvironment("Test") || 
                 builder.Configuration.GetValue<bool>("TestMode") ||
                 args.Contains("--test-mode");

if (isTestMode)
{
    Console.WriteLine("[Startup] Running in TEST MODE with in-memory database.");
    builder.Services.AddDbContext<FiszkiDbContext>(options =>
        options.UseInMemoryDatabase("FiszkiTestDb"));
}
else
{
    builder.Services.AddDbContext<FiszkiDbContext>(options =>
        options.UseNpgsql(builder.Configuration.GetConnectionString("FiszkiDatabase")));
}

// Register domain services
builder.Services.AddFiszkiServices(
    builder.Configuration,
    new FiszkiServicesHostOptions(IsTestMode: isTestMode, IsDevelopment: builder.Environment.IsDevelopment()));

// OAuth 2.1 authorization server for MCP hosts (OpenIddict)
builder.AddFiszkiOAuthServer(isTestMode);

// Metrics and traces for the local monitoring stack, in the Development and Test environments only
builder.AddFiszkiTelemetry();

var app = builder.Build();

app.LogAiGenerationSetup();

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseOAuthPagesTransportSecurity(isTestMode);
app.UseOAuthAvailability();
app.UseStaticFiles();
app.UseAntiforgery();

// Before authentication: OpenIddict handles the authorization request inside UseAuthentication, and the
// rate limit must stop a request before it fetches a client metadata document.
app.UseRateLimiter();

// Cookie auth middleware (harmless even if unused by custom provider)
app.UseAuthentication();
app.UseAuthorization();

app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.MapFiszkiOAuthEndpoints();
app.MapFiszkiMetrics();

// Database initialization
try
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<FiszkiDbContext>();
    
    if (isTestMode)
    {
        // For in-memory database, ensure the database is created
        await db.Database.EnsureCreatedAsync();
        Console.WriteLine("[Startup] In-memory database initialized successfully.");
        
        // Seed test data
        var testDataSeeder = scope.ServiceProvider.GetRequiredService<TestDataSeeder>();
        await testDataSeeder.SeedAsync();
        Console.WriteLine("[Startup] Test data seeding completed.");
    }
    else
    {
        // For PostgreSQL, just check connectivity
        var canConnect = db.Database.CanConnect();
        Console.WriteLine(canConnect
            ? "[Startup] Database connection successful."
            : "[Startup] Database connection FAILED.");
    }
}
catch (Exception ex)
{
    Console.WriteLine($"[Startup] Database initialization FAILED with exception: {ex.Message}");
    if (!isTestMode)
    {
        throw; // Re-throw for production/development environments
    }
}

app.Run();

/// <summary>Visible to integration tests (WebApplicationFactory).</summary>
public partial class Program;
