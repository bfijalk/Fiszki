using System.Net;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>
/// Spec oauth-authorization, "OAuth problems do not take the website down": with missing or unusable keys
/// in production the website starts and only the OAuth addresses answer 503 (hotfix after 2026-12-03).
/// </summary>
public abstract class OAuthAvailabilityTests<TFactory> : IClassFixture<TFactory>
    where TFactory : ProductionLikeWebApplicationFactory
{
    private readonly TFactory _factory;

    protected OAuthAvailabilityTests(TFactory factory) => _factory = factory;

    private HttpClient Https() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false,
    });

    [Fact]
    public async Task TheWebsiteStillServesItsPages()
    {
        using var client = Https();

        var home = await client.GetAsync("/");
        var protectedPage = await client.GetAsync("/connected-apps");

        home.StatusCode.Should().Be(HttpStatusCode.OK);
        protectedPage.StatusCode.Should().Be(HttpStatusCode.Redirect, "protected pages still send visitors to /login");
        protectedPage.Headers.Location!.AbsolutePath.Should().Be("/login");
    }

    [Theory]
    [InlineData("/.well-known/oauth-authorization-server")]
    [InlineData("/.well-known/openid-configuration")]
    [InlineData("/.well-known/jwks")]
    [InlineData("/connect/authorize?client_id=x")]
    [InlineData("/oauth/signin?ReturnUrl=%2Fconnect%2Fauthorize%3Fx%3D1")]
    [InlineData("/oauth/consent?ReturnUrl=%2Fconnect%2Fauthorize%3Fx%3D1")]
    public async Task OAuthAddresses_Answer503(string path)
    {
        using var client = Https();

        var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }

    [Fact]
    public async Task TokenRequests_Answer503()
    {
        using var client = Https();

        var response = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["client_id"] = "x",
            ["refresh_token"] = "y",
        }));

        response.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
    }
}

public sealed class MissingKeysAvailabilityTests : OAuthAvailabilityTests<MissingKeysProductionLikeWebApplicationFactory>
{
    public MissingKeysAvailabilityTests(MissingKeysProductionLikeWebApplicationFactory factory) : base(factory) { }
}

public sealed class BrokenKeysAvailabilityTests : OAuthAvailabilityTests<BrokenKeysProductionLikeWebApplicationFactory>
{
    public BrokenKeysAvailabilityTests(BrokenKeysProductionLikeWebApplicationFactory factory) : base(factory) { }
}

/// <summary>With usable keys the signing key is published, with a stable id, for the MCP server.</summary>
public class PublishedSigningKeyTests : IClassFixture<ProductionLikeWebApplicationFactory>
{
    private readonly ProductionLikeWebApplicationFactory _factory;

    public PublishedSigningKeyTests(ProductionLikeWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task TheKeySetHoldsTheRsaSigningKey()
    {
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });

        var response = await client.GetAsync("/.well-known/jwks");

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var key = json.RootElement.GetProperty("keys").EnumerateArray().Single();
        key.GetProperty("kty").GetString().Should().Be("RSA");
        key.GetProperty("kid").GetString().Should().HaveLength(16);
        key.TryGetProperty("d", out _).Should().BeFalse("only the public key is published");
    }
}
