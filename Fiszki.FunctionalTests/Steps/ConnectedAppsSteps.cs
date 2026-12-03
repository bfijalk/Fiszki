using System.Text.Json;
using Fiszki.FunctionalTests.Constants;
using Fiszki.FunctionalTests.PageObjects;
using Fiszki.FunctionalTests.Steps.Base;
using Fiszki.FunctionalTests.Support;
using FluentAssertions;
using Microsoft.Playwright;
using TechTalk.SpecFlow;

namespace Fiszki.FunctionalTests.Steps;

/// <summary>Steps for the Connected apps page (spec connected-apps).</summary>
[Binding]
public class ConnectedAppsSteps : BaseSteps
{
    private const string ClientKey = "ConnectedTestClient";
    private readonly ScenarioContext _scenarioContext;

    public ConnectedAppsSteps(ScenarioContext scenarioContext) : base(scenarioContext) => _scenarioContext = scenarioContext;

    private IPage Page => (IPage)_scenarioContext[TestContextKeys.Page];

    [Given("the test client is connected to my account")]
    public async Task GivenTheTestClientIsConnectedToMyAccount()
    {
        var client = GetPage<OAuthAuthorizationPage>();
        await client.ConnectAsync(
            _scenarioContext[TestContextKeys.TestUserEmail]!.ToString()!,
            _scenarioContext[TestContextKeys.TestUserPassword]!.ToString()!);
        _scenarioContext[ClientKey] = client;
    }

    /// <summary>Through the menu: a full page load would end the web app login, which lives in the circuit.</summary>
    [When("I open the Connected apps page")]
    public async Task WhenIOpenTheConnectedAppsPage()
    {
        await Page.GetByTestId("nav-connected-apps").ClickAsync();
        await Page.GetByTestId("connected-apps-page").WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = TestConstants.Timeouts.ElementWaitMs });
        await Page.GetByTestId("connected-apps-loading").WaitForAsync(new() { State = WaitForSelectorState.Detached, Timeout = TestConstants.Timeouts.ElementWaitMs });
    }

    [Then("I should see that no apps are connected")]
    public async Task ThenIShouldSeeThatNoAppsAreConnected()
    {
        var empty = Page.GetByTestId("connected-apps-empty");
        await empty.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = TestConstants.Timeouts.ElementWaitMs });
        (await empty.InnerTextAsync()).Should().Be("No apps are connected to your account.");
    }

    [Then("I should see {string} in my connected apps")]
    public async Task ThenIShouldSeeInMyConnectedApps(string appName)
    {
        var row = Row(appName);
        await row.WaitForAsync(new() { State = WaitForSelectorState.Visible, Timeout = TestConstants.Timeouts.ElementWaitMs });
        (await row.GetByTestId("connected-app-scopes").InnerTextAsync()).Should()
            .Contain("Read the leaderboard").And.Contain("Read your flashcards");
        (await row.GetByTestId("connected-app-date").InnerTextAsync()).Should().StartWith("Allowed ");
    }

    [When("I start disconnecting {string}")]
    public async Task WhenIStartDisconnecting(string appName)
    {
        await Row(appName).GetByTestId("connected-app-disconnect").ClickAsync();
        await Page.GetByTestId("disconnect-confirmation-modal").WaitForAsync(new() { State = WaitForSelectorState.Visible });
    }

    [When("I cancel the disconnect")]
    public async Task WhenICancelTheDisconnect()
    {
        await Page.GetByTestId("cancel-disconnect-button").ClickAsync();
        await Page.GetByTestId("disconnect-confirmation-modal").WaitForAsync(new() { State = WaitForSelectorState.Detached });
    }

    [When("I confirm the disconnect")]
    public async Task WhenIConfirmTheDisconnect()
    {
        await Page.GetByTestId("confirm-disconnect-button").ClickAsync();
        await Page.GetByTestId("disconnect-confirmation-modal").WaitForAsync(new() { State = WaitForSelectorState.Detached });
    }

    [Then("the test client's refresh token should be refused")]
    public async Task ThenTheTestClientsRefreshTokenShouldBeRefused()
    {
        var client = (OAuthAuthorizationPage)_scenarioContext[ClientKey];
        var response = await client.RefreshAsync();
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("error").GetString().Should().Be("invalid_grant");
    }

    [Then("the test client's refresh token should still work")]
    public async Task ThenTheTestClientsRefreshTokenShouldStillWork()
    {
        var client = (OAuthAuthorizationPage)_scenarioContext[ClientKey];
        var response = await client.RefreshAsync();
        response.IsSuccessStatusCode.Should().BeTrue(await response.Content.ReadAsStringAsync());
    }

    private ILocator Row(string appName) =>
        Page.GetByTestId("connected-app-row").Filter(new() { Has = Page.GetByTestId("connected-app-name").GetByText(appName, new() { Exact = true }) });
}
