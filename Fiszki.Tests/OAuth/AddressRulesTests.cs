using System.Net;
using FluentAssertions;
using Fiszki.OAuth.ClientMetadata;
using Xunit;

namespace Fiszki.Tests.OAuth;

public class AddressRulesTests
{
    [Theory]
    [InlineData("93.184.215.14", true)]
    [InlineData("8.8.8.8", true)]
    [InlineData("2606:4700:4700::1111", true)]
    [InlineData("10.0.0.5", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.31.255.255", false)]
    [InlineData("192.168.1.10", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("169.254.169.254", false)] // cloud instance metadata
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("255.255.255.255", false)]
    [InlineData("::1", false)]
    [InlineData("::", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("ff02::1", false)]
    [InlineData("::ffff:10.0.0.5", false)]
    [InlineData("::ffff:93.184.215.14", true)]
    [InlineData("2001:db8::1", false)]
    public void OnlyPublicAddressesAreReachable(string address, bool expected) =>
        NetworkAddressPolicy.IsPublic(IPAddress.Parse(address)).Should().Be(expected);

    [Theory]
    [InlineData("https://callback.example.net/oauth", true)]
    [InlineData("http://localhost/callback", true)]
    [InlineData("http://127.0.0.1:33418/", true)]
    [InlineData("http://[::1]/cb", true)]
    [InlineData("http://example.com/callback", false)]
    [InlineData("https://example.com/cb#x", false)]
    [InlineData("myapp://callback", false)]
    [InlineData("not a url", false)]
    public void AllowedRedirectAddresses(string address, bool expected) =>
        RedirectUriRules.IsAllowed(address).Should().Be(expected);

    [Theory]
    [InlineData("http://127.0.0.1:53682/callback", true)]   // loopback, other port
    [InlineData("http://localhost:3118/callback", true)]
    [InlineData("http://127.0.0.1/callback", true)]         // exact
    [InlineData("http://127.0.0.1:53682/other", false)]     // other path
    [InlineData("http://localhost:3118/callback?x=1", false)]
    [InlineData("http://192.168.0.2:53682/callback", false)]
    public void LoopbackPortIsIgnored(string requested, bool expected) =>
        RedirectUriRules.Matches(requested, new[] { "http://127.0.0.1/callback", "http://localhost/callback" })
            .Should().Be(expected);

    [Theory]
    [InlineData("https://callback.example.net/oauth", true)]
    [InlineData("https://callback.example.net:8443/oauth", false)] // HTTPS port is never ignored
    [InlineData("https://callback.example.net/oauth/", false)]
    [InlineData("https://evil.example.com/oauth", false)]
    public void HttpsAddressesMatchExactly(string requested, bool expected) =>
        RedirectUriRules.Matches(requested, new[] { "https://callback.example.net/oauth" }).Should().Be(expected);
}
