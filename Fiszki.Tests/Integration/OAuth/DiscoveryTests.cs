using System.Net;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace Fiszki.Tests.Integration.OAuth;

/// <summary>Spec oauth-authorization, requirement "Authorization server metadata".</summary>
public class DiscoveryTests : IClassFixture<FiszkiWebApplicationFactory>
{
    private readonly FiszkiWebApplicationFactory _factory;

    public DiscoveryTests(FiszkiWebApplicationFactory factory) => _factory = factory;

    [Theory]
    [InlineData("/.well-known/oauth-authorization-server")]
    [InlineData("/.well-known/openid-configuration")]
    public async Task AHostDiscoversTheServer(string path)
    {
        using var client = _factory.CreateClient();

        var response = await client.GetAsync(path);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var metadata = document.RootElement;

        metadata.GetProperty("authorization_endpoint").GetString().Should().EndWith("/connect/authorize");
        metadata.GetProperty("token_endpoint").GetString().Should().EndWith("/connect/token");
        metadata.GetProperty("revocation_endpoint").GetString().Should().EndWith("/connect/revoke");
        metadata.TryGetProperty("registration_endpoint", out _).Should().BeFalse("clients use metadata documents, not registration");

        Strings(metadata, "scopes_supported").Should().BeEquivalentTo("leaderboard:read", "flashcards:read", "offline_access");
        metadata.GetProperty("client_id_metadata_document_supported").GetBoolean().Should().BeTrue();
        Strings(metadata, "token_endpoint_auth_methods_supported").Should().Equal("none");
        Strings(metadata, "code_challenge_methods_supported").Should().Equal("S256");
        Strings(metadata, "grant_types_supported").Should().BeEquivalentTo("authorization_code", "refresh_token");
    }

    private static string[] Strings(JsonElement metadata, string name) =>
        metadata.GetProperty(name).EnumerateArray().Select(e => e.GetString()!).ToArray();
}
