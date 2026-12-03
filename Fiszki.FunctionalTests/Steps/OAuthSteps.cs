using System.Net;
using System.Text.Json;
using Fiszki.FunctionalTests.Constants;
using Fiszki.FunctionalTests.PageObjects;
using Fiszki.FunctionalTests.Steps.Base;
using Fiszki.FunctionalTests.Support;
using FluentAssertions;
using Microsoft.Playwright;
using TechTalk.SpecFlow;

namespace Fiszki.FunctionalTests.Steps;

/// <summary>Steps for connecting an app with OAuth (change add-oauth-authorization-server).</summary>
[Binding]
public class OAuthSteps : BaseSteps
{
    private readonly ScenarioContext _scenarioContext;
    private OAuthAuthorizationPage? _page;

    public OAuthSteps(ScenarioContext scenarioContext) : base(scenarioContext) => _scenarioContext = scenarioContext;

    private OAuthAuthorizationPage OAuthPage => _page ??= GetPage<OAuthAuthorizationPage>();

    /// <summary>
    /// A fresh account per run: consent is remembered for the app's lifetime, so a shared seeded user would
    /// skip the consent page on the second run against the same app.
    /// </summary>
    [Given("I have a new Fiszki account")]
    public async Task GivenIHaveANewFiszkiAccount()
    {
        var email = $"oauth-{Guid.NewGuid():N}@example.com";
        const string password = "Secret123";
        var page = OAuthPage.PageInstance;
        var baseUrl = (string)_scenarioContext[TestContextKeys.BaseUrl];

        await page.GotoAsync(baseUrl.TrimEnd('/') + "/register");
        await page.GetByTestId("email-input").FillAsync(email);
        await page.GetByTestId("password-input").FillAsync(password);
        await page.GetByTestId("password-confirm-input").FillAsync(password);
        await page.GetByTestId("register-button").ClickAsync();
        await page.WaitForURLAsync(url => !url.Contains("/register"), new() { Timeout = TestConstants.Timeouts.ElementWaitMs });

        _scenarioContext[TestContextKeys.TestUserEmail] = email;
        _scenarioContext[TestContextKeys.TestUserPassword] = password;
    }

    [When("I open the Fiszki website")]
    public async Task WhenIOpenTheFiszkiWebsite()
    {
        var baseUrl = (string)_scenarioContext[TestContextKeys.BaseUrl];
        await OAuthPage.PageInstance.GotoAsync(baseUrl.TrimEnd('/') + "/");
    }

    [When("the test client starts an authorization")]
    public async Task WhenTheTestClientStartsAnAuthorization() => await OAuthPage.StartAuthorizationAsync();

    [Then("I should see the app sign-in page")]
    public async Task ThenIShouldSeeTheAppSignInPage()
    {
        await OAuthPage.SignInButton.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = TestConstants.Timeouts.ElementWaitMs });
        OAuthPage.PageInstance.Url.Should().Contain("/oauth/signin");
    }

    [When("I sign in to connect the app with my test user")]
    public async Task WhenISignInToConnectTheAppWithMyTestUser()
    {
        var email = _scenarioContext[TestContextKeys.TestUserEmail]!.ToString()!;
        var password = _scenarioContext[TestContextKeys.TestUserPassword]!.ToString()!;
        await OAuthPage.SignInButton.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = TestConstants.Timeouts.ElementWaitMs });
        await OAuthPage.SignInAsync(email, password);
        await OAuthPage.PageInstance.WaitForURLAsync(url => !url.Contains("/oauth/signin"),
            new() { Timeout = TestConstants.Timeouts.ElementWaitMs });
    }

    [Then("I should see the consent page for {string}")]
    public async Task ThenIShouldSeeTheConsentPageFor(string appName)
    {
        try
        {
            await OAuthPage.ConsentAppName.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = TestConstants.Timeouts.ElementWaitMs });
        }
        catch (TimeoutException)
        {
            var text = await OAuthPage.PageInstance.InnerTextAsync("body");
            throw new InvalidOperationException(
                $"The consent page did not appear. URL: {OAuthPage.PageInstance.Url}. Page text: {text[..Math.Min(text.Length, 400)]}");
        }
        (await OAuthPage.ConsentAppName.InnerTextAsync()).Should().Be(appName);
        (await OAuthPage.PageInstance.GetByTestId("oauth-consent-not-verified").IsVisibleAsync()).Should().BeTrue();
    }

    [When("I allow the app")]
    public async Task WhenIAllowTheApp() => await OAuthPage.AllowAsync();

    [Then("the test client should receive a code")]
    public void ThenTheTestClientShouldReceiveACode()
    {
        OAuthPage.Callback.Should().NotBeNull("the browser should have been sent back to the client");
        OAuthPage.CallbackParameter("code").Should().NotBeNullOrEmpty();
        OAuthPage.CallbackParameter("state").Should().Be(OAuthPage.State);
    }

    [Then("the test client can exchange the code for an access token")]
    public async Task ThenTheTestClientCanExchangeTheCodeForAnAccessToken()
    {
        var response = await OAuthPage.ExchangeCodeAsync();
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);
        using var json = JsonDocument.Parse(body);
        json.RootElement.GetProperty("access_token").GetString().Should().NotBeNullOrEmpty();
    }
}
