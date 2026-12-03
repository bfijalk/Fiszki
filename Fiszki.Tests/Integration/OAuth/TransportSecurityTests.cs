using System.Net;
using System.Security.Cryptography;
using FluentAssertions;
using Fiszki.Database;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>
/// The web app as in production (not Development, not test mode, real certificates) with an in-memory
/// database swapped in. Spec oauth-authorization, "HTTPS only" (task 8.2).
/// </summary>
public class ProductionLikeWebApplicationFactory : WebApplicationFactory<Program>
{
    /// <summary>A fresh RSA private key in PEM, as an operator would generate it with openssl.</summary>
    public static string NewSigningKeyPem()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportPkcs8PrivateKeyPem();
    }

    public static string NewEncryptionKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    /// <summary>The OAuth key settings; subclasses leave them out or break them.</summary>
    protected virtual void ConfigureKeys(IWebHostBuilder builder)
    {
        builder.UseSetting("OAuth:SigningKey", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(NewSigningKeyPem())));
        builder.UseSetting("OAuth:EncryptionKey", NewEncryptionKey());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Production");
        builder.UseSetting("TestMode", "false");
        builder.UseSetting("ConnectionStrings:FiszkiDatabase", "Host=unused");
        builder.UseSetting("OAuth:Issuer", "https://localhost/");
        builder.UseSetting("OAuth:Resources:0", FiszkiWebApplicationFactory.McpResource);
        ConfigureKeys(builder);

        builder.ConfigureTestServices(services =>
        {
            // Replace PostgreSQL with an in-memory database; every EF Core options registration goes.
            foreach (var descriptor in services.Where(d =>
                         d.ServiceType == typeof(DbContextOptions<FiszkiDbContext>) ||
                         d.ServiceType == typeof(DbContextOptions) ||
                         (d.ServiceType.IsGenericType && d.ServiceType.GetGenericTypeDefinition() == typeof(IDbContextOptionsConfiguration<>)))
                     .ToList())
            {
                services.Remove(descriptor);
            }
            services.AddDbContext<FiszkiDbContext>(o => o.UseInMemoryDatabase("production-like-" + Guid.NewGuid()));
        });
    }

}

/// <summary>Production without any OAuth key settings.</summary>
public sealed class MissingKeysProductionLikeWebApplicationFactory : ProductionLikeWebApplicationFactory
{
    protected override void ConfigureKeys(IWebHostBuilder builder) { }
}

/// <summary>Production with key settings that cannot be used.</summary>
public sealed class BrokenKeysProductionLikeWebApplicationFactory : ProductionLikeWebApplicationFactory
{
    protected override void ConfigureKeys(IWebHostBuilder builder)
    {
        builder.UseSetting("OAuth:SigningKey", "-----BEGIN PRIVATE KEY-----\nnot a key\n-----END PRIVATE KEY-----");
        builder.UseSetting("OAuth:EncryptionKey", "too-short");
    }
}

public class TransportSecurityTests : IClassFixture<ProductionLikeWebApplicationFactory>
{
    private readonly ProductionLikeWebApplicationFactory _factory;

    public TransportSecurityTests(ProductionLikeWebApplicationFactory factory) => _factory = factory;

    private HttpClient Client(string scheme) => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri($"{scheme}://localhost"),
        AllowAutoRedirect = false,
    });

    [Fact]
    public async Task PlainHttpTokenRequest_IsRefusedAndIssuesNoToken()
    {
        using var http = Client("http");

        var response = await http.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["client_id"] = "fiszki-test-client",
            ["code"] = "x",
            ["code_verifier"] = "y",
            ["redirect_uri"] = "http://127.0.0.1/callback",
        }));

        response.IsSuccessStatusCode.Should().BeFalse();
        (await response.Content.ReadAsStringAsync()).Should().NotContain("access_token");
    }

    [Fact]
    public async Task PlainHttpAuthorizationRequest_IsRefusedWithoutRedirect()
    {
        using var http = Client("http");

        var response = await http.GetAsync(new PkceRequest().AuthorizeUrl("https://app.example.com/c.json", "https://callback.example.net/oauth"));

        response.IsSuccessStatusCode.Should().BeFalse();
        response.Headers.Location?.Host.Should().NotBe("callback.example.net");
    }

    [Theory]
    [InlineData("/oauth/signin?ReturnUrl=%2Fconnect%2Fauthorize%3Fx%3D1")]
    [InlineData("/oauth/consent?ReturnUrl=%2Fconnect%2Fauthorize%3Fx%3D1")]
    public async Task PlainHttpSignInAndConsentPages_AreRefused(string path)
    {
        using var http = Client("http");

        var response = await http.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).Should().Contain("only available over HTTPS");
    }

    [Fact]
    public async Task OverHttps_TheServerAnswers()
    {
        using var https = Client("https");

        var response = await https.GetAsync("/.well-known/oauth-authorization-server");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = System.Text.Json.JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("issuer").GetString().Should().Be("https://localhost/");
    }
}
